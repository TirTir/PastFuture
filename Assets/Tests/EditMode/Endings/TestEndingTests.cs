using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Application.Endings;
using PastFuture.Application.Entities;
using PastFuture.Application.Items;
using PastFuture.Application.Knowledge;
using PastFuture.Application.Loops;
using PastFuture.Application.Persistence;
using PastFuture.Application.Player;
using PastFuture.Application.Prediction;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Commerce;
using PastFuture.Domain.Endings;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Player;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.Endings
{
    // ADR-607. Reduced: END_T001(예정 사고 사망 → 기록·회차 종료)·END_T002(다른 원인 사망 → 기록 없음)의 테스트 엔딩 축소판이다.
    // 테스트 사고는 ADR-649부터 Main에 없고 TestAccidentLoop에만 있다. 정식 END_001/EVT_010은 FormalAccidentTests. 그 밖은 Handover ID 없음. Shared Unity/headless source.
    public sealed class TestEndingTests
    {
        private static readonly EntityId Player = MainScenarioContent.Protagonist;
        private static readonly WorldPosition AtPoint = TestAccidentContent.Point;
        private static readonly WorldPosition JustOutside = new WorldPosition(0f, 0f, -32f + TestAccidentContent.Radius + 0.5f);
        private static readonly GameTime Accident = GameTime.At(2, 19, 0);
        private readonly ScheduledEventPayloadCodecs _codec = ScheduledEventPayloadCodecs.CreateDefault();
        private readonly List<SessionRuntime> _sessions = new List<SessionRuntime>();
        private EntityPresentationRegistry _registry;
        private EntityBinding _playerBinding;
        private SessionRuntime _session;
        private string _folder;
        private LoopRuntime Loop => _session.ActiveLoop;

        private sealed class View : IEntityPresentation
        {
            public View(EntityId id) => EntityId = id;
            public EntityId EntityId { get; }
            public string DebugName => EntityId.ToString();
        }

        [SetUp] public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "PastFutureEndings", Guid.NewGuid().ToString("N"));
            _session = NewSession();
            Attach(_session);
        }

        [TearDown] public void TearDown()
        {
            foreach (var session in _sessions) session.Dispose();
            _sessions.Clear();
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        private SessionRuntime NewSession()
        {
            var session = SessionRuntime.CreateNew(TestAccidentLoop.Create());
            _sessions.Add(session);
            session.StartFirstLoop();
            return session;
        }

        private void Attach(SessionRuntime session)
        {
            _registry = new EntityPresentationRegistry();
            Assert.That(_registry.TryBind(Player, new View(Player), out _playerBinding), Is.EqualTo(BindResult.Bound));
            var loop = session.ActiveLoop;
            loop.Simulation.SetTimeScale(1);
            if (loop.World.Abilities.Status == AbilitySelectionStatus.Completed) return;
            Execute(loop, loop.Abilities.Select(Player, new EntityId(105)));
            loop.Simulation.Tick(0); // the selection's lifecycle completes and the 07:00 hold is released
            Assert.That(loop.Simulation.Clock.IsHeld, Is.False);
        }

        private static CommandReceipt Execute(LoopRuntime loop, CommandSubmission submission, bool success = true)
        {
            Assert.That(submission.IsAccepted, Is.True, submission.ToString());
            loop.Simulation.Tick(0);
            Assert.That(loop.Simulation.TryGetReceipt(submission.Id, out var receipt), Is.True);
            if (success) Assert.That(receipt.IsCompleted, Is.True, receipt.ToString());
            return receipt;
        }

        private void MoveTo(WorldPosition position, SessionRuntime session = null)
        {
            var loop = (session ?? _session).ActiveLoop;
            var service = loop.PlayerPoses;
            Execute(loop, service.Observe(new PlayerPoseObservation(service.Context, _playerBinding, service.IssueSequence(), PlayerPose.At(position)), _registry));
        }

        /// <summary>Scale 1, at most 60 game seconds per Tick (the coordinator's heartbeat limit).</summary>
        private static void RunTo(LoopRuntime loop, GameTime time)
        {
            var guard = 0;
            while (loop.Simulation.Now < time && !loop.Simulation.IsFinal)
            {
                loop.Simulation.Tick(Math.Min((time.Milliseconds - loop.Simulation.Now.Milliseconds) / 1000.0, 60));
                Assert.That(++guard, Is.LessThan(20000), "Clock did not advance.");
            }
        }

        private static void Settle(SessionRuntime session)
        {
            for (var i = 0; i < 10 && !session.IsAtSafePoint; i++) session.ActiveLoop.Simulation.Tick(1); // 18:58 is a busy boundary (ADR-649)
            Assert.That(session.IsAtSafePoint, Is.True);
        }

        /// <summary>The accident time shifted by whole seconds, either way.</summary>
        private static GameTime At(int seconds) => new GameTime(Accident.Milliseconds + seconds * 1000L);

        private static Exception Failure(Action action) { try { action(); return null; } catch (Exception e) { return e; } }
        private byte[] WorldBytes(LoopRuntime loop = null) => SaveJson.ToBytes(WorldSnapshot.Capture((loop ?? Loop).World, _codec));
        private ScheduledEvent AccidentEvent(LoopRuntime loop = null)
        {
            Assert.That((loop ?? Loop).World.Schedule.TryGetByOccurrence(TestAccidentService.EventType, ScheduledEventDefinition.InitialOccurrence, out var e), Is.True);
            return e;
        }

        private void DieInTheAccident()
        {
            RunTo(Loop, At(-2 * 60));
            MoveTo(AtPoint);
            RunTo(Loop, Accident + GameDuration.FromSeconds(30));
        }

        private void SurviveTheAccident()
        {
            RunTo(Loop, Accident + GameDuration.FromSeconds(30));
        }

        // ---- content ----

        [Test] public void Content_SchedulesOneGatedTestAccidentAtTheRuleTime_OnlyInTheTestLoop()
        {
            var accident = Loop.Definition.InitialEvents.First();
            Assert.That(MainScenarioContent.CreateSessionDefinition().Loop.InitialEvents.Any(e => e.EventType == TestAccidentService.EventType), Is.False);
            Assert.That((accident.EventType, accident.Time), Is.EqualTo((TestAccidentService.EventType, LoopDefinition.ScheduledAccidentTime)));
            Assert.That(accident.Time, Is.EqualTo(Accident));
            Assert.That(accident.Conditions.Participants.Single().Actor, Is.EqualTo(Player));
            Assert.That(accident.Conditions.Window, Is.EqualTo(GameDuration.Zero));
            Assert.That(accident.Conditions.TestTraceOnlyEffect, Is.False);
            Assert.That(Loop.World.Endings.Records.Count, Is.Zero);
            Assert.That(Loop.TestAccident.Definition, Is.SameAs(accident));
        }

        // ---- the accident ----

        [Test] public void AtThePoint_AtTheAccidentTime_TheProtagonistDies_TheEndingIsRecorded_AndTheLoopEnds()
        {
            DieInTheAccident();
            Assert.That(Loop.IsTerminationRequested, Is.True);
            Assert.That(Loop.World.LoopState.Termination.Reason, Is.EqualTo(LoopTerminationReason.PlayerDeath));
            Assert.That(Loop.World.Health.TryGetDeath(Player, out var death), Is.True);
            Assert.That((death.CauseKey, death.Time), Is.EqualTo((TestAccidentService.CauseKey, Accident)));
            var record = Loop.World.Endings.Records.Single();
            Assert.That((record.Id, record.Loop, record.Time, record.Actor), Is.EqualTo((TestEndings.AccidentDeath, LoopId.First, Accident, Player)));
            Assert.That(record.Cause, Is.EqualTo(death.Cause));
            Assert.That(AccidentEvent().Outcome, Is.EqualTo(ScheduledEventOutcome.Executed));
            Assert.That(WorldSnapshot.Validate(Loop.World), Is.Empty);
        }

        [Test] public void AwayFromThePoint_TheAccidentExpires_SurvivalIsRecorded_AndTheWorldGoesOnToDay3()
        {
            MoveTo(JustOutside);
            SurviveTheAccident();
            Assert.That(Loop.IsTerminationRequested, Is.False);
            Assert.That(Loop.World.Health.IsDead(Player), Is.False);
            Assert.That(AccidentEvent().Outcome, Is.EqualTo(ScheduledEventOutcome.WindowExpired));
            var record = Loop.World.Endings.Records.Single();
            Assert.That((record.Id, record.Time), Is.EqualTo((TestEndings.SurvivedAccident, Accident)));
            // Handover 1절: no forced end — Day 3 comes and the town goes on (the keeper attends again).
            RunTo(Loop, GameTime.At(3, 7, 10));
            Assert.That((Loop.Simulation.Now.Day, Loop.IsTerminationRequested), Is.EqualTo((3, false)));
            Assert.That(CommerceOperations.IsAttended(Loop.World, Loop.Definition.Commerce), Is.True);
            Assert.That(Loop.World.Endings.Records.Count, Is.EqualTo(1), "a survival is recorded once");
            Assert.That(WorldSnapshot.Validate(Loop.World), Is.Empty);
        }

        [Test] public void OnlyThePoseAtTheAccidentTimeCounts_LeavingThePointBeforeItIsSurvival()
        {
            RunTo(Loop, At(-2 * 60));
            MoveTo(AtPoint);
            RunTo(Loop, At(-30));
            MoveTo(JustOutside);
            SurviveTheAccident();
            Assert.That(Loop.World.Endings.Records.Single().Id, Is.EqualTo(TestEndings.SurvivedAccident));
            Assert.That(AccidentEvent().LastEvaluation.Checks.Single(c => c.ConditionId == "victim.at").Reason, Is.EqualTo("Outside"));
        }

        [Test] public void AnotherDeath_OrARestart_RecordsNoEnding()
        {
            Execute(Loop, Loop.Termination.DebugKill(Player));
            Assert.That(Loop.IsTerminationRequested, Is.True);
            Assert.That(Loop.World.Endings.Records.Count, Is.Zero, "END_T002: a death by another cause is not the accident's");
            Assert.That(_session.AdvanceToNextLoop().Succeeded, Is.True);
            Attach(_session);
            Execute(Loop, Loop.Termination.Restart(Player));
            Assert.That(_session.AdvanceToNextLoop().Succeeded, Is.True);
            Assert.That(_session.AllEndings.Count, Is.Zero);
        }

        [Test] public void TheRecordOperation_RefusesOtherActors_UnknownIds_AndASecondRecordInTheLoop()
        {
            MoveTo(JustOutside);
            SurviveTheAccident();
            var cause = Loop.World.Endings.Records.Single().Cause;
            WorldRuleViolation Try(string id, EntityId actor) =>
                Loop.Simulation.Commit(Loop.World.BeginChange(Loop.Simulation.Now).Add(EndingOperations.Record(id, actor, cause)).Build()).Violation;
            Assert.That(Try(TestEndings.SurvivedAccident, Player), Is.EqualTo(WorldRuleViolation.EndingAlreadyRecorded));
            Assert.That(Try(TestEndings.AccidentDeath, TestShopContent.Keeper), Is.EqualTo(WorldRuleViolation.InvalidEnding));
            Assert.That(Try("END_002", Player), Is.EqualTo(WorldRuleViolation.InvalidEnding), "an ending without an authored condition is never written");
            Assert.That(Loop.World.Endings.Records.Count, Is.EqualTo(1));
        }

        // ---- across loops, views ----

        [Test] public void TheNextLoop_StartsWithoutEndings_TheSessionKeepsTheEarlierOnes_AndTheNotebookListsThem()
        {
            DieInTheAccident();
            Assert.That(_session.AdvanceToNextLoop().Succeeded, Is.True);
            Attach(_session);
            Assert.That(Loop.World.Endings.Records.Count, Is.Zero);
            Assert.That(_session.ExperiencedEndings.Single().Id, Is.EqualTo(TestEndings.AccidentDeath));
            var hud = new PlayerHudReader(Loop, new ItemInteractionService(Loop.Simulation, _registry), new Application.Abilities.TelekinesisService(Loop.Simulation, _registry));
            Assert.That((hud.EndingCount, hud.LatestEnding), Is.EqualTo((0, (string)null)));
            MoveTo(JustOutside);
            SurviveTheAccident();
            Assert.That((hud.EndingCount, hud.LatestEnding), Is.EqualTo((1, "테스트 사고 시각을 살아서 넘김")));
            using var journal = _session.OpenJournal(Player);
            Assert.That(journal.Endings.Select(e => (e.Id, e.Loop.Sequence)),
                Is.EqualTo(new[] { (TestEndings.AccidentDeath, 1), (TestEndings.SurvivedAccident, 2) }));
        }

        [Test] public void Prediction_SeesTheDeathOnlyInsideTheSandbox()
        {
            RunTo(Loop, At(-5 * 60));
            MoveTo(AtPoint);
            Settle(_session);
            var before = WorldBytes();
            var result = new PredictionSandbox(_codec).Predict(_session, GameDuration.FromMinutes(10));
            Assert.That(result.Status, Is.EqualTo(PredictionStatus.LoopEnded), result.ToString());
            Assert.That(result.Observations.Any(o => o.Kind == PredictedObservationKind.ActorDeath && o.Time == Accident), Is.True);
            Assert.That(WorldBytes(), Is.EqualTo(before));
            Assert.That(Loop.World.Endings.Records.Count, Is.Zero);
            Assert.That(_session.AllEndings.Count, Is.Zero, "a predicted ending is never merged");
        }

        // ---- save and load ----

        [Test] public void SaveLoad_BeforeAtAndAfterTheAccident_GivesTheSameOutcome([Values(-60, 0, 60)] int secondsFromAccident)
        {
            var store = new FileSessionSaveStore(_folder, _session.Id);
            var saver = new SessionSaveService(store, _codec);
            RunTo(Loop, At(-2 * 60));
            MoveTo(JustOutside);
            RunTo(Loop, At(secondsFromAccident));
            Settle(_session);
            Assert.That(saver.Save(_session, SaveReasons.Manual).IsSaved, Is.True);
            var load = SessionSaveService.Load(store, _session.Definition, _codec);
            Assert.That(load.Succeeded, Is.True, load.ToString());
            _sessions.Add(load.Session);
            var loop = load.Session.ActiveLoop;
            loop.Simulation.SetTimeScale(1);
            RunTo(loop, Accident + GameDuration.FromSeconds(90));
            RunTo(Loop, Accident + GameDuration.FromSeconds(90));
            Assert.That(loop.World.Endings.Records.Single(), Is.EqualTo(Loop.World.Endings.Records.Single()));
            Assert.That(loop.World.Endings.Records.Single().Id, Is.EqualTo(TestEndings.SurvivedAccident));
            Assert.That(AccidentEvent(loop).Outcome, Is.EqualTo(AccidentEvent().Outcome));
            Assert.That(loop.IsTerminationRequested, Is.False);
        }

        [Test] public void SaveLoad_InThePointJustBeforeTheAccident_DiesAfterLoading()
        {
            var store = new FileSessionSaveStore(_folder, _session.Id);
            RunTo(Loop, At(-2 * 60));
            MoveTo(AtPoint);
            Settle(_session);
            Assert.That(new SessionSaveService(store, _codec).Save(_session, SaveReasons.Manual).IsSaved, Is.True);
            var load = SessionSaveService.Load(store, _session.Definition, _codec);
            Assert.That(load.Succeeded, Is.True, load.ToString());
            _sessions.Add(load.Session);
            var loop = load.Session.ActiveLoop;
            loop.Simulation.SetTimeScale(1);
            RunTo(loop, Accident + GameDuration.FromSeconds(30));
            Assert.That(loop.IsTerminationRequested, Is.True);
            Assert.That(loop.World.Endings.Records.Single().Id, Is.EqualTo(TestEndings.AccidentDeath));
            Assert.That(WorldSnapshot.Validate(loop.World), Is.Empty);
        }

        [Test] public void SaveLoad_AfterTheTransition_KeepsTheEarlierLoopsEndings()
        {
            DieInTheAccident();
            Assert.That(_session.AdvanceToNextLoop().Succeeded, Is.True);
            Attach(_session);
            Settle(_session);
            var store = new FileSessionSaveStore(_folder, _session.Id);
            Assert.That(new SessionSaveService(store, _codec).Save(_session, SaveReasons.Manual).IsSaved, Is.True);
            var load = SessionSaveService.Load(store, _session.Definition, _codec);
            Assert.That(load.Succeeded, Is.True, load.ToString());
            _sessions.Add(load.Session);
            Assert.That(load.Session.ExperiencedEndings, Is.EqualTo(_session.ExperiencedEndings));
            Assert.That(load.Session.ActiveLoop.World.Endings.Records.Count, Is.Zero);
        }

        [Test] public void WorldSnapshot_WhoseEndingDisagreesWithTheWorld_IsNotRestored()
        {
            MoveTo(JustOutside);
            SurviveTheAccident();
            var bytes = WorldBytes();
            void Rejected(Action<WorldSnapshotData> tamper, string what)
            {
                var data = SaveJson.FromBytes<WorldSnapshotData>(bytes);
                tamper(data);
                Assert.That(Failure(() => WorldSnapshot.Restore(data, _codec)), Is.InstanceOf<SnapshotException>(), what);
            }

            Assert.That(WorldSnapshot.Restore(SaveJson.FromBytes<WorldSnapshotData>(bytes), _codec), Is.Not.Null);
            Rejected(d => d.Endings[0].Id = TestEndings.AccidentDeath, "a death ending without the death");
            Rejected(d => d.Endings = new[] { d.Endings[0], d.Endings[0] }, "the same ending twice");
            Rejected(d => d.Endings[0].Time += 1000, "not the cause's finish time");
            Rejected(d => d.Endings[0].Loop = 2, "another loop");
            Rejected(d => d.Endings[0].Actor = TestShopContent.Keeper.Value, "another actor");
            Rejected(d => d.Endings[0].Id = "END_001", "a formal ending of another cause");
            Rejected(d => d.Endings[0].Id = "END_002", "an ending that cannot happen yet");
            Rejected(d => d.Endings = null, "missing section");
        }

        [Test] public void SessionSnapshot_WhoseEndingsDoNotFollowTheFinishedLoops_IsNotRestored()
        {
            DieInTheAccident();
            Assert.That(_session.AdvanceToNextLoop().Succeeded, Is.True);
            Attach(_session);
            Settle(_session);
            var bytes = SaveJson.ToBytes(SessionSnapshots.Capture(_session, _codec));
            void Rejected(Action<SessionSnapshotData> tamper, string what)
            {
                var data = SaveJson.FromBytes<SessionSnapshotData>(bytes);
                tamper(data);
                Assert.That(Failure(() => SessionSnapshots.Restore(data, _session.Definition, _codec)?.Dispose()), Is.InstanceOf<SnapshotException>(), what);
            }

            var ok = SessionSnapshots.Restore(SaveJson.FromBytes<SessionSnapshotData>(bytes), _session.Definition, _codec);
            Assert.That(ok.ExperiencedEndings.Count, Is.EqualTo(1));
            ok.Dispose();
            Rejected(d => d.Endings[0].Loop = 2, "the active loop's ending belongs to its world");
            Rejected(d => d.Endings = new[] { d.Endings[0], d.Endings[0] }, "the same ending twice");
            Rejected(d => d.Endings[0].Time -= 1000, "not the archived death");
            Rejected(d => d.Endings = null, "missing section");
        }

        [Test] public void SessionSnapshot_ADeathEndingInALoopThatWasRestarted_IsNotRestored()
        {
            Execute(Loop, Loop.Termination.Restart(Player));
            Assert.That(_session.AdvanceToNextLoop().Succeeded, Is.True);
            Attach(_session);
            Settle(_session);
            var data = SessionSnapshots.Capture(_session, _codec);
            data.Endings = new[]
            {
                new EndingData { Id = TestEndings.AccidentDeath, Loop = 1, Time = 0, Actor = Player.Value, Cause = new CauseData { Kind = (int)CauseKind.ScheduledEvent, Id = 1 } },
            };
            var bytes = SaveJson.ToBytes(data);
            Assert.That(Failure(() => SessionSnapshots.Restore(SaveJson.FromBytes<SessionSnapshotData>(bytes), _session.Definition, _codec)),
                Is.InstanceOf<SnapshotException>());
        }

        // ---- development fast-forward ----

        private static void FastForward(LoopRuntime loop, DebugFastForward fastForward)
        {
            var guard = 0;
            while (fastForward.IsActive)
            {
                fastForward.BeforeTick(loop, 0.05);
                if (!fastForward.IsActive) break; // later Ticks are normal play
                loop.Simulation.Tick(0.05);
                Assert.That(++guard, Is.LessThan(10000), "Fast-forward did not stop.");
            }
        }

        [Test] public void FastForward_StopsAtDay2_1855_AndPutsTheScaleBack()
        {
            Loop.Simulation.SetTimeScale(20);
            var fastForward = new DebugFastForward();
            Assert.That(fastForward.Start(Loop), Is.True, fastForward.LastStopReason);
            fastForward.BeforeTick(Loop, 0.05);
            Assert.That(Loop.Simulation.Clock.Scale, Is.EqualTo(DebugFastForward.Scale));
            FastForward(Loop, fastForward);
            Assert.That(fastForward.LastStopReason, Does.StartWith("reached"));
            Assert.That(Loop.Simulation.Clock.Scale, Is.EqualTo(20));
            Assert.That(Loop.Simulation.Now <= DebugFastForward.StopAt, Is.True, Loop.Simulation.Now.ToString());
            Assert.That(Loop.Simulation.Now.Milliseconds + Loop.Simulation.Clock.PendingTimeBudget, Is.GreaterThanOrEqualTo(DebugFastForward.StopAt.Milliseconds));
            Assert.That(Loop.World.Endings.Records.Count, Is.Zero, "it stops before the accident");
            Assert.That(fastForward.Start(Loop), Is.False, "nothing left to skip");
        }

        [Test] public void FastForward_IsRefusedWhileChoosing_AndStopsOnAPause()
        {
            var session = NewSession();
            var fastForward = new DebugFastForward();
            Assert.That(fastForward.Start(session.ActiveLoop), Is.False, "the selection hold keeps 07:00");
            Assert.That(fastForward.Start(Loop), Is.True, fastForward.LastStopReason);
            var pause = Loop.Simulation.Pause("Test.Notebook");
            fastForward.BeforeTick(Loop, 0.05);
            Assert.That((fastForward.IsActive, fastForward.LastStopReason), Is.EqualTo((false, "paused")));
            Assert.That(Loop.Simulation.Clock.Scale, Is.EqualTo(1));
            pause.Dispose();
        }

        [Test] public void FastForward_GivesTheSameWorldAsPlayingAtNormalSpeed()
        {
            // The same session id, so that the two worlds can be compared byte for byte.
            var other = new SessionRuntime(_session.Id, TestAccidentLoop.Create());
            _sessions.Add(other);
            other.StartFirstLoop();
            Attach(other);
            var fastForward = new DebugFastForward();
            Assert.That(fastForward.Start(Loop), Is.True, fastForward.LastStopReason);
            FastForward(Loop, fastForward);
            var target = DebugFastForward.StopAt + GameDuration.FromMinutes(1);
            RunTo(Loop, target);
            RunTo(other.ActiveLoop, target);
            Assert.That(Loop.Simulation.Now, Is.EqualTo(other.ActiveLoop.Simulation.Now));
            Assert.That(WorldBytes(), Is.EqualTo(WorldBytes(other.ActiveLoop)));
        }
    }
}
