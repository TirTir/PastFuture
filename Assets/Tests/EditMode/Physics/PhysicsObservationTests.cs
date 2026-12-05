using System;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Entities;
using PastFuture.Application.Physics;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
using PastFuture.Tests.EditMode.Items;

namespace PastFuture.Tests.EditMode.Physics
{
    // Physics observation processing and item resting position (ADR-575; rest applied as a phase-1 Command, ADR-579). Handover ID 없음
    // (ADR-503 "no duplicate contact episodes" is a title only; UNITY_T014 is about damage, which does not exist yet).
    [Category("Physics")]
    public sealed class PhysicsObservationTests
    {
        private static readonly EntityId Actor = new EntityId(10);
        private static readonly EntityId Box = new EntityId(21); // registered as an item by ItemPlacementTests.CreateWorld
        private static readonly EntityId Table = new EntityId(30);
        private static readonly EntityId Wall = new EntityId(31);
        private static readonly WorldPosition Here = new WorldPosition(1f, 0.15f, 2f);
        private const long FloorKey = 777;

        private sealed class FakePresentation : IEntityPresentation
        {
            public FakePresentation(EntityId id) => EntityId = id;

            public EntityId EntityId { get; }

            public string DebugName => EntityId.ToString();
        }

        private RuntimeWorldState _world;
        private EntityPresentationRegistry _registry;
        private SimulationCoordinator _simulation;
        private PhysicsObservationProcessor _processor;

        [SetUp]
        public void SetUp()
        {
            _world = ItemPlacementTests.CreateWorld();
            _registry = new EntityPresentationRegistry();
            _simulation = new SimulationCoordinator(_world, new GameClock());
            _processor = new PhysicsObservationProcessor(_simulation, _registry, logCapacity: 3);
        }

        [Test]
        public void WorldPosition_NonFinite_Throws()
        {
            Assert.Throws<ArgumentException>(() => new WorldPosition(float.NaN, 0f, 0f));
            Assert.Throws<ArgumentException>(() => new WorldPosition(0f, float.PositiveInfinity, 0f));
        }

        [Test]
        public void ItemPlacementStore_RestingPosition_OnlyForInWorldItems_AndClearedOnPickUp()
        {
            Assert.That(_world.Items.TryGetRestingPosition(Box, out _), Is.False, "Unknown until observed.");
            Assert.That(ItemPlacementTests.Apply(_world, ItemOperations.RecordResting(Box, Here)), Is.EqualTo(WorldRuleViolation.None));
            Assert.That(_world.Items.TryGetRestingPosition(Box, out var position), Is.True);
            Assert.That(position, Is.EqualTo(Here));

            ItemPlacementTests.Apply(_world, ItemOperations.PickUp(Box, Actor));
            Assert.That(_world.Items.TryGetRestingPosition(Box, out _), Is.False);
            Assert.That(ItemPlacementTests.Apply(_world, ItemOperations.RecordResting(Box, Here)), Is.EqualTo(WorldRuleViolation.NotInWorld));
            Assert.That(ItemPlacementTests.Apply(_world, ItemOperations.RecordResting(new EntityId(99), Here)), Is.EqualTo(WorldRuleViolation.UnknownItem));
        }

        [Test]
        public void Processor_CameToRest_UpdatesItemRestingPosition()
        {
            var box = Bind(Box);

            Assert.That(_processor.Submit(Rest(box, Here)), Is.EqualTo(PhysicsObservationStatus.Accepted));
            Assert.That(_world.Items.TryGetRestingPosition(Box, out _), Is.False, "Applied at the next boundary (ADR-579).");
            _simulation.Tick(0);

            Assert.That(_world.Items.TryGetRestingPosition(Box, out var position), Is.True);
            Assert.That(position, Is.EqualTo(Here));
        }

        [Test]
        public void Processor_RestForHeldItem_IsRejected_AndChangesNothing()
        {
            var box = Bind(Box);
            ItemPlacementTests.Apply(_world, ItemOperations.PickUp(Box, Actor));

            Assert.That(_processor.Submit(Rest(box, Here)), Is.EqualTo(PhysicsObservationStatus.RuleRejected));
            Assert.That(_simulation.PendingCommandCount, Is.EqualTo(0));
            _simulation.Tick(0);
            Assert.That(_world.Items.TryGetRestingPosition(Box, out _), Is.False);
            Assert.That(_processor.AcceptedCount, Is.EqualTo(0));
        }

        [Test]
        public void Processor_RestForNonItem_IsAccepted_WithoutDomainChange()
        {
            var table = Bind(Table);

            Assert.That(_processor.Submit(Rest(table, Here)), Is.EqualTo(PhysicsObservationStatus.Accepted));
            Assert.That(_simulation.PendingCommandCount, Is.EqualTo(0), "No Command for a non-item.");
            Assert.That(_world.Items.TryGetPlacement(Table, out _), Is.False);
        }

        [Test]
        public void Processor_StaleSourceOrTarget_IsRejected()
        {
            var oldBox = Bind(Box);
            _registry.Unbind(oldBox);
            var newBox = Bind(Box);
            var oldTable = Bind(Table);
            _registry.Unbind(oldTable);

            Assert.That(_processor.Submit(Rest(oldBox, Here)), Is.EqualTo(PhysicsObservationStatus.StaleBinding));
            Assert.That(_processor.Submit(Contact(PhysicsObservationType.ContactBegan, newBox, oldTable)),
                Is.EqualTo(PhysicsObservationStatus.StaleBinding));
            _simulation.Tick(0);
            Assert.That(_world.Items.TryGetRestingPosition(Box, out _), Is.False);
            Assert.That(_processor.OpenEpisodeCount, Is.EqualTo(0));
        }

        [Test]
        public void Processor_RepeatedContactBegan_InOneEpisode_IsDropped_AndNewEpisodeAfterEnd()
        {
            var box = Bind(Box);
            var began = ContactWithFloor(PhysicsObservationType.ContactBegan, box);

            Assert.That(_processor.Submit(began), Is.EqualTo(PhysicsObservationStatus.Accepted));
            Assert.That(_processor.Submit(began), Is.EqualTo(PhysicsObservationStatus.DuplicateEpisode));
            Assert.That(_processor.OpenEpisodeCount, Is.EqualTo(1));

            Assert.That(_processor.Submit(ContactWithFloor(PhysicsObservationType.ContactEnded, box)), Is.EqualTo(PhysicsObservationStatus.Accepted));
            Assert.That(_processor.Submit(ContactWithFloor(PhysicsObservationType.ContactEnded, box)), Is.EqualTo(PhysicsObservationStatus.NoOpenEpisode));
            Assert.That(_processor.Submit(began), Is.EqualTo(PhysicsObservationStatus.Accepted), "A new contact after the end is a new episode.");
        }

        [Test]
        public void Processor_DifferentTargets_AreSeparateEpisodes()
        {
            var box = Bind(Box);
            var table = Bind(Table);
            var wall = Bind(Wall);

            Assert.That(_processor.Submit(Contact(PhysicsObservationType.ContactBegan, box, table)), Is.EqualTo(PhysicsObservationStatus.Accepted));
            Assert.That(_processor.Submit(Contact(PhysicsObservationType.ContactBegan, box, wall)), Is.EqualTo(PhysicsObservationStatus.Accepted));
            Assert.That(_processor.Submit(ContactWithFloor(PhysicsObservationType.ContactBegan, box)), Is.EqualTo(PhysicsObservationStatus.Accepted));
            Assert.That(_processor.OpenEpisodeCount, Is.EqualTo(3));
        }

        [Test]
        public void Processor_EpisodeOfDestroyedView_IsPruned_AndRebindStartsFresh()
        {
            var oldBox = Bind(Box);
            _processor.Submit(ContactWithFloor(PhysicsObservationType.ContactBegan, oldBox));
            _registry.Unbind(oldBox); // view destroyed mid-contact, no ContactEnded arrives
            var newBox = Bind(Box);

            Assert.That(_processor.Submit(ContactWithFloor(PhysicsObservationType.ContactBegan, newBox)), Is.EqualTo(PhysicsObservationStatus.Accepted));
            Assert.That(_processor.OpenEpisodeCount, Is.EqualTo(1), "The old view's episode must be gone.");
        }

        [Test]
        public void Processor_AcceptedObservations_GetIncreasingIds_AndLogIsBounded()
        {
            var box = Bind(Box);
            for (var i = 0; i < 5; i++)
            {
                _processor.Submit(Rest(box, new WorldPosition(i, 0f, 0f)));
            }

            Assert.That(_processor.AcceptedCount, Is.EqualTo(5));
            _simulation.Tick(0);
            Assert.That(_world.Items.TryGetRestingPosition(Box, out var last), Is.True);
            Assert.That(last, Is.EqualTo(new WorldPosition(4, 0f, 0f)), "Rest Commands apply in acceptance order.");
            Assert.That(_processor.RecentAccepted.Select(o => o.Id), Is.EqualTo(new long[] { 3, 4, 5 }));
            Assert.That(_processor.Submit(default), Is.EqualTo(PhysicsObservationStatus.Malformed));
        }

        private EntityBinding Bind(EntityId id)
        {
            Assert.That(_registry.TryBind(id, new FakePresentation(id), out var binding), Is.EqualTo(BindResult.Bound));
            return binding;
        }

        private static PhysicsObservation Rest(EntityBinding source, WorldPosition position) =>
            new PhysicsObservation(PhysicsObservationType.CameToRest, source, default, 0, 1, position, 0f);

        private static PhysicsObservation Contact(PhysicsObservationType type, EntityBinding source, EntityBinding target) =>
            new PhysicsObservation(type, source, target, 0, 1, Here, 1f);

        private static PhysicsObservation ContactWithFloor(PhysicsObservationType type, EntityBinding source) =>
            new PhysicsObservation(type, source, default, FloorKey, 1, Here, 1f);
    }
}
