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

namespace PastFuture.Tests.Headless
{
    /// <summary>
    /// The Command pipeline (ADR-579) runs on plain .NET: a player request is queued, runs at the next Tick, and leaves
    /// a receipt that names its transaction. Detailed cases are in the EditMode CommandPipelineTests. Handover ID 없음.
    /// </summary>
    [Category("HeadlessSmoke")]
    public sealed class HeadlessCommandTests
    {
        private sealed class Presentation : IEntityPresentation
        {
            public Presentation(EntityId id) => EntityId = id;

            public EntityId EntityId { get; }

            public string DebugName => EntityId.ToString();
        }

        [Test]
        public void PlayerCommand_RunsAtTheNextTick_Headless()
        {
            var world = new RuntimeWorldState(new SessionId(new Guid("bbbbbbbb-0000-0000-0000-000000000002")), LoopId.First);
            var simulation = new SimulationCoordinator(world, new GameClock());
            var registry = new EntityPresentationRegistry();
            var items = new ItemInteractionService(simulation, registry);
            var cup = new EntityId(20);
            var actor = new EntityId(10);
            // Player Commands need an Actor of the world (ADR-581).
            Assert.That(simulation.Commit(simulation.BeginChange().Add(EntityOperations.Register(actor, EntityKind.Actor)).Build()).IsCommitted, Is.True);
            Assert.That(items.RegisterWorldItem(cup), Is.True);
            registry.TryBind(cup, new Presentation(cup), out var binding);

            var pending = items.PickUp(new PickUpItemRequest(actor, binding, 1f));
            Assert.That(pending.IsPending, Is.True);
            Assert.That(items.GetHeldItems(actor), Is.Empty);

            simulation.Tick(0);

            Assert.That(items.Refresh(pending).IsCompleted, Is.True);
            Assert.That(simulation.TryGetReceipt(pending.Command, out var receipt), Is.True);
            Assert.That(receipt.TransactionId, Is.EqualTo(world.LastTransactionId));
            Assert.That(receipt.ProcessedTime, Is.EqualTo(GameTime.Start));
            Assert.That(items.GetHeldItems(actor), Is.EqualTo(new[] { cup }));
        }
    }
}
