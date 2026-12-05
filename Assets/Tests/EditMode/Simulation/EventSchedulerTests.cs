using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Commands;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
using PastFuture.Tests.EditMode.Items;

namespace PastFuture.Tests.EditMode.Simulation
{
    // Scheduled events in phase 4, exact event boundaries between heartbeats, defer/cancel and terminal states
    // (ADR-580). Handover ID 없음 (EVT_T001~026 and SIM_T001~025 exist only as ranges; GDD EVT_001~010 are not used).
    // The clock runs at 1× here so that real seconds equal game seconds.
    [Category("Simulation")]
    public sealed class EventSchedulerTests
    {
        private const string Ring = "Test.Ring";
        private static readonly EntityId Actor = new EntityId(10);

        private RuntimeWorldState _world;
        private SimulationCoordinator _simulation;
        private List<string> _log;

        [SetUp]
        public void SetUp()
        {
            (_world, _simulation, _log) = Create();
        }

        [Test]
        public void Events_RunAtTheirExactTimes_BetweenHeartbeats_InTimeOrder()
        {
            var times = new List<(string, long)>();
            _simulation.SubscribeWorldEvents(e => times.Add((e.Type.ToString() + ":" + e.Subject.Value, e.Time.Milliseconds)));
            var a = Schedule("a", 2_500, payload: new RegisterEffect(50));
            var b = Schedule("b", 1_200, payload: new RegisterEffect(51));
            var c = Schedule("c", 2_000, payload: new RegisterEffect(52));

            Assert.That(_simulation.Tick(3.0), Is.EqualTo(3));

            Assert.That(_log, Is.EqualTo(new[] { "b@1200", "c@2000", "a@2500" }));
            Assert.That(Get(b).FinishedTime, Is.EqualTo(new GameTime(1_200)));
            Assert.That(Get(a).FinishedTime, Is.EqualTo(new GameTime(2_500)));
            Assert.That(new[] { Get(b), Get(c), Get(a) }.Select(e => e.ExecutionSequence), Is.EqualTo(new long[] { 1, 2, 3 }));
            Assert.That(new[] { a, b, c }.Select(e => Get(e).Outcome), Is.All.EqualTo(ScheduledEventOutcome.Executed));
            Assert.That(times, Is.EqualTo(new[] { ("EntityRegistered:51", 1_200L), ("EntityRegistered:52", 2_000L), ("EntityRegistered:50", 2_500L) }),
                "Effects are committed at the event's own time, not at the heartbeat.");
            Assert.That(_simulation.Now, Is.EqualTo(new GameTime(3_000)));
            Assert.That(_simulation.BoundaryCount, Is.EqualTo(5), "Heartbeats 1, 2, 3 and exact boundaries 1.2, 2.5.");
        }

        [Test]
        public void SameTime_RunsByPriority_ThenByScheduleOrder()
        {
            Schedule("x", 1_500, priority: 5);
            Schedule("y", 1_500, priority: 0);
            Schedule("z", 1_500, priority: 0);
            Schedule("w", 1_500, priority: -1);

            _simulation.Tick(2.0);

            Assert.That(_log, Is.EqualTo(new[] { "w@1500", "y@1500", "z@1500", "x@1500" }));
        }

        [Test]
        public void Cancel_StopsTheEvent_AndTerminalEventsAreNeverRevived()
        {
            var bell = Schedule("bell", 1_000);
            Assert.That(Apply(ScheduleOperations.Cancel(bell.Id)), Is.EqualTo(WorldRuleViolation.None));

            _simulation.Tick(2.0);

            Assert.That(_log, Is.Empty);
            Assert.That(Get(bell).Status, Is.EqualTo(ScheduledEventStatus.Cancelled));
            Assert.That(Get(bell).FinishedTime, Is.EqualTo(GameTime.Start));
            Assert.That(Apply(ScheduleOperations.Cancel(bell.Id)), Is.EqualTo(WorldRuleViolation.EventNotScheduled));
            Assert.That(Apply(ScheduleOperations.Defer(bell.Id, new GameTime(9_000))), Is.EqualTo(WorldRuleViolation.EventNotScheduled));
            Assert.That(Apply(ScheduleOperations.Finish(bell.Id, 1, ScheduledEventOutcome.Executed, 1)), Is.EqualTo(WorldRuleViolation.EventNotScheduled));
            Assert.That(Apply(ScheduleOperations.Schedule(Ring, "bell", new GameTime(9_000))), Is.EqualTo(WorldRuleViolation.DuplicateOccurrence),
                "The same occurrence cannot be scheduled again.");
            Assert.That(Apply(ScheduleOperations.Cancel(new ScheduledEventId(99))), Is.EqualTo(WorldRuleViolation.UnknownEvent));
        }

        [Test]
        public void Defer_KeepsTheId_RunsOnlyAtTheNewTime_AndTheOldEntryGoesStale()
        {
            var bell = Schedule("bell", 1_000);
            Assert.That(Apply(ScheduleOperations.Defer(bell.Id, new GameTime(3_000))), Is.EqualTo(WorldRuleViolation.None));

            var deferred = Get(bell);
            Assert.That((deferred.ScheduleVersion, deferred.Deferrals), Is.EqualTo((2L, 1)));
            Assert.That(deferred.OriginalTime, Is.EqualTo(new GameTime(1_000)));
            Assert.That(deferred.ScheduledTime, Is.EqualTo(new GameTime(3_000)));
            Assert.That(_world.Schedule.QueueLength, Is.EqualTo(2), "The old entry stays until it reaches the top.");
            Assert.That(Apply(ScheduleOperations.Defer(bell.Id, new GameTime(2_000))), Is.EqualTo(WorldRuleViolation.DeferNotLater));
            Assert.That(Apply(ScheduleOperations.Finish(bell.Id, 1, ScheduledEventOutcome.Executed, 1)), Is.EqualTo(WorldRuleViolation.EventVersionMismatch));

            _simulation.Tick(2.0);
            Assert.That(_log, Is.Empty, "The version-1 entry at 1.0 s is stale.");
            Assert.That(_world.Schedule.QueueLength, Is.EqualTo(1));

            _simulation.Tick(1.0);
            Assert.That(_log, Is.EqualTo(new[] { "bell@3000" }));
            Assert.That(Get(bell).Status, Is.EqualTo(ScheduledEventStatus.Completed));
            Assert.That(Apply(ScheduleOperations.Defer(bell.Id, new GameTime(9_000))), Is.EqualTo(WorldRuleViolation.EventNotScheduled));
        }

        [Test]
        public void RejectedChangeSet_LeavesNoScheduleBehind()
        {
            var rejected = _simulation.Commit(_simulation.BeginChange()
                .Add(ScheduleOperations.Schedule(Ring, "ghost", new GameTime(1_000)))
                .Add(ItemOperations.PickUp(new EntityId(999), Actor))
                .Build());
            Assert.That(rejected.Violation, Is.EqualTo(WorldRuleViolation.UnknownItem));
            Assert.That((_world.Schedule.Count, _world.Schedule.QueueLength, _world.Schedule.NextIdValue), Is.EqualTo((0, 0, 1L)));

            var real = Schedule("real", 1_000);
            Assert.That(real.Id, Is.EqualTo(new ScheduledEventId(1)), "The undone schedule gave its id back.");

            // A refused deferral keeps the old version and its queue entry.
            var deferRejected = _simulation.Commit(_simulation.BeginChange()
                .Add(ScheduleOperations.Defer(real.Id, new GameTime(5_000)))
                .Add(ItemOperations.PickUp(new EntityId(999), Actor))
                .Build());
            Assert.That(deferRejected.Status, Is.EqualTo(WorldCommitStatus.Rejected));
            Assert.That(Get(real).ScheduleVersion, Is.EqualTo(1));
            Assert.That(_world.Schedule.QueueLength, Is.EqualTo(1));

            _simulation.Tick(2.0);
            Assert.That(_log, Is.EqualTo(new[] { "real@1000" }), "Runs once, at its original time; the ghost never runs.");
        }

        [Test]
        public void ScheduleAtOrBeforeTheChangeTime_IsRefused()
        {
            Assert.That(Apply(ScheduleOperations.Schedule(Ring, "now", GameTime.Start)), Is.EqualTo(WorldRuleViolation.ScheduleNotInFuture));
            Assert.That(Apply(ScheduleOperations.Schedule(Ring, "soon", new GameTime(1))), Is.EqualTo(WorldRuleViolation.None));
            Assert.Throws<ArgumentException>(() => ScheduleOperations.Schedule(Ring, string.Empty, new GameTime(5)));
            Assert.Throws<ArgumentException>(() => ScheduleOperations.Schedule(null, "x", new GameTime(5)));

            _simulation.Tick(1.0);
            Assert.That(_log, Is.EqualTo(new[] { "soon@1" }));
            Assert.That(Apply(ScheduleOperations.Defer(Get("soon").Id, new GameTime(500))), Is.EqualTo(WorldRuleViolation.EventNotScheduled));
        }

        [Test]
        public void Effects_CommitWithTheCompletion_OrOnlyTheAttemptIsRecorded()
        {
            var good = Schedule("good", 1_000, payload: new RegisterEffect(50));
            var bad = Schedule("bad", 2_000, payload: new BadEffect());
            var revision = _world.Revision;

            _simulation.Tick(1.0);
            Assert.That(_world.Revision, Is.EqualTo(revision + 1), "Effect and completion are one transaction.");
            Assert.That(_world.Entities.TryGetKind(new EntityId(50), out _), Is.True);
            Assert.That(Get(good).Outcome, Is.EqualTo(ScheduledEventOutcome.Executed));

            _simulation.Tick(1.0);
            Assert.That(_world.Revision, Is.EqualTo(revision + 2), "Only the attempt was committed.");
            Assert.That(Get(bad).Status, Is.EqualTo(ScheduledEventStatus.Completed));
            Assert.That(Get(bad).Outcome, Is.EqualTo(ScheduledEventOutcome.EffectRejected));
            Assert.That(Get(bad).EffectViolation, Is.EqualTo(WorldRuleViolation.UnknownItem));
        }

        [Test]
        public void HandlerFaultAndMissingHandler_AreFaulted_TimeStaysConsistent_AndLaterWorkRuns()
        {
            var faulty = Schedule("faulty", 1_200, payload: new ThrowEffect());
            var orphan = Schedule("orphan", 1_400, type: "Test.NoHandler");
            var fine = Schedule("fine", 1_600, payload: new RegisterEffect(50));

            var error = Assert.Throws<AggregateException>(() => _simulation.Tick(2.0));

            Assert.That(error.InnerExceptions.Single(), Is.InstanceOf<InvalidOperationException>());
            Assert.That((Get(faulty).Status, Get(faulty).Outcome), Is.EqualTo((ScheduledEventStatus.Faulted, ScheduledEventOutcome.HandlerFault)));
            Assert.That((Get(orphan).Status, Get(orphan).Outcome), Is.EqualTo((ScheduledEventStatus.Faulted, ScheduledEventOutcome.NoHandler)));
            Assert.That(Get(fine).Outcome, Is.EqualTo(ScheduledEventOutcome.Executed));
            Assert.That(_simulation.Now, Is.EqualTo(new GameTime(2_000)), "The heartbeat still completed.");
            Assert.That(_world.LastCommitTime, Is.LessThanOrEqualTo(_simulation.Now));

            var after = _simulation.Submit(CommandSource.Debug, Actor, new LoggedCommand("cmd"));
            Assert.DoesNotThrow(() => _simulation.Tick(0));
            Assert.That(_simulation.TryGetReceipt(after.Id, out var receipt) && receipt.IsCompleted, Is.True);
        }

        [Test]
        public void EventScheduledByAnEvent_RunsAtItsOwnExactTime_InTheSameTick()
        {
            Schedule("a", 1_200, payload: new FollowUpEffect(("b", 300), ("c", 1_300)));

            _simulation.Tick(3.0);

            Assert.That(_log, Is.EqualTo(new[] { "a@1200", "b@1500", "c@2500" }));
            Assert.That(Get("b").CreatedTime, Is.EqualTo(new GameTime(1_200)));
        }

        [Test]
        public void CommandsRunInPhase2_BeforeEventsInPhase4_AtTheSameBoundary()
        {
            Schedule("first", 1_000, payload: new SubmitEffect());
            Schedule("second", 2_000);

            _simulation.Tick(2.0);

            // first@1000 submits a Command; it runs at the next boundary (2.0 s) in phase 2, before second (phase 4).
            Assert.That(_log, Is.EqualTo(new[] { "first@1000", "cmd@2000", "second@2000" }));
            Assert.That(Get("second").ExecutionSequence, Is.EqualTo(3));
        }

        [Test]
        public void PausedClock_RunsNoEvents()
        {
            Schedule("bell", 1_000);
            using (_simulation.Pause("Test menu"))
            {
                _simulation.Tick(5.0);
            }

            Assert.That(_log, Is.Empty);
            _simulation.Tick(1.0);
            Assert.That(_log, Is.EqualTo(new[] { "bell@1000" }));
        }

        [TestCase(new[] { 10.0 })]
        [TestCase(new[] { 0.1, 0.1, 0.1, 0.1, 0.1, 0.1, 0.1, 0.1, 0.1, 0.1, 9.0 })]
        [TestCase(new[] { 0.37, 2.9, 0.016, 1.23, 0.5, 0.004, 3.1, 0.77, 1.11 })]
        public void SameSchedule_InDifferentFrameSplits_GivesTheSameHistory(double[] frames)
        {
            var reference = RunScenario(new[] { 10.0 });
            var split = RunScenario(frames);

            Assert.That(reference.log, Does.Contain("cmd@6000"), "A Command from the 5 s event runs at the next simulation boundary.");
            Assert.That(split.log, Is.EqualTo(reference.log));
            Assert.That(split.history, Is.EqualTo(reference.history));
            Assert.That(split.revision, Is.EqualTo(reference.revision));
        }

        private static (List<string> log, List<string> history, long revision) RunScenario(double[] frames)
        {
            var (world, simulation, log) = Create();
            var system = simulation.BeginChange()
                .Add(ScheduleOperations.Schedule(Ring, "a", new GameTime(700), payload: new FollowUpEffect(("a1", 450), ("a2", 2_300))))
                .Add(ScheduleOperations.Schedule(Ring, "b", new GameTime(1_150), payload: new RegisterEffect(60)))
                .Add(ScheduleOperations.Schedule(Ring, "c", new GameTime(1_150), priority: -2, payload: new SubmitEffect()))
                .Add(ScheduleOperations.Schedule(Ring, "d", new GameTime(4_000), payload: new BadEffect()))
                .Add(ScheduleOperations.Schedule(Ring, "e", new GameTime(8_999), payload: new FollowUpEffect(("e1", 1))))
                .Add(ScheduleOperations.Schedule(Ring, "f", new GameTime(5_000), payload: new SubmitEffect()))
                .Build();
            Assert.That(simulation.Commit(system).IsCommitted, Is.True);
            foreach (var frame in frames)
            {
                simulation.Tick(frame);
            }

            // Every case adds up to 10 s; a last 10 ms frame absorbs sub-millisecond rounding of the splits.
            simulation.Tick(0.01);
            Assert.That(simulation.Now, Is.EqualTo(new GameTime(10_000)));
            var history = world.Schedule.GetAll()
                .Select(e => $"{e.OccurrenceIdentity} {e.Status} {e.Outcome} @{e.FinishedTime?.Milliseconds} exec {e.ExecutionSequence}")
                .ToList();
            return (log, history, world.Revision);
        }

        private static (RuntimeWorldState world, SimulationCoordinator simulation, List<string> log) Create()
        {
            var world = ItemPlacementTests.CreateWorld();
            var simulation = new SimulationCoordinator(world, new GameClock(1.0));
            var log = new List<string>();
            simulation.RegisterEventHandler(Ring, new RingHandler(log));
            simulation.RegisterHandler(LoggedCommand.TypeName, new LoggedCommandHandler(log));
            return (world, simulation, log);
        }

        private ScheduledEvent Schedule(string identity, long atMilliseconds, int priority = 0, IScheduledEventPayload payload = null, string type = Ring)
        {
            Assert.That(Apply(ScheduleOperations.Schedule(type, identity, new GameTime(atMilliseconds), priority, payload)), Is.EqualTo(WorldRuleViolation.None));
            return Get(identity, type);
        }

        private WorldRuleViolation Apply(WorldOperation operation)
        {
            var result = _simulation.Commit(_simulation.BeginChange().Add(operation).Build());
            Assert.That(result.Status, Is.EqualTo(WorldCommitStatus.Committed).Or.EqualTo(WorldCommitStatus.Rejected), result.ToString());
            return result.Violation;
        }

        private ScheduledEvent Get(ScheduledEvent scheduledEvent) => Get(scheduledEvent.OccurrenceIdentity, scheduledEvent.EventType);

        private ScheduledEvent Get(string identity, string type = Ring)
        {
            Assert.That(_world.Schedule.TryGetByOccurrence(type, identity, out var found), Is.True, $"No event {type}/{identity}.");
            return found;
        }

        private sealed class RegisterEffect : IScheduledEventPayload
        {
            public RegisterEffect(long entity) => Entity = entity;

            public long Entity { get; }
        }

        /// <summary>Picks up an item that does not exist: the world refuses it.</summary>
        private sealed class BadEffect : IScheduledEventPayload
        {
        }

        private sealed class ThrowEffect : IScheduledEventPayload
        {
        }

        private sealed class SubmitEffect : IScheduledEventPayload
        {
        }

        private sealed class FollowUpEffect : IScheduledEventPayload
        {
            public FollowUpEffect(params (string Identity, long AfterMilliseconds)[] followUps) => FollowUps = followUps;

            public (string Identity, long AfterMilliseconds)[] FollowUps { get; }
        }

        private sealed class RingHandler : IScheduledEventHandler
        {
            private readonly List<string> _log;

            public RingHandler(List<string> log) => _log = log;

            public void Plan(ScheduledEventContext context)
            {
                _log.Add($"{context.Event.OccurrenceIdentity}@{context.Now.Milliseconds}");
                switch (context.Event.Payload)
                {
                    case RegisterEffect register:
                        context.Change.Add(EntityOperations.Register(new EntityId(register.Entity), EntityKind.Actor));
                        break;
                    case BadEffect _:
                        context.Change.Add(ItemOperations.PickUp(new EntityId(999), Actor));
                        break;
                    case ThrowEffect _:
                        throw new InvalidOperationException("Event handler failure for the test.");
                    case SubmitEffect _:
                        context.Simulation.Submit(CommandSource.ScheduledEvent, EntityId.None, new LoggedCommand("cmd"));
                        break;
                    case FollowUpEffect followUp:
                        foreach (var (identity, after) in followUp.FollowUps)
                        {
                            context.Change.Add(ScheduleOperations.Schedule(Ring, identity, new GameTime(context.Now.Milliseconds + after)));
                        }

                        break;
                }
            }
        }

        private sealed class LoggedCommand : ICommandPayload, IEquatable<LoggedCommand>
        {
            public const string TypeName = "Test.Logged";

            public LoggedCommand(string tag) => Tag = tag;

            public string CommandType => TypeName;

            public string Tag { get; }

            public bool Equals(LoggedCommand other) => other != null && Tag == other.Tag;

            public override bool Equals(object obj) => Equals(obj as LoggedCommand);

            public override int GetHashCode() => Tag.GetHashCode();
        }

        private sealed class LoggedCommandHandler : ICommandHandler
        {
            private readonly List<string> _log;

            public LoggedCommandHandler(List<string> log) => _log = log;

            public CommandHandlerResult Handle(CommandContext context)
            {
                _log.Add($"{((LoggedCommand)context.Command.Payload).Tag}@{context.Now.Milliseconds}");
                return CommandHandlerResult.Completed();
            }
        }
    }
}
