using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Abilities;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Application.Entities;
using PastFuture.Application.Loops;
using PastFuture.Application.Persistence;
using PastFuture.Application.Player;
using PastFuture.Application.Prediction;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Player;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.Abilities
{
    // ADR-610. Shared with headless; Handover ID 없음 except the explicitly named save/changed-future cases.
    public sealed class PrecognitionTests
    {
        private readonly ScheduledEventPayloadCodecs _codec = ScheduledEventPayloadCodecs.CreateDefault();
        private readonly List<SessionRuntime> _sessions = new List<SessionRuntime>();
        private readonly List<PrecognitionPreviewService> _previews = new List<PrecognitionPreviewService>();
        private SessionRuntime _session;
        private string _folder;
        private LoopRuntime Loop => _session.ActiveLoop;
        private long Uses => Loop.World.Activations.GetUseCount(Loop.Protagonist, PrecognitionService.Id);

        [SetUp] public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "PastFuturePrecognition", Guid.NewGuid().ToString("N"));
            _session = Start();
        }

        [TearDown] public void TearDown()
        {
            foreach (var preview in _previews) preview.Dispose();
            foreach (var session in _sessions) session.Dispose();
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        [Test] public void PaperChoice_RequestsOneInitialForecastAtSeven_WithoutCountingAUse()
        {
            Choose();
            Assert.That(Loop.World.Abilities.InitialEffectOutcome, Is.EqualTo(InitialAbilityEffectOutcome.Applied));
            Assert.That(Loop.Precognition.HasPending, Is.True);
            Assert.That(Loop.Abilities.IsHoldingTime, Is.False);
            var preview = Preview();
            var before = SavedBytes();
            Assert.That(preview.Process(), Is.True);
            Assert.That((preview.Version, preview.IsInitial, Uses), Is.EqualTo((1, true, 0L)));
            Assert.That(preview.Result.Source.Time, Is.EqualTo(GameTime.Start));
            Assert.That(preview.Result.Status, Is.EqualTo(PredictionStatus.Completed));
            Assert.That(preview.Freshness, Is.EqualTo(PredictionFreshness.Current));
            Assert.That(preview.Process(), Is.False);
            Assert.That(Loop.Precognition.HasPending, Is.False);
            Assert.That(SavedBytes(), Is.EqualTo(before));
        }

        [Test] public void ManualUse_IsACommandReceiptAndAnInstantEndedUse_BeforeTheReadOnlyCalculation()
        {
            Choose(); var preview = Preview(); preview.Process();
            var command = Loop.Precognition.Activate(Loop.Protagonist);
            Assert.That(Uses, Is.Zero, "Submission alone cannot change the world.");
            var receipt = Execute(command);
            Assert.That(receipt.IsCompleted, Is.True, receipt.ToString());
            Assert.That(Uses, Is.EqualTo(1));
            var use = Loop.World.Activations.RecentlyEnded.Single();
            Assert.That((use.Ability, use.Actor, use.Target), Is.EqualTo((PrecognitionService.Id, Loop.Protagonist, Loop.Protagonist)));
            Assert.That((use.StartCommand, use.EndCommand, use.EndReason), Is.EqualTo((command.Id, command.Id, AbilityActivationEndReason.InstantUse)));
            Assert.That(use.StartTime, Is.EqualTo(use.EndTime));
            Assert.That(Loop.World.Activations.Active, Is.Empty);
            var before = SavedBytes();
            Assert.That(preview.Process(), Is.True);
            Assert.That((preview.Version, preview.IsInitial, preview.Freshness), Is.EqualTo((2, false, PredictionFreshness.Current)));
            Assert.That(SavedBytes(), Is.EqualTo(before));
        }

        [TestCase(0)]
        [TestCase(104)]
        [TestCase(109)]
        public void NoChoiceOrAnotherAbility_RejectsPrecognitionWithoutAUse(int selection)
        {
            if (selection != 0) Choose(selection);
            var receipt = Execute(Loop.Precognition.Activate(Loop.Protagonist));
            Assert.That(receipt.Violation, Is.EqualTo(WorldRuleViolation.AbilityNotAvailable));
            Assert.That(Loop.Precognition.IsAvailable, Is.False);
            Assert.That(Uses, Is.Zero);
            Assert.That(Preview().Process(), Is.False);
        }

        [Test] public void AnotherActor_AndNpcSource_CannotActivateTheProtagonistsAbility()
        {
            Choose(); Preview().Process();
            Assert.That(Execute(Loop.Precognition.Activate(TestMysteryContent.Resident)).Violation, Is.EqualTo(WorldRuleViolation.NotAbilityOwner));
            Assert.That(Execute(Loop.Simulation.Submit(CommandSource.Npc, Loop.Protagonist, new PrecognitionCommand())).Rejection,
                Is.EqualTo(CommandRejection.SourceNotAllowed));
            Assert.That(Uses, Is.Zero);
        }

        [Test] public void DuplicateQueuedInput_AndAnUnprocessedForecast_DoNotCreateExtraUses()
        {
            Choose(); var preview = Preview(); preview.Process();
            var first = Loop.Precognition.Activate(Loop.Protagonist);
            var duplicate = Loop.Precognition.Activate(Loop.Protagonist);
            Assert.That(duplicate.Id, Is.EqualTo(first.Id));
            Assert.That(Execute(first).IsCompleted, Is.True);
            Assert.That(Execute(Loop.Precognition.Activate(Loop.Protagonist)).IsCompleted, Is.False);
            Assert.That(Uses, Is.EqualTo(1));
            Assert.That(preview.Process(), Is.True);
            Assert.That(preview.Version, Is.EqualTo(2));
            Assert.That(preview.Process(), Is.False);
        }

        [Test] public void PreviewWaitsForASafePointAndPauseRelease_WithoutLosingTheRequest()
        {
            Choose(); var preview = Preview();
            using (Loop.Simulation.Pause("Test.Precognition"))
                Assert.That(preview.Process(), Is.False);
            var assertion = Loop.Knowledge.ForActor(Loop.Protagonist).Assert(new KnowledgeKey("Test.Precognition.Unverified"),
                "A guess", KnowledgeTemporalScope.CurrentLoop, 0);
            Assert.That(preview.Process(), Is.False);
            Assert.That(Loop.Precognition.HasPending, Is.True);
            Execute(assertion);
            Assert.That(preview.Process(), Is.True);
            Assert.That(preview.Result.Fragments, Is.Empty);
        }

        [Test] public void RawCommandsInOneBoundary_CannotBypassTheSingleUnprocessedUseLimit()
        {
            Choose(); var preview = Preview(); preview.Process();
            var first = Loop.Simulation.Submit(CommandSource.Player, Loop.Protagonist, new PrecognitionCommand());
            var second = Loop.Simulation.Submit(CommandSource.Player, Loop.Protagonist, new PrecognitionCommand());
            Assert.That(Execute(first).IsCompleted, Is.True);
            Assert.That(Loop.Simulation.TryGetReceipt(second.Id, out var receipt), Is.True);
            Assert.That(receipt.IsCompleted, Is.False);
            Assert.That(Uses, Is.EqualTo(1));
        }

        [Test] public void CheckpointIsCapturedBeforePredicting_AndTheSnapshotContainsTheCurrentPose()
        {
            Choose(); var preview = Preview(); preview.Process();
            RunTo(GameTime.At(1, 7, 2));
            Assert.That(Execute(Loop.Precognition.Activate(Loop.Protagonist)).IsCompleted, Is.True);
            Assert.That(preview.Process(() => Move(new WorldPosition(0, 0, -10))), Is.True);
            var fragment = preview.Result.Fragments.Single();
            Assert.That(fragment.Value, Is.EqualTo(TestMysteryContent.SightingText));
            Assert.That(fragment.Verification, Is.EqualTo(KnowledgeVerification.Unverified));
            Assert.That(preview.Result.Source.WorldRevision, Is.EqualTo(Loop.World.Revision));
            Assert.That(preview.Freshness, Is.EqualTo(PredictionFreshness.Current));
            Assert.That(Loop.Knowledge.ForActor(Loop.Protagonist).Reader.GetAll(), Is.Empty);
            using (var journal = _session.OpenJournal(Loop.Protagonist)) Assert.That(journal.Current, Is.Empty);
        }

        [Test] public void T_015_AnInitialAndManualResult_BecomeOldWhenTimeOrPositionChanges()
        {
            Choose(); var preview = Preview(); preview.Process();
            var first = preview.Result;
            RunTo(new GameTime(1000));
            Assert.That(preview.Freshness, Is.Not.EqualTo(PredictionFreshness.Current));
            Execute(Loop.Precognition.Activate(Loop.Protagonist)); preview.Process();
            Assert.That(preview.Freshness, Is.EqualTo(PredictionFreshness.Current));
            Move(new WorldPosition(0, 0, -1));
            Assert.That(preview.Freshness, Is.EqualTo(PredictionFreshness.WorldChanged));
            Assert.That(first.Source.Time, Is.EqualTo(GameTime.Start));
        }

        [Test] public void CheckpointFailure_IsConsumedOnce_AndManualRetryRemainsPossible()
        {
            Choose(); var preview = Preview();
            Assert.That(preview.Process(() => throw new InvalidOperationException("PRIVATE_CHECKPOINT")), Is.True);
            Assert.That(preview.Failure, Is.EqualTo(PrecognitionPreviewFailure.Checkpoint));
            Assert.That(preview.Result, Is.Null);
            Assert.That(preview.Process(), Is.False);
            Assert.That(Uses, Is.Zero);
            Execute(Loop.Precognition.Activate(Loop.Protagonist));
            Assert.That(preview.Process(), Is.True);
            Assert.That(preview.Failure, Is.EqualTo(PrecognitionPreviewFailure.None));
            Assert.That(Uses, Is.EqualTo(1));
        }

        [Test] public void CalculationFailure_StillRecordsOnlyTheApprovedUse_AndPublishesNoPrivateException()
        {
            _session = Start(new SessionDefinition(new ContentVersion("PastFuture.Test.Precognition.Fault", 1),
                new LoopDefinition("Loop.Test.Precognition.Fault", MainScenarioContent.Protagonist, AbilitySelectionPolicy.ChooseOne,
                    MainScenarioContent.CreateAbilities(), new[] { new ScheduledEventDefinition(TestFatalAccident.EventType,
                        new GameTime(6000), 0, new TestFatalAccidentPayload(MainScenarioContent.Protagonist), "Test.Precognition.Fault") })));
            Choose(); Preview().Process();
            Execute(Loop.Precognition.Activate(Loop.Protagonist));
            var preview = Preview(new BrokenCodec());
            var before = SavedBytes();
            Assert.That(preview.Process(), Is.True);
            Assert.That(preview.Failure, Is.EqualTo(PrecognitionPreviewFailure.Calculation));
            Assert.That(preview.Result, Is.Null);
            Assert.That(Uses, Is.EqualTo(1));
            Assert.That(SavedBytes(), Is.EqualTo(before));
        }

        [Test] public void ACheckpointThatChangesLoops_CannotPublishIntoTheNewLoop()
        {
            Choose(); var preview = Preview();
            preview.Process(() =>
            {
                Execute(Loop.Termination.Restart(Loop.Protagonist));
                Assert.That(_session.AdvanceToNextLoop().Succeeded, Is.True);
            });
            Assert.That(preview.IsActive, Is.False);
            Assert.That(preview.Result, Is.Null);
            Assert.That(Uses, Is.Zero);
        }

        [Test] public void DeathAndLoopTransition_CloseOldRequestsAndStartANewInitialEffect()
        {
            Choose(); var preview = Preview(); preview.Process();
            var old = Loop.Precognition;
            Execute(Loop.Termination.DebugKill(Loop.Protagonist));
            Assert.That(old.Activate(Loop.Protagonist).IsAccepted, Is.False);
            Assert.That(preview.Result, Is.Null);
            Assert.That(_session.AdvanceToNextLoop().Succeeded, Is.True);
            Assert.That(old.Activate(Loop.Protagonist).IsAccepted, Is.False);
            Choose();
            var next = Preview();
            Assert.That(next.Process(), Is.True);
            Assert.That((next.IsInitial, next.Version, Uses), Is.EqualTo((true, 1, 0L)));
            Assert.That(preview.Process(), Is.False);
        }

        [Test] public void SAVE_T019_Reduced_FileLoadRetainsActualUses_WithoutReplayingTheInitialEffectOrImportingFragments()
        {
            Choose(); var preview = Preview(); preview.Process();
            RunTo(GameTime.At(1, 7, 2)); Move(new WorldPosition(0, 0, -10));
            Execute(Loop.Precognition.Activate(Loop.Protagonist)); preview.Process();
            Assert.That(preview.Result.Fragments.Count, Is.EqualTo(1));
            var store = new FileSessionSaveStore(_folder, _session.Id);
            Assert.That(new SessionSaveService(store, _codec).Save(_session, SaveReasons.Manual).IsSaved, Is.True);
            var loaded = SessionSaveService.Load(store, _session.Definition, _codec);
            Assert.That(loaded.Succeeded, Is.True, loaded.ToString());
            _sessions.Add(loaded.Session);
            _session.Dispose(); _session = loaded.Session;
            var after = Preview();
            Loop.Simulation.Tick(0);
            Assert.That((Uses, after.Version, Loop.Precognition.HasPending), Is.EqualTo((1L, 0, false)));
            Assert.That(Loop.World.Abilities.InitialEffectOutcome, Is.EqualTo(InitialAbilityEffectOutcome.Applied));
            Assert.That(after.Process(), Is.False);
            Assert.That(after.Result, Is.Null);
            Assert.That(preview.Result, Is.Null);
            Assert.That(Loop.Knowledge.ForActor(Loop.Protagonist).Reader.GetAll(), Is.Empty);
            Execute(Loop.Precognition.Activate(Loop.Protagonist));
            Assert.That(after.Process(), Is.True);
            Assert.That((after.IsInitial, Uses), Is.EqualTo((false, 2L)));
        }

        [Test] public void SavingAnAcceptedUseBeforeDisplay_DoesNotTurnLoadingIntoAnotherUse()
        {
            Choose(); Preview().Process(); Execute(Loop.Precognition.Activate(Loop.Protagonist));
            Assert.That(Loop.Precognition.HasPending, Is.True);
            var loaded = SessionSnapshots.Restore(SessionSnapshots.Capture(_session, _codec), _session.Definition, _codec);
            _sessions.Add(loaded);
            Assert.That(loaded.ActiveLoop.World.Activations.GetUseCount(loaded.ActiveLoop.Protagonist, PrecognitionService.Id), Is.EqualTo(1));
            Assert.That(loaded.ActiveLoop.Precognition.HasPending, Is.False);
        }

        [TestCase("target")]
        [TestCase("reason")]
        [TestCase("time")]
        [TestCase("command")]
        [TestCase("ability")]
        [TestCase("future")]
        public void RestoringAMalformedInstantUse_IsRejected(string field)
        {
            Choose(); Preview().Process(); Execute(Loop.Precognition.Activate(Loop.Protagonist));
            var data = WorldSnapshot.Capture(Loop.World, _codec);
            var use = data.Activations.RecentlyEnded.Single();
            switch (field)
            {
                case "target": use.Target = 107; break;
                case "reason": use.EndReason = (int)AbilityActivationEndReason.Released; break;
                case "time": use.EndTime++; break;
                case "command": use.EndCommand = 0; break;
                case "ability": use.Ability = "AB_009"; break;
                case "future": use.StartTime += 1000; use.EndTime += 1000; break;
            }
            Assert.That(Failure(() => WorldSnapshot.Restore(data, _codec)), Is.InstanceOf<SnapshotException>());
        }

        [Test] public void HistoryIsBoundedButTheCumulativeUseCountSurvivesASnapshot()
        {
            Choose(); var preview = Preview(); preview.Process();
            for (var i = 0; i < AbilityActivationStore.HistoryLimit + 2; i++)
            { Assert.That(Execute(Loop.Precognition.Activate(Loop.Protagonist)).IsCompleted, Is.True); preview.Process(); }
            Assert.That(Loop.World.Activations.RecentlyEnded.Count, Is.EqualTo(AbilityActivationStore.HistoryLimit));
            var copy = WorldSnapshot.Restore(WorldSnapshot.Capture(Loop.World, _codec), _codec);
            Assert.That(copy.Activations.GetUseCount(Loop.Protagonist, PrecognitionService.Id), Is.EqualTo(34));
        }

        [Test] public void DisposedPreviewCannotComputeOrReturnAPreviousResult()
        {
            Choose(); var preview = Preview(); preview.Process(); preview.Dispose();
            Assert.That(preview.Result, Is.Null);
            Assert.That(preview.Process(), Is.False);
        }

        [Test] public void AnInstantUseWithoutACommand_CannotBeCreated()
        {
            Assert.That(Failure(() => PrecognitionOperations.Activate(Loop.Protagonist, CommandId.None)), Is.TypeOf<ArgumentException>());
            Assert.That(Uses, Is.Zero);
        }

        private SessionRuntime Start(SessionDefinition definition = null)
        {
            var session = SessionRuntime.CreateNew(definition ?? MainScenarioContent.CreateSessionDefinition()); _sessions.Add(session);
            session.StartFirstLoop().Simulation.SetTimeScale(1); return session;
        }
        private void Choose(int item = 107)
        {
            Assert.That(Execute(Loop.Abilities.Select(Loop.Protagonist, new EntityId(item))).IsCompleted, Is.True);
            for (var i = 0; i < 4 && Loop.World.Abilities.Status != AbilitySelectionStatus.Completed; i++) Loop.Simulation.Tick(0);
            Assert.That(Loop.World.Abilities.Status, Is.EqualTo(AbilitySelectionStatus.Completed));
        }
        private PrecognitionPreviewService Preview(IScheduledEventPayloadCodec codec = null)
        { var preview = new PrecognitionPreviewService(_session, codec ?? _codec); _previews.Add(preview); return preview; }
        private CommandReceipt Execute(CommandSubmission command)
        {
            Assert.That(command.IsAccepted, Is.True, command.ToString()); Loop.Simulation.Tick(0);
            Assert.That(Loop.Simulation.TryGetReceipt(command.Id, out var receipt), Is.True); return receipt;
        }
        private void RunTo(GameTime target)
        {
            for (var guard = 0; Loop.Simulation.Now < target && guard < 1000; guard++)
                Loop.Simulation.Tick(Math.Min(30, (target - Loop.Simulation.Now).Milliseconds / 1000.0));
            Assert.That(Loop.Simulation.Now, Is.EqualTo(target));
        }
        private sealed class View : IEntityPresentation
        { public EntityId EntityId => MainScenarioContent.Protagonist; public string DebugName => "Test precognition player"; }
        private void Move(WorldPosition position)
        {
            var registry = new EntityPresentationRegistry();
            Assert.That(registry.TryBind(Loop.Protagonist, new View(), out var binding), Is.EqualTo(BindResult.Bound));
            Assert.That(Execute(Loop.PlayerPoses.Observe(new PlayerPoseObservation(Loop.PlayerPoses.Context, binding,
                Loop.PlayerPoses.IssueSequence(), PlayerPose.At(position)), registry)).IsCompleted, Is.True);
        }
        private byte[] SavedBytes() => SaveJson.ToBytes(SessionSnapshots.Capture(_session, _codec));
        private static Exception Failure(Action action) { try { action(); return null; } catch (Exception e) { return e; } }
        private sealed class BrokenCodec : IScheduledEventPayloadCodec
        {
            public bool TryEncode(string type, IScheduledEventPayload payload, out string data) => throw new InvalidOperationException("PRIVATE_CODEC_FAILURE");
            public bool TryDecode(string type, string data, out IScheduledEventPayload payload) => throw new InvalidOperationException("PRIVATE_CODEC_FAILURE");
        }
    }
}
