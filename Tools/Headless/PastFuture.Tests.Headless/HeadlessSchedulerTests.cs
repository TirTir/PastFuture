using System;
using NUnit.Framework;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Tests.Headless
{
    /// <summary>
    /// A scheduled event (ADR-580) runs on plain .NET at its exact time between two heartbeats, and its effect commits
    /// together with its completion. Detailed cases are in the EditMode EventSchedulerTests. Handover ID 없음.
    /// </summary>
    [Category("HeadlessSmoke")]
    public sealed class HeadlessSchedulerTests
    {
        private sealed class RegisterActor : IScheduledEventHandler
        {
            public void Plan(ScheduledEventContext context) =>
                context.Change.Add(EntityOperations.Register(new EntityId(50), EntityKind.Actor));
        }

        [Test]
        public void ScheduledEvent_RunsAtItsExactTime_Headless()
        {
            var world = new RuntimeWorldState(new SessionId(new Guid("bbbbbbbb-0000-0000-0000-000000000003")), LoopId.First);
            var simulation = new SimulationCoordinator(world, new GameClock(1.0));
            simulation.RegisterEventHandler("Test.Register", new RegisterActor());
            Assert.That(simulation.Commit(simulation.BeginChange()
                .Add(ScheduleOperations.Schedule("Test.Register", "once", new GameTime(1_250)))
                .Build()).IsCommitted, Is.True);

            simulation.Tick(2.0);

            Assert.That(world.Schedule.TryGetByOccurrence("Test.Register", "once", out var done), Is.True);
            Assert.That(done.Status, Is.EqualTo(ScheduledEventStatus.Completed));
            Assert.That(done.FinishedTime, Is.EqualTo(new GameTime(1_250)));
            Assert.That(world.Entities.TryGetKind(new EntityId(50), out _), Is.True);
            Assert.That(world.LastCommitTime, Is.EqualTo(new GameTime(1_250)));
            Assert.That(simulation.Now, Is.EqualTo(new GameTime(2_000)));
        }
    }
}
