using System;
using NUnit.Framework;
using PastFuture.Application.Entities;
using PastFuture.Application.Items;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Tests.EditMode.Items
{
    // Item placement rules and handler (ADR-574), committed through the world change set (ADR-577); requests are
    // Commands processed at the next simulation boundary (ADR-579). Handover ID 없음.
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

        private SimulationCoordinator _simulation;

        [Test]
        public void ItemPlacementStore_RegisterTwice_KeepsCurrentPlacement()
        {
            var (service, registry) = CreateService(out var world);
            registry.TryBind(Cup, new FakePresentation(Cup), out var binding);
            Process(service, service.PickUp(new PickUpItemRequest(Actor, binding, 1f)));
            var revision = world.Revision;

            Assert.That(service.RegisterWorldItem(Cup), Is.False, "A scene reload must not reset the item.");
            Assert.That(world.Revision, Is.EqualTo(revision), "Re-registering changes nothing.");
            Assert.That(world.Items.TryGetPlacement(Cup, out var placement), Is.True);
            Assert.That(placement, Is.EqualTo(ItemPlacement.HeldBy(Actor)));
            Assert.Throws<ArgumentException>(() => service.RegisterWorldItem(EntityId.None));
        }

        [Test]
        public void ItemPlacementStore_PickUpThenDrop_MovesBetweenWorldAndHolder()
        {
            var world = CreateWorld();

            Assert.That(Apply(world, ItemOperations.PickUp(Cup, Actor)), Is.EqualTo(WorldRuleViolation.None));
            Assert.That(world.Items.GetHeldItems(Actor), Is.EqualTo(new[] { Cup }));

            Assert.That(Apply(world, ItemOperations.Drop(Cup, Actor)), Is.EqualTo(WorldRuleViolation.None));
            Assert.That(world.Items.GetHeldItems(Actor), Is.Empty);
            world.Items.TryGetPlacement(Cup, out var placement);
            Assert.That(placement, Is.EqualTo(ItemPlacement.InWorld));
        }

        [Test]
        public void ItemPlacementStore_HeldItem_CannotBePickedUpByAnyone()
        {
            var world = CreateWorld();
            Apply(world, ItemOperations.PickUp(Cup, Actor));

            Assert.That(Apply(world, ItemOperations.PickUp(Cup, OtherActor)), Is.EqualTo(WorldRuleViolation.AlreadyHeld));
            Assert.That(Apply(world, ItemOperations.PickUp(Cup, Actor)), Is.EqualTo(WorldRuleViolation.AlreadyHeld));
            Assert.That(world.Items.GetHeldItems(OtherActor), Is.Empty);
            Assert.That(world.Items.GetHeldItems(Actor), Is.EqualTo(new[] { Cup }));
        }

        [Test]
        public void ItemPlacementStore_SecondItem_IsRejectedWhileHandsFull()
        {
            var world = CreateWorld();
            Apply(world, ItemOperations.PickUp(Cup, Actor));

            Assert.That(Apply(world, ItemOperations.PickUp(Box, Actor)), Is.EqualTo(WorldRuleViolation.HandsFull));
            world.Items.TryGetPlacement(Box, out var box);
            Assert.That(box, Is.EqualTo(ItemPlacement.InWorld), "A rejected pick-up must change nothing.");
        }

        [Test]
        public void ItemPlacementStore_DropByNonHolder_IsRejected()
        {
            var world = CreateWorld();

            Assert.That(Apply(world, ItemOperations.Drop(Cup, Actor)), Is.EqualTo(WorldRuleViolation.NotHolding));
            Apply(world, ItemOperations.PickUp(Cup, Actor));
            Assert.That(Apply(world, ItemOperations.Drop(Cup, OtherActor)), Is.EqualTo(WorldRuleViolation.NotHolding));
            Assert.That(world.Items.GetHeldItems(Actor), Is.EqualTo(new[] { Cup }));
        }

        [Test]
        public void ItemPlacementStore_UnknownItemOrInvalidActor_IsRejected()
        {
            var world = CreateWorld();
            var unknown = new EntityId(99);

            Assert.That(Apply(world, ItemOperations.PickUp(unknown, Actor)), Is.EqualTo(WorldRuleViolation.UnknownItem));
            Assert.That(Apply(world, ItemOperations.Drop(unknown, Actor)), Is.EqualTo(WorldRuleViolation.UnknownItem));
            Assert.That(Apply(world, ItemOperations.PickUp(Cup, EntityId.None)), Is.EqualTo(WorldRuleViolation.InvalidActor));
            Assert.That(Apply(world, ItemOperations.PlaceInWorld(unknown)), Is.EqualTo(WorldRuleViolation.UnknownEntity),
                "Only registered item entities can be placed.");
        }

        [Test]
        public void ItemInteractionService_PickUpInReach_WithCurrentBinding_Completes()
        {
            var (service, registry) = CreateService();
            registry.TryBind(Cup, new FakePresentation(Cup), out var binding);

            var submitted = service.PickUp(new PickUpItemRequest(Actor, binding, 1.5f));
            Assert.That(submitted.Status, Is.EqualTo(ItemInteractionStatus.Pending));
            Assert.That(service.GetHeldItems(Actor), Is.Empty, "Nothing changes before the boundary.");
            var result = Process(service, submitted);

            Assert.That(result.IsCompleted, Is.True, result.ToString());
            Assert.That(service.GetHeldItems(Actor), Is.EqualTo(new[] { Cup }));
        }

        [Test]
        public void ItemInteractionService_OutOfReach_IsRejected_AndChangesNothing()
        {
            var (service, registry) = CreateService();
            registry.TryBind(Cup, new FakePresentation(Cup), out var binding);

            Assert.That(Process(service, service.PickUp(new PickUpItemRequest(Actor, binding, service.MaxReach + 0.01f))).Status,
                Is.EqualTo(ItemInteractionStatus.OutOfReach));
            Assert.That(Process(service, service.PickUp(new PickUpItemRequest(Actor, binding, float.NaN))).Status,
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

            Assert.That(result.Status, Is.EqualTo(ItemInteractionStatus.StaleBinding), "Refused before queueing.");
            Assert.That(_simulation.PendingCommandCount, Is.EqualTo(0));
            Assert.That(service.GetHeldItems(Actor), Is.Empty);
        }

        [Test]
        public void ItemInteractionService_RuleRejection_ReportsDomainReason()
        {
            var (service, registry) = CreateService();
            registry.TryBind(Cup, new FakePresentation(Cup), out var binding);
            Process(service, service.PickUp(new PickUpItemRequest(Actor, binding, 1f)));

            var result = Process(service, service.PickUp(new PickUpItemRequest(OtherActor, binding, 1f)));
            var drop = Process(service, service.Drop(new DropItemRequest(OtherActor, Cup)));

            Assert.That(result.Status, Is.EqualTo(ItemInteractionStatus.RuleRejected));
            Assert.That(result.Violation, Is.EqualTo(WorldRuleViolation.AlreadyHeld));
            Assert.That(drop.Status, Is.EqualTo(ItemInteractionStatus.RuleRejected));
            Assert.That(drop.Violation, Is.EqualTo(WorldRuleViolation.NotHolding));
            Assert.That(service.GetHeldItems(Actor), Is.EqualTo(new[] { Cup }));
        }

        private (ItemInteractionService service, EntityPresentationRegistry registry) CreateService() => CreateService(out _);

        private (ItemInteractionService service, EntityPresentationRegistry registry) CreateService(out RuntimeWorldState world)
        {
            world = CreateWorld();
            var registry = new EntityPresentationRegistry();
            _simulation = new SimulationCoordinator(world, new GameClock());
            return (new ItemInteractionService(_simulation, registry), registry);
        }

        /// <summary>Runs the next boundary (as the next frame's Tick does) and returns the final result.</summary>
        private ItemInteractionResult Process(ItemInteractionService service, ItemInteractionResult submitted)
        {
            _simulation.Tick(0);
            var result = service.Refresh(submitted);
            Assert.That(result.IsPending, Is.False, "Still pending after a boundary.");
            return result;
        }

        /// <summary>
        /// A world with Actor and OtherActor registered as actors (Player/NPC Commands need one, ADR-581) and Cup and Box
        /// registered as items lying in the world.
        /// </summary>
        internal static RuntimeWorldState CreateWorld()
        {
            var world = new RuntimeWorldState(new SessionId(new Guid("11111111-2222-3333-4444-555555555555")), LoopId.First);
            var change = world.BeginChange(GameTime.Start)
                .Add(EntityOperations.Register(Actor, EntityKind.Actor))
                .Add(EntityOperations.Register(OtherActor, EntityKind.Actor))
                .Add(EntityOperations.Register(Cup, EntityKind.Item))
                .Add(ItemOperations.PlaceInWorld(Cup))
                .Add(EntityOperations.Register(Box, EntityKind.Item))
                .Add(ItemOperations.PlaceInWorld(Box))
                .Build();
            Assert.That(world.Commit(change).IsCommitted, Is.True);
            return world;
        }

        /// <summary>Commits one operation and returns the rule it broke, or None.</summary>
        internal static WorldRuleViolation Apply(RuntimeWorldState world, WorldOperation operation) =>
            world.Commit(world.BeginChange(GameTime.Start).Add(operation).Build()).Violation;
    }
}
