using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Application.Loops;
using PastFuture.Application.Persistence;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.Persistence
{
    // Saving and loading a session (ADR-588, ADR-590). LOOP_T008/T009 and SAVE_T001/T002/T003/T005/T008/T013/T014/T015/
    // T018/T021/T032~T039/T048 are Handover IDs; SAVE_T059 is covered in a reduced form (named so); the others have no
    // Handover ID.
    [Category("Persistence")]
    public sealed class SessionSaveTests
    {
        private static readonly SessionId FixedSession = new SessionId(new Guid("88888888-0000-0000-0000-000000000001"));
        private static readonly EntityId Player = new EntityId(900001);
        private static readonly EntityId Npc = new EntityId(900002);
        private static readonly EntityId OtherNpc = new EntityId(900003);
        private static readonly EntityId PencilHolder = new EntityId(109);
        private static readonly GameTime AccidentTime = GameTime.Start + new GameDuration(10_500);

        private readonly ScheduledEventPayloadCodecs _codec = ScheduledEventPayloadCodecs.CreateDefault();
        private string _root;

        [SetUp]
        public void SetUp() => _root = Path.Combine(Path.GetTempPath(), "PastFutureSaveTests", Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, true);
            }
        }

        [Test]
        public void SAVE_T001_NewSession_SavesAValidGeneration()
        {
            var session = new SessionRuntime(FixedSession, TestDefinition());
            session.StartFirstLoop();
            var store = Store();

            var attempt = new SessionSaveService(store, _codec).Save(session, SaveReasons.Manual);

            Assert.That(attempt.Outcome, Is.EqualTo(SaveOutcome.Saved), attempt.ToString());
            Assert.That(attempt.Commit.Generation, Is.EqualTo(1));
            var read = Store().LoadCurrent();
            Assert.That((read.Status, read.Generation, read.RecoveredWithoutHead), Is.EqualTo((SaveLoadStatus.Loaded, 1L, false)), read.ToString());
            Assert.That(File.Exists(store.HeadPath), Is.True);
            Assert.That(Directory.GetFiles(store.GenerationDirectory(1)).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal),
                Is.EqualTo(new[] { "COMMIT", "manifest.json", "session.json", "simulation.json", "world.json" }));
        }

        [Test]
        public void SAVE_T002_Continue_LoadsTheSameLoop_InTheNextExecutionGeneration()
        {
            var session = new SessionRuntime(FixedSession, MainScenarioContent.CreateSessionDefinition());
            var loop = session.StartFirstLoop();
            loop.Abilities.Select(loop.Protagonist, new EntityId(101));
            loop.Simulation.Tick(0);
            loop.Simulation.Tick(0);
            loop.Simulation.Tick(12.25);
            Assert.That(Saver().Save(session, SaveReasons.Manual).IsSaved, Is.True);

            var load = SessionSaveService.Load(Store(), MainScenarioContent.CreateSessionDefinition(), _codec);

            Assert.That(load.Succeeded, Is.True, load.ToString());
            var loaded = load.Session.ActiveLoop;
            Assert.That((loaded.Id, loaded.Simulation.Now, loaded.Lifecycle, loaded.ExecutionGeneration),
                Is.EqualTo((loop.Id, loop.Simulation.Now, LoopLifecycleState.Running, loop.ExecutionGeneration + 1)));
            Assert.That(loaded.World, Is.Not.SameAs(loop.World));
            Assert.That(loaded.Simulation.Clock.TickIndex, Is.EqualTo(loop.Simulation.Clock.TickIndex));
            Assert.That(load.Session.Id, Is.EqualTo(FixedSession));
        }

        [Test]
        public void SAVE_T003_SaveAndLoad_KeepTheLogicalState()
        {
            var session = new SessionRuntime(FixedSession, MainScenarioContent.CreateSessionDefinition());
            var loop = session.StartFirstLoop();
            loop.Abilities.Select(loop.Protagonist, PencilHolder);
            loop.Simulation.Tick(0);
            loop.Simulation.Tick(0);
            loop.Simulation.Tick(3.5);
            var before = WorldJson(loop);
            Assert.That(Saver().Save(session, SaveReasons.Manual).IsSaved, Is.True);

            var loaded = Load(MainScenarioContent.CreateSessionDefinition());

            Assert.That(loaded.ActiveLoop.World.Revision, Is.EqualTo(loop.World.Revision));
            Assert.That(WorldJson(loaded.ActiveLoop), Is.EqualTo(before), "Every store, counter and id allocator comes back as it was.");
            var again = SessionSnapshots.Capture(loaded, _codec);
            var original = SessionSnapshots.Capture(session, _codec);
            again.ActiveLoop.ExecutionGeneration = original.ActiveLoop.ExecutionGeneration;
            Assert.That(Encoding.UTF8.GetString(SaveJson.ToBytes(again)), Is.EqualTo(Encoding.UTF8.GetString(SaveJson.ToBytes(original))));
        }

        [Test]
        public void SavedWhileChoosing_TheLoadedLoop_StillHoldsTimeForTheChoice()
        {
            var session = new SessionRuntime(FixedSession, MainScenarioContent.CreateSessionDefinition());
            session.StartFirstLoop();
            Assert.That(Saver().Save(session, SaveReasons.Manual).IsSaved, Is.True);

            var loaded = Load(MainScenarioContent.CreateSessionDefinition()).ActiveLoop;

            Assert.That((loaded.Lifecycle, loaded.Abilities.IsHoldingTime), Is.EqualTo((LoopLifecycleState.AwaitingAbilitySelection, true)),
                "The hold is not saved; it follows the world again (ADR-588).");
            Assert.That(loaded.Simulation.Tick(5.0), Is.EqualTo(0));
            Assert.That(loaded.Simulation.Now, Is.EqualTo(GameTime.Start));
        }

        [Test]
        public void LOOP_T008_SAVE_T008_SavedRightAfterTheChoice_KeepsTheChoice_AndAllowsNoOther()
        {
            var session = new SessionRuntime(FixedSession, MainScenarioContent.CreateSessionDefinition());
            var loop = session.StartFirstLoop();
            Assert.That(loop.Abilities.Select(loop.Protagonist, new EntityId(101)).IsAccepted, Is.True);
            loop.Simulation.Tick(0);
            var saved = SaveAtNextSafePoint(session, loop);
            Assume.That(loop.World.Abilities.Selected, Is.EqualTo(new AbilityId("AB_001")));

            var loaded = Load(MainScenarioContent.CreateSessionDefinition()).ActiveLoop;

            Assert.That(saved.IsSaved, Is.True, saved.ToString());
            Assert.That((loaded.World.Abilities.Selected, loaded.World.Abilities.InitialEffectOutcome),
                Is.EqualTo((loop.World.Abilities.Selected, loop.World.Abilities.InitialEffectOutcome)));
            var again = loaded.Abilities.Select(loaded.Protagonist, PencilHolder);
            loaded.Simulation.Tick(0);
            Assert.That(loaded.World.Abilities.Selected, Is.EqualTo(new AbilityId("AB_001")), $"A second choice was taken: {again}");
            Assert.That(loaded.Abilities.IsHoldingTime, Is.False);
        }

        [Test]
        public void LOOP_T009_LoadedAfterTheInitialEffect_DoesNotApplyItAgain()
        {
            var session = new SessionRuntime(FixedSession, MainScenarioContent.CreateSessionDefinition());
            var loop = session.StartFirstLoop();
            loop.Abilities.Select(loop.Protagonist, PencilHolder);
            loop.Simulation.Tick(0);
            loop.Simulation.Tick(0);
            Assume.That(loop.World.Abilities.InitialEffectOutcome, Is.EqualTo(InitialAbilityEffectOutcome.Applied));
            Assume.That(loop.World.PhysicalEffects.Count, Is.EqualTo(1));
            Assert.That(Saver().Save(session, SaveReasons.Manual).IsSaved, Is.True);

            var loaded = Load(MainScenarioContent.CreateSessionDefinition()).ActiveLoop;
            loaded.Simulation.Tick(0);
            loaded.Simulation.Tick(2.0);

            Assert.That(loaded.World.Abilities.InitialEffectOutcome, Is.EqualTo(InitialAbilityEffectOutcome.Applied));
            Assert.That(loaded.World.PhysicalEffects.Count, Is.EqualTo(1), "The lift is requested once in the loop, not once per load.");
            var request = loaded.World.PhysicalEffects.GetPending().Single();
            Assert.That((request.Id, request.Target), Is.EqualTo((1L, PencilHolder)), "The waiting request is kept for the adapter to finish.");
        }

        [Test]
        public void SAVE_T005_ADeadNpc_StaysDead()
        {
            var session = new SessionRuntime(FixedSession, TestDefinition());
            var loop = session.StartFirstLoop();
            loop.Termination.DebugKill(Npc);
            loop.Simulation.Tick(0);
            Assume.That(loop.World.Health.IsDead(Npc), Is.True);
            Assert.That(Saver().Save(session, SaveReasons.Manual).IsSaved, Is.True);

            var loaded = Load(TestDefinition()).ActiveLoop;

            Assert.That((loaded.World.Health.IsDead(Npc), loaded.World.Health.IsDead(Player)), Is.EqualTo((true, false)));
            loaded.Termination.DebugKill(Npc);
            loaded.Simulation.Tick(0);
            Assert.That(loaded.World.Health.DeathCount, Is.EqualTo(1), "The death is not confirmed twice.");
        }

        [Test]
        public void SAVE_T013_ACompletedEvent_DoesNotRunAgain()
        {
            var definition = TestDefinition(Accident(Npc, "first"));
            var session = new SessionRuntime(FixedSession, definition);
            var loop = session.StartFirstLoop();
            loop.Simulation.Tick(12.0);
            Assume.That(Event(loop, "first").Status, Is.EqualTo(ScheduledEventStatus.Completed));
            Assert.That(Saver().Save(session, SaveReasons.Manual).IsSaved, Is.True);

            var loaded = Load(TestDefinition(Accident(Npc, "first"))).ActiveLoop;
            var events = new List<WorldEvent>();
            loaded.Simulation.SubscribeWorldEvents(events.Add);
            loaded.Simulation.Tick(30.0);

            Assert.That(Event(loaded, "first").Status, Is.EqualTo(ScheduledEventStatus.Completed));
            Assert.That(events.Where(e => e.Type == WorldEventType.ActorDied), Is.Empty);
            Assert.That(loaded.World.Health.DeathCount, Is.EqualTo(1));
        }

        [Test]
        public void SAVE_T014_EventsAtTheSameTime_KeepTheirOrder()
        {
            ScheduledEventDefinition[] Events() => new[] { Accident(OtherNpc, "b"), Accident(Npc, "a") };
            var control = new SessionRuntime(FixedSession, TestDefinition(Events())).StartFirstLoop();
            var controlDeaths = new List<EntityId>();
            control.Simulation.SubscribeWorldEvents(e =>
            {
                if (e.Type == WorldEventType.ActorDied)
                {
                    controlDeaths.Add(e.Subject);
                }
            });
            control.Simulation.Tick(12.0);
            Assume.That(controlDeaths.Count, Is.EqualTo(2));

            var session = new SessionRuntime(FixedSession, TestDefinition(Events()));
            var loop = session.StartFirstLoop();
            loop.Simulation.Tick(0.25);
            Assume.That(loop.Simulation.Now, Is.LessThan(AccidentTime));
            Assert.That(Saver().Save(session, SaveReasons.Manual).IsSaved, Is.True);
            var loaded = Load(TestDefinition(Events())).ActiveLoop;
            var deaths = new List<EntityId>();
            loaded.Simulation.SubscribeWorldEvents(e =>
            {
                if (e.Type == WorldEventType.ActorDied)
                {
                    deaths.Add(e.Subject);
                }
            });
            loaded.Simulation.Tick(8.0);

            Assert.That(deaths, Is.EqualTo(controlDeaths));
        }

        [Test]
        public void SAVE_T015_ACancelledEvent_IsNotActivatedAgain()
        {
            var session = new SessionRuntime(FixedSession, TestDefinition(Accident(Npc, "first")));
            var loop = session.StartFirstLoop();
            var change = loop.Simulation.BeginChange().Add(ScheduleOperations.Cancel(Event(loop, "first").Id)).Build();
            Assume.That(loop.Simulation.Commit(change).Violation, Is.EqualTo(WorldRuleViolation.None));
            Assert.That(Saver().Save(session, SaveReasons.Manual).IsSaved, Is.True);

            var loaded = Load(TestDefinition(Accident(Npc, "first"))).ActiveLoop;
            loaded.Simulation.Tick(30.0);

            Assume.That(loaded.Simulation.Now, Is.GreaterThan(AccidentTime));
            Assert.That(Event(loaded, "first").Status, Is.EqualTo(ScheduledEventStatus.Cancelled));
            Assert.That(loaded.World.Health.IsDead(Npc), Is.False);
        }

        [Test]
        public void SAVE_T018_TheOldRuntime_CannotReachTheLoadedWorld()
        {
            var session = new SessionRuntime(FixedSession, TestDefinition());
            var loop = session.StartFirstLoop();
            Assert.That(Saver().Save(session, SaveReasons.Manual).IsSaved, Is.True);
            var loaded = Load(TestDefinition()).ActiveLoop;
            var revision = loaded.World.Revision;

            session.Dispose();
            var late = loop.Termination.DebugKill(Npc);
            loop.Simulation.Tick(1.0);

            Assert.That(late.Rejection, Is.EqualTo(CommandRejection.LoopNotActive), "A callback of the old generation is refused.");
            Assert.That((loaded.World.Revision, loaded.World.Health.IsDead(Npc)), Is.EqualTo((revision, false)));
            Assert.That(loaded.ExecutionGeneration, Is.GreaterThan(loop.ExecutionGeneration));
        }

        [Test]
        public void SAVE_T021_ACaptureFailure_KeepsTheLastSave()
        {
            var session = new SessionRuntime(FixedSession, TestDefinition(Accident(Npc, "first")));
            session.StartFirstLoop();
            var saver = Saver();
            Assert.That(saver.Save(session, SaveReasons.Manual).IsSaved, Is.True);
            var withoutCodec = new SessionSaveService(Store(), new ScheduledEventPayloadCodecs(), saver.CommittedGeneration);

            var attempt = withoutCodec.Save(session, SaveReasons.Manual);

            Assert.That(attempt.Outcome, Is.EqualTo(SaveOutcome.CaptureFailed), attempt.ToString());
            Assert.That(attempt.Error, Does.Contain(TestFatalAccident.EventType));
            Assert.That(Store().LoadCurrent().Generation, Is.EqualTo(1));
            Assert.That(Directory.GetDirectories(Store().GenerationsDirectory).Length, Is.EqualTo(1));
        }

        [Test]
        public void NotAtASafePoint_NothingIsCaptured()
        {
            var session = new SessionRuntime(FixedSession, TestDefinition());
            var loop = session.StartFirstLoop();
            loop.Termination.DebugKill(Npc);

            var attempt = Saver().Save(session, SaveReasons.Manual);

            Assert.That(attempt.Outcome, Is.EqualTo(SaveOutcome.NotAtSafePoint));
            Assert.That(Store().ReadHeadGeneration(), Is.EqualTo(0));
            Assert.Throws<SnapshotException>(() => SessionSnapshots.Capture(session, _codec));
        }

        [Test]
        public void SAVE_T032_AnOlderSaveRequest_DoesNotOverwriteANewerGeneration()
        {
            var session = new SessionRuntime(FixedSession, TestDefinition());
            session.StartFirstLoop();
            var first = Saver();
            Assert.That(first.Save(session, SaveReasons.Manual).IsSaved, Is.True);
            var stale = Saver(first.CommittedGeneration);
            Assert.That(first.Save(session, SaveReasons.Manual).IsSaved, Is.True);

            var attempt = stale.Save(session, SaveReasons.Manual);

            Assert.That((attempt.Outcome, attempt.Commit.Status, attempt.Commit.Generation),
                Is.EqualTo((SaveOutcome.NotCommitted, SaveCommitStatus.Conflict, 2L)), attempt.ToString());
            Assert.That(Store().ReadHeadGeneration(), Is.EqualTo(2));
        }

        [Test]
        public void SAVE_T033_SAVE_T037_SavedAfterTheDeath_TheLoadResumesTheSameTransition()
        {
            var session = new SessionRuntime(FixedSession, TestDefinition(Accident(Player, "initial")));
            var loop = session.StartFirstLoop();
            loop.Simulation.Tick(12.0);
            Assume.That(session.IsLoopEnding, Is.True);
            var transition = session.PrepareTransition();
            Assert.That(Saver().Save(session, SaveReasons.LoopEnded).IsSaved, Is.True, "Save A: the loop ended and its transition is fixed.");

            var loaded = Load(TestDefinition(Accident(Player, "initial")));

            Assert.That(loaded.IsLoopEnding, Is.True, "The loaded loop is still over; it is not played on.");
            Assert.That(loaded.ActiveLoop.Simulation.Tick(5.0), Is.EqualTo(0));
            Assert.That((loaded.PendingTransition.TransitionId, loaded.PendingTransition.TargetLoop),
                Is.EqualTo((transition.TransitionId, transition.TargetLoop)));
            var result = loaded.AdvanceToNextLoop();
            Assert.That(result.Succeeded, Is.True, result.ToString());
            Assert.That((loaded.ActiveLoop.Id, loaded.LastTransition.TransitionId), Is.EqualTo((transition.TargetLoop, transition.TransitionId)));
            Assert.That(loaded.ActiveLoop.World.Health.IsDead(Player), Is.False);
        }

        [Test]
        public void SAVE_T034_SAVE_T035_ResumingATransition_ArchivesAndInheritsOnce()
        {
            var session = new SessionRuntime(FixedSession, TestDefinition(Accident(Player, "initial")));
            var loop = session.StartFirstLoop();
            var learn = loop.Simulation.BeginChange()
                .Add(KnowledgeOperations.Learn(Player, new KnowledgeKey("Test.Door"), KnowledgeChannel.Observation, KnowledgeClassification.Historical))
                .Build();
            Assume.That(loop.Simulation.Commit(learn).Violation, Is.EqualTo(WorldRuleViolation.None));
            loop.Simulation.Tick(12.0);
            var stopAfterA = new FileSaveStoreOptions
            {
                Fault = (step, _) =>
                {
                    if (step == SaveCommitStep.PayloadWritten && session.ActiveLoop != loop)
                    {
                        throw new ProcessStopped();
                    }
                },
            };
            var saver = new SessionSaveService(new FileSessionSaveStore(_root, FixedSession, stopAfterA), _codec);

            // The game stops while writing C, after the new loop was committed in memory.
            Assert.Throws<ProcessStopped>(() => saver.AdvanceToNextLoop(session));
            Assert.That(saver.LastEndedSave.IsSaved, Is.True);

            // The next start loads A and finishes the same transition.
            var resumed = Load(TestDefinition(Accident(Player, "initial")), Store(), out var generation);
            Assert.That(generation, Is.EqualTo(saver.LastEndedSave.Commit.Generation));
            var result = resumed.AdvanceToNextLoop();

            Assert.That(result.Succeeded, Is.True, result.ToString());
            Assert.That(resumed.Archive.Count, Is.EqualTo(1), "The ended loop is archived once.");
            Assert.That(resumed.PersistentKnowledge.Count, Is.EqualTo(1), "Its knowledge is inherited once.");
            Assert.That(resumed.Archive.Single().Loop, Is.EqualTo(LoopId.First));
            Assert.That(resumed.NextLoopSequence, Is.EqualTo(session.NextLoopSequence));
        }

        [Test]
        public void SAVE_T036_WhenTheNextWorldCannotBePrepared_TheEndedLoopIsSavedAndKept()
        {
            var factory = new FailingWorldFactory { Failures = 1 };
            var session = new SessionRuntime(FixedSession, TestDefinition(Accident(Player, "initial")), factory);
            session.StartFirstLoop().Simulation.Tick(12.0);
            var saver = Saver();

            var result = saver.AdvanceToNextLoop(session);

            Assert.That(result.Succeeded, Is.False);
            Assert.That(saver.LastEndedSave.IsSaved, Is.True);
            Assert.That(saver.LastStartedSave, Is.Null);
            var transition = session.PendingTransition;
            var loaded = Load(TestDefinition(Accident(Player, "initial")));
            Assert.That((loaded.IsLoopEnding, loaded.ActiveLoop.Id, loaded.PendingTransition.TransitionId, loaded.PendingTransition.TargetLoop),
                Is.EqualTo((true, LoopId.First, transition.TransitionId, transition.TargetLoop)));

            // A retry of the same transition is not saved as A again.
            var retry = saver.AdvanceToNextLoop(session);
            Assert.That(retry.Succeeded, Is.True, retry.ToString());
            Assert.That((saver.LastEndedSave.Commit.Generation, saver.LastStartedSave.Commit.Generation), Is.EqualTo((1L, 2L)));
        }

        [Test]
        public void SAVE_T038_SavedAfterTheNewLoopStarted_TheLoadIsInTheNewLoop()
        {
            var session = new SessionRuntime(FixedSession, TestDefinition(Accident(Player, "initial")));
            session.StartFirstLoop().Simulation.Tick(12.0);
            var saver = Saver();

            var result = saver.AdvanceToNextLoop(session);

            Assert.That(result.Succeeded, Is.True, result.ToString());
            Assert.That(saver.LastStartedSave.IsSaved, Is.True, "Save C: the next loop is committed.");
            var loaded = Load(TestDefinition(Accident(Player, "initial")));
            Assert.That((loaded.ActiveLoop.Id, loaded.IsLoopEnding, loaded.PendingTransition, loaded.Archive.Count),
                Is.EqualTo((new LoopId(2), false, (LoopTransitionRecord)null, 1)));
            Assert.That(loaded.LastTransition.TransitionId, Is.EqualTo(session.LastTransition.TransitionId));
            Assert.That(loaded.ActiveLoop.Simulation.Now, Is.EqualTo(GameTime.Start));
        }

        [Test]
        public void SAVE_T039_AnOlderSaveFromBeforeTheDeath_IsNotActivatedInsteadOfTheEndedLoop()
        {
            var session = new SessionRuntime(FixedSession, TestDefinition(Accident(Player, "initial")));
            var loop = session.StartFirstLoop();
            var saver = Saver();
            Assert.That(saver.Save(session, SaveReasons.Manual).IsSaved, Is.True);
            loop.Simulation.Tick(12.0);
            saver.AdvanceToNextLoop(session);
            var ended = saver.LastEndedSave.Commit.Generation;
            var store = Store();
            Damage(Path.Combine(store.GenerationDirectory(saver.LastStartedSave.Commit.Generation), SaveModules.WorldPath));

            var read = Store().LoadCurrent();

            Assert.That(read.Status, Is.EqualTo(SaveLoadStatus.Corrupt), read.ToString());
            Assert.That(read.Snapshot, Is.Null, "Neither A nor the save from before the death is chosen by itself.");
            Assert.That(Directory.Exists(store.GenerationDirectory(ended)), Is.True, "The older generations are kept for a review.");
            Assert.That(Directory.Exists(store.GenerationDirectory(1)), Is.True);
        }

        [Test]
        public void SAVE_T048_ASaveOfOtherContent_IsNotLoaded()
        {
            var session = new SessionRuntime(FixedSession, TestDefinition());
            session.StartFirstLoop();
            Assert.That(Saver().Save(session, SaveReasons.Manual).IsSaved, Is.True);
            var otherVersion = new SessionDefinition(
                new ContentVersion("PastFuture.Test.Saves", 2),
                new LoopDefinition("Loop.Test.Saves", Player, AbilitySelectionPolicy.NotOfferedTestOnly, null, Array.Empty<ScheduledEventDefinition>(), new[] { Npc, OtherNpc }));

            var load = SessionSaveService.Load(Store(), otherVersion, _codec);

            Assert.That((load.Succeeded, load.Read.Status), Is.EqualTo((false, SaveLoadStatus.Loaded)));
            Assert.That(load.Error, Does.Contain("PastFuture.Test.Saves"));
        }

        [Test]
        public void SAVE_T059_Reduced_TwentyTransitionsWithSaves_LeaveNoExtraFilesOrIds()
        {
            var session = new SessionRuntime(FixedSession, TestDefinition());
            session.StartFirstLoop();
            var saver = Saver();
            var store = Store();
            for (var i = 0; i < 20; i++)
            {
                session.ActiveLoop.Termination.Restart(Player);
                session.ActiveLoop.Simulation.Tick(0);
                var result = saver.AdvanceToNextLoop(session);
                Assert.That(result.Succeeded && saver.LastEndedSave.IsSaved && saver.LastStartedSave.IsSaved, Is.True, $"Transition {i + 1}: {result}");
            }

            Assert.That(saver.CommittedGeneration, Is.EqualTo(40));
            Assert.That(Directory.GetDirectories(store.GenerationsDirectory).Select(Path.GetFileName),
                Is.EquivalentTo(new[] { 37L, 38L, 39L, 40L }.Select(SaveFileFormat.GenerationFolderName)), "The current and three previous generations.");
            Assert.That(Directory.Exists(store.StagingDirectory) ? Directory.GetFileSystemEntries(store.StagingDirectory) : Array.Empty<string>(), Is.Empty);
            Assert.That(File.Exists(store.HeadPath + ".tmp"), Is.False);
            var loaded = Load(TestDefinition());
            Assert.That((loaded.ActiveLoop.Id, loaded.Archive.Count, loaded.NextLoopSequence, loaded.NextTransitionId),
                Is.EqualTo((new LoopId(21), 20, 22, session.NextTransitionId)));
            Assert.That(loaded.Archive.Select(r => r.Loop.Sequence), Is.EqualTo(Enumerable.Range(1, 20)));
        }

        private static SessionDefinition TestDefinition(params ScheduledEventDefinition[] events) =>
            new SessionDefinition(
                new ContentVersion("PastFuture.Test.Saves", 1),
                new LoopDefinition("Loop.Test.Saves", Player, AbilitySelectionPolicy.NotOfferedTestOnly, null, events, new[] { Npc, OtherNpc }));

        private static ScheduledEventDefinition Accident(EntityId victim, string occurrence) =>
            new ScheduledEventDefinition(TestFatalAccident.EventType, AccidentTime, 0, new TestFatalAccidentPayload(victim), occurrence);

        private static ScheduledEvent Event(LoopRuntime loop, string occurrence)
        {
            Assert.That(loop.World.Schedule.TryGetByOccurrence(TestFatalAccident.EventType, occurrence, out var scheduled), Is.True);
            return scheduled;
        }

        /// <summary>
        /// Changes the last digit of the file: still valid JSON of the same length, so only the integrity checks (length,
        /// SHA-256, commit record) can tell, not the parser.
        /// </summary>
        private static void Damage(string path)
        {
            var bytes = File.ReadAllBytes(path);
            var index = Array.FindLastIndex(bytes, b => b >= (byte)'0' && b <= (byte)'9');
            Assume.That(index, Is.GreaterThanOrEqualTo(0), path);
            bytes[index] = (byte)('0' + ((bytes[index] - '0' + 1) % 10));
            File.WriteAllBytes(path, bytes);
        }

        private FileSessionSaveStore Store() => new FileSessionSaveStore(_root, FixedSession);

        private SessionSaveService Saver(long baseGeneration = 0) => new SessionSaveService(Store(), _codec, baseGeneration);

        private SaveAttempt SaveAtNextSafePoint(SessionRuntime session, LoopRuntime loop)
        {
            var saver = Saver();
            for (var i = 0; i < 3 && !session.IsAtSafePoint; i++)
            {
                loop.Simulation.Tick(0);
            }

            return saver.Save(session, SaveReasons.Manual);
        }

        private string WorldJson(LoopRuntime loop) => Encoding.UTF8.GetString(SaveJson.ToBytes(WorldSnapshot.Capture(loop.World, _codec)));

        private SessionRuntime Load(SessionDefinition definition) => Load(definition, Store(), out _);

        private SessionRuntime Load(SessionDefinition definition, FileSessionSaveStore store, out long generation)
        {
            var load = SessionSaveService.Load(store, definition, _codec);
            Assert.That(load.Succeeded, Is.True, load.ToString());
            generation = load.Read.Generation;
            return load.Session;
        }

        private sealed class ProcessStopped : Exception
        {
        }

        private sealed class FailingWorldFactory : ILoopWorldFactory
        {
            public int Failures { get; set; }

            public RuntimeWorldState Build(SessionId session, LoopId loop, SessionDefinition definition)
            {
                if (Failures > 0 && loop != LoopId.First)
                {
                    Failures--;
                    throw new InvalidOperationException("Test: no world");
                }

                return InitialWorldBuilder.Build(session, loop, definition);
            }
        }
    }
}
