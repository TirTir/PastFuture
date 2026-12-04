using System;
using NUnit.Framework;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Tests.Headless
{
    /// <summary>
    /// The world change pipeline (ADR-577) runs on plain .NET with no engine: commit, rollback of a rejected
    /// set, and the revision rule. Detailed cases are in the EditMode WorldStateTests. Handover ID 없음.
    /// </summary>
    [Category("HeadlessSmoke")]
    public sealed class HeadlessWorldStateTests
    {
        [Test]
        public void WorldChangeSet_CommitsAndRollsBack_Headless()
        {
            var world = new RuntimeWorldState(new SessionId(new Guid("bbbbbbbb-0000-0000-0000-000000000001")), LoopId.First);
            var actor = new EntityId(10);
            var builder = world.BeginChange(GameTime.Start);
            var cup = builder.AllocateDynamicId();
            var committed = world.Commit(builder
                .Add(EntityOperations.Register(cup, EntityKind.Item))
                .Add(ItemOperations.PlaceInWorld(cup))
                .Build());

            Assert.That(committed.IsCommitted, Is.True, committed.ToString());
            Assert.That(world.Revision, Is.EqualTo(1));

            var rejected = world.Commit(world.BeginChange(GameTime.Start)
                .Add(ItemOperations.PickUp(cup, actor))
                .Add(ItemOperations.Drop(cup, new EntityId(11)))
                .Build());

            Assert.That(rejected.Violation, Is.EqualTo(WorldRuleViolation.NotHolding));
            Assert.That(world.Revision, Is.EqualTo(1));
            Assert.That(world.Items.GetHeldItems(actor), Is.Empty);
            Assert.That(world.Ids.NextValue, Is.EqualTo(EntityIdRanges.DynamicMin + 1));
        }
    }
}
