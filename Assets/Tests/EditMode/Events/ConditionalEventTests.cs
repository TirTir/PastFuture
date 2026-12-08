using System;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using PastFuture.Application.Content;
using PastFuture.Application.Entities;
using PastFuture.Application.Events;
using PastFuture.Application.Loops;
using PastFuture.Application.Persistence;
using PastFuture.Application.Physics;
using PastFuture.Application.Prediction;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Causality;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Physics;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.Events
{
    // ADR-599. Condition-gated scheduled events: participants, cancel/preconditions, waiting window, expiry, faults,
    // causal trace, save/load, loops and prediction. Shared unchanged with headless. Handover ID 없음 (fixture values
    // are provisional).
    public sealed class ConditionalEventTests
    {
        private static readonly EntityId Host = ConditionalEventTestContent.Host, Guest = ConditionalEventTestContent.Guest,
            Pot = ConditionalEventTestContent.Pot, Player = ConditionalEventTestContent.Player;
        private const string Meeting = ConditionalEventTestContent.MeetingType;
        private static readonly long MeetingAt = ConditionalEventTestContent.MeetingAt.Milliseconds;
        private readonly ScheduledEventPayloadCodecs _codec = ScheduledEventPayloadCodecs.CreateDefault();

        private sealed class View : IEntityPresentation
        {
            public View(EntityId entity) => EntityId = entity;
            public EntityId EntityId { get; }
            public string DebugName => EntityId.ToString();
        }

        private SessionRuntime _session;
        private EntityPresentationRegistry _registry;
        private EntityBinding _pot, _host;
        private string _folder;
        private LoopRuntime Loop => _session.ActiveLoop;

        [SetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "PastFutureConditionalEvent", Guid.NewGuid().ToString("N"));
        }

        [TearDown]
        public void TearDown()
        {
            _session?.Dispose();
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        private void Start(SessionDefinition definition)
        {
            _session?.Dispose();
            _session = SessionRuntime.CreateNew(definition);
            _session.StartFirstLoop().Simulation.SetTimeScale(1);
            _registry = new EntityPresentationRegistry();
            Assert.That(_registry.TryBind(Pot, new View(Pot), out _pot), Is.EqualTo(BindResult.Bound));
            Assert.That(_registry.TryBind(Host, new View(Host), out _host), Is.EqualTo(BindResult.Bound));
            Assert.That(_registry.TryBind(Guest, new View(Guest), out _), Is.EqualTo(BindResult.Bound));
        }

        private void Start(GameDuration? window = null) => Start(ConditionalEventTestContent.CreateSession(window));

        private static void RunTo(LoopRuntime loop, long milliseconds)
        {
            var guard = 0;
            while (loop.Simulation.Now.Milliseconds < milliseconds && !loop.Simulation.IsFinal)
            {
                var remaining = (milliseconds - loop.Simulation.Now.Milliseconds) / 1000.0;
                loop.Simulation.Tick(Math.Min(remaining, 30));
                Assert.That(++guard, Is.LessThan(10000), "Clock did not advance.");
            }
        }

        private void RunTo(long milliseconds) => RunTo(Loop, milliseconds);

        private void Settle()
        {
            for (var i = 0; i < 10 && !_session.IsAtSafePoint; i++) Loop.Simulation.Tick(1);
            Assert.That(_session.IsAtSafePoint, Is.True);
        }

        /// <summary>The pot falls at 5 s; a real contact reported by the physics adapter injures the host.</summary>
        private void InjureHost()
        {
            RunTo(5000);
            Assert.That(Loop.FallingHazards.TryGet(Pot, out var state), Is.True);
            var observation = new FallingHazardObservation(Loop.FallingHazards.Context, _pot, _host, state.Sequence + 1,
                new HazardBodyState(new WorldPosition(0, 1, 0), BodyRotation.Identity, new WorldPosition(0, -7, 0), new WorldPosition(0, 0, 0)),
                false, 7, state.ReleaseEvent);
            var submitted = Loop.FallingHazards.Observe(observation, _registry);
            Assert.That(submitted.IsAccepted, Is.True, submitted.ToString());
            Loop.Simulation.Tick(0);
            Assert.That(Loop.World.Health.IsIncapacitated(Host), Is.True);
        }

        private void Kill(EntityId actor)
        {
            var kill = Loop.Termination.DebugKill(actor);
            Assert.That(kill.IsAccepted, Is.True, kill.ToString());
            Loop.Simulation.Tick(0);
            Assert.That(Loop.World.Health.IsDead(actor), Is.True);
        }

        private ScheduledEvent Event(LoopRuntime loop = null) =>
            (loop ?? Loop).World.Schedule.GetAll().Single(e => e.EventType == Meeting);

        private static EventConditionCheck Check(ScheduledEvent e, string id) => e.LastEvaluation.Checks.Single(c => c.ConditionId == id);
        private CausalTraceNode Node(string kind) => Loop.World.Causality.Nodes.Single(n => n.Kind == kind);

        private long LatestFactOf(EntityId actor, long beforeId, GameTime at) =>
            Loop.World.Causality.Nodes.Where(n => n.Subject == actor && n.Id < beforeId && n.Time <= at).Select(n => n.Id).DefaultIfEmpty(0).Max();

        private string WorldText(LoopRuntime loop)
        {
            var data = WorldSnapshot.Capture(loop.World, _codec);
            data.Session = "compared";
            return Encoding.UTF8.GetString(SaveJson.ToBytes(data));
        }

        private byte[] WorldBytes(LoopRuntime loop) => SaveJson.ToBytes(WorldSnapshot.Capture(loop.World, _codec));
        private byte[] SessionBytes() => SaveJson.ToBytes(SessionSnapshots.Capture(_session, _codec));

        private static Exception Failure(Action action)
        {
            try { action(); return null; }
            catch (Exception exception) { return exception; }
        }

        private static void Throws<T>(System.Action action, string message = null) where T : System.Exception
        {
            System.Exception thrown = null;
            try { action(); }
            catch (System.Exception exception) { thrown = exception; }
            Assert.That(thrown, Is.TypeOf<T>(), message);
        }

        // ---- Held, waiting, expiry, cancel ----

        [Test]
        public void BothPresentAndCapable_TheEventRunsAtItsTime_WithAProceedEvaluationAndAHeldFact()
        {
            Start();
            RunTo(MeetingAt - 1000);
            Assert.That(Event().Status, Is.EqualTo(ScheduledEventStatus.Scheduled));
            Assert.That(Event().LastEvaluation, Is.Null, "Nothing is evaluated before the event comes due.");

            RunTo(MeetingAt + 1000);
            var e = Event();
            Assert.That((e.Status, e.Outcome), Is.EqualTo((ScheduledEventStatus.Completed, ScheduledEventOutcome.Executed)));
            Assert.That(e.FinishedTime, Is.EqualTo(new GameTime(MeetingAt)));
            Assert.That(e.Deferrals, Is.Zero);
            Assert.That(e.LastEvaluation.Decision, Is.EqualTo(EventEvaluationDecision.Proceed));
            Assert.That(e.LastEvaluation.Time, Is.EqualTo(new GameTime(MeetingAt)));
            Assert.That(e.LastEvaluation.Checks.Select(c => c.Result), Is.EqualTo(new[]
            {
                EventConditionResult.Unsatisfied, EventConditionResult.Unsatisfied, // cancel: nobody dead
                EventConditionResult.Satisfied, EventConditionResult.Satisfied, EventConditionResult.Satisfied, EventConditionResult.Satisfied,
            }));
            var held = Node("EventHeld");
            Assert.That((held.Subject, held.Related, held.Rule), Is.EqualTo((Host, Guest, ConditionalEventService.TraceRule)));
            Assert.That(held.ParentIds, Is.Empty, "It did not wait for anyone.");
            Assert.That(held.Time, Is.EqualTo(new GameTime(MeetingAt)));
            Assert.That(held.ExecutionSequence, Is.EqualTo(e.ExecutionSequence));
            Assert.That(WorldSnapshot.Validate(Loop.World), Is.Empty);
        }

        [Test]
        public void InjuredHost_LongWindow_WaitsWhileTreated_ThenRunsAfterItsReturn_CausedByTheResumedCare()
        {
            Start();
            InjureHost();
            RunTo(MeetingAt + 500);
            var waiting = Event();
            Assert.That(waiting.Status, Is.EqualTo(ScheduledEventStatus.Scheduled));
            Assert.That(waiting.Deferrals, Is.EqualTo(1));
            Assert.That(waiting.ScheduledTime, Is.EqualTo(new GameTime(MeetingAt) + ConditionalEventTestContent.Retry));
            Assert.That(waiting.OriginalTime, Is.EqualTo(new GameTime(MeetingAt)));
            Assert.That(waiting.LastEvaluation.Decision, Is.EqualTo(EventEvaluationDecision.Waiting));
            Assert.That((Check(waiting, "host.capable").Result, Check(waiting, "host.capable").Reason),
                Is.EqualTo((EventConditionResult.Unsatisfied, "Incapacitated")));
            Assert.That(Check(waiting, "guest.at").Result, Is.EqualTo(EventConditionResult.Satisfied));
            Assert.That(Loop.World.Causality.Nodes.Any(n => n.Rule == ConditionalEventService.TraceRule), Is.False, "Waiting writes no fact.");

            RunTo(MeetingAt + ConditionalEventTestContent.LongWindow.Milliseconds + 1000);
            var e = Event();
            Assert.That((e.Status, e.Outcome), Is.EqualTo((ScheduledEventStatus.Completed, ScheduledEventOutcome.Executed)), e.ToString());
            Assert.That(e.Deferrals, Is.GreaterThan(1));
            var resumed = Node("CareResumed");
            Assert.That(e.FinishedTime.Value, Is.GreaterThan(resumed.Time), "It cannot run before the host is back.");
            Assert.That(e.FinishedTime.Value.Milliseconds, Is.LessThanOrEqualTo(MeetingAt + ConditionalEventTestContent.LongWindow.Milliseconds));
            var held = Node("EventHeld");
            Assert.That(held.ParentIds.ToArray(), Is.EqualTo(new[] { resumed.Id }), "Caused by the latest fact of the host it waited for.");
            Assert.That(held.Time, Is.EqualTo(e.FinishedTime.Value));
            Assert.That(WorldSnapshot.Validate(Loop.World), Is.Empty);
        }

        [Test]
        public void InjuredHost_ShortWindow_ExpiresAtTheEndOfItsWindow_WithoutAHeldFact()
        {
            Start(ConditionalEventTestContent.ShortWindow);
            InjureHost();
            var end = MeetingAt + ConditionalEventTestContent.ShortWindow.Milliseconds;
            RunTo(end - 1000);
            Assert.That(Event().Status, Is.EqualTo(ScheduledEventStatus.Scheduled));

            RunTo(end + 1000);
            var e = Event();
            Assert.That((e.Status, e.Outcome), Is.EqualTo((ScheduledEventStatus.Expired, ScheduledEventOutcome.WindowExpired)));
            Assert.That(e.FinishedTime, Is.EqualTo(new GameTime(end)), "The last retry is clamped to the end of the window.");
            Assert.That(e.Deferrals, Is.EqualTo(6));
            Assert.That(e.LastEvaluation.Decision, Is.EqualTo(EventEvaluationDecision.Expired));
            Assert.That(Check(e, "host.capable").Reason, Is.EqualTo("Incapacitated"));
            var expired = Node("EventExpired");
            Assert.That(expired.Subject, Is.EqualTo(Host), "The first blocking precondition names the host.");
            Assert.That(expired.ParentIds.ToArray(), Is.EqualTo(new[] { LatestFactOf(Host, expired.Id, expired.Time) }));
            Assert.That(Loop.World.Causality.Nodes.Any(n => n.Kind == "EventHeld"), Is.False);
            Assert.That(WorldSnapshot.Validate(Loop.World), Is.Empty);

            RunTo(end + 600000);
            Assert.That(Event().Status, Is.EqualTo(ScheduledEventStatus.Expired), "A terminal event never runs later, even after recovery.");
        }

        [Test]
        public void DeadGuest_CancelsTheEvent_AtItsTime_EvenWhileTheHostIsAlsoInjured()
        {
            Start();
            InjureHost();
            RunTo(50000);
            Kill(Guest);
            RunTo(MeetingAt + 1000);

            var e = Event();
            Assert.That((e.Status, e.Outcome), Is.EqualTo((ScheduledEventStatus.Cancelled, ScheduledEventOutcome.ConditionCancelled)));
            Assert.That(e.FinishedTime, Is.EqualTo(new GameTime(MeetingAt)), "A cancel condition wins over waiting.");
            Assert.That(e.Deferrals, Is.Zero);
            Assert.That(Check(e, "guest.dead").Result, Is.EqualTo(EventConditionResult.Satisfied));
            var cancelled = Node("EventCancelled");
            Assert.That(cancelled.Subject, Is.EqualTo(Guest));
            Assert.That(cancelled.ParentIds, Is.Empty, "The debug death writes no causal fact to point at.");
            Assert.That(WorldSnapshot.Validate(Loop.World), Is.Empty);
        }

        [Test]
        public void DeathWhileWaiting_CancelsAtTheNextRetry()
        {
            Start();
            InjureHost();
            RunTo(MeetingAt + 15000);
            Assert.That(Event().Status, Is.EqualTo(ScheduledEventStatus.Scheduled));
            Kill(Guest);
            RunTo(MeetingAt + 40000);

            var e = Event();
            Assert.That(e.Status, Is.EqualTo(ScheduledEventStatus.Cancelled));
            Assert.That(e.FinishedTime, Is.EqualTo(new GameTime(MeetingAt + 20000)));
            Assert.That(e.Deferrals, Is.EqualTo(2));
            Assert.That(WorldSnapshot.Validate(Loop.World), Is.Empty);
        }

        [Test]
        public void AnUnavailableFact_IsNeverSatisfied_SoTheEventExpires()
        {
            // The protagonist has no logical NPC position: "within" cannot be read and must not count as met.
            var policy = new EventConditionPolicy(new[] { new EventParticipant("player", Player) },
                new[] { EventConditionDefinition.Within("player.at", "player", new WorldPosition(0, 0, 0), 1000f) },
                null, GameDuration.FromSeconds(20), GameDuration.FromSeconds(10), testTraceOnlyEffect: true);
            Start(new SessionDefinition(new ContentVersion("PastFuture.Test.ConditionalEvent.Unavailable", 1),
                new LoopDefinition("Loop.Test.Unavailable", Player, AbilitySelectionPolicy.NotOfferedTestOnly, null,
                    new[] { new ScheduledEventDefinition("Test.PlayerWait", new GameTime(10000), conditions: policy) })));

            RunTo(40000);
            var e = Loop.World.Schedule.GetAll().Single();
            Assert.That((e.Status, e.Outcome), Is.EqualTo((ScheduledEventStatus.Expired, ScheduledEventOutcome.WindowExpired)));
            Assert.That((e.LastEvaluation.Checks.Single().Result, e.LastEvaluation.Checks.Single().Reason),
                Is.EqualTo((EventConditionResult.Unavailable, "NoLogicalPosition")));
            Assert.That(e.FinishedTime, Is.EqualTo(new GameTime(30000)));
            Assert.That(Loop.World.Causality.Nodes.Single().Kind, Is.EqualTo("EventExpired"));
        }

        [Test]
        public void AWindowThatIsNotAMultipleOfTheRetry_ClampsTheLastWaitToItsEnd()
        {
            Start(GameDuration.FromSeconds(25));
            InjureHost();
            RunTo(MeetingAt + 22000);
            Assert.That(Event().ScheduledTime, Is.EqualTo(new GameTime(MeetingAt + 25000)), "110 s, 120 s, then the window end, not 130 s.");
            RunTo(MeetingAt + 40000);
            var e = Event();
            Assert.That((e.Status, e.Deferrals, e.FinishedTime),
                Is.EqualTo((ScheduledEventStatus.Expired, 3, (GameTime?)new GameTime(MeetingAt + 25000))));
        }

        [Test]
        public void ZeroWindow_ExpiresAtOnce_WhenThePreconditionsAreNotMet()
        {
            Start(GameDuration.Zero);
            InjureHost();
            RunTo(MeetingAt + 1000);
            var e = Event();
            Assert.That((e.Status, e.Deferrals, e.FinishedTime), Is.EqualTo((ScheduledEventStatus.Expired, 0, (GameTime?)new GameTime(MeetingAt))));
        }

        // ---- Gate faults and coordinator rules ----

        private sealed class ThrowingGate : IScheduledEventGate
        {
            public EventGateDecision Evaluate(ScheduledEventGateContext context) => throw new InvalidOperationException("gate failure");
        }

        private sealed class BadTraceGate : IScheduledEventGate
        {
            public EventGateDecision Evaluate(ScheduledEventGateContext context) =>
                EventGateDecision.Finish(new EventEvaluation(context.Now, EventEvaluationDecision.Cancelled, Array.Empty<EventConditionCheck>()),
                    new[] { CausalTraceOperations.Record("bad", "Test", "Bad", Player, EntityId.None, "bad", context.ExecutionSequence, 999) });
        }

        private sealed class CountingHandler : IScheduledEventHandler
        {
            public int Calls;
            public void Plan(ScheduledEventContext context) => Calls++;
        }

        private ScheduledEvent ScheduleTestEvent(string type, long at)
        {
            var result = Loop.Simulation.Commit(Loop.World.BeginChange(Loop.Simulation.Now)
                .Add(ScheduleOperations.Schedule(type, "one", new GameTime(at))).Build());
            Assert.That(result.IsCommitted, Is.True, result.ToString());
            return Loop.World.Schedule.GetAll().Single(e => e.EventType == type);
        }

        [Test]
        public void AThrowingGate_FaultsTheEvent_NeverRunsItsHandler_AndReportsTheException()
        {
            Start();
            var handler = new CountingHandler();
            Loop.Simulation.RegisterEventGate("Test.Throwing", new ThrowingGate());
            Loop.Simulation.RegisterEventHandler("Test.Throwing", handler);
            ScheduleTestEvent("Test.Throwing", 2000);

            var thrown = Failure(() => RunTo(3000));
            Assert.That(thrown, Is.InstanceOf<AggregateException>());
            var e = Loop.World.Schedule.GetAll().Single(x => x.EventType == "Test.Throwing");
            Assert.That((e.Status, e.Outcome), Is.EqualTo((ScheduledEventStatus.Faulted, ScheduledEventOutcome.ConditionFault)));
            Assert.That(e.LastEvaluation.Decision, Is.EqualTo(EventEvaluationDecision.Faulted));
            Assert.That(handler.Calls, Is.Zero);
            Assert.That(WorldSnapshot.Validate(Loop.World), Is.Empty);
        }

        [Test]
        public void ARefusedGateDecision_FaultsTheEvent_WithoutItsInvalidTraceFact()
        {
            Start();
            Loop.Simulation.RegisterEventGate("Test.BadTrace", new BadTraceGate());
            ScheduleTestEvent("Test.BadTrace", 2000);

            Assert.That(Failure(() => RunTo(3000)), Is.InstanceOf<AggregateException>());
            var e = Loop.World.Schedule.GetAll().Single(x => x.EventType == "Test.BadTrace");
            Assert.That((e.Status, e.Outcome), Is.EqualTo((ScheduledEventStatus.Faulted, ScheduledEventOutcome.ConditionFault)));
            Assert.That(Loop.World.Causality.Count, Is.Zero);
        }

        [Test]
        public void GateRegistration_IsOnePerType_AndClosedWithTheLoop()
        {
            Start();
            Throws<InvalidOperationException>(() => Loop.Simulation.RegisterEventGate(Meeting, new ThrowingGate()));
            Throws<InvalidOperationException>(() => Loop.Simulation.RegisterEventHandler(Meeting, new CountingHandler()));
            var loop = Loop;
            _session.Dispose();
            _session = null;
            Throws<InvalidOperationException>(() => loop.Simulation.RegisterEventGate("Test.Late", new ThrowingGate()));
            Assert.That(loop.Simulation.RegistrationCount, Is.Zero);
        }

        [Test]
        public void EvaluationOperation_RefusesAnotherTimeOrAnOldVersion()
        {
            Start();
            var e = ScheduleTestEvent("Test.Plain", 2000);
            var early = Loop.Simulation.Commit(Loop.World.BeginChange(Loop.Simulation.Now)
                .Add(ScheduleOperations.RecordEvaluation(e.Id, 1, new EventEvaluation(Loop.Simulation.Now, EventEvaluationDecision.Waiting,
                    Array.Empty<EventConditionCheck>()))).Build());
            Assert.That(early.Violation, Is.EqualTo(WorldRuleViolation.EventEvaluationMismatch), "Not due yet.");
            var version = Loop.Simulation.Commit(Loop.World.BeginChange(Loop.Simulation.Now)
                .Add(ScheduleOperations.RecordEvaluation(e.Id, 2, new EventEvaluation(Loop.Simulation.Now, EventEvaluationDecision.Waiting,
                    Array.Empty<EventConditionCheck>()))).Build());
            Assert.That(version.Violation, Is.EqualTo(WorldRuleViolation.EventVersionMismatch));
            Assert.That(Loop.World.Schedule.GetAll().Single(x => x.Id == e.Id).LastEvaluation, Is.Null);
        }

        // ---- Definitions ----

        [Test]
        public void Conditions_ReadOnlyWorldFacts()
        {
            Start();
            InjureHost();
            var participants = new[] { new EventParticipant("host", Host), new EventParticipant("guest", Guest) };
            var now = Loop.Simulation.Now;
            EventConditionCheck Eval(EventConditionDefinition d) => d.Evaluate(Loop.World, participants, now);
            var before = WorldBytes(Loop);

            Assert.That(Eval(EventConditionDefinition.Alive("a", "host")).Result, Is.EqualTo(EventConditionResult.Satisfied));
            Assert.That(Eval(EventConditionDefinition.Dead("d", "host")).Result, Is.EqualTo(EventConditionResult.Unsatisfied));
            Assert.That(Eval(EventConditionDefinition.Capable("c", "host")).Reason, Is.EqualTo("Incapacitated"));
            Assert.That(Eval(EventConditionDefinition.Capable("c", "guest")).Result, Is.EqualTo(EventConditionResult.Satisfied));
            Assert.That(Eval(EventConditionDefinition.Within("w", "guest", Loop.World.Npcs.GetAll().Single(n => n.Actor == Guest).PositionAt(now), 0.01f)).Result,
                Is.EqualTo(EventConditionResult.Satisfied));
            Assert.That(Eval(EventConditionDefinition.Within("w", "guest", new WorldPosition(500, 0, 0), 2f)).Reason, Is.EqualTo("Outside"));
            Assert.That(Eval(EventConditionDefinition.Alive("x", "nobody")).Result, Is.EqualTo(EventConditionResult.Error), "Unbound role.");
            Assert.That(EventConditionDefinition.Alive("x", "p").Evaluate(Loop.World, new[] { new EventParticipant("p", new EntityId(424242)) }, now).Reason,
                Is.EqualTo("UnknownActor"));
            Assert.That(WorldBytes(Loop), Is.EqualTo(before), "Evaluation changes nothing.");
        }

        [Test]
        public void Policy_AndLoopDefinition_RefuseMalformedGates()
        {
            var host = new EventParticipant("host", Host);
            var alive = EventConditionDefinition.Alive("a", "host");
            var w = GameDuration.FromSeconds(10);
            Throws<ArgumentException>(() => new EventConditionPolicy(null, new[] { alive }, null, w, w));
            Throws<ArgumentException>(() => new EventConditionPolicy(new[] { host, new EventParticipant("host", Guest) }, null, null, w, w));
            Throws<ArgumentException>(() => new EventConditionPolicy(new[] { host, new EventParticipant("guest", Host) }, null, null, w, w));
            Throws<ArgumentException>(() => new EventConditionPolicy(new[] { host }, new[] { EventConditionDefinition.Alive("a", "guest") }, null, w, w));
            Throws<ArgumentException>(() => new EventConditionPolicy(new[] { host }, new[] { alive }, new[] { EventConditionDefinition.Dead("a", "host") }, w, w));
            Throws<ArgumentOutOfRangeException>(() => new EventConditionPolicy(new[] { host }, null, null, new GameDuration(-1), w));
            Throws<ArgumentOutOfRangeException>(() => new EventConditionPolicy(new[] { host }, null, null, w, GameDuration.Zero));
            Throws<ArgumentOutOfRangeException>(() => EventConditionDefinition.Within("w", "host", default, 0f));

            var policy = new EventConditionPolicy(new[] { host }, new[] { alive }, null, w, w);
            Throws<ArgumentException>(() => new LoopDefinition("L", Player, AbilitySelectionPolicy.NotOfferedTestOnly, null,
                new[] { new ScheduledEventDefinition("Test.G", new GameTime(1000), conditions: policy) }), "Host is not an actor of this loop.");
            Throws<ArgumentException>(() => new LoopDefinition("L", Player, AbilitySelectionPolicy.NotOfferedTestOnly, null,
                new[]
                {
                    new ScheduledEventDefinition("Test.G", new GameTime(1000), occurrenceIdentity: "a", conditions: policy),
                    new ScheduledEventDefinition("Test.G", new GameTime(2000), occurrenceIdentity: "b"),
                }, new[] { Host }), "A gated type has one definition.");
            Assert.That(new LoopDefinition("L", Player, AbilitySelectionPolicy.NotOfferedTestOnly, null,
                new[] { new ScheduledEventDefinition("Test.G", new GameTime(1000), conditions: policy) }, new[] { Host }).InitialEvents.Single().Conditions,
                Is.SameAs(policy));
        }

        // ---- Determinism, save/load, loops, prediction ----

        [Test]
        public void FrameSplitting_DoesNotChangeTheEvaluationsOrTheResult()
        {
            Start();
            InjureHost();
            RunTo(400000);
            var whole = WorldText(Loop);

            Start();
            InjureHost();
            while (Loop.Simulation.Now.Milliseconds < 400000) Loop.Simulation.Tick(0.37);
            RunTo(400000);
            Assert.That(WorldText(Loop), Is.EqualTo(whole));
        }

        [TestCase(false, 99000)]  // before the first evaluation
        [TestCase(false, 105000)] // waiting
        [TestCase(false, 250000)] // waiting, host back on its way
        [TestCase(true, 140000)]  // short window, waiting
        [TestCase(true, 170000)]  // short window, expired
        public void FileSaveLoad_WhileWaitingOrAfterTheEnd_ContinuesLikeTheUninterruptedRun(bool shortWindow, long saveAt)
        {
            Start(shortWindow ? ConditionalEventTestContent.ShortWindow : (GameDuration?)null);
            InjureHost();
            RunTo(saveAt);
            Settle();
            var store = new FileSessionSaveStore(_folder, _session.Id);
            Assert.That(store.Commit(SessionSnapshots.Capture(_session, _codec), SaveReasons.Manual, 0).IsCommitted, Is.True);
            using (var loaded = SessionSnapshots.Restore(store.LoadCurrent().Snapshot, _session.Definition, _codec))
            {
                loaded.ActiveLoop.Simulation.SetTimeScale(1);
                Assert.That(WorldSnapshot.Validate(loaded.ActiveLoop.World), Is.Empty);
                Assert.That(Event(loaded.ActiveLoop).LastEvaluation?.ToString(), Is.EqualTo(Event().LastEvaluation?.ToString()));
                RunTo(loaded.ActiveLoop, 720000);
                RunTo(720000);
                Assert.That(Encoding.UTF8.GetString(WorldBytes(loaded.ActiveLoop)), Is.EqualTo(Encoding.UTF8.GetString(WorldBytes(Loop))));
            }
        }

        [Test]
        public void NewLoop_SchedulesTheEventAgain_WithNoEvaluationOrTrace()
        {
            Start(ConditionalEventTestContent.ShortWindow);
            InjureHost();
            RunTo(200000);
            Assert.That(Event().Status, Is.EqualTo(ScheduledEventStatus.Expired));
            var restart = Loop.Termination.Restart(Player);
            Loop.Simulation.Tick(0);
            Assert.That(Loop.Simulation.TryGetReceipt(restart.Id, out var receipt) && receipt.IsCompleted, Is.True);
            Assert.That(_session.AdvanceToNextLoop().Succeeded, Is.True);

            var fresh = Event();
            Assert.That((fresh.Status, fresh.Deferrals, fresh.LastEvaluation), Is.EqualTo((ScheduledEventStatus.Scheduled, 0, (EventEvaluation)null)));
            Assert.That(Loop.World.Causality.Count, Is.Zero);
            Loop.Simulation.SetTimeScale(1);
            RunTo(MeetingAt + 1000);
            Assert.That(Event().Outcome, Is.EqualTo(ScheduledEventOutcome.Executed), "Without the contact the new loop holds the meeting on time.");
        }

        [Test]
        public void Prediction_RunsTheSameGate_WithoutChangingTheActualWorld()
        {
            Start();
            InjureHost();
            RunTo(MeetingAt + 5000);
            Settle();
            var before = SessionBytes();
            var waiting = Event().ToString();
            var result = new PredictionSandbox(_codec).Predict(_session, GameDuration.FromSeconds(300));
            Assert.That(result.Fault, Is.Null, result.Fault?.ToString());
            Assert.That(SessionBytes(), Is.EqualTo(before));
            Assert.That(Event().ToString(), Is.EqualTo(waiting));
        }

        // ---- Snapshot meaning checks ----

        [TestCase("expiredWithoutEvaluation")]
        [TestCase("expiredWithOtherOutcome")]
        [TestCase("scheduledWithProceed")]
        [TestCase("scheduledEvaluationNotEarlier")]
        [TestCase("cancelledByConditionWithWaitingEvaluation")]
        [TestCase("executedWithExpiredEvaluation")]
        [TestCase("evaluationTimeNotFinish")]
        [TestCase("unknownDecision")]
        [TestCase("unknownResult")]
        [TestCase("nullChecks")]
        public void Snapshot_WithAnInconsistentEvaluation_IsRejected(string corruption)
        {
            Start(ConditionalEventTestContent.ShortWindow);
            InjureHost();
            RunTo(130000);
            var waitingData = SaveJson.FromBytes<WorldSnapshotData>(WorldBytes(Loop));
            RunTo(170000);
            var expiredData = SaveJson.FromBytes<WorldSnapshotData>(WorldBytes(Loop));
            Assert.That(WorldSnapshot.Restore(SaveJson.FromBytes<WorldSnapshotData>(SaveJson.ToBytes(waitingData)), _codec), Is.Not.Null);
            Assert.That(WorldSnapshot.Restore(SaveJson.FromBytes<WorldSnapshotData>(SaveJson.ToBytes(expiredData)), _codec), Is.Not.Null);

            ScheduledEventData Meet(WorldSnapshotData d) => d.Schedule.Events.Single(e => e.EventType == Meeting);
            var data = expiredData;
            switch (corruption)
            {
                case "expiredWithoutEvaluation": Meet(data).LastEvaluation = null; break;
                case "expiredWithOtherOutcome": Meet(data).Outcome = (int)ScheduledEventOutcome.Executed; break;
                case "scheduledWithProceed": data = waitingData; Meet(data).LastEvaluation.Decision = (int)EventEvaluationDecision.Proceed; break;
                case "scheduledEvaluationNotEarlier": data = waitingData; Meet(data).LastEvaluation.Time = Meet(data).ScheduledTime; break;
                case "cancelledByConditionWithWaitingEvaluation":
                    Meet(data).Status = (int)ScheduledEventStatus.Cancelled;
                    Meet(data).Outcome = (int)ScheduledEventOutcome.ConditionCancelled;
                    Meet(data).LastEvaluation.Decision = (int)EventEvaluationDecision.Waiting;
                    break;
                case "executedWithExpiredEvaluation":
                    Meet(data).Status = (int)ScheduledEventStatus.Completed;
                    Meet(data).Outcome = (int)ScheduledEventOutcome.Executed;
                    break;
                case "evaluationTimeNotFinish": Meet(data).LastEvaluation.Time -= 1; break;
                case "unknownDecision": Meet(data).LastEvaluation.Decision = 99; break;
                case "unknownResult": Meet(data).LastEvaluation.Checks[0].Result = 99; break;
                case "nullChecks": Meet(data).LastEvaluation.Checks = null; break;
                default: Assert.Fail(corruption); break;
            }

            var bytes = SaveJson.ToBytes(data);
            Assert.That(Failure(() => WorldSnapshot.Restore(SaveJson.FromBytes<WorldSnapshotData>(bytes), _codec)), Is.InstanceOf<SnapshotException>());
        }
    }
}
