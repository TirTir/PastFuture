using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Application.Entities;
using PastFuture.Application.Items;
using PastFuture.Application.Knowledge;
using PastFuture.Application.Loops;
using PastFuture.Application.Persistence;
using PastFuture.Application.Player;
using PastFuture.Domain.Devices;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Investigation;
using PastFuture.Domain.Items;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.Investigation
{
    // ADR-623: a camera recording copied by hand onto a real card, read and handed in. Shared Unity/headless source. No Handover ID.
    public sealed class RecordCardTests
    {
        private static readonly EntityId Player = MainScenarioContent.Protagonist;
        private static readonly EntityId Resident = TestMysteryContent.Resident;
        private static readonly EntityId Investigator = TestMysteryContent.Investigator;
        private static readonly EntityId Card = TestDeviceContent.Card;
        private static readonly EntityId Recorder = TestDeviceContent.Recorder;
        private static readonly EntityId Camera = TestDeviceContent.Camera;
        private static readonly EntityId Breaker = TestDeviceContent.Breaker;
        private static readonly WorldPosition AtInvestigator = new WorldPosition(-1.2f, 0, -4.5f);
        private static readonly WorldPosition AtRecorder = new WorldPosition(-1.5f, 0, -16.5f);
        private static readonly WorldPosition AtBreaker = new WorldPosition(-2f, 0.05f, -20f);
        private static readonly WorldPosition NearHome = new WorldPosition(0.5f, 0, -32f);
        private static readonly GameTime BeforeBench = GameTime.At(1, 7, 9);
        private static readonly GameTime AfterBench = GameTime.At(1, 7, 33);
        private readonly ScheduledEventPayloadCodecs _codec = ScheduledEventPayloadCodecs.CreateDefault();
        private readonly List<SessionRuntime> _sessions = new List<SessionRuntime>();
        private readonly Dictionary<EntityId, EntityBinding> _bindings = new Dictionary<EntityId, EntityBinding>();
        private EntityPresentationRegistry _registry;
        private ItemInteractionService _items;
        private SessionRuntime _session;
        private string _folder;
        private LoopRuntime Loop => _session.ActiveLoop;
        private RuntimeWorldState World => Loop.World;
        private CaseAssessment Assessment => Loop.Investigation.Assessment;

        private sealed class View : IEntityPresentation
        {
            public View(EntityId id) => EntityId = id;
            public EntityId EntityId { get; }
            public string DebugName => EntityId.ToString();
        }

        [SetUp] public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "PastFutureRecordCard", Guid.NewGuid().ToString("N"));
            Begin(MainScenarioContent.CreateSessionDefinition());
        }

        [TearDown] public void TearDown()
        {
            foreach (var session in _sessions) session.Dispose();
            _sessions.Clear();
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        private void Begin(SessionDefinition definition)
        {
            var session = SessionRuntime.CreateNew(definition);
            session.StartFirstLoop();
            Attach(session);
        }

        private void Attach(SessionRuntime session)
        {
            if (!_sessions.Contains(session)) _sessions.Add(session);
            _session = session;
            _registry = new EntityPresentationRegistry();
            _bindings.Clear();
            foreach (var id in new[] { Player }.Concat(Loop.Definition.Investigation.Documents.Select(d => d.Item).Distinct().Append(Card)))
            {
                Assert.That(_registry.TryBind(id, new View(id), out var binding), Is.EqualTo(BindResult.Bound));
                _bindings[id] = binding;
            }

            _items = new ItemInteractionService(Loop.Simulation, _registry);
            Loop.Simulation.SetTimeScale(1);
            // The monitor only makes the room light flicker (ADR-618); copying never uses the ability.
            if (World.Abilities.Status != Domain.Abilities.AbilitySelectionStatus.Completed) Execute(Loop.Abilities.Select(Player, new EntityId(105)));
        }

        private CommandReceipt Execute(CommandSubmission submission, bool success = true)
        {
            Assert.That(submission.IsAccepted, Is.True, submission.ToString());
            Loop.Simulation.Tick(0);
            Assert.That(Loop.Simulation.TryGetReceipt(submission.Id, out var receipt), Is.True);
            if (success) Assert.That(receipt.IsCompleted, Is.True, receipt.ToString());
            return receipt;
        }

        private void MoveTo(WorldPosition position)
        {
            var service = Loop.PlayerPoses;
            Execute(service.Observe(new PlayerPoseObservation(service.Context, _bindings[Player], service.IssueSequence(), PlayerPose.At(position)), _registry));
        }

        private void RunTo(GameTime time)
        {
            var guard = 0;
            while (Loop.Simulation.Now < time)
            {
                Loop.Simulation.Tick(Math.Min((time.Milliseconds - Loop.Simulation.Now.Milliseconds) / 1000.0, 30));
                Assert.That(++guard, Is.LessThan(10000), "Clock did not advance.");
            }
        }

        private void PickUp(EntityId item)
        {
            var pick = _items.PickUp(new PickUpItemRequest(Player, _bindings[item], 1f));
            Loop.Simulation.Tick(0);
            Assert.That(_items.Refresh(pick).IsCompleted, Is.True, _items.Refresh(pick).ToString());
        }

        private void Hear()
        {
            if (Loop.Simulation.Now < GameTime.At(1, 7, 32)) RunTo(GameTime.At(1, 7, 32));
            MoveTo(NearHome);
            Execute(Loop.Investigation.Talk(Resident));
        }

        private void Settle()
        {
            for (var i = 0; i < 10 && !_session.IsAtSafePoint; i++) Loop.Simulation.Tick(0);
            Assert.That(_session.IsAtSafePoint, Is.True);
        }

        private SessionSnapshotData Snapshot() { Settle(); return SaveJson.FromBytes<SessionSnapshotData>(SaveJson.ToBytes(SessionSnapshots.Capture(_session, _codec))); }
        private byte[] WorldBytes() => SaveJson.ToBytes(WorldSnapshot.Capture(World, _codec));
        private static Exception Failure(Action action) { try { action(); return null; } catch (Exception e) { return e; } }
        private IReadOnlyList<KnownClaimView> Known(EntityId actor) => Loop.Knowledge.ForActor(actor).Reader.GetAll();
        private IEnumerable<KnownClaimView> Records(EntityId actor) => Known(actor).Where(v => v.Key == TestDeviceContent.BenchRecordKey || v.Key == TestDeviceContent.CounterRecordKey);
        private ItemPlacement PlacementOf(EntityId item) { Assert.That(World.Items.TryGetPlacement(item, out var placement), Is.True); return placement; }
        private CommandReceipt Copy(bool success = true) => Execute(Loop.Devices.CopyRecord(Player, Recorder), success);
        private void SwitchBreaker() { MoveTo(AtBreaker); Execute(Loop.Devices.SwitchBreaker(Player, Breaker)); }
        private void HandIn(EntityId item) { PickUp(item); MoveTo(AtInvestigator); Execute(Loop.Investigation.Submit(item)); }
        private void Tell() { Hear(); MoveTo(AtInvestigator); Execute(Loop.Investigation.Report()); }
        private void CopyBench() { if (Loop.Simulation.Now < AfterBench) RunTo(AfterBench); if (!Loop.Devices.HoldsCard) PickUp(Card); MoveTo(AtRecorder); Copy(); }
        private void ExpectValid() => Assert.That(WorldSnapshot.Validate(World), Is.Empty);

        // ---- content ----

        [Test] public void Content_StartsWithABlankTestCard_AndARecorderBehindTheBreaker()
        {
            Assert.That(new[] { Card, Recorder }.All(id => EntityIdRanges.Classify(id) == EntityIdRange.TestFixture), Is.True);
            var card = Loop.Definition.Devices.Card;
            Assert.That((card.EvidenceId, card.Recorder, card.Camera), Is.EqualTo(("TEST_EV_004", Recorder, Camera)));
            Assert.That(card.Name, Does.StartWith("테스트"));
            Assert.That(Loop.Definition.Devices.Find(Recorder).Name, Does.StartWith("테스트"));
            Assert.That(Loop.Definition.Devices.Find(Recorder).PowerSource, Is.EqualTo(Breaker));
            Assert.That((World.Devices.Card, World.Devices.CardClaim, World.Devices.Copies.Count), Is.EqualTo((Card, 0L, 0)));
            Assert.That(PlacementOf(Card), Is.EqualTo(ItemPlacement.InWorld));
            Assert.That(Loop.Investigation.IsDocument(Card) && !Loop.Investigation.CanSubmit(Card), Is.True);
            Assert.That(Loop.Definition.Investigation.Case.ContradictingRecords, Is.EqualTo(new[] { TestDeviceContent.BenchRecordKey }));
            ExpectValid();
        }

        [Test] public void Definitions_RefuseCardsThatCannotWork()
        {
            var main = TestDeviceContent.Create();
            RecordCardDefinition Make(EntityId item, EntityId recorder, EntityId camera) => new RecordCardDefinition("X", "x", item, new ItemMass(1), recorder, camera);
            DeviceNetworkDefinition Network(RecordCardDefinition card) => new DeviceNetworkDefinition(main.Devices, main.Recordings, main.CameraView, main.InitialLight, card);
            LoopDefinition With(DeviceNetworkDefinition devices, InvestigationDefinition investigation)
            {
                var loop = MainScenarioContent.CreateSessionDefinition().Loop;
                return new LoopDefinition("Test.Card", Player, AbilitySelectionPolicy.ChooseOne, loop.Abilities, null, loop.InitialActors, loop.Npcs,
                    playerStart: loop.PlayerStart, investigation: investigation, devices: devices);
            }

            Assert.That(Failure(() => With(Network(Make(Card, Recorder, Camera)), TestMysteryContent.CreateInvestigation())), Is.Null);
            Assert.That(Failure(() => Network(Make(Card, Camera, Camera))), Is.InstanceOf<ArgumentException>(), "A camera writes no card.");
            Assert.That(Failure(() => Network(Make(Card, Recorder, Recorder))), Is.InstanceOf<ArgumentException>(), "A recorder sees nothing.");
            Assert.That(Failure(() => Network(Make(Breaker, Recorder, Camera))), Is.InstanceOf<ArgumentException>(), "The card is a device.");
            Assert.That(Failure(() => Make(EntityId.None, Recorder, Camera)), Is.InstanceOf<ArgumentException>());
            Assert.That(Failure(() => With(Network(Make(TestMysteryContent.Note, Recorder, Camera)), TestMysteryContent.CreateInvestigation())), Is.InstanceOf<ArgumentException>(), "The note is another item.");
            Assert.That(Failure(() => With(Network(null), TestMysteryContent.CreateInvestigation())), Is.InstanceOf<ArgumentException>(), "The case needs a record no card can hold.");
            Assert.That(Failure(() => With(main, null)), Is.Null, "A card without a case is only an object.");
        }

        // ---- copying ----

        [Test] public void Copy_PutsTheNewestRecordingOnTheCard_WithoutAUse_AndTeachesNobody()
        {
            PickUp(Card);
            RunTo(AfterBench);
            MoveTo(AtRecorder);
            Copy();
            var copy = World.Devices.Copies.Single();
            Assert.That((copy.Npc, copy.Camera, copy.Recorder, copy.Claim), Is.EqualTo((Resident, Camera, Recorder, World.Devices.CardClaim)));
            Assert.That(Records(Player), Is.Empty, "Copying is not reading.");
            Assert.That(Records(Investigator), Is.Empty);
            Assert.That(Loop.Devices.ReadCount, Is.Zero, "AB_005 can still read it.");
            Assert.That(World.Activations.GetUseCount(Player, World.Abilities.Selected), Is.Zero);
            Assert.That(PlacementOf(Card), Is.EqualTo(ItemPlacement.HeldBy(Player)));
            Assert.That(Loop.Investigation.CanSubmit(Card), Is.True);
            ExpectValid();
        }

        [TestCase(106)]
        [TestCase(109)]
        public void Copy_WorksWithAnyAbility(long selection)
        {
            var session = SessionRuntime.CreateNew(MainScenarioContent.CreateSessionDefinition());
            session.StartFirstLoop();
            var selected = session.ActiveLoop.Abilities.Select(Player, new EntityId(selection));
            session.ActiveLoop.Simulation.Tick(0);
            session.ActiveLoop.Simulation.Tick(0);
            Assert.That(session.ActiveLoop.Simulation.TryGetReceipt(selected.Id, out var receipt) && receipt.IsCompleted, Is.True);
            Attach(session);
            Assert.That(World.Abilities.Selected, Is.Not.EqualTo(Domain.Abilities.TechnokinesisAbility.Id));
            CopyBench();
            Assert.That(World.Devices.CardClaim, Is.Positive);
        }

        [Test] public void Copy_NeedsTheCardInHand_TheRecorderInReach_Power_AndARecording()
        {
            MoveTo(AtRecorder);
            Assert.That(Copy(false).Violation, Is.EqualTo(WorldRuleViolation.NotHolding));
            PickUp(TestMysteryContent.Note);
            Assert.That(Copy(false).Violation, Is.EqualTo(WorldRuleViolation.NotHolding), "Another item is no card.");
            Execute(Loop.Investigation.Submit(TestMysteryContent.Note), false);
            MoveTo(AtInvestigator);
            Execute(Loop.Investigation.Submit(TestMysteryContent.Note));
            PickUp(Card);
            MoveTo(AtRecorder);
            Assert.That(World.Devices.Recordings, Is.Empty);
            Assert.That(Copy(false).Violation, Is.EqualTo(WorldRuleViolation.NoRecordingToRead));
            Assert.That(World.Devices.CardClaim, Is.Zero);
            RunTo(AfterBench);
            SwitchBreaker();
            MoveTo(AtRecorder);
            Assert.That(Copy(false).Violation, Is.EqualTo(WorldRuleViolation.DeviceWithoutPower), "What was recorded is there, but the recorder is off.");
            SwitchBreaker();
            MoveTo(AtRecorder);
            Copy();
            ExpectValid();
        }

        [TestCase(2.49f, true)]
        [TestCase(2.51f, false)]
        public void Copy_NeedsHandReach(float distance, bool expected)
        {
            PickUp(Card);
            RunTo(AfterBench);
            MoveTo(new WorldPosition(-2.9f + distance, 0, -16.5f));
            var receipt = Copy(false);
            Assert.That((receipt.IsCompleted, receipt.Violation), Is.EqualTo((expected, expected ? WorldRuleViolation.None : WorldRuleViolation.DeviceOutOfReach)));
        }

        [Test] public void Copy_ReplacesAnOlderRecording_ButNeverGoesBack()
        {
            PickUp(Card);
            RunTo(BeforeBench);
            MoveTo(AtRecorder);
            Copy();
            var first = World.Devices.CardClaim;
            Assert.That(World.Devices.Copies.Single().Npc, Is.EqualTo(TestShopContent.Keeper));
            Assert.That(Copy(false).Violation, Is.EqualTo(WorldRuleViolation.NoRecordingToRead), "Nothing newer yet.");
            RunTo(AfterBench);
            Copy();
            Assert.That(World.Devices.CardClaim, Is.Not.EqualTo(first));
            Assert.That(World.Devices.Copies.Select(c => c.Npc), Is.EqualTo(new[] { TestShopContent.Keeper, Resident }));
            var before = WorldBytes();
            Assert.That(Copy(false).Violation, Is.EqualTo(WorldRuleViolation.NoRecordingToRead), "The older one does not come back.");
            Assert.That(WorldBytes(), Is.EqualTo(before));
            ExpectValid();
        }

        [Test] public void Copy_OfTwoRecordingsOfTheSameMoment_CanReachBoth()
        {
            PickUp(Card);
            SwitchBreaker();
            RunTo(GameTime.At(1, 7, 15));
            SwitchBreaker();
            RunTo(GameTime.At(1, 7, 16));
            Assert.That(World.Devices.Recordings.Select(r => r.Time).Distinct().Count(), Is.EqualTo(1));
            Assert.That(World.Devices.Recordings.Count, Is.EqualTo(2));
            MoveTo(AtRecorder);
            var seen = new List<long>();
            for (var i = 0; i < 4; i++) { Copy(); seen.Add(World.Devices.CardClaim); }
            Assert.That(seen.Distinct().Count(), Is.EqualTo(2));
            Assert.That((seen[0], seen[1]), Is.EqualTo((seen[2], seen[3])));
            Assert.That(World.Devices.Copies.Count, Is.EqualTo(2), "Copying again makes no second record.");
            SessionSnapshots.Restore(Snapshot(), _session.Definition, _codec).Dispose();
        }

        [Test] public void Copy_AfterThePowerWasOffDuringTheVisit_HasNoBench()
        {
            PickUp(Card);
            SwitchBreaker();
            RunTo(AfterBench);
            SwitchBreaker();
            MoveTo(AtRecorder);
            RunTo(GameTime.At(1, 7, 36));
            Copy();
            Assert.That(World.Devices.Copies.Select(c => c.Npc), Is.EqualTo(new[] { TestShopContent.Keeper }));
        }

        [Test] public void Copy_ByOthers_AtOtherDevices_OrWithAB005_IsRefused()
        {
            CopyBench();
            var before = World.Devices.CardClaim;
            Assert.That(Execute(Loop.Devices.CopyRecord(Resident, Recorder), false).Violation, Is.EqualTo(WorldRuleViolation.InvalidActor));
            Assert.That(Execute(Loop.Devices.CopyRecord(Player, Camera), false).Rejection, Is.EqualTo(CommandRejection.InvalidPayload));
            Assert.That(Execute(Loop.Devices.Use(Player, Recorder), false).Violation, Is.EqualTo(WorldRuleViolation.InvalidDevice), "AB_005 does not use the recorder.");
            Execute(Loop.Termination.DebugKill(Player));
            Assert.That(Loop.Devices.CopyRecord(Player, Recorder).IsAccepted && Loop.IsActive && !Loop.IsTerminationRequested, Is.False);
            Assert.That(World.Devices.CardClaim, Is.EqualTo(before));
        }

        // ---- reading ----

        [Test] public void Read_GivesTheCamerasRecord_WithItsTime_NotSomethingSeen()
        {
            PickUp(Card);
            Assert.That(Execute(Loop.Investigation.Read(Card), false).Violation, Is.EqualTo(WorldRuleViolation.RecordCardBlank));
            CopyBench();
            Execute(Loop.Investigation.Read(Card));
            var read = Records(Player).Single();
            Assert.That((read.Value, read.Speaker, read.Verification, read.Scope),
                Is.EqualTo((TestDeviceContent.BenchRecordText, Camera, KnowledgeVerification.DeviceRecord, KnowledgeTemporalScope.CurrentLoop)));
            Assert.That(read.OccurrenceTime, Is.EqualTo(World.Devices.Recordings.Single(r => r.Npc == Resident).Time.Milliseconds));
            Assert.That(Loop.Devices.ReadCount, Is.Zero);
            ExpectValid();
        }

        [Test] public void Board_MarksTheSameRecording_ReadWithAB005AndFromTheCard_AsTheSameInformation()
        {
            CopyBench();
            Execute(Loop.Investigation.Read(Card));
            Execute(Loop.Devices.Use(Player, Camera));
            ExpectValid();
            Settle();
            using var journal = _session.OpenJournal(Player);
            var cards = journal.Current.Where(i => i.Source.Key == TestDeviceContent.BenchRecordKey).ToArray();
            Assert.That(cards.Length, Is.EqualTo(2));
            Assert.That(journal.TryCompare(cards, out var board), Is.True);
            Assert.That(board.Notices.Select(n => n.Relation), Is.EqualTo(new[] { BoardRelation.SameInformation }));
            Assert.That(board.Cards.Select(c => c.TimeKind), Is.All.EqualTo(BoardTimeKind.Recorded));
        }

        [Test] public void Notebook_ListsTheCardOnlyOnceItsContentIsKnown_AndNotForAnAB005Reading()
        {
            NotebookEvidenceStatus? Status()
            {
                Settle();
                using var journal = _session.OpenJournal(Player);
                return journal.Evidence.SingleOrDefault(e => e.Name == TestDeviceContent.CardName)?.Status;
            }

            CopyBench();
            Execute(Loop.Devices.Use(Player, Camera));
            Assert.That(Status(), Is.Null, "The recording is known, but not from the card.");
            Execute(Loop.Investigation.Read(Card));
            Assert.That(Status(), Is.EqualTo(NotebookEvidenceStatus.HeldNow));
            MoveTo(AtInvestigator);
            Execute(Loop.Investigation.Submit(Card));
            Assert.That(Status(), Is.EqualTo(NotebookEvidenceStatus.Submitted));
            Execute(Loop.Termination.Restart(Player));
            Assert.That(_session.AdvanceToNextLoop().Succeeded, Is.True);
            Attach(_session);
            Assert.That(Status(), Is.EqualTo(NotebookEvidenceStatus.RememberedOnly));
        }

        [Test] public void Hud_SaysWhatTheRecorderNeeds_AndNotWhetherSomethingWasRecorded()
        {
            var hud = new PlayerHudReader(Loop, _items, new Application.Abilities.TelekinesisService(Loop.Simulation, _registry));
            Assert.That(hud.DeviceHint(Recorder), Is.Null, "Too far away.");
            MoveTo(AtRecorder);
            Assert.That(hud.DeviceHint(Recorder), Does.Contain("기록 카드를 들고"));
            PickUp(Card);
            Assert.That(hud.DeviceHint(Recorder), Is.EqualTo("[E] CCTV 최신 기록을 카드에 복사"));
            Assert.That(hud.AssessorHint(Investigator, 1), Is.EqualTo("[E] 판단 묻기"), "A blank card is nothing to hand in.");
            RunTo(AfterBench);
            Copy();
            Assert.That(hud.AssessorHint(Investigator, 1), Is.EqualTo("[E] 자료 제출 · " + TestDeviceContent.CardName + " (돌려받을 수 없음)"));
            SwitchBreaker();
            MoveTo(AtRecorder);
            Assert.That(hud.DeviceHint(Recorder), Is.EqualTo("전원 없음"));
        }

        // ---- handing in ----

        [Test] public void Submit_RefusesABlankCard_AndHandsOverTheRealOne()
        {
            PickUp(Card);
            MoveTo(AtInvestigator);
            Assert.That(Execute(Loop.Investigation.Submit(Card), false).Violation, Is.EqualTo(WorldRuleViolation.RecordCardBlank));
            Assert.That(PlacementOf(Card), Is.EqualTo(ItemPlacement.HeldBy(Player)));
            CopyBench();
            MoveTo(AtInvestigator);
            Execute(Loop.Investigation.Submit(Card));
            Assert.That(PlacementOf(Card), Is.EqualTo(ItemPlacement.SubmittedTo(Investigator)));
            var learned = Records(Investigator).Single();
            Assert.That((learned.Speaker, learned.Verification), Is.EqualTo((Camera, KnowledgeVerification.Reported)));
            Assert.That(Records(Player), Is.Empty, "Handing an unread card over teaches the player nothing.");
            Assert.That((Assessment.Outcome, Assessment.Sources), Is.EqualTo((CaseOutcome.NoStatement, 1)));
            MoveTo(AtRecorder);
            Assert.That(Copy(false).Violation, Is.EqualTo(WorldRuleViolation.NotHolding), "The investigator keeps it.");
            ExpectValid();
        }

        [Test] public void WhatAB005Read_OrIsOnlyRemembered_CannotBeHandedIn()
        {
            RunTo(AfterBench);
            MoveTo(AtRecorder);
            Execute(Loop.Devices.Use(Player, Camera));
            Assert.That(Records(Player).Count(), Is.EqualTo(1));
            PickUp(Card);
            MoveTo(AtInvestigator);
            Assert.That(Execute(Loop.Investigation.Submit(Card), false).Violation, Is.EqualTo(WorldRuleViolation.RecordCardBlank));
            Tell();
            Assert.That((Assessment.Outcome, Assessment.Sources), Is.EqualTo((CaseOutcome.Insufficient, 0)));
        }

        /// <summary>With two of the three papers missed, the remaining one and the card prove the case, without any ability.</summary>
        [TestCase(900511, true)]
        [TestCase(900513, true)]
        [TestCase(900514, true)]
        [TestCase(900511, false)]
        [TestCase(900513, false)]
        [TestCase(900514, false)]
        public void OnePaperAndTheCard_ProveTheCase(long paper, bool cardFirst)
        {
            Tell();
            if (cardFirst) { CopyBench(); MoveTo(AtInvestigator); Execute(Loop.Investigation.Submit(Card)); } else HandIn(new EntityId(paper));
            Assert.That((Assessment.Outcome, Assessment.Sources), Is.EqualTo((CaseOutcome.Insufficient, 1)), "The camera alone is one source.");
            if (cardFirst) HandIn(new EntityId(paper)); else { CopyBench(); MoveTo(AtInvestigator); Execute(Loop.Investigation.Submit(Card)); }
            Assert.That((Assessment.Outcome, Assessment.Sources), Is.EqualTo((CaseOutcome.Proven, 2)));
            Assert.That(Known(Player).Single(v => v.Key == TestMysteryContent.VerdictKey).Value, Is.EqualTo(TestMysteryContent.VerdictText));
            Assert.That(World.Activations.GetUseCount(Player, World.Abilities.Selected), Is.Zero);
            SessionSnapshots.Restore(Snapshot(), _session.Definition, _codec).Dispose();
        }

        [Test] public void TheCardAndAPaper_WithoutTheTestimony_ProveNothing()
        {
            HandIn(TestMysteryContent.Note);
            CopyBench();
            MoveTo(AtInvestigator);
            Execute(Loop.Investigation.Submit(Card));
            Assert.That((Assessment.Outcome, Assessment.Sources), Is.EqualTo((CaseOutcome.NoStatement, 2)));
        }

        [Test] public void TheKeepersRecording_IsAccepted_ButSaysNothingAboutTheTestimony()
        {
            PickUp(Card);
            RunTo(BeforeBench);
            MoveTo(AtRecorder);
            Copy();
            MoveTo(AtInvestigator);
            Execute(Loop.Investigation.Submit(Card));
            HandIn(TestMysteryContent.Note);
            Tell();
            Assert.That((Assessment.Outcome, Assessment.Sources), Is.EqualTo((CaseOutcome.Insufficient, 1)));
            Assert.That(World.Investigation.Submissions.Count, Is.EqualTo(3));
        }

        // ---- loops and saves ----

        [Test] public void NextLoop_HasABlankCardAgain_AndOnlyRemembersWhatWasRead()
        {
            CopyBench();
            Execute(Loop.Investigation.Read(Card));
            Execute(Loop.Termination.Restart(Player));
            Assert.That(_session.AdvanceToNextLoop().Succeeded, Is.True);
            Attach(_session);
            Assert.That((World.Devices.Card, World.Devices.CardClaim, World.Devices.Copies.Count), Is.EqualTo((Card, 0L, 0)));
            Assert.That(PlacementOf(Card), Is.EqualTo(ItemPlacement.InWorld));
            var past = Loop.Knowledge.ForActor(Player).Past.GetAll().Single(p => p.Key == TestDeviceContent.BenchRecordKey);
            Assert.That((past.Speaker, past.Verification), Is.EqualTo((Camera, KnowledgeVerification.DeviceRecord)));
            PickUp(Card);
            MoveTo(AtInvestigator);
            Assert.That(Execute(Loop.Investigation.Submit(Card), false).Violation, Is.EqualTo(WorldRuleViolation.RecordCardBlank));
            SessionSnapshots.Restore(Snapshot(), _session.Definition, _codec).Dispose();
        }

        [Test] public void File_KeepsTheCard_ItsOlderCopies_AndGoesOn()
        {
            PickUp(Card);
            RunTo(BeforeBench);
            MoveTo(AtRecorder);
            Copy();
            Execute(Loop.Investigation.Read(Card));
            RunTo(AfterBench);
            Copy();
            Settle();
            var before = WorldBytes();
            var store = new FileSessionSaveStore(_folder, _session.Id);
            Assert.That(new SessionSaveService(store, _codec).Save(_session, SaveReasons.Manual).IsSaved, Is.True);
            var load = SessionSaveService.Load(store, _session.Definition, _codec);
            Assert.That(load.Succeeded, Is.True, load.ToString());
            Attach(load.Session);
            Assert.That(WorldBytes(), Is.EqualTo(before));
            Assert.That(Records(Player).Single().Key, Is.EqualTo(TestDeviceContent.CounterRecordKey), "The overwritten content stays known.");
            Execute(Loop.Investigation.Read(Card));
            Assert.That(Records(Player).Count(), Is.EqualTo(2));
            Tell();
            Execute(Loop.Investigation.Submit(Card));
            HandIn(TestMysteryContent.Log);
            Assert.That(Assessment.Outcome, Is.EqualTo(CaseOutcome.Proven));
        }

        [TestCase("copiesMissing")]
        [TestCase("copyMissing")]
        [TestCase("claimMissing")]
        [TestCase("cardMissing")]
        [TestCase("cardIsNoItem")]
        [TestCase("cardIsAnotherItem")]
        [TestCase("blankWithCopies")]
        [TestCase("olderCopyHeld")]
        [TestCase("unknownClaimHeld")]
        [TestCase("copyTwice")]
        [TestCase("neverRecorded")]
        [TestCase("anotherRecording")]
        [TestCase("anotherRecorder")]
        [TestCase("anotherCamera")]
        [TestCase("speaker")]
        [TestCase("time")]
        [TestCase("scopeText")]
        [TestCase("contentKey")]
        [TestCase("copiedBeforeRecorded")]
        [TestCase("copiedWithoutPower")]
        [TestCase("recorderSwitched")]
        [TestCase("deviceClaimWithoutCopy")]
        [TestCase("knowledgeAbility")]
        [TestCase("knowledgeSeen")]
        [TestCase("submissionOfAnOlderCopy")]
        [TestCase("submissionItem")]
        public void CorruptSnapshot_IsRefused(string field)
        {
            PickUp(Card);
            RunTo(BeforeBench);
            MoveTo(AtRecorder);
            Copy();
            Execute(Loop.Investigation.Read(Card));
            RunTo(AfterBench);
            Copy();
            Execute(Loop.Investigation.Read(Card));
            MoveTo(AtInvestigator);
            Execute(Loop.Investigation.Submit(Card));
            SwitchBreaker();
            // 07:39, not 07:40: that minute NPC_011 sets out (ADR-646), and a decision made at the clock's stop waits for the next heartbeat.
            RunTo(GameTime.At(1, 7, 39));
            MoveTo(AtRecorder);
            Assert.That(Failure(() => SessionSnapshots.Restore(Snapshot(), _session.Definition, _codec).Dispose()), Is.Null);
            var data = Snapshot();
            var world = data.ActiveLoop.World;
            var store = world.Devices;
            var keeper = store.Copies[0];
            var bench = store.Copies[1];
            ClaimData Claim(long id) => world.KnowledgeSources.Claims.Single(c => c.Id == id);
            var known = world.Knowledge.Records.Single(k => k.Owner == Player.Value && k.ClaimId == bench.Claim);
            var submission = world.Investigation.Submissions.Single();
            switch (field)
            {
                case "copiesMissing": store.Copies = null; break;
                case "copyMissing": store.Copies = new[] { bench }; break;
                case "claimMissing": bench.Claim = 99999; break;
                case "cardMissing": store.Card = 0; break;
                case "cardIsNoItem": store.Card = Recorder.Value; break;
                case "cardIsAnotherItem": store.Card = TestMysteryContent.Note.Value; break;
                case "blankWithCopies": store.CardClaim = 0; break;
                case "olderCopyHeld": store.CardClaim = keeper.Claim; submission.Claim = keeper.Claim; world.Knowledge.Records.Single(k => k.Owner == Investigator.Value && k.ClaimId == bench.Claim).ClaimId = keeper.Claim;
                    world.Knowledge.Records.Single(k => k.Owner == Investigator.Value && k.ClaimId == keeper.Claim).Key = TestDeviceContent.CounterRecordKey.Value; break;
                case "unknownClaimHeld": store.CardClaim = 99999; break;
                case "copyTwice": store.Copies = store.Copies.Append(bench).ToArray(); break;
                case "neverRecorded": store.Recordings = store.Recordings.Where(r => r.Npc != Resident.Value).ToArray(); break;
                case "anotherRecording": (keeper.Claim, bench.Claim) = (bench.Claim, keeper.Claim); break;
                case "anotherRecorder": bench.Recorder = Camera.Value; break;
                case "anotherCamera": bench.Camera = Recorder.Value; break;
                case "speaker": Claim(bench.Claim).Speaker = Player.Value; break;
                case "time": Claim(bench.Claim).OccurrenceTime -= 1000; break;
                case "scopeText": Claim(bench.Claim).Value = "지어낸 기록"; break;
                case "contentKey": Claim(keeper.Claim).Key = "TestMystery.Record.Other"; world.Knowledge.Records.Single(k => k.ClaimId == keeper.Claim).Key = "TestMystery.Record.Other"; break;
                case "copiedBeforeRecorded": store.Recordings.Single(r => r.Npc == Resident.Value).Time = Claim(bench.Claim).AssertedAt + 1000; break;
                case "copiedWithoutPower": store.Devices.Single(d => d.Id == Breaker.Value).ChangedAt = Claim(bench.Claim).AssertedAt - 1000; break;
                case "recorderSwitched": store.Devices.Single(d => d.Id == Recorder.Value).Switches = 2; break;
                case "deviceClaimWithoutCopy": Claim(world.Investigation.Documents.Single(d => d.Item == TestMysteryContent.Note.Value).Claim).Speaker = Camera.Value; break;
                case "knowledgeAbility": known.Channel = (int)KnowledgeChannel.Ability; break;
                case "knowledgeSeen": known.Verification = (int)KnowledgeVerification.Reported; known.Channel = (int)KnowledgeChannel.Communication; break;
                case "submissionOfAnOlderCopy":
                    // Consistent everywhere else: the investigator knows exactly that older content.
                    submission.Claim = keeper.Claim;
                    var received = world.Knowledge.Records.Single(k => k.Owner == Investigator.Value && k.ClaimId == bench.Claim);
                    received.ClaimId = keeper.Claim;
                    received.Key = TestDeviceContent.CounterRecordKey.Value;
                    break;
                case "submissionItem": submission.Item = TestMysteryContent.Note.Value; break;
            }

            var error = Failure(() => SessionSnapshots.Restore(data, _session.Definition, _codec).Dispose());
            Assert.That(error, Is.InstanceOf<SnapshotException>(), field);
        }
    }
}
