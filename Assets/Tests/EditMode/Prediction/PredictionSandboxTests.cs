using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Application.Loops;
using PastFuture.Application.Persistence;
using PastFuture.Application.Prediction;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.Prediction
{
    // AB_007 prediction sandbox experiment (ADR-591). LOOP_T050, SAVE_T019 and T_015 are Handover IDs; the others have
    // no Handover ID.
    [Category("Prediction")]
    public sealed class PredictionSandboxTests
    {
        private static readonly SessionId FixedSession = new SessionId(new Guid("99999999-0000-0000-0000-000000000001"));
        private static readonly EntityId Player = new EntityId(900001);
        private static readonly EntityId Npc = new EntityId(900002);
        private static readonly EntityId OtherNpc = new EntityId(900003);
        private static readonly GameTime NpcAccident = GameTime.Start + new GameDuration(10_500);
        private static readonly GameTime OtherNpcAccident = GameTime.Start + GameDuration.FromMinutes(3);
        private static readonly GameTime PlayerAccident = GameTime.Start + new GameDuration(5 * 60_000 + 250);

        private readonly ScheduledEventPayloadCodecs _codec = ScheduledEventPayloadCodecs.CreateDefault();
        private string _root;

        [SetUp]
        public void SetUp() => _root = Path.Combine(Path.GetTempPath(), "PastFuturePredictionTests", Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, true);
            }
        }

        [Test]
        public void LOOP_T050_APredictedNpcDeath_LeavesTheActualNpcAlive_AndTheActualLoopUntouched()
        {
            var session = new SessionRuntime(FixedSession, TestDefinition(Accident(Npc, "npc", NpcAccident)));
            var loop = session.StartFirstLoop();
            var actualEvents = new List<WorldEvent>();
            loop.Simulation.SubscribeWorldEvents(actualEvents.Add);
            var before = Fingerprint(session);

            var result = new PredictionSandbox(_codec).Predict(session, GameDuration.FromMinutes(1));

            Assert.That(result.Status, Is.EqualTo(PredictionStatus.Completed), result.ToString());
            Assert.That(result.Observations, Is.EqualTo(new[] { new PredictedObservation(PredictedObservationKind.ActorDeath, NpcAccident, Npc, TestFatalAccident.CauseKey) }));
            Assert.That(result.ReachedTime, Is.EqualTo(GameTime.Start + GameDuration.FromMinutes(1)));
            Assert.That(result.Source, Is.EqualTo(new PredictionSource(FixedSession, LoopId.First, LoopRuntime.FirstExecutionGeneration, loop.World.Revision, GameTime.Start)));
            Assert.That(result.Assumptions, Is.EqualTo(PredictionAssumptions.All));

            // The actual world, clock, coordinator and session are exactly as before (16-3 예측 Sandbox 격리).
            Assert.That(Fingerprint(session), Is.EqualTo(before));
            Assert.That(loop.World.Health.IsDead(Npc), Is.False);
            Assert.That(actualEvents, Is.Empty, "The sandbox's facts reached the actual subscribers.");
            Assert.That(loop.World.Schedule.TryGetByOccurrence(TestFatalAccident.EventType, "npc", out var accident) && accident.Status == ScheduledEventStatus.Scheduled, Is.True);
            Assert.That(result.CheckFreshness(loop), Is.EqualTo(PredictionFreshness.Current));
        }

        [Test]
        public void APrediction_IsWhatTheActualWorldThenDoes_WithoutInput_UpToTheEndOfTheLoop()
        {
            var definition = TestDefinition(
                Accident(Npc, "npc", NpcAccident),
                Accident(OtherNpc, "other", OtherNpcAccident),
                Accident(Player, "player", PlayerAccident));
            var session = new SessionRuntime(FixedSession, definition);
            var loop = session.StartFirstLoop();

            var result = new PredictionSandbox(_codec).Predict(session, PredictionSandbox.MaxHorizon);

            Assert.That(result.Status, Is.EqualTo(PredictionStatus.LoopEnded), result.ToString());
            Assert.That(result.ReachedTime, Is.LessThanOrEqualTo(PlayerAccident));
            Assert.That(result.Observations.Select(o => (o.Kind, o.Time, o.Subject)), Is.EqualTo(new[]
            {
                (PredictedObservationKind.ActorDeath, NpcAccident, Npc),
                (PredictedObservationKind.ActorDeath, OtherNpcAccident, OtherNpc),
                (PredictedObservationKind.ActorDeath, PlayerAccident, Player),
                (PredictedObservationKind.LoopEnd, PlayerAccident, Player),
            }));

            // The actual loop, run with no input, does the same.
            var actual = new List<PredictedObservation>();
            loop.Simulation.SubscribeWorldEvents(e => Observe(loop, e, actual));
            for (var i = 0; i < 100 && !loop.IsTerminationRequested; i++)
            {
                loop.Simulation.Tick(1.0);
            }

            Assert.That(actual, Is.EqualTo(result.Observations));
            Assert.That(loop.Simulation.Now, Is.EqualTo(result.ReachedTime));
        }

        [Test]
        public void T_015_APredictionIsTheFutureOfItsSource_AndAChangedWorldMakesItStale()
        {
            var session = new SessionRuntime(FixedSession, TestDefinition(Accident(Npc, "npc", NpcAccident)));
            var loop = session.StartFirstLoop();
            var sandbox = new PredictionSandbox(_codec);
            var first = sandbox.Predict(session, GameDuration.FromSeconds(30));
            Assert.That(first.Observations.Select(o => o.Subject), Is.EqualTo(new[] { Npc }));

            // Time moves on without a change: the future is still the same, but the prediction is no longer of now.
            loop.Simulation.Tick(0.05);
            Assert.That(loop.Simulation.Now, Is.EqualTo(GameTime.Start + GameDuration.FromSeconds(1)));
            Assert.That(first.CheckFreshness(loop), Is.EqualTo(PredictionFreshness.TimeMoved));

            // The world changes (here: the accident is called off). The old prediction is stale and does not happen.
            Assert.That(loop.World.Schedule.TryGetByOccurrence(TestFatalAccident.EventType, "npc", out var accident), Is.True);
            Assert.That(loop.Simulation.Commit(loop.Simulation.BeginChange().Add(ScheduleOperations.Cancel(accident.Id)).Build()).IsCommitted, Is.True);
            Assert.That(first.CheckFreshness(loop), Is.EqualTo(PredictionFreshness.WorldChanged));
            var second = sandbox.Predict(session, GameDuration.FromSeconds(30));
            Assert.That((second.Status, second.Observations.Count, second.Id), Is.EqualTo((PredictionStatus.Completed, 0, 2L)), second.ToString());
            loop.Simulation.Tick(1.0);
            Assert.That(loop.World.Health.IsDead(Npc), Is.False);

            // A loaded loop is another execution generation; the next loop is another loop.
            var saved = SessionSnapshots.Capture(session, _codec);
            var loaded = SessionSnapshots.Restore(saved, session.Definition, _codec);
            Assert.That(second.CheckFreshness(loaded.ActiveLoop), Is.EqualTo(PredictionFreshness.OtherExecutionGeneration));
            Assert.That(loop.Termination.Restart(Player).Status, Is.EqualTo(CommandSubmissionStatus.Queued));
            loop.Simulation.Tick(0);
            Assert.That(session.AdvanceToNextLoop().Succeeded, Is.True);
            Assert.That(second.CheckFreshness(session.ActiveLoop), Is.EqualTo(PredictionFreshness.OtherLoop));
            var other = new SessionRuntime(new SessionId(Guid.NewGuid()), session.Definition);
            Assert.That(second.CheckFreshness(other.StartFirstLoop()), Is.EqualTo(PredictionFreshness.OtherSession));
        }

        [Test]
        public void SAVE_T019_ASaveAfterAPrediction_HoldsOnlyTheActualState()
        {
            var session = new SessionRuntime(FixedSession, TestDefinition(Accident(Npc, "npc", NpcAccident)));
            var loop = session.StartFirstLoop();
            loop.Simulation.Tick(0.2);
            var before = SaveJson.ToBytes(SessionSnapshots.Capture(session, _codec));

            var result = new PredictionSandbox(_codec).Predict(session, GameDuration.FromMinutes(1));
            Assert.That(result.Observations.Count, Is.EqualTo(1));
            var saved = new SessionSaveService(new FileSessionSaveStore(_root, FixedSession), _codec).Save(session, SaveReasons.Manual);

            Assert.That(saved.IsSaved, Is.True, saved.ToString());
            var load = SessionSaveService.Load(new FileSessionSaveStore(_root, FixedSession), session.Definition, _codec);
            Assert.That(load.Succeeded, Is.True, load.ToString());
            Assert.That(SaveJson.ToBytes(SessionSnapshots.Capture(session, _codec)), Is.EqualTo(before));
            Assert.That(load.Read.Snapshot.ActiveLoop.World.Deaths, Is.Empty);
            Assert.That(load.Session.ActiveLoop.World.Health.IsDead(Npc), Is.False);
            Assert.That(load.Session.ActiveLoop.World.Revision, Is.EqualTo(loop.World.Revision));
        }

        [Test]
        public void APrediction_IsRefused_WithoutAnActiveLoop_OutsideASafePoint_OrAfterTheEnd()
        {
            var sandbox = new PredictionSandbox(_codec);
            var session = new SessionRuntime(FixedSession, TestDefinition(Accident(Player, "player", NpcAccident)));
            Assert.That(sandbox.Predict(session, GameDuration.FromSeconds(10)).Refusal, Is.EqualTo(PredictionRefusal.NoActiveLoop));

            var loop = session.StartFirstLoop();
            loop.Termination.DebugKill(Npc);
            var queued = sandbox.Predict(session, GameDuration.FromSeconds(10));
            Assert.That((queued.Status, queued.Refusal, queued.Id), Is.EqualTo((PredictionStatus.Refused, PredictionRefusal.NotAtSafePoint, 0L)));

            loop.Simulation.Tick(1.0);
            Assert.That(loop.IsTerminationRequested, Is.True);
            Assert.That(sandbox.Predict(session, GameDuration.FromSeconds(10)).Refusal, Is.EqualTo(PredictionRefusal.LoopEnded));

            var fresh = new SessionRuntime(new SessionId(Guid.NewGuid()), TestDefinition());
            fresh.StartFirstLoop();
            foreach (var horizon in new[] { GameDuration.Zero, new GameDuration(1_500), new GameDuration(PredictionSandbox.MaxHorizon.Milliseconds + 1_000) })
            {
                Assert.That(Failure(() => sandbox.Predict(fresh, horizon)), Is.TypeOf<ArgumentOutOfRangeException>(), horizon.ToString());
            }
        }

        [Test]
        public void WhileTheChoiceIsOpen_TheSandboxHoldsTimeToo_AndForeseesNothing()
        {
            var session = new SessionRuntime(FixedSession, MainScenarioContent.CreateSessionDefinition());
            var loop = session.StartFirstLoop();
            var before = Fingerprint(session);

            var result = new PredictionSandbox(_codec).Predict(session, GameDuration.FromMinutes(1));

            Assert.That((result.Status, result.ReachedTime, result.Observations.Count), Is.EqualTo((PredictionStatus.TimeHeld, GameTime.Start, 0)), result.ToString());
            Assert.That(Fingerprint(session), Is.EqualTo(before));
            Assert.That(loop.Abilities.IsHoldingTime, Is.True);
        }

        [Test]
        public void TheBoundaryBudget_StopsAPrediction_AtItsLimit()
        {
            var session = new SessionRuntime(FixedSession, TestDefinition(Accident(OtherNpc, "other", OtherNpcAccident)));
            session.StartFirstLoop();

            var result = new PredictionSandbox(_codec, maxBoundaries: 30).Predict(session, PredictionSandbox.MaxHorizon);

            Assert.That((result.Status, result.Boundaries, result.Observations.Count), Is.EqualTo((PredictionStatus.BudgetExceeded, 30L, 0)), result.ToString());
            Assert.That(result.ReachedTime, Is.LessThan(OtherNpcAccident));
        }

        [Test]
        public void AFaultingRule_EndsThePrediction_AsFaulted_AndNotTheActualLoop()
        {
            var broken = new ScheduledEventDefinition(TestFatalAccident.EventType, NpcAccident, 0, null, "broken");
            var session = new SessionRuntime(FixedSession, TestDefinition(broken));
            var loop = session.StartFirstLoop();
            var before = Fingerprint(session);

            var result = new PredictionSandbox(_codec).Predict(session, GameDuration.FromMinutes(1));

            Assert.That(result.Status, Is.EqualTo(PredictionStatus.Faulted), result.ToString());
            Assert.That(result.Fault, Does.Contain(nameof(TestFatalAccidentPayload)));
            Assert.That(Fingerprint(session), Is.EqualTo(before));
            Assert.That(loop.Simulation.IsClosed, Is.False);
        }

        [Test]
        public void ManyPredictions_LeaveNothingBehind()
        {
            var session = new SessionRuntime(FixedSession, TestDefinition(Accident(Npc, "npc", NpcAccident)));
            var loop = session.StartFirstLoop();
            loop.Simulation.Tick(0.1);
            var before = Fingerprint(session);
            var sandbox = new PredictionSandbox(_codec);

            var results = Enumerable.Range(0, 50).Select(_ => sandbox.Predict(session, GameDuration.FromSeconds(20))).ToArray();

            Assert.That(results.Select(r => r.Id), Is.EqualTo(Enumerable.Range(1, 50).Select(i => (long)i)));
            Assert.That(results.Select(r => r.Observations.Single()).Distinct().Count(), Is.EqualTo(1));
            Assert.That(Fingerprint(session), Is.EqualTo(before));
            TestContext.Out.WriteLine($"Prediction of 20 s: capture {results.Average(r => r.CaptureDuration.TotalMilliseconds):F3} ms, run {results.Average(r => r.RunDuration.TotalMilliseconds):F3} ms (mean of 50).");
        }

        private static Exception Failure(Action action)
        {
            try { action(); return null; }
            catch (Exception e) { return e; }
        }

        private static SessionDefinition TestDefinition(params ScheduledEventDefinition[] events) =>
            new SessionDefinition(
                new ContentVersion("PastFuture.Test.Prediction", 1),
                new LoopDefinition("Loop.Test.Prediction", Player, AbilitySelectionPolicy.NotOfferedTestOnly, null, events, new[] { Npc, OtherNpc }));

        private static ScheduledEventDefinition Accident(EntityId victim, string occurrence, GameTime time) =>
            new ScheduledEventDefinition(TestFatalAccident.EventType, time, 0, new TestFatalAccidentPayload(victim), occurrence);

        private static void Observe(LoopRuntime loop, WorldEvent e, List<PredictedObservation> observations)
        {
            if (e.Type == WorldEventType.ActorDied)
            {
                loop.World.Health.TryGetDeath(e.Subject, out var death);
                observations.Add(new PredictedObservation(PredictedObservationKind.ActorDeath, e.Time, e.Subject, death.CauseKey));
            }
            else if (e.Type == WorldEventType.LoopTerminationRequested)
            {
                observations.Add(new PredictedObservation(PredictedObservationKind.LoopEnd, e.Time, e.Subject, null));
            }
        }

        /// <summary>Everything of the actual session a prediction could touch: its saved form and the runtime counters.</summary>
        private string Fingerprint(SessionRuntime session)
        {
            var loop = session.ActiveLoop;
            var simulation = loop.Simulation;
            var clock = simulation.Clock;
            var json = Convert.ToBase64String(SaveJson.ToBytes(SessionSnapshots.Capture(session, _codec)));
            return string.Join("|",
                json,
                clock.CommittedTime, clock.PendingTimeBudget, clock.FractionalRemainder, clock.TickIndex, clock.HoldCount, clock.PauseCount,
                simulation.ExecutionSequence, simulation.BoundaryCount, simulation.ReceiptCount, simulation.SubscriberCount,
                simulation.RegistrationCount, simulation.PendingCommandCount, simulation.LastIssuedCommandId, simulation.UndeliveredEventCount,
                loop.World.Ids.NextValue, loop.World.LastEventSequence, session.NextLoopSequence, session.NextTransitionId, session.Archive.Count);
        }
    }
}
