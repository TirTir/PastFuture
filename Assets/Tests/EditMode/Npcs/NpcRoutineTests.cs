using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Application.Loops;
using PastFuture.Application.Npcs;
using PastFuture.Application.Persistence;
using PastFuture.Application.Prediction;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Health;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.Npcs
{
    // ADR-593. Handover ID 없음. Shared unchanged with the headless runner.
    public sealed class NpcRoutineTests
    {
        private static readonly SessionId SessionId = new SessionId(new Guid("33333333-0000-0000-0000-000000000001"));
        private static readonly EntityId First = NpcRoutineTestContent.FirstNpc;
        private static readonly EntityId Second = NpcRoutineTestContent.SecondNpc;
        private readonly ScheduledEventPayloadCodecs _codec = ScheduledEventPayloadCodecs.CreateDefault();
        private string _folder;

        [SetUp] public void SetUp() => _folder = Path.Combine(Path.GetTempPath(), "PastFutureNpcTests", Guid.NewGuid().ToString("N"));
        [TearDown] public void TearDown() { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); }

        private static SessionRuntime Create(params ScheduledEventDefinition[] events)
        {
            var fixture = NpcRoutineTestContent.CreateSession();
            var loop = fixture.Loop;
            var session = new SessionRuntime(SessionId, new SessionDefinition(fixture.Content,
                new LoopDefinition(loop.Id, loop.Protagonist, loop.SelectionPolicy, loop.Abilities, events, loop.InitialActors, loop.Npcs)));
            session.StartFirstLoop().Simulation.SetTimeScale(1);
            return session;
        }

        private static NpcState State(SessionRuntime session, EntityId actor)
        {
            Assert.That(session.ActiveLoop.World.Npcs.TryGet(actor, out var state), Is.True);
            return state;
        }

        private byte[] Fingerprint(SessionRuntime session) => SaveJson.ToBytes(SessionSnapshots.Capture(session, _codec));
        private static Exception Failure(Action action)
        {
            try { action(); return null; }
            catch (Exception error) { return error; }
        }
        private static ScheduledEventDefinition Death(EntityId actor, long time) => new ScheduledEventDefinition(
            TestFatalAccident.EventType, new GameTime(time), 0, new TestFatalAccidentPayload(actor), "Test.Npc.Death");

        [Test]
        public void Routines_RunWithoutPlayerInput_AtExactActionBoundaries()
        {
            using var session = Create();
            var simulation = session.ActiveLoop.Simulation;
            var events = new List<WorldEvent>();
            simulation.SubscribeWorldEvents(events.Add);
            simulation.Tick(6);
            var moving = State(session, First);
            Assert.That(moving.Status, Is.EqualTo(NpcRoutineStatus.Moving));
            Assert.That(moving.PositionAt(simulation.Now), Is.EqualTo(new WorldPosition(6, 0, 0)));
            Assert.That((moving.StartedAt.Milliseconds, moving.EndsAt.Milliseconds), Is.EqualTo((3000L, 7500L)));
            Assert.That(State(session, Second).Status, Is.EqualTo(NpcRoutineStatus.Moving));
            simulation.Tick(24);
            Assert.That(State(session, First).Status, Is.EqualTo(NpcRoutineStatus.Completed));
            Assert.That(State(session, Second).Status, Is.EqualTo(NpcRoutineStatus.Completed));
            Assert.That(State(session, First).PositionAt(simulation.Now), Is.EqualTo(new WorldPosition(9, 0, 6)));
            Assert.That(State(session, Second).PositionAt(simulation.Now), Is.EqualTo(new WorldPosition(0, 0, 4)));
            Assert.That(events.Where(e => e.Subject == First && e.Type == WorldEventType.NpcArrived).Select(e => e.Time.Milliseconds), Is.EqualTo(new long[] { 7500, 18000 }));
            var revision = simulation.World.Revision;
            simulation.Tick(20);
            Assert.That(simulation.World.Revision, Is.EqualTo(revision), "Completed routines must not repeat or make no-op commits.");
        }

        [Test]
        public void FrameSplitting_AndZeroTicks_DoNotChangeTheNpcHistory()
        {
            using var whole = Create();
            using var split = Create();
            var wholeEvents = new List<WorldEvent>();
            var splitEvents = new List<WorldEvent>();
            whole.ActiveLoop.Simulation.SubscribeWorldEvents(wholeEvents.Add);
            split.ActiveLoop.Simulation.SubscribeWorldEvents(splitEvents.Add);
            whole.ActiveLoop.Simulation.Tick(30);
            for (var i = 0; i < 120; i++) { split.ActiveLoop.Simulation.Tick(0.25); split.ActiveLoop.Simulation.Tick(0); }
            Assert.That(SaveJson.ToBytes(WorldSnapshot.Capture(split.ActiveLoop.World, _codec)), Is.EqualTo(SaveJson.ToBytes(WorldSnapshot.Capture(whole.ActiveLoop.World, _codec))));
            Assert.That(splitEvents.Select(e => e.ToString()), Is.EqualTo(wholeEvents.Select(e => e.ToString())));
        }

        [Test]
        public void ADecision_QueuesOneCommand_ForTheNextSimulationBoundary()
        {
            using var session = Create();
            var simulation = session.ActiveLoop.Simulation;
            simulation.Tick(2);
            Assert.That(State(session, First).Status, Is.EqualTo(NpcRoutineStatus.Waiting));
            Assert.That(simulation.PendingCommandCount, Is.EqualTo(1));
            Assert.That(session.IsAtSafePoint, Is.False);
            Assert.That(Failure(() => SessionSnapshots.Capture(session, _codec)), Is.TypeOf<SnapshotException>());
            for (var i = 0; i < 10; i++) simulation.Tick(0);
            Assert.That(simulation.PendingCommandCount, Is.EqualTo(1));
            simulation.Tick(1);
            Assert.That(State(session, First).Status, Is.EqualTo(NpcRoutineStatus.Moving));
            Assert.That(session.IsAtSafePoint, Is.True);
        }

        [Test]
        public void PauseAndHold_DoNotAccrueNpcTravelTime()
        {
            using var session = Create();
            var simulation = session.ActiveLoop.Simulation;
            simulation.Tick(6);
            var before = SaveJson.ToBytes(WorldSnapshot.Capture(session.ActiveLoop.World, _codec));
            using (simulation.Pause("Test.Npc.Pause")) simulation.Tick(100);
            using (simulation.HoldTime("Test.Npc.Hold")) simulation.Tick(100);
            Assert.That(simulation.Now.Milliseconds, Is.EqualTo(6000));
            Assert.That(State(session, First).PositionAt(simulation.Now), Is.EqualTo(new WorldPosition(6, 0, 0)));
            Assert.That(SaveJson.ToBytes(WorldSnapshot.Capture(session.ActiveLoop.World, _codec)), Is.EqualTo(before));
            Assert.That(simulation.Clock.PendingTimeBudget, Is.Zero);
            simulation.Tick(2);
            Assert.That(State(session, First).Status, Is.EqualTo(NpcRoutineStatus.Acting));
        }

        [TestCase(6)]
        [TestCase(9)]
        [TestCase(13)]
        public void FileSaveLoad_ResumesMovingActingAndWaiting_WithoutRepeatingActions(int seconds)
        {
            using var session = Create();
            session.ActiveLoop.Simulation.Tick(seconds);
            var store = new FileSessionSaveStore(_folder, SessionId);
            Assert.That(store.Commit(SessionSnapshots.Capture(session, _codec), SaveReasons.Manual, 0).IsCommitted, Is.True);
            var loadedData = store.LoadCurrent();
            Assert.That(loadedData.Status, Is.EqualTo(SaveLoadStatus.Loaded));
            using var loaded = SessionSnapshots.Restore(loadedData.Snapshot, session.Definition, _codec);
            Assert.That(loaded.ActiveLoop.ExecutionGeneration, Is.EqualTo(2));
            Assert.That(State(loaded, First).PositionAt(loaded.ActiveLoop.Simulation.Now), Is.EqualTo(State(session, First).PositionAt(session.ActiveLoop.Simulation.Now)));
            var originalEvents = new List<WorldEvent>();
            var restoredEvents = new List<WorldEvent>();
            session.ActiveLoop.Simulation.SubscribeWorldEvents(originalEvents.Add);
            loaded.ActiveLoop.Simulation.SubscribeWorldEvents(restoredEvents.Add);
            session.ActiveLoop.Simulation.Tick(30);
            loaded.ActiveLoop.Simulation.Tick(30);
            Assert.That(restoredEvents.Select(e => e.ToString()), Is.EqualTo(originalEvents.Select(e => e.ToString())));
            Assert.That(SaveJson.ToBytes(WorldSnapshot.Capture(loaded.ActiveLoop.World, _codec)), Is.EqualTo(SaveJson.ToBytes(WorldSnapshot.Capture(session.ActiveLoop.World, _codec))));
        }

        [Test]
        public void DeathDuringTravel_FreezesThePositionAtDeath_AndRejectsFurtherActions()
        {
            using var session = Create(Death(First, 6250));
            session.ActiveLoop.Simulation.Tick(30);
            var state = State(session, First);
            Assert.That(state.Status, Is.EqualTo(NpcRoutineStatus.Interrupted));
            Assert.That(state.StartedAt.Milliseconds, Is.EqualTo(6250));
            Assert.That(state.PositionAt(GameTime.At(2, 0, 0)), Is.EqualTo(new WorldPosition(6.5f, 0, 0)));
            Assert.That(session.ActiveLoop.Simulation.Submit(CommandSource.Npc, First, new NpcBeginStepCommand(1)).Rejection, Is.EqualTo(CommandRejection.ActorDead));
            using var restored = SessionSnapshots.Restore(SessionSnapshots.Capture(session, _codec), session.Definition, _codec);
            restored.ActiveLoop.Simulation.Tick(20);
            Assert.That(State(restored, First).Origin, Is.EqualTo(state.Origin));
            Assert.That(State(restored, Second).Status, Is.EqualTo(NpcRoutineStatus.Completed));
        }

        [Test]
        public void ArrivalAtTheSameInstantAsDeath_CompletesInPhaseOneBeforeTheEvent()
        {
            using var session = Create(Death(First, 7500));
            var events = new List<WorldEvent>();
            session.ActiveLoop.Simulation.SubscribeWorldEvents(events.Add);
            session.ActiveLoop.Simulation.Tick(10);
            Assert.That(State(session, First).Origin, Is.EqualTo(new WorldPosition(9, 0, 0)));
            var arrival = events.Single(e => e.Subject == First && e.Type == WorldEventType.NpcArrived);
            var death = events.Single(e => e.Subject == First && e.Type == WorldEventType.ActorDied);
            Assert.That(arrival.Time, Is.EqualTo(death.Time));
            Assert.That(arrival.Sequence, Is.LessThan(death.Sequence));
        }

        [Test]
        public void ARejectedTransaction_RollsBackBothDeathAndNpcInterruption()
        {
            using var session = Create();
            var simulation = session.ActiveLoop.Simulation;
            simulation.Tick(6);
            var before = Fingerprint(session);
            var result = simulation.Commit(simulation.BeginChange()
                .Add(HealthOperations.ConfirmDeath(First, "Test.Rollback", CauseRef.FromCommand(new CommandId(1))))
                .Add(NpcOperations.BeginStep(First, 1, session.Definition.Loop.Npcs[0].Steps[1])).Build());
            Assert.That(result.IsCommitted, Is.False);
            Assert.That(Fingerprint(session), Is.EqualTo(before));
        }

        [Test]
        public void Restart_RecreatesTheInitialNpcWorld_AndClosesOldNpcWork()
        {
            using var session = Create();
            var old = session.ActiveLoop;
            old.Simulation.Tick(6);
            old.Termination.Restart(NpcRoutineTestContent.Player);
            old.Simulation.Tick(0);
            session.AdvanceToNextLoop();
            Assert.That(session.ActiveLoop.Id, Is.EqualTo(new LoopId(2)));
            Assert.That(State(session, First).Status, Is.EqualTo(NpcRoutineStatus.Waiting));
            Assert.That(State(session, First).Origin, Is.EqualTo(new WorldPosition(0, 0, 0)));
            Assert.That(old.Simulation.RegistrationCount, Is.Zero);
            Assert.That(old.Simulation.Submit(CommandSource.Npc, First, new NpcBeginStepCommand(0)).Rejection, Is.EqualTo(CommandRejection.LoopNotActive));
            var before = Fingerprint(session);
            old.Simulation.Tick(100);
            Assert.That(Fingerprint(session), Is.EqualTo(before));
        }

        [Test]
        public void LoadingANewGeneration_AndDisposingTheOldSession_IsolatesNpcServices()
        {
            using var session = Create();
            session.ActiveLoop.Simulation.Tick(6);
            var old = session.ActiveLoop;
            using var loaded = SessionSnapshots.Restore(SessionSnapshots.Capture(session, _codec), session.Definition, _codec);
            session.Dispose();
            var before = Fingerprint(loaded);
            Assert.That(old.Simulation.Submit(CommandSource.Npc, First, new NpcBeginStepCommand(0)).Rejection, Is.EqualTo(CommandRejection.LoopNotActive));
            old.Simulation.Tick(30);
            Assert.That(Fingerprint(loaded), Is.EqualTo(before));
        }

        [Test]
        public void Prediction_ExecutesNpcBoundaries_WithoutChangingTheActualWorld()
        {
            using var session = Create();
            session.ActiveLoop.Simulation.Tick(6);
            var before = Fingerprint(session);
            var beforeBoundaries = session.ActiveLoop.Simulation.BoundaryCount;
            var prediction = new PredictionSandbox(_codec).Predict(session, GameDuration.FromSeconds(24));
            Assert.That(prediction.Status, Is.EqualTo(PredictionStatus.Completed), prediction.Fault);
            Assert.That(prediction.Assumptions, Does.Contain(PredictionAssumptions.NoPlayerCommands));
            Assert.That(prediction.Observations, Is.Empty, "NPC action internals are not player-visible prediction observations.");
            Assert.That(Fingerprint(session), Is.EqualTo(before));
            session.ActiveLoop.Simulation.Tick(24);
            Assert.That(prediction.Boundaries, Is.EqualTo(session.ActiveLoop.Simulation.BoundaryCount - beforeBoundaries));
            Assert.That(prediction.Boundaries, Is.GreaterThan(24), "The sandbox skipped the NPC's exact 7.5-second arrival.");
        }

        [TestCase("missing")]
        [TestCase("duplicate")]
        [TestCase("unknownActor")]
        [TestCase("routine")]
        [TestCase("route")]
        [TestCase("step")]
        [TestCase("time")]
        public void Load_RejectsInconsistentNpcSnapshots(string corruption)
        {
            using var session = Create();
            session.ActiveLoop.Simulation.Tick(6);
            var data = SessionSnapshots.Capture(session, _codec);
            var npc = data.ActiveLoop.World.Npcs[0];
            switch (corruption)
            {
                case "missing": data.ActiveLoop.World.Npcs = null; break;
                case "duplicate": data.ActiveLoop.World.Npcs = new[] { npc, npc }; break;
                case "unknownActor": npc.Actor = 900999; break;
                case "routine": npc.Routine = "Test.OtherRoutine"; break;
                case "route": npc.Destination.X = 123; break;
                case "step": npc.StepIndex = 99; break;
                case "time": npc.EndsAt = npc.StartedAt; break;
            }
            Assert.That(Failure(() => SessionSnapshots.Restore(data, session.Definition, _codec)), Is.TypeOf<SnapshotException>());
        }

        [Test]
        public void InvalidOrStaleNpcCommands_ChangeNothing()
        {
            using var session = Create();
            var simulation = session.ActiveLoop.Simulation;
            var before = SaveJson.ToBytes(WorldSnapshot.Capture(simulation.World, _codec));
            var foreign = simulation.Submit(CommandSource.Player, First, new NpcBeginStepCommand(0));
            simulation.Tick(0);
            Assert.That(simulation.TryGetReceipt(foreign.Id, out var receipt), Is.True);
            Assert.That(receipt.Rejection, Is.EqualTo(CommandRejection.SourceNotAllowed));
            var early = simulation.Submit(CommandSource.Npc, First, new NpcBeginStepCommand(0));
            simulation.Tick(0);
            Assert.That(simulation.TryGetReceipt(early.Id, out receipt), Is.True);
            Assert.That(receipt.Violation, Is.EqualTo(WorldRuleViolation.NpcActionNotDue));
            Assert.That(SaveJson.ToBytes(WorldSnapshot.Capture(simulation.World, _codec)), Is.EqualTo(before));
            simulation.Tick(6);
            var duplicate = simulation.Submit(CommandSource.Npc, First, new NpcBeginStepCommand(0));
            simulation.Tick(0);
            Assert.That(simulation.TryGetReceipt(duplicate.Id, out receipt), Is.True);
            Assert.That(receipt.Violation, Is.EqualTo(WorldRuleViolation.NpcStateConflict));
        }

        [TestCase("duplicate")]
        [TestCase("nonActor")]
        [TestCase("empty")]
        [TestCase("zeroDuration")]
        public void MalformedRoutineDefinitions_AreRejectedBeforeAWorldStarts(string kind)
        {
            var fixture = NpcRoutineTestContent.CreateSession().Loop;
            Exception error = Failure(() =>
            {
                switch (kind)
                {
                    case "duplicate":
                        new LoopDefinition("Test.Invalid", fixture.Protagonist, fixture.SelectionPolicy, null, null,
                            fixture.InitialActors, new[] { fixture.Npcs[0], fixture.Npcs[0] });
                        break;
                    case "nonActor":
                        new LoopDefinition("Test.Invalid", fixture.Protagonist, fixture.SelectionPolicy, null, null,
                            null, fixture.Npcs);
                        break;
                    case "empty":
                        new NpcRoutineDefinition("Test.Empty", First, default, Array.Empty<NpcRoutineStep>());
                        break;
                    default:
                        new NpcRoutineStep("Test.Invalid", GameTime.Start, default, GameDuration.Zero, GameDuration.FromSeconds(1));
                        break;
                }
            });
            Assert.That(error, Is.InstanceOf<ArgumentException>());
        }

        [Test]
        public void EarlyActionCompletion_IsRefusedWithoutChangingPositionOrProgress()
        {
            using var session = Create();
            var simulation = session.ActiveLoop.Simulation;
            simulation.Tick(6);
            var before = Fingerprint(session);
            var result = simulation.Commit(simulation.BeginChange().Add(NpcOperations.CompleteAction(First, 0, NpcRoutineStatus.Moving, new GameDuration(2500))).Build());
            Assert.That(result.Violation, Is.EqualTo(WorldRuleViolation.NpcActionNotDue));
            Assert.That(Fingerprint(session), Is.EqualTo(before));
        }
    }
}
