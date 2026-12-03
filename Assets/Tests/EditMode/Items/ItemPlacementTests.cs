using System;
using NUnit.Framework;
using PastFuture.Application.Entities;
using PastFuture.Application.Items;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;

namespace PastFuture.Tests.EditMode.Items
{
    // Item placement store and handler (ADR-574). Handover ID 없음.
    [Category("Items")]
    public sealed class ItemPlacementTests
    {
        private static readonly EntityId Actor = new EntityId(10);
        private static readonly EntityId OtherActor = new EntityId(11);
        private static readonly EntityId Cup = new EntityId(20);
        private static readonly EntityId Box = new EntityId(21);

        private sealed class FakePresentation : IEntityPresentation
        {
            public FakePresentation(EntityId id) => EntityId = id;

            public EntityId EntityId { get; }

            public string DebugName => EntityId.ToString();
        }

        [Test]
        public void ItemPlacementStore_RegisterTwice_KeepsCurrentPlacement()
        {
            var store = new ItemPlacementStore();
            Assert.That(store.RegisterInWorld(Cup), Is.True);
            store.PickUp(Cup, Actor);

            Assert.That(store.RegisterInWorld(Cup), Is.False, "A scene reload must not reset the item.");
            Assert.That(store.TryGetPlacement(Cup, out var placement), Is.True);
            Assert.That(placement, Is.EqualTo(ItemPlacement.HeldBy(Actor)));
            Assert.Throws<ArgumentException>(() => store.RegisterInWorld(EntityId.None));
        }

        [Test]
        public void ItemPlacementStore_PickUpThenDrop_MovesBetweenWorldAndHolder()
        {
            var store = new ItemPlacementStore();
            store.RegisterInWorld(Cup);

            Assert.That(store.PickUp(Cup, Actor), Is.EqualTo(ItemPlacementResult.Completed));
            Assert.That(store.GetHeldItems(Actor), Is.EqualTo(new[] { Cup }));

            Assert.That(store.Drop(Cup, Actor), Is.EqualTo(ItemPlacementResult.Completed));
            Assert.That(store.GetHeldItems(Actor), Is.Empty);
            store.TryGetPlacement(Cup, out var placement);
            Assert.That(placement, Is.EqualTo(ItemPlacement.InWorld));
        }

        [Test]
        public void ItemPlacementStore_HeldItem_CannotBePickedUpByAnyone()
        {
            var store = new ItemPlacementStore();
            store.RegisterInWorld(Cup);
            store.PickUp(Cup, Actor);

            Assert.That(store.PickUp(Cup, OtherActor), Is.EqualTo(ItemPlacementResult.AlreadyHeld));
            Assert.That(store.PickUp(Cup, Actor), Is.EqualTo(ItemPlacementResult.AlreadyHeld));
            Assert.That(store.GetHeldItems(OtherActor), Is.Empty);
            Assert.That(store.GetHeldItems(Actor), Is.EqualTo(new[] { Cup }));
        }

        [Test]
        public void ItemPlacementStore_SecondItem_IsRejectedWhileHandsFull()
        {
            var store = new ItemPlacementStore();
            store.RegisterInWorld(Cup);
            store.RegisterInWorld(Box);
            store.PickUp(Cup, Actor);

            Assert.That(store.PickUp(Box, Actor), Is.EqualTo(ItemPlacementResult.HandsFull));
            store.TryGetPlacement(Box, out var box);
            Assert.That(box, Is.EqualTo(ItemPlacement.InWorld), "A rejected pick-up must change nothing.");
        }

        [Test]
        public void ItemPlacementStore_DropByNonHolder_IsRejected()
        {
            var store = new ItemPlacementStore();
            store.RegisterInWorld(Cup);

            Assert.That(store.Drop(Cup, Actor), Is.EqualTo(ItemPlacementResult.NotHolding));
            store.PickUp(Cup, Actor);
            Assert.That(store.Drop(Cup, OtherActor), Is.EqualTo(ItemPlacementResult.NotHolding));
            Assert.That(store.GetHeldItems(Actor), Is.EqualTo(new[] { Cup }));
        }

        [Test]
        public void ItemPlacementStore_UnknownItemOrInvalidActor_IsRejected()
        {
            var store = new ItemPlacementStore();
            store.RegisterInWorld(Cup);

            Assert.That(store.PickUp(Box, Actor), Is.EqualTo(ItemPlacementResult.UnknownItem));
            Assert.That(store.Drop(Box, Actor), Is.EqualTo(ItemPlacementResult.UnknownItem));
            Assert.That(store.PickUp(Cup, EntityId.None), Is.EqualTo(ItemPlacementResult.InvalidActor));
        }

        [Test]
        public void ItemInteractionService_PickUpInReach_WithCurrentBinding_Completes()
        {
            var (service, registry) = CreateService();
            registry.TryBind(Cup, new FakePresentation(Cup), out var binding);

            var result = service.PickUp(new PickUpItemRequest(Actor, binding, 1.5f));

            Assert.That(result.IsCompleted, Is.True, result.ToString());
            Assert.That(service.GetHeldItems(Actor), Is.EqualTo(new[] { Cup }));
        }

        [Test]
        public void ItemInteractionService_OutOfReach_IsRejected_AndChangesNothing()
        {
            var (service, registry) = CreateService();
            registry.TryBind(Cup, new FakePresentation(Cup), out var binding);

            Assert.That(service.PickUp(new PickUpItemRequest(Actor, binding, service.MaxReach + 0.01f)).Status,
                Is.EqualTo(ItemInteractionStatus.OutOfReach));
            Assert.That(service.PickUp(new PickUpItemRequest(Actor, binding, float.NaN)).Status,
                Is.EqualTo(ItemInteractionStatus.OutOfReach));
            Assert.That(service.GetHeldItems(Actor), Is.Empty);
        }

        [Test]
        public void ItemInteractionService_StaleBinding_IsRejected_AndChangesNothing()
        {
            var (service, registry) = CreateService();
            registry.TryBind(Cup, new FakePresentation(Cup), out var oldBinding);
            registry.Unbind(oldBinding);
            registry.TryBind(Cup, new FakePresentation(Cup), out _);

            var result = service.PickUp(new PickUpItemRequest(Actor, oldBinding, 1f));

            Assert.That(result.Status, Is.EqualTo(ItemInteractionStatus.StaleBinding));
            Assert.That(service.GetHeldItems(Actor), Is.Empty);
        }

        [Test]
        public void ItemInteractionService_RuleRejection_ReportsDomainReason()
        {
            var (service, registry) = CreateService();
            registry.TryBind(Cup, new FakePresentation(Cup), out var binding);
            service.PickUp(new PickUpItemRequest(Actor, binding, 1f));

            var result = service.PickUp(new PickUpItemRequest(OtherActor, binding, 1f));
            var drop = service.Drop(new DropItemRequest(OtherActor, Cup));

            Assert.That(result.Status, Is.EqualTo(ItemInteractionStatus.RuleRejected));
            Assert.That(result.PlacementResult, Is.EqualTo(ItemPlacementResult.AlreadyHeld));
            Assert.That(drop.PlacementResult, Is.EqualTo(ItemPlacementResult.NotHolding));
            Assert.That(service.GetHeldItems(Actor), Is.EqualTo(new[] { Cup }));
        }

        private static (ItemInteractionService service, EntityPresentationRegistry registry) CreateService()
        {
            var store = new ItemPlacementStore();
            store.RegisterInWorld(Cup);
            store.RegisterInWorld(Box);
            var registry = new EntityPresentationRegistry();
            return (new ItemInteractionService(store, registry), registry);
        }
    }
}
