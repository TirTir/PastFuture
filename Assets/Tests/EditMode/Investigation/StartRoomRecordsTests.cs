using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Application.Entities;
using PastFuture.Application.Investigation;
using PastFuture.Application.Items;
using PastFuture.Application.Knowledge;
using PastFuture.Application.Loops;
using PastFuture.Application.Persistence;
using PastFuture.Application.Player;
using PastFuture.Application.Simulation;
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
    // ADR-642 (M7 step 2). E_001~004 as real items of the start room. Shared unchanged with headless. Handover ID 없음;
    // the contracts of the other formal evidence stay NotRun.
    public sealed class StartRoomRecordsTests
    {
        private static readonly EntityId Player = MainScenarioContent.Protagonist;
        private static readonly EntityId Phone = StartRoomRecordsContent.Phone;
        private static readonly EntityId Travel = StartRoomRecordsContent.TravelNotebook;
        private static readonly WorldPosition NearPhone = new WorldPosition(-1.2f, 0.05f, 0.5f);
        private static readonly WorldPosition NearTravel = new WorldPosition(1.4f, 0.05f, 0.2f);
        private static readonly WorldPosition AtInvestigator = new WorldPosition(-1.2f, 0, -4.5f);
        private readonly ScheduledEventPayloadCodecs _codec = ScheduledEventPayloadCodecs.CreateDefault();
        private readonly List<SessionRuntime> _sessions = new List<SessionRuntime>();
        private EntityPresentationRegistry _registry;
        private EntityBinding _player;
        private SessionRuntime _session;
        private LoopRuntime Loop => _session.ActiveLoop;

        private sealed class View : IEntityPresentation
        {
            public View(EntityId id) => EntityId = id;
            public EntityId EntityId { get; }
            public string DebugName => EntityId.ToString();
        }

        [SetUp] public void SetUp() => Begin(MainScenarioContent.CreateSessionDefinition());

        [TearDown] public void TearDown()
        {
            foreach (var session in _sessions) session.Dispose();
            _sessions.Clear();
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
            Assert.That(_registry.TryBind(Player, new View(Player), out _player), Is.EqualTo(BindResult.Bound));
            Loop.Simulation.SetTimeScale(1);
        }

        private void Choose() => Execute(Loop.Abilities.Select(Player, new EntityId(105)));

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
            Execute(service.Observe(new PlayerPoseObservation(service.Context, _player, service.IssueSequence(), PlayerPose.At(position)), _registry));
        }

        private void PickUp(EntityId item)
        {
            Assert.That(_registry.TryBind(item, new View(item), out var binding), Is.EqualTo(BindResult.Bound));
            var items = new ItemInteractionService(Loop.Simulation, _registry);
            var pick = items.PickUp(new PickUpItemRequest(Player, binding, 1f));
            Loop.Simulation.Tick(0);
            Assert.That(items.Refresh(pick).IsCompleted, Is.True);
        }

        private void ReadEverything()
        {
            MoveTo(NearPhone);
            foreach (var record in Loop.Investigation.RecordsOn(Phone)) Execute(Loop.Investigation.Read(Phone, record.EvidenceId));
            MoveTo(NearTravel);
            Execute(Loop.Investigation.Read(Travel));
        }

        private SessionSnapshotData Snapshot()
        {
            for (var i = 0; i < 10 && !_session.IsAtSafePoint; i++) Loop.Simulation.Tick(0);
            return SaveJson.FromBytes<SessionSnapshotData>(SaveJson.ToBytes(SessionSnapshots.Capture(_session, _codec)));
        }

        private IReadOnlyList<KnownClaimView> Known => Loop.Knowledge.ForActor(Player).Reader.GetAll();
        private static Exception Failure(Action action) { try { action(); return null; } catch (Exception e) { return e; } }

        // ---- content ----

        [Test] public void Content_IsTheFourFormalRows_OnThePhoneAndTheNotebook()
        {
            var records = StartRoomRecordsContent.CreateDocuments(Player);
            var rows = MainScenarioCase.AllEvidence().Take(4).ToList();
            Assert.That(records.Select(r => (r.EvidenceId, r.Name)), Is.EqualTo(rows.Select(r => (r.Id, r.Name))));
            foreach (var pair in records.Zip(rows, (record, row) => (record, row)))
                Assert.That(pair.record.Item, Is.EqualTo(pair.row.Custody == "주인공 휴대폰" ? Phone : Travel), pair.row.ToString());
            Assert.That(new[] { Phone, Travel }.All(i => EntityIdRanges.Classify(i) == EntityIdRange.ContentFixed), Is.True);
            Assert.That(records.All(r => r.Author == Player && !r.CanBeSubmitted), Is.True);
        }

        [Test] public void Texts_KeepTheGddLine_AndTellNothingTheProtagonistCannotKnow()
        {
            var texts = StartRoomRecordsContent.CreateDocuments(Player).ToDictionary(r => r.EvidenceId, r => r.Text);
            Assert.That(texts["E_003"], Does.Contain("오랜만이에요. 그날 바다에서 찍었던 사진, 아직 가지고 있나요? 꼭 확인하고 싶은 게 있어요."));
            Assert.That(texts["E_003"], Does.EndWith("(답장 없음)").And.Not.Contain("2일 뒤").And.Not.Contain("찾았어요"));
            Assert.That(texts["E_002"], Does.Contain("윤해원이요"));
            foreach (var id in new[] { "E_001", "E_002", "E_004" }) Assert.That(texts[id], Does.Contain("10월 26일"), id);
            foreach (var id in new[] { "E_001", "E_004" }) Assert.That(texts[id], Does.Contain("해림").And.Contain("해변").And.Not.Contain("윤해원"), id);
            foreach (var text in texts.Values)
                foreach (var hidden in new[] { "이현", "사망", "고발", "가문", "보호시설", "재단", "백서진" })
                    Assert.That(text, Does.Not.Contain(hidden));
        }

        [Test] public void NewLoop_HasBothItemsInTheRoom_AndNobodyKnowsTheirContent()
        {
            Assert.That(InitialWorldBuilder.Validate(Loop.World, _session.Definition), Is.Empty);
            foreach (var item in new[] { Phone, Travel })
            {
                Assert.That(Loop.World.Items.TryGetPlacement(item, out var placement) && placement.Equals(ItemPlacement.InWorld), Is.True);
                Assert.That(Loop.World.Items.TryGetSpatial(item, out var spatial), Is.True);
                Assert.That(MainCityContent.Create().TryLocate(spatial.Pose.Position, out var place) && place.Site == MainCityContent.StartRoomSite, Is.True);
            }
            Assert.That(Loop.World.Investigation.Documents.Count(d => d.Item == Phone), Is.EqualTo(3));
            Assert.That(Known, Is.Empty);
            using var journal = _session.OpenJournal(Player);
            Assert.That(journal.Evidence, Is.Empty);
        }

        [Test] public void Definition_SeveralRecordsOnOneItem_MustDescribeTheSameItem_AndCannotBeSubmittedOrNamedByACase()
        {
            DocumentDefinition Record(string id, long grams = 200, string itemName = "휴대폰", bool submit = false) =>
                new DocumentDefinition(id, id, Phone, new ItemMass(grams), Player, new KnowledgeKey("Test." + id), "x", 0, itemName, submit);
            InvestigationDefinition Make(params DocumentDefinition[] documents) => new InvestigationDefinition(documents, null, null);
            Assert.That(Make(Record("B"), Record("A")).FindDocuments(Phone).Select(d => d.EvidenceId), Is.EqualTo(new[] { "B", "A" }), "Authored order.");
            Assert.That(Failure(() => Make(Record("A"), Record("A"))), Is.InstanceOf<ArgumentException>(), "one evidence twice");
            Assert.That(Failure(() => Make(Record("A"), Record("B", grams: 201))), Is.InstanceOf<ArgumentException>());
            Assert.That(Failure(() => Make(Record("A"), Record("B", itemName: "수첩"))), Is.InstanceOf<ArgumentException>());
            Assert.That(Failure(() => Make(Record("A", submit: true), Record("B"))), Is.InstanceOf<ArgumentException>());
            Assert.That(Failure(() => Make(Record("A"), Record("B", submit: true))), Is.InstanceOf<ArgumentException>());
            var main = MainScenarioContent.CreateSessionDefinition().Loop.Investigation;
            var @case = new CaseDefinition("Test.Own", TestMysteryContent.Investigator, "x", TestMysteryContent.Resident,
                new[] { TestMysteryContent.Note, TestMysteryContent.Log, Travel }, 2, TestMysteryContent.VerdictKey, "x");
            Assert.That(Failure(() => new InvestigationDefinition(main.Documents, main.Testimonies, null, @case: @case)), Is.InstanceOf<ArgumentException>());
        }

        // ---- reading ----

        [Test] public void Reading_WorksBeforeTheChoice_WhileTimeStands_AndTeachesOneRecordAtATime()
        {
            Assert.That(Loop.Lifecycle, Is.EqualTo(LoopLifecycleState.AwaitingAbilitySelection));
            MoveTo(NearPhone);
            Execute(Loop.Investigation.Read(Phone, "E_003"));
            var view = Known.Single();
            Assert.That(view.Key, Is.EqualTo(StartRoomRecordsContent.MessageKey));
            Assert.That(view.Value, Is.EqualTo(StartRoomRecordsContent.MessageText));
            Assert.That((view.Speaker, view.Verification, view.Scope), Is.EqualTo((Player, KnowledgeVerification.Reported, KnowledgeTemporalScope.Historical)));
            Assert.That(Loop.Simulation.Now, Is.EqualTo(GameTime.Start));
            Assert.That(Loop.Lifecycle, Is.EqualTo(LoopLifecycleState.AwaitingAbilitySelection));

            Execute(Loop.Investigation.Read(Phone, "E_001"));
            Execute(Loop.Investigation.Read(Phone, "E_003"));
            Assert.That(Known.Select(v => v.Key), Is.EquivalentTo(new[] { StartRoomRecordsContent.PhotoKey, StartRoomRecordsContent.MessageKey }));
            Choose();
            Loop.Simulation.Tick(0); // The initial effect.
            Assert.That(Loop.Lifecycle, Is.EqualTo(LoopLifecycleState.Running));
        }

        [Test] public void Reading_NeedsReach_AndTheNameOfARecordThatTheItemCarries()
        {
            MoveTo(NearTravel);
            Assert.That(Execute(Loop.Investigation.Read(Phone, "E_001"), false).Violation, Is.EqualTo(WorldRuleViolation.InvestigationOutOfReach));
            MoveTo(NearPhone);
            foreach (var wrong in new[] { null, "E_004", "E_005" })
                Assert.That(Execute(Loop.Investigation.Read(Phone, wrong), false).Rejection, Is.EqualTo(CommandRejection.InvalidPayload), wrong ?? "none");
            Assert.That(Known, Is.Empty);
        }

        [Test] public void Notebook_ListsEachReadRecord_AndTheBoardCallsThemTheOwnersOwn()
        {
            ReadEverything();
            using var journal = _session.OpenJournal(Player);
            Assert.That(journal.Evidence.Select(e => e.Name), Is.EqualTo(new[] { "3년 전 사진", "과거 대화 기록", "최근 메시지", "오래된 여행 기록" }));
            Assert.That(journal.Evidence.All(e => e.Status == NotebookEvidenceStatus.ReadNotHeld), Is.True);
            Assert.That(journal.TryCompare(journal.Current.ToArray(), out var board), Is.True);
            Assert.That(board.Cards.All(c => c.IsOwn && c.TimeKind == BoardTimeKind.BeforeLoop), Is.True);
        }

        // ---- the investigator of the test case ----

        [Test] public void HeldPhone_IsNotTakenByTheInvestigator()
        {
            Choose();
            MoveTo(NearPhone);
            PickUp(Phone);
            MoveTo(AtInvestigator);
            Assert.That(Loop.Investigation.IsDocument(Phone) && !Loop.Investigation.CanSubmit(Phone) && !Loop.Investigation.CanSubmit(Travel), Is.True);
            Assert.That(Execute(Loop.Investigation.Submit(Phone), false).Rejection, Is.EqualTo(CommandRejection.InvalidPayload));
            Assert.That(Loop.World.Items.GetHeldItems(Player), Is.EqualTo(new[] { Phone }));
            Assert.That(Loop.World.Investigation.Submissions, Is.Empty);
            Assert.That(Failure(() => InvestigationOperations.Submit(Player, Loop.Definition.Investigation.Case,
                Loop.Definition.Investigation.FindDocument(Travel), 2.5f)), Is.InstanceOf<ArgumentException>());
        }

        [Test] public void SavedSubmissionOfAnOwnRecord_IsRefused()
        {
            // The same loop, except that its investigator would take the travel notebook.
            var main = MainScenarioContent.CreateSessionDefinition().Loop.Investigation;
            var documents = main.Documents.Select(d => d.Item != Travel ? d
                : new DocumentDefinition(d.EvidenceId, d.Name, d.Item, d.Mass, d.Author, d.Key, d.Text, d.WrittenAt, d.ItemName)).ToArray();
            var open = new InvestigationDefinition(documents, main.Testimonies, main.Sightings, main.Reach, main.Memories, main.OldMemory, main.Afterimages, main.Case, topics: main.Topics);
            Choose();
            MoveTo(NearTravel);
            PickUp(Travel);
            MoveTo(AtInvestigator);
            var copy = WorldSnapshot.Restore(WorldSnapshot.Capture(Loop.World, _codec), _codec);
            var simulation = new SimulationCoordinator(copy, new GameClock());
            var submission = new InvestigationService(simulation, Player, open).Submit(Travel);
            simulation.Tick(0);
            Assert.That(simulation.TryGetReceipt(submission.Id, out var receipt) && receipt.IsCompleted, Is.True, submission + " " + receipt);
            Assert.That(copy.Investigation.Submissions.Count, Is.EqualTo(1));
            Assert.That(WorldSnapshot.Validate(copy), Is.Empty);
            Assert.That(Failure(() => new InvestigationService(new SimulationCoordinator(copy, new GameClock()), Player, open)), Is.Null);
            Assert.That(Failure(() => new InvestigationService(new SimulationCoordinator(copy, new GameClock()), Player, main)), Is.InstanceOf<ArgumentException>());
        }

        // ---- save and loops ----

        [Test] public void SaveLoad_KeepsWhatWasRead_AndTheNextLoopRemembersItWhileTheItemsReturn()
        {
            Choose();
            ReadEverything();
            PickUp(Travel);
            var restored = SessionSnapshots.Restore(Snapshot(), _session.Definition, _codec);
            var known = Known.Select(v => (v.Key, v.Value, v.AcquiredAt)).ToArray();
            Attach(restored);
            Assert.That(Known.Select(v => (v.Key, v.Value, v.AcquiredAt)), Is.EqualTo(known));
            Assert.That(Loop.World.Items.GetHeldItems(Player), Is.EqualTo(new[] { Travel }));

            Execute(Loop.Termination.Restart(Player));
            Assert.That(_session.AdvanceToNextLoop().Succeeded, Is.True);
            Attach(_session);
            Assert.That(Known, Is.Empty);
            Assert.That(Loop.World.Items.TryGetPlacement(Travel, out var placement) && placement.Equals(ItemPlacement.InWorld), Is.True);
            var again = SessionSnapshots.Restore(Snapshot(), _session.Definition, _codec);
            Attach(again);
            Assert.That(Loop.Knowledge.ForActor(Player).Past.GetAll().Select(v => v.Key), Is.EquivalentTo(known.Select(k => k.Key)));
            using var journal = _session.OpenJournal(Player);
            Assert.That(journal.Evidence.Count, Is.EqualTo(4));
            Assert.That(journal.Evidence.All(e => e.Status == NotebookEvidenceStatus.RememberedOnly), Is.True);
        }

        [TestCase("missingRecord")]
        [TestCase("sameEvidenceTwice")]
        [TestCase("sameClaimTwice")]
        [TestCase("heard")]
        public void Snapshot_WithAnOwnRecordThatWasNotReadFromItsItem_IsRefused(string change)
        {
            ReadEverything();
            var data = SaveJson.FromBytes<WorldSnapshotData>(SaveJson.ToBytes(WorldSnapshot.Capture(Loop.World, _codec)));
            Assert.That(Failure(() => WorldSnapshot.Restore(data, _codec)), Is.Null);
            var photo = data.Investigation.Documents.Single(d => d.EvidenceId == "E_001");
            var message = data.Investigation.Documents.Single(d => d.EvidenceId == "E_003");
            switch (change)
            {
                case "missingRecord": data.Investigation.Documents = data.Investigation.Documents.Where(d => d != photo).ToArray(); break;
                case "sameEvidenceTwice": message.EvidenceId = "E_001"; break;
                case "sameClaimTwice": message.Claim = photo.Claim; break;
                case "heard": data.Knowledge.Records.First(k => k.ClaimId == photo.Claim).Channel = (int)KnowledgeChannel.Communication; break;
            }
            Assert.That(Failure(() => WorldSnapshot.Restore(data, _codec)), Is.InstanceOf<SnapshotException>());
        }

        [Test] public void PastKnowledge_OfOnesOwn_IsOnlyARecordFromBeforeTheLoopThatWasRead()
        {
            PersistentClaimSnapshot Make(KnowledgeTemporalScope scope, KnowledgeChannel channel) => new PersistentClaimSnapshot(Player,
                new[] { new ClaimRecord(1, StartRoomRecordsContent.PhotoKey, "v", Player, GameTime.Start, scope, 0, 0, 0, 1) }, null, GameTime.Start, channel, KnowledgeVerification.Reported);
            Assert.That(Make(KnowledgeTemporalScope.Historical, KnowledgeChannel.Document).Owner, Is.EqualTo(Player));
            Assert.That(Failure(() => Make(KnowledgeTemporalScope.CurrentLoop, KnowledgeChannel.Document)), Is.InstanceOf<ArgumentException>());
            Assert.That(Failure(() => Make(KnowledgeTemporalScope.Historical, KnowledgeChannel.Communication)), Is.InstanceOf<ArgumentException>());
        }
    }
}
