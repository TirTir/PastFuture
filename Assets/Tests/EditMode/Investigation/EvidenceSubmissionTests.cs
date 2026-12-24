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
    // ADR-619, ADR-620. Shared Unity/headless source. The formal E_001~035 and M_001~007 contracts stay NotRun.
    public sealed class EvidenceSubmissionTests
    {
        private static readonly EntityId Player = MainScenarioContent.Protagonist;
        private static readonly EntityId Resident = TestMysteryContent.Resident;
        private static readonly EntityId Investigator = TestMysteryContent.Investigator;
        private static readonly EntityId Note = TestMysteryContent.Note;
        private static readonly EntityId Log = TestMysteryContent.Log;
        private static readonly EntityId Memo = TestMysteryContent.Memo;
        private static readonly EntityId SecondNote = new EntityId(900591);
        private static readonly EntityId Unrelated = new EntityId(900592);
        private static readonly WorldPosition AtInvestigator = new WorldPosition(-1.2f, 0, -4.5f);
        private static readonly WorldPosition NearHome = new WorldPosition(0.5f, 0, -32f);
        private static readonly WorldPosition InRoom = new WorldPosition(0, 0.05f, -0.6f);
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
            _folder = Path.Combine(Path.GetTempPath(), "PastFutureSubmission", Guid.NewGuid().ToString("N"));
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
            foreach (var id in new[] { Player }.Concat(Loop.Definition.Investigation.Documents.Select(d => d.Item).Distinct()))
            {
                Assert.That(_registry.TryBind(id, new View(id), out var binding), Is.EqualTo(BindResult.Bound));
                _bindings[id] = binding;
            }

            _items = new ItemInteractionService(Loop.Simulation, _registry);
            Loop.Simulation.SetTimeScale(1);
            // The monitor only makes the room light flicker (ADR-618); no test here ever uses the ability.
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

        private void HandIn(EntityId item) { PickUp(item); MoveTo(AtInvestigator); Execute(Loop.Investigation.Submit(item)); }
        private void Tell() { Hear(); MoveTo(AtInvestigator); Execute(Loop.Investigation.Report()); }

        private void Do(string action)
        {
            switch (action)
            {
                case "note": HandIn(Note); break;
                case "log": HandIn(Log); break;
                case "memo": HandIn(Memo); break;
                case "tell": Tell(); break;
                default: throw new ArgumentException(action);
            }
        }

        private void Settle()
        {
            for (var i = 0; i < 10 && !_session.IsAtSafePoint; i++) Loop.Simulation.Tick(0);
            Assert.That(_session.IsAtSafePoint, Is.True);
        }

        private IReadOnlyList<KnownClaimView> Known(EntityId actor) => Loop.Knowledge.ForActor(actor).Reader.GetAll();
        private IEnumerable<KnowledgeKey> MysteryKeys(EntityId actor) => Known(actor).Select(v => v.Key).Where(k => k.Value.StartsWith("TestMystery.", StringComparison.Ordinal));
        private ItemPlacement PlacementOf(EntityId item) { Assert.That(World.Items.TryGetPlacement(item, out var placement), Is.True); return placement; }
        private byte[] WorldBytes() => SaveJson.ToBytes(WorldSnapshot.Capture(World, _codec));
        private static Exception Failure(Action action) { try { action(); return null; } catch (Exception e) { return e; } }
        private SessionSnapshotData Snapshot() { Settle(); return SaveJson.FromBytes<SessionSnapshotData>(SaveJson.ToBytes(SessionSnapshots.Capture(_session, _codec))); }

        private static SessionDefinition WithInvestigation(InvestigationDefinition investigation)
        {
            var main = MainScenarioContent.CreateSessionDefinition();
            var loop = main.Loop;
            return new SessionDefinition(new ContentVersion("Test.Submission", 1), new LoopDefinition("Test.Submission", Player, AbilitySelectionPolicy.ChooseOne,
                loop.Abilities, null, loop.InitialActors, loop.Npcs, playerStart: loop.PlayerStart, investigation: investigation, devices: loop.Devices));
        }

        private static InvestigationDefinition Investigation(CaseDefinition @case, params DocumentDefinition[] extra)
        {
            var main = TestMysteryContent.CreateInvestigation();
            return new InvestigationDefinition(main.Documents.Concat(extra), main.Testimonies, null, @case: @case);
        }

        private static DocumentDefinition Document(EntityId item, EntityId author, string name) =>
            new DocumentDefinition("TEST_EV_" + name, name, item, new ItemMass(5), author, new KnowledgeKey("TestMystery.Extra." + name), "테스트 " + name, -1000);

        private static CaseDefinition Case(int required, params EntityId[] items) =>
            new CaseDefinition("Test.Case", Investigator, "테스트 조사원", Resident, items, required, TestMysteryContent.VerdictKey, TestMysteryContent.VerdictText);

        // ---- content ----

        [Test] public void Content_HasOneTestCase_WithThreeAuthors_AndStartsWithNothingSubmitted()
        {
            var @case = Loop.Definition.Investigation.Case;
            Assert.That(new[] { Investigator, Log, Memo }.All(id => EntityIdRanges.Classify(id) == EntityIdRange.TestFixture), Is.True);
            Assert.That(@case.AssessorName, Does.StartWith("테스트"));
            Assert.That(@case.VerdictText, Does.StartWith("테스트"));
            Assert.That(@case.RequiredSources, Is.EqualTo(2));
            Assert.That(@case.Contradicting.Select(i => Loop.Definition.Investigation.FindDocument(i).Author).Distinct().Count(), Is.EqualTo(3));
            Assert.That(World.Investigation.Submissions, Is.Empty);
            Assert.That(Assessment.Outcome, Is.EqualTo(CaseOutcome.NoStatement));
            Assert.That(PlacementOf(Log), Is.EqualTo(ItemPlacement.InWorld));
            Assert.That(MysteryKeys(Investigator), Is.Empty);
            using var journal = _session.OpenJournal(Player);
            Assert.That(journal.Case, Is.Null, "An untouched case is not announced.");
        }

        [Test] public void Definitions_RefuseCasesThatCannotWork()
        {
            Assert.That(Failure(() => Case(0, Note)), Is.InstanceOf<ArgumentException>(), "no source needed");
            Assert.That(Failure(() => Case(1, Note, Note)), Is.InstanceOf<ArgumentException>(), "listed twice");
            Assert.That(Failure(() => Investigation(Case(1, new EntityId(900599)))), Is.InstanceOf<ArgumentException>(), "unknown document");
            Assert.That(Failure(() => Investigation(Case(2, Note, SecondNote), Document(SecondNote, Resident, "B"))), Is.InstanceOf<ArgumentException>(), "one author cannot prove it");
            Assert.That(Failure(() => Investigation(new CaseDefinition("x", Investigator, "x", TestShopContent.Keeper, new[] { Note }, 1, TestMysteryContent.VerdictKey, "x"))),
                Is.InstanceOf<ArgumentException>(), "nobody testifies");
            Assert.That(Failure(() => WithInvestigation(Investigation(new CaseDefinition("x", new EntityId(900598), "x", Resident, new[] { Note }, 1, TestMysteryContent.VerdictKey, "x")))),
                Is.InstanceOf<ArgumentException>(), "assessor is not an NPC");
        }

        // ---- handing over ----

        [Test] public void Submit_MovesTheRealItemToTheInvestigator_WhoLearnsItsContent_AndThePlayerCannotTakeItBack()
        {
            PickUp(Note);
            MoveTo(AtInvestigator);
            Execute(Loop.Investigation.Submit(Note));
            Assert.That(PlacementOf(Note), Is.EqualTo(ItemPlacement.SubmittedTo(Investigator)));
            Assert.That(World.Items.GetHeldItems(Player), Is.Empty);
            var learned = Known(Investigator).Single(v => v.Key == TestMysteryContent.NoteKey);
            Assert.That(learned.Verification, Is.EqualTo(KnowledgeVerification.Reported));
            Assert.That(learned.Speaker, Is.EqualTo(Resident), "The source stays the author, not the one who handed it in.");
            Assert.That(MysteryKeys(Player), Is.Empty, "Handing an unread document over teaches the player nothing.");
            using (var journal = _session.OpenJournal(Player))
            {
                Assert.That(journal.Evidence.Single().Status, Is.EqualTo(NotebookEvidenceStatus.Submitted));
                Assert.That(journal.Case.Documents, Is.EqualTo(1));
                Assert.That(journal.Case.Assessment.Outcome, Is.EqualTo(CaseOutcome.NoStatement));
            }

            var before = WorldBytes();
            var pick = _items.PickUp(new PickUpItemRequest(Player, _bindings[Note], 1f));
            Loop.Simulation.Tick(0);
            Assert.That(_items.Refresh(pick).IsCompleted, Is.False);
            Assert.That(Execute(Loop.Investigation.Submit(Note), false).Violation, Is.EqualTo(WorldRuleViolation.NotHolding));
            Assert.That(Execute(Loop.Investigation.Read(Note), false).Violation, Is.EqualTo(WorldRuleViolation.InvestigationOutOfReach));
            Assert.That(WorldBytes(), Is.EqualTo(before));
        }

        [Test] public void Submit_NeedsTheItemInHand_TheInvestigatorInReach_AndAlive()
        {
            MoveTo(AtInvestigator);
            var before = WorldBytes();
            Assert.That(Execute(Loop.Investigation.Submit(Note), false).Violation, Is.EqualTo(WorldRuleViolation.NotHolding), "It lies in the lane.");
            Assert.That(Execute(Loop.Investigation.Submit(new EntityId(104)), false).Rejection, Is.EqualTo(CommandRejection.InvalidPayload), "The book is no document.");
            Assert.That(WorldBytes(), Is.EqualTo(before));
            PickUp(Note);
            MoveTo(InRoom);
            Assert.That(Execute(Loop.Investigation.Submit(Note), false).Violation, Is.EqualTo(WorldRuleViolation.InvestigationOutOfReach));
            MoveTo(new WorldPosition(TestMysteryContent.InvestigatorPost.X + 2.6f, 0, TestMysteryContent.InvestigatorPost.Z));
            Assert.That(Execute(Loop.Investigation.Submit(Note), false).Violation, Is.EqualTo(WorldRuleViolation.InvestigationOutOfReach));
            MoveTo(AtInvestigator);
            Execute(Loop.Termination.DebugKill(Investigator));
            Assert.That(Execute(Loop.Investigation.Submit(Note), false).Violation, Is.EqualTo(WorldRuleViolation.ActorDead));
            Assert.That(PlacementOf(Note), Is.EqualTo(ItemPlacement.HeldBy(Player)));
            Assert.That(World.Investigation.Submissions, Is.Empty);
        }

        [Test] public void Commands_OfAnotherActorOrSource_AreRefused()
        {
            PickUp(Note);
            MoveTo(AtInvestigator);
            Assert.That(Execute(Loop.Simulation.Submit(CommandSource.Player, Resident, new Application.Investigation.SubmitDocumentCommand(Note)), false).IsCompleted, Is.False);
            Assert.That(Execute(Loop.Simulation.Submit(CommandSource.Npc, Player, new Application.Investigation.SubmitDocumentCommand(Note)), false).Rejection,
                Is.EqualTo(CommandRejection.SourceNotAllowed));
            Assert.That(PlacementOf(Note), Is.EqualTo(ItemPlacement.HeldBy(Player)));
        }

        // ---- the statement ----

        [Test] public void Report_NeedsATestimonyHeardInThisLoop_AndIsToldOnce()
        {
            MoveTo(AtInvestigator);
            Assert.That(Loop.Investigation.CanReport, Is.False);
            Assert.That(Execute(Loop.Investigation.Report(), false).Violation, Is.EqualTo(WorldRuleViolation.NoStatementToReport));
            Hear();
            Assert.That(Loop.Investigation.CanReport, Is.True);
            Assert.That(Execute(Loop.Investigation.Report(), false).Violation, Is.EqualTo(WorldRuleViolation.InvestigationOutOfReach));
            MoveTo(AtInvestigator);
            Execute(Loop.Investigation.Report());
            var told = Known(Investigator).Single(v => v.Key == TestMysteryContent.TestimonyKey);
            Assert.That(told.Speaker, Is.EqualTo(Resident));
            Assert.That(told.Verification, Is.EqualTo(KnowledgeVerification.Reported));
            Assert.That(Assessment.Outcome, Is.EqualTo(CaseOutcome.Insufficient));
            Assert.That(Loop.Investigation.CanReport, Is.False);
            Assert.That(Execute(Loop.Investigation.Report(), false).Violation, Is.EqualTo(WorldRuleViolation.StatementAlreadyReported));
        }

        [Test] public void Hint_SaysWhatEWillDo_OnlyWithinReach_AndNeverWhetherADocumentHelps()
        {
            var hud = new PlayerHudReader(Loop, _items, new Application.Abilities.TelekinesisService(Loop.Simulation, _registry));
            var reach = Loop.Investigation.Reach;
            Assert.That(hud.AssessorHint(Investigator, reach), Is.EqualTo("[E] 판단 묻기"));
            Assert.That(hud.AssessorHint(Investigator, reach + 0.01f), Is.Null);
            Assert.That(hud.AssessorHint(Resident, 1), Is.Null);
            Hear();
            Assert.That(hud.AssessorHint(Investigator, reach), Is.EqualTo("[E] 들은 증언 알리기"));
            PickUp(Note);
            Assert.That(hud.AssessorHint(Investigator, reach), Is.EqualTo("[E] 자료 제출 · " + TestMysteryContent.NoteName + " (돌려받을 수 없음)"));
            Assert.That(hud.AssessorHint(Investigator, reach + 0.01f), Is.Null);
        }

        // ---- the judgement ----

        /// <summary>Handover T_009 "초능력 없이 조사 → 일반 조사 경로", reduced to the test case.</summary>
        [TestCase("note", "log", "tell")]
        [TestCase("note", "tell", "log")]
        [TestCase("log", "note", "tell")]
        [TestCase("log", "tell", "note")]
        [TestCase("tell", "note", "log")]
        [TestCase("tell", "log", "note")]
        public void T_009_Reduced_WithoutAnyAbility_TheCaseIsProvenInEveryOrder_OnlyByTheLastPiece(string first, string second, string third)
        {
            Do(first); Assert.That(Assessment.Outcome, Is.Not.EqualTo(CaseOutcome.Proven));
            Do(second); Assert.That(Assessment.Outcome, Is.Not.EqualTo(CaseOutcome.Proven));
            Assert.That(MysteryKeys(Player), Has.No.Member(TestMysteryContent.VerdictKey));
            Do(third);
            Assert.That(Assessment.Outcome, Is.EqualTo(CaseOutcome.Proven));
            Assert.That(Assessment.Sources, Is.EqualTo(2));
            var verdict = Known(Player).Single(v => v.Key == TestMysteryContent.VerdictKey);
            Assert.That(verdict.Value, Is.EqualTo(TestMysteryContent.VerdictText));
            Assert.That(verdict.Speaker, Is.EqualTo(Investigator));
            Assert.That(verdict.Verification, Is.EqualTo(KnowledgeVerification.Reported), "The investigator's opinion, not an observed fact.");
            Assert.That(Known(Investigator).Single(v => v.Key == TestMysteryContent.VerdictKey).Verification, Is.EqualTo(KnowledgeVerification.Unverified));
            Assert.That(World.Activations.GetUseCount(Player, World.Abilities.Selected), Is.Zero);
            Assert.That(MysteryKeys(Resident), Is.EqualTo(new[] { TestMysteryContent.TestimonyKey }), "The resident is not told about the verdict.");
            Assert.That(Snapshot(), Is.Not.Null);
        }

        [TestCase(new[] { "note" }, CaseOutcome.NoStatement, 1)]
        [TestCase(new[] { "note", "log" }, CaseOutcome.NoStatement, 2)]
        [TestCase(new[] { "tell" }, CaseOutcome.Insufficient, 0)]
        [TestCase(new[] { "tell", "note" }, CaseOutcome.Insufficient, 1)]
        [TestCase(new[] { "tell", "log" }, CaseOutcome.Insufficient, 1)]
        [TestCase(new[] { "memo" }, CaseOutcome.NoStatement, 1)]
        [TestCase(new[] { "tell", "memo" }, CaseOutcome.Insufficient, 1)]
        [TestCase(new[] { "note", "log", "memo" }, CaseOutcome.NoStatement, 3)]
        public void Judgement_WithoutEverythingItNeeds_IsNotProven(string[] actions, CaseOutcome outcome, int sources)
        {
            foreach (var action in actions) Do(action);
            Assert.That(Assessment.Outcome, Is.EqualTo(outcome));
            Assert.That(Assessment.Sources, Is.EqualTo(sources));
            Assert.That(World.Investigation.TryGetTestimony(Investigator, out _), Is.False);
        }

        // ---- the substitute document (ADR-620) ----

        /// <summary>Whichever document is missed, the other two still prove the case, without any ability.</summary>
        [TestCase("note", "log", "memo")]
        [TestCase("note", "memo", "log")]
        [TestCase("memo", "note", "log")]
        [TestCase("log", "memo", "note")]
        [TestCase("memo", "log", "note")]
        public void Substitute_AnyTwoOfTheThreeDocuments_ProveTheCase_WithoutTheMissedOne(string first, string second, string missed)
        {
            Do("tell");
            Do(first);
            Assert.That(Assessment.Outcome, Is.EqualTo(CaseOutcome.Insufficient));
            Do(second);
            Assert.That((Assessment.Outcome, Assessment.Sources), Is.EqualTo((CaseOutcome.Proven, 2)));
            Assert.That(Known(Player).Single(v => v.Key == TestMysteryContent.VerdictKey).Value, Is.EqualTo(TestMysteryContent.VerdictText));
            var left = missed == "note" ? Note : missed == "log" ? Log : Memo;
            Assert.That(PlacementOf(left), Is.EqualTo(ItemPlacement.InWorld));
            Assert.That(World.Activations.GetUseCount(Player, World.Abilities.Selected), Is.Zero);
        }

        [Test] public void Substitute_AThirdDocumentAfterTheProof_IsKept_ButTheVerdictIsNotStatedAgain()
        {
            Do("tell"); Do("note"); Do("log");
            Assert.That(World.Investigation.TryGetTestimony(Investigator, out var verdict), Is.True);
            Do("memo");
            Assert.That((Assessment.Outcome, Assessment.Sources), Is.EqualTo((CaseOutcome.Proven, 3)));
            Assert.That(PlacementOf(Memo), Is.EqualTo(ItemPlacement.SubmittedTo(Investigator)));
            Assert.That(World.Investigation.TryGetTestimony(Investigator, out var after) && after.Claim == verdict.Claim, Is.True);
            Assert.That(Known(Player).Count(v => v.Key == TestMysteryContent.VerdictKey), Is.EqualTo(1));
            SessionSnapshots.Restore(Snapshot(), _session.Definition, _codec).Dispose();
        }

        [Test] public void Memo_IsReadWhereItLies_AsThePasserbysOwnRecordFromBeforeTheLoop()
        {
            MoveTo(new WorldPosition(1.7f, 0, -8f));
            Execute(Loop.Investigation.Read(Memo));
            var read = Known(Player).Single(v => v.Key == TestMysteryContent.MemoKey);
            Assert.That(read.Value, Is.EqualTo(TestMysteryContent.MemoText));
            Assert.That(read.Speaker, Is.EqualTo(TestShopContent.Passerby));
            Assert.That(read.Verification, Is.EqualTo(KnowledgeVerification.Reported));
            Assert.That(Loop.Definition.Investigation.FindDocument(Memo).WrittenAt, Is.Negative);
            Assert.That(TestMysteryContent.MemoName, Does.StartWith("테스트"));
            Assert.That(MysteryKeys(Investigator), Is.Empty);
            MoveTo(AtInvestigator);
            Assert.That(Execute(Loop.Investigation.Submit(Memo), false).Violation, Is.EqualTo(WorldRuleViolation.NotHolding), "Having read it is not enough.");
        }

        [Test] public void Memo_ReturnsInTheNextLoop_AndASaveKeepsItsSubmission()
        {
            Do("memo"); Do("tell");
            var restored = SessionSnapshots.Restore(Snapshot(), _session.Definition, _codec);
            Attach(restored);
            Assert.That(PlacementOf(Memo), Is.EqualTo(ItemPlacement.SubmittedTo(Investigator)));
            Do("log");
            Assert.That(Assessment.Outcome, Is.EqualTo(CaseOutcome.Proven));
            Execute(Loop.Termination.Restart(Player));
            Assert.That(_session.AdvanceToNextLoop().Succeeded, Is.True);
            Attach(_session);
            Assert.That(PlacementOf(Memo), Is.EqualTo(ItemPlacement.InWorld));
            Assert.That(World.Items.TryGetSpatial(Memo, out var spatial) && spatial.Pose.Position.Equals(TestMysteryContent.MemoPosition), Is.True);
            Assert.That(Assessment.Outcome, Is.EqualTo(CaseOutcome.NoStatement));
        }

        /// <summary>Saves made before the hearsay existed (Main content 18) are refused, not converted (2026-12-21 user choice).</summary>
        [Test] public void Snapshot_OfThePreviousContentVersion_IsRefused()
        {
            var data = Snapshot();
            Assert.That(data.Content.Version, Is.EqualTo(29));
            data.Content.Version = 23;
            data.ActiveLoop.World.Content.Version = 23;
            Assert.That(Failure(() => SessionSnapshots.Restore(data, _session.Definition, _codec)), Is.InstanceOf<SnapshotException>());
        }

        [Test] public void Judgement_CountsOneAuthorOnce_AndIgnoresUnrelatedDocuments()
        {
            Begin(WithInvestigation(Investigation(Case(2, Note, SecondNote, Log), Document(SecondNote, Resident, "B"), Document(Unrelated, TestShopContent.Passerby, "C"))));
            Tell();
            HandIn(Note);
            HandIn(SecondNote);
            Assert.That(Assessment.Sources, Is.EqualTo(1), "Two papers by the same person are one source.");
            HandIn(Unrelated);
            Assert.That(Assessment.Sources, Is.EqualTo(1), "It says nothing about the testimony.");
            Assert.That(Assessment.Outcome, Is.EqualTo(CaseOutcome.Insufficient));
            HandIn(Log);
            Assert.That(Assessment.Outcome, Is.EqualTo(CaseOutcome.Proven));
            Assert.That(World.Investigation.Submissions.Count, Is.EqualTo(5));
        }

        /// <summary>Handover T_006 "증거를 비공개로 발견 → 정보를 받지 못한 NPC는 모름", reduced to the test investigator.</summary>
        [Test] public void T_006_Reduced_WhatThePlayerKnowsThinksOrSaw_IsNotKnownToTheInvestigator()
        {
            MoveTo(new WorldPosition(1.8f, 0, -26f));
            Execute(Loop.Investigation.Read(Note));
            MoveTo(new WorldPosition(-2.3f, 0, -10.5f));
            Execute(Loop.Investigation.Read(Log));
            MoveTo(new WorldPosition(0, 0, -10f));
            RunTo(GameTime.At(1, 7, 12));
            Assert.That(MysteryKeys(Player), Does.Contain(TestMysteryContent.SightingKey));
            Hear();
            Settle();
            using (var journal = _session.OpenJournal(Player))
                Assert.That(journal.Apply(journal.CreateHypothesis("거짓말", "자료가 둘 다 어긋난다", journal.Current.Take(2).ToArray(), HypothesisStatus.Supported)).Succeeded, Is.True);
            Assert.That(MysteryKeys(Investigator), Is.Empty);
            Assert.That(Assessment.Outcome, Is.EqualTo(CaseOutcome.NoStatement));
            MoveTo(AtInvestigator);
            Execute(Loop.Investigation.Report());
            Assert.That(Assessment.Outcome, Is.EqualTo(CaseOutcome.Insufficient), "Having seen it is not a document.");
            Assert.That(Assessment.Sources, Is.Zero);
        }

        // ---- loops and saves ----

        /// <summary>Handover T_007 "이전 회차의 증거를 기억만 함 → 제출 가능한 증거로 처리하지 않음", reduced to the test case.</summary>
        [Test] public void T_007_Reduced_InTheNextLoop_TheMemoryRemainsButNothingIsSubmittedOrCanBe()
        {
            Do("note"); Do("log"); Do("tell");
            Execute(Loop.Termination.Restart(Player));
            Assert.That(_session.AdvanceToNextLoop().Succeeded, Is.True);
            Attach(_session);
            Assert.That(World.Investigation.Submissions, Is.Empty);
            Assert.That(PlacementOf(Note), Is.EqualTo(ItemPlacement.InWorld));
            Assert.That(PlacementOf(Log), Is.EqualTo(ItemPlacement.InWorld));
            Assert.That(MysteryKeys(Investigator), Is.Empty);
            Assert.That(Assessment.Outcome, Is.EqualTo(CaseOutcome.NoStatement));
            using (var journal = _session.OpenJournal(Player))
            {
                Assert.That(journal.Past.Select(p => p.Source.Key), Has.Member(TestMysteryContent.VerdictKey).And.Member(TestMysteryContent.TestimonyKey));
                Assert.That(journal.Current.Select(p => p.Source.Key), Has.No.Member(TestMysteryContent.VerdictKey));
                Assert.That(journal.Case, Is.Null);
            }

            MoveTo(AtInvestigator);
            Assert.That(Execute(Loop.Investigation.Submit(Note), false).Violation, Is.EqualTo(WorldRuleViolation.NotHolding));
            Assert.That(Execute(Loop.Investigation.Report(), false).Violation, Is.EqualTo(WorldRuleViolation.NoStatementToReport));
            Do("note"); Do("log"); Do("tell");
            Assert.That(Assessment.Outcome, Is.EqualTo(CaseOutcome.Proven), "Found again, it counts again.");
        }

        /// <summary>Handover SAVE_T004 "증거/소유 복원 → 출처/소유 유지", for the submitted test documents.</summary>
        [Test] public void SAVE_T004_FileRoundTrip_KeepsTheSubmissions_AndTheCaseGoesOn()
        {
            Do("note"); Do("tell");
            Settle();
            var before = WorldBytes();
            var store = new FileSessionSaveStore(_folder, _session.Id);
            Assert.That(new SessionSaveService(store, _codec).Save(_session, SaveReasons.Manual).IsSaved, Is.True);
            var load = SessionSaveService.Load(store, _session.Definition, _codec);
            Assert.That(load.Succeeded, Is.True, load.ToString());
            Attach(load.Session);
            Assert.That(WorldBytes(), Is.EqualTo(before));
            Assert.That(PlacementOf(Note), Is.EqualTo(ItemPlacement.SubmittedTo(Investigator)));
            Assert.That(Assessment.Outcome, Is.EqualTo(CaseOutcome.Insufficient));
            Assert.That(Loop.Investigation.CanReport, Is.False);
            Do("log");
            Assert.That(Assessment.Outcome, Is.EqualTo(CaseOutcome.Proven));
            SessionSnapshots.Restore(Snapshot(), _session.Definition, _codec).Dispose();
        }

        private static IEnumerable<TestCaseData> Tampered()
        {
            TestCaseData Make(string name, Action<WorldSnapshotData> change) => new TestCaseData(change).SetName("Snapshot_IsRefused_When_" + name);
            ItemData Item(WorldSnapshotData w, EntityId id) => w.Items.Single(i => i.Id == id.Value);
            InvestigationSubmissionData Of(WorldSnapshotData w, EntityId id) => w.Investigation.Submissions.Single(s => s.Item == id.Value);
            yield return Make("SubmissionsAreMissing", w => w.Investigation.Submissions = null);
            yield return Make("ADocumentSubmissionIsDropped", w => w.Investigation.Submissions = w.Investigation.Submissions.Where(s => s.Item != Note.Value).ToArray());
            yield return Make("TheStatementIsDropped", w => w.Investigation.Submissions = w.Investigation.Submissions.Where(s => s.Item != 0).ToArray());
            yield return Make("ASubmissionIsListedTwice", w => w.Investigation.Submissions = w.Investigation.Submissions.Append(Of(w, Note)).ToArray());
            yield return Make("TheItemLiesInTheWorld", w => { Item(w, Note).Placement = (int)ItemPlacementKind.InWorld; Item(w, Note).Holder = 0; });
            yield return Make("ThePlayerHoldsTheItem", w => { Item(w, Note).Placement = (int)ItemPlacementKind.HeldBy; Item(w, Note).Holder = Player.Value; });
            yield return Make("SomeoneElseKeepsTheItem", w => Item(w, Note).Holder = Resident.Value);
            yield return Make("NobodyKeepsTheItem", w => Item(w, Note).Holder = 0);
            yield return Make("AnUnrelatedItemWasHandedOver", w => { Item(w, new EntityId(104)).Placement = (int)ItemPlacementKind.SubmittedTo; Item(w, new EntityId(104)).Holder = Investigator.Value; });
            yield return Make("AnItemInTheWorldHasAHolder", w => Item(w, new EntityId(104)).Holder = Investigator.Value);
            yield return Make("TheDocumentWasOnlyTalkedAbout", w => w.Knowledge.Records.Single(k => k.Owner == Investigator.Value && k.ClaimId == Of(w, Note).Claim).Channel = (int)KnowledgeChannel.Communication);
            yield return Make("TheReceiptTimeDiffersFromTheSubmission", w => { var k = w.Knowledge.Records.Single(r => r.Owner == Investigator.Value && r.ClaimId == Of(w, Note).Claim); k.AcquiredTime += 1; });
            yield return Make("TheStatementWasReportedBeforeItWasHeard", w =>
            {
                var told = w.Investigation.Submissions.Single(x => x.Item == 0);
                told.At -= 1000;
                w.Knowledge.Records.Single(k => k.Owner == Investigator.Value && k.ClaimId == told.Claim).AcquiredTime -= 1000;
            });
            yield return Make("TheRecipientIsAnother", w => Of(w, Note).Recipient = TestShopContent.Keeper.Value);
            yield return Make("TheTimeDiffers", w => Of(w, Note).At += 1);
            yield return Make("TheTwoClaimsAreSwapped", w => { var a = Of(w, Note); var b = Of(w, Log); (a.Claim, b.Claim) = (b.Claim, a.Claim); (a.At, b.At) = (b.At, a.At); });
            yield return Make("ADocumentIsCalledAStatement", w => Of(w, Note).Item = 0);
            yield return Make("TheInvestigatorDoesNotKnowIt", w => w.Knowledge.Records = w.Knowledge.Records.Where(k => !(k.Owner == Investigator.Value && k.ClaimId == Of(w, Note).Claim)).ToArray());
            yield return Make("TheVerdictIsMissing", w =>
            {
                var claim = w.Investigation.Testimonies.Single(t => t.Npc == Investigator.Value).Claim;
                w.Investigation.Testimonies = w.Investigation.Testimonies.Where(t => t.Npc != Investigator.Value).ToArray();
                w.Knowledge.Records = w.Knowledge.Records.Where(k => k.ClaimId != claim).ToArray();
            });
            yield return Make("TheVerdictIsRewritten", w =>
            {
                var claim = w.Investigation.Testimonies.Single(t => t.Npc == Investigator.Value).Claim;
                w.KnowledgeSources.Claims.Single(c => c.Id == claim).Value = "지어낸 판단";
            });
        }

        [TestCaseSource(nameof(Tampered))]
        public void TamperedSnapshot_IsRefused(Action<WorldSnapshotData> change)
        {
            Do("note"); Do("log"); Do("tell");
            SessionSnapshots.Restore(Snapshot(), _session.Definition, _codec).Dispose();
            var data = Snapshot();
            change(data.ActiveLoop.World);
            Assert.That(Failure(() => SessionSnapshots.Restore(data, _session.Definition, _codec)), Is.Not.Null);
        }

        [Test] public void Snapshot_WithAVerdictBeforeTheProof_IsRefused()
        {
            Do("note"); Do("log"); Do("tell");
            var data = Snapshot();
            var world = data.ActiveLoop.World;
            // Consistently undo the log's submission, but leave the verdict.
            var submission = world.Investigation.Submissions.Single(s => s.Item == Log.Value);
            world.Investigation.Submissions = world.Investigation.Submissions.Where(s => s.Item != Log.Value).ToArray();
            world.Knowledge.Records = world.Knowledge.Records.Where(k => !(k.Owner == Investigator.Value && k.ClaimId == submission.Claim)).ToArray();
            var log = world.Items.Single(i => i.Id == Log.Value);
            log.Placement = (int)ItemPlacementKind.InWorld; log.Holder = 0;
            var error = Failure(() => SessionSnapshots.Restore(data, _session.Definition, _codec));
            Assert.That(error, Is.Not.Null);
            Assert.That(error.ToString(), Does.Contain("verdict"));
        }
    }
}
