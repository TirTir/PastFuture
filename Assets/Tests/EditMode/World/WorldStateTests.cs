using System;
using System.Linq;
using NUnit.Framework;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Tests.EditMode.World
{
    // RuntimeWorldState, WorldChangeSet commit, IdAllocator and ID ranges (ADR-577).
    // Handover ID 없음 (WS_T001~020 exist only as a range; their individual meanings are not in the source).
    [Category("World")]
    public sealed class WorldStateTests
    {
        private static readonly SessionId Session = new SessionId(new Guid("aaaaaaaa-0000-0000-0000-000000000001"));
        private static readonly EntityId Actor = new EntityId(10);
        private static readonly EntityId Cup = new EntityId(20);
        private static readonly EntityId Box = new EntityId(21);
        private static readonly WorldPosition Here = new WorldPosition(1f, 0f, 2f);

        /// <summary>Applies like any operation would, then throws: simulates a bug inside a store.</summary>
        private sealed class ThrowingOperation : WorldOperation
        {
            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context) =>
                throw new InvalidOperationException("boom");
        }

        [Test]
        public void EntityIdRanges_Classify_UsesBandBoundaries()
        {
            Assert.That(EntityIdRanges.Classify(EntityId.None), Is.EqualTo(EntityIdRange.None));
            Assert.That(EntityIdRanges.Classify(new EntityId(1)), Is.EqualTo(EntityIdRange.ContentFixed));
            Assert.That(EntityIdRanges.Classify(new EntityId(899_999)), Is.EqualTo(EntityIdRange.ContentFixed));
            Assert.That(EntityIdRanges.Classify(new EntityId(900_000)), Is.EqualTo(EntityIdRange.TestFixture));
            Assert.That(EntityIdRanges.Classify(new EntityId(900_201)), Is.EqualTo(EntityIdRange.TestFixture), "M1 test room cup.");
            Assert.That(EntityIdRanges.Classify(new EntityId(999_999)), Is.EqualTo(EntityIdRange.TestFixture));
            Assert.That(EntityIdRanges.Classify(new EntityId(1_000_000)), Is.EqualTo(EntityIdRange.Dynamic));
            Assert.That(EntityIdRanges.Classify(new EntityId(long.MaxValue)), Is.EqualTo(EntityIdRange.Dynamic));
        }

        [Test]
        public void SessionLoopAndLoopEntityRef_RejectInvalid_AndDistinguishLoops()
        {
            Assert.Throws<ArgumentException>(() => new SessionId(Guid.Empty));
            Assert.Throws<ArgumentOutOfRangeException>(() => new LoopId(0));
            Assert.That(LoopId.First.ToString(), Is.EqualTo("Loop#001"));

            var dynamicId = new EntityId(EntityIdRanges.DynamicMin);
            var inLoop1 = new LoopEntityRef(Session, LoopId.First, dynamicId);
            var inLoop2 = new LoopEntityRef(Session, new LoopId(2), dynamicId);
            Assert.That(inLoop1, Is.Not.EqualTo(inLoop2), "The same dynamic value in another loop is another entity.");
            Assert.That(inLoop1, Is.EqualTo(new LoopEntityRef(Session, LoopId.First, dynamicId)));
            Assert.Throws<ArgumentException>(() => new LoopEntityRef(Session, LoopId.None, dynamicId));
        }

        [Test]
        public void Commit_SeveralOperations_IncreasesRevisionOnce_WithTransactionAndOrderedEvents()
        {
            var world = NewWorld();
            Assert.That(world.Revision, Is.EqualTo(0));

            var result = world.Commit(world.BeginChange(GameTime.Start)
                .Add(EntityOperations.Register(Cup, EntityKind.Item))
                .Add(ItemOperations.PlaceInWorld(Cup))
                .Add(ItemOperations.PickUp(Cup, Actor))
                .Build());

            Assert.That(result.Status, Is.EqualTo(WorldCommitStatus.Committed), result.ToString());
            Assert.That(result.TransactionId, Is.EqualTo(1));
            Assert.That(world.Revision, Is.EqualTo(1));
            Assert.That(world.LastTransactionId, Is.EqualTo(1));
            Assert.That(result.Events.Select(e => e.Type), Is.EqualTo(new[]
            {
                WorldEventType.EntityRegistered, WorldEventType.ItemPlacedInWorld, WorldEventType.ItemPickedUp,
            }));
            Assert.That(result.Events.Select(e => e.Sequence), Is.EqualTo(new long[] { 1, 2, 3 }));
            Assert.That(result.Events.All(e => e.TransactionId == 1 && e.Revision == 1), Is.True);
            Assert.That(result.Events[2].Related, Is.EqualTo(Actor));

            var second = world.Commit(world.BeginChange(GameTime.Start).Add(ItemOperations.Drop(Cup, Actor)).Build());
            Assert.That(second.TransactionId, Is.EqualTo(2));
            Assert.That(second.Events.Single().Sequence, Is.EqualTo(4), "Event sequence continues across transactions.");
        }

        [Test]
        public void Commit_RejectedOperation_UndoesEarlierOperations_AndKeepsRevision()
        {
            var world = WorldWithItems();
            Apply(world, ItemOperations.RecordResting(Cup, Here));
            var revision = world.Revision;
            var transaction = world.LastTransactionId;

            // The pick-up and the new entity apply, then the second pick-up breaks the one-hand rule.
            var result = world.Commit(world.BeginChange(GameTime.Start)
                .Add(ItemOperations.PickUp(Cup, Actor))
                .Add(EntityOperations.Register(new EntityId(30), EntityKind.Actor))
                .Add(ItemOperations.PickUp(Box, Actor))
                .Build());

            Assert.That(result.Status, Is.EqualTo(WorldCommitStatus.Rejected));
            Assert.That(result.FailedOperationIndex, Is.EqualTo(2));
            Assert.That(result.Violation, Is.EqualTo(WorldRuleViolation.HandsFull));
            Assert.That(result.Events, Is.Empty);
            Assert.That(world.Revision, Is.EqualTo(revision));
            Assert.That(world.LastTransactionId, Is.EqualTo(transaction));
            Assert.That(world.Items.TryGetPlacement(Cup, out var cup), Is.True);
            Assert.That(cup, Is.EqualTo(ItemPlacement.InWorld), "The earlier pick-up must be undone.");
            Assert.That(world.Items.TryGetRestingPosition(Cup, out var resting), Is.True, "The cleared resting position must come back.");
            Assert.That(resting, Is.EqualTo(Here));
            Assert.That(world.Entities.Contains(new EntityId(30)), Is.False, "The registration must be undone.");
        }

        [Test]
        public void Commit_OperationThrows_UndoesEverything_AndRethrows()
        {
            var world = WorldWithItems();
            var revision = world.Revision;

            Assert.Throws<InvalidOperationException>(() => world.Commit(world.BeginChange(GameTime.Start)
                .Add(ItemOperations.PickUp(Cup, Actor))
                .Add(new ThrowingOperation())
                .Build()));

            Assert.That(world.Revision, Is.EqualTo(revision));
            Assert.That(world.Items.GetHeldItems(Actor), Is.Empty);

            // The world is usable afterwards.
            Assert.That(Apply(world, ItemOperations.PickUp(Cup, Actor)), Is.EqualTo(WorldRuleViolation.None));
        }

        [Test]
        public void Commit_WithoutEffectiveChange_KeepsRevision()
        {
            var world = WorldWithItems();
            Apply(world, ItemOperations.RecordResting(Cup, Here));
            var revision = world.Revision;
            var transaction = world.LastTransactionId;

            var empty = world.Commit(world.BeginChange(GameTime.Start).Build());
            var repeat = world.Commit(world.BeginChange(GameTime.Start)
                .Add(EntityOperations.Register(Cup, EntityKind.Item))
                .Add(ItemOperations.PlaceInWorld(Cup))
                .Add(ItemOperations.RecordResting(Cup, Here))
                .Build());

            Assert.That(empty.Status, Is.EqualTo(WorldCommitStatus.NoChange));
            Assert.That(repeat.Status, Is.EqualTo(WorldCommitStatus.NoChange));
            Assert.That(repeat.Succeeded, Is.True);
            Assert.That(repeat.Events, Is.Empty);
            Assert.That(world.Revision, Is.EqualTo(revision));
            Assert.That(world.LastTransactionId, Is.EqualTo(transaction));
        }

        [Test]
        public void Commit_StaleExpectedRevision_OrOtherLoop_IsRefused_AndChangesNothing()
        {
            var world = WorldWithItems();
            var stale = world.BeginChange(GameTime.Start).Add(ItemOperations.PickUp(Cup, Actor)).Build();
            Apply(world, ItemOperations.RecordResting(Box, Here)); // someone else commits first
            var revision = world.Revision;

            var conflict = world.Commit(stale);
            var otherLoop = world.Commit(new WorldChangeSet(new LoopId(2), null, GameTime.Start, new[] { ItemOperations.PickUp(Cup, Actor) }));

            Assert.That(conflict.Status, Is.EqualTo(WorldCommitStatus.RevisionConflict));
            Assert.That(otherLoop.Status, Is.EqualTo(WorldCommitStatus.WrongLoop));
            Assert.That(world.Revision, Is.EqualTo(revision));
            Assert.That(world.Items.GetHeldItems(Actor), Is.Empty);

            var unchecked_ = world.Commit(new WorldChangeSet(LoopId.First, null, GameTime.Start, new[] { ItemOperations.PickUp(Cup, Actor) }));
            Assert.That(unchecked_.IsCommitted, Is.True, "Without an expected revision only the rules are checked.");
        }

        [Test]
        public void IdAllocator_AllocatesInOrder_OnlyWhenTheChangeSetCommits()
        {
            var world = NewWorld();
            Assert.That(world.Ids.NextValue, Is.EqualTo(EntityIdRanges.DynamicMin));

            // Rejected set: the reserved IDs are not handed out.
            var rejected = world.BeginChange(GameTime.Start);
            var lost = rejected.AllocateDynamicId();
            rejected.Add(EntityOperations.Register(lost, EntityKind.Item)).Add(ItemOperations.PickUp(lost, Actor));
            Assert.That(world.Commit(rejected.Build()).Status, Is.EqualTo(WorldCommitStatus.Rejected));
            Assert.That(world.Ids.NextValue, Is.EqualTo(EntityIdRanges.DynamicMin));
            Assert.That(world.Entities.Contains(lost), Is.False);

            var builder = world.BeginChange(GameTime.Start);
            var first = builder.AllocateDynamicId();
            var second = builder.AllocateDynamicId();
            builder.Add(EntityOperations.Register(first, EntityKind.Item)).Add(EntityOperations.Register(second, EntityKind.Actor));
            Assert.That(world.Commit(builder.Build()).IsCommitted, Is.True);

            Assert.That(first.Value, Is.EqualTo(EntityIdRanges.DynamicMin));
            Assert.That(second.Value, Is.EqualTo(EntityIdRanges.DynamicMin + 1));
            Assert.That(world.Ids.NextValue, Is.EqualTo(EntityIdRanges.DynamicMin + 2));
            Assert.That(world.Ids.HasAllocated(first) && world.Ids.HasAllocated(second), Is.True);

            var next = world.BeginChange(GameTime.Start).AllocateDynamicId();
            Assert.That(next.Value, Is.EqualTo(EntityIdRanges.DynamicMin + 2), "Handed-out IDs are never given again.");
        }

        [Test]
        public void RegisterEntity_UnallocatedDynamicId_OrOtherKind_IsRefused()
        {
            var world = WorldWithItems();

            Assert.That(Apply(world, EntityOperations.Register(new EntityId(EntityIdRanges.DynamicMin + 5), EntityKind.Item)),
                Is.EqualTo(WorldRuleViolation.IdNotAllocated));
            Assert.That(Apply(world, EntityOperations.Register(Cup, EntityKind.Actor)), Is.EqualTo(WorldRuleViolation.EntityKindMismatch));
            Assert.That(Apply(world, EntityOperations.Register(new EntityId(900_001), EntityKind.Actor)), Is.EqualTo(WorldRuleViolation.None),
                "Fixed and test-fixture IDs are registered directly.");
            Assert.That(Apply(world, ItemOperations.PlaceInWorld(new EntityId(900_001))), Is.EqualTo(WorldRuleViolation.EntityKindMismatch),
                "An actor is not an item.");
        }

        [Test]
        public void Commit_FromInsideAnOperation_IsNotAllowed()
        {
            var world = NewWorld();
            var reentrant = new ReentrantOperation();

            Assert.Throws<InvalidOperationException>(() => world.Commit(world.BeginChange(GameTime.Start).Add(reentrant).Build()));
            Assert.That(world.Revision, Is.EqualTo(0));

            // The guard is released after the failed commit.
            Assert.That(world.Commit(world.BeginChange(GameTime.Start).Add(EntityOperations.Register(Cup, EntityKind.Item)).Build()).IsCommitted, Is.True);
        }

        private sealed class ReentrantOperation : WorldOperation
        {
            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                world.Commit(world.BeginChange(GameTime.Start).Build());
                return WorldRuleViolation.None;
            }
        }

        private static RuntimeWorldState NewWorld() => new RuntimeWorldState(Session, LoopId.First);

        private static RuntimeWorldState WorldWithItems()
        {
            var world = NewWorld();
            var result = world.Commit(world.BeginChange(GameTime.Start)
                .Add(EntityOperations.Register(Cup, EntityKind.Item))
                .Add(ItemOperations.PlaceInWorld(Cup))
                .Add(EntityOperations.Register(Box, EntityKind.Item))
                .Add(ItemOperations.PlaceInWorld(Box))
                .Build());
            Assert.That(result.IsCommitted, Is.True);
            return world;
        }

        private static WorldRuleViolation Apply(RuntimeWorldState world, WorldOperation operation) =>
            world.Commit(world.BeginChange(GameTime.Start).Add(operation).Build()).Violation;
    }
}
