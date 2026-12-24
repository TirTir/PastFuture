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
    // ADR-624. Shared Unity/headless source, no Handover ID. The resident answers until noon; its neighbour repeats what it was told.
    public sealed class HearsayTests
    {
        private static readonly EntityId Player = MainScenarioContent.Protagonist;
        private static readonly EntityId Resident = TestMysteryContent.Resident;
        private static readonly EntityId Passerby = TestShopContent.Passerby;
        private static readonly EntityId Investigator = TestMysteryContent.Investigator;
        private static readonly EntityId Note = TestMysteryContent.Note;
        private static readonly EntityId Log = TestMysteryContent.Log;
        private static readonly KnowledgeKey Testimony = TestMysteryContent.TestimonyKey;
        private static readonly KnowledgeKey Hearsay = TestMysteryContent.HearsayKey;
        private static readonly GameTime Told = TestMysteryContent.TellsNeighbour;
        private static readonly GameTime Noon = TestMysteryContent.AnswersUntil;
        private static readonly WorldPosition AtInvestigator = new WorldPosition(-1.2f, 0, -4.5f);
        private static readonly WorldPosition NearResident = new WorldPosition(0.5f, 0, -32.5f);
        private static readonly WorldPosition NearPasserby = new WorldPosition(1.2f, 0, -29f);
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
            _folder = Path.Combine(Path.GetTempPath(), "PastFutureHearsay", Guid.NewGuid().ToString("N"));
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

        private void Settle()
        {
            for (var i = 0; i < 10 && !_session.IsAtSafePoint; i++) Loop.Simulation.Tick(0);
            Assert.That(_session.IsAtSafePoint, Is.True);
        }

        private IReadOnlyList<KnownClaimView> Known(EntityId actor) => Loop.Knowledge.ForActor(actor).Reader.GetAll();
        private ItemPlacement PlacementOf(EntityId item) { Assert.That(World.Items.TryGetPlacement(item, out var placement), Is.True); return placement; }
        private static Exception Failure(Action action) { try { action(); return null; } catch (Exception e) { return e; } }
        private SessionSnapshotData Snapshot() { Settle(); return SaveJson.FromBytes<SessionSnapshotData>(SaveJson.ToBytes(SessionSnapshots.Capture(_session, _codec))); }
        private int Count(EntityId actor, KnowledgeKey key) => Known(actor).Count(v => v.Key == key);

        private CommandReceipt Ask(EntityId npc, bool success = true)
        {
            MoveTo(npc == Resident ? NearResident : NearPasserby);
            return Execute(Loop.Investigation.Talk(npc), success);
        }

        private void Report() { MoveTo(AtInvestigator); Execute(Loop.Investigation.Report()); }
        private void HandIn(EntityId item) { PickUp(item); MoveTo(AtInvestigator); Execute(Loop.Investigation.Submit(item)); }

        // ---- the resident stops answering ----

        [Test] public void Resident_AnswersUntilNoon_AndNobodyAfterwards()
        {
            RunTo(new GameTime(Noon.Milliseconds - 1000));
            Ask(Resident);
            Assert.That(Count(Player, Testimony), Is.EqualTo(1));
            RunTo(Noon);
            Assert.That(Ask(Resident, false).Violation, Is.EqualTo(WorldRuleViolation.TestimonyUnavailable));
        }

        [Test] public void Resident_FirstAskedAtNoon_TeachesNothing()
        {
            RunTo(Noon);
            Assert.That(Ask(Resident, false).Violation, Is.EqualTo(WorldRuleViolation.TestimonyUnavailable));
            Assert.That(Known(Player).Select(v => v.Key), Has.No.Member(Testimony).And.No.Member(Hearsay));
        }

        // ---- the resident tells its neighbour ----

        [Test] public void Neighbour_KnowsNothingBeforeItIsTold_ThenExactlyWhatWasSaid()
        {
            RunTo(new GameTime(Told.Milliseconds - 1000));
            Assert.That(World.Investigation.Relays, Is.Empty);
            Assert.That(World.Investigation.StatesTestimonyOf(Passerby, Resident), Is.False);
            Assert.That(Ask(Passerby, false).Violation, Is.EqualTo(WorldRuleViolation.TestimonyUnavailable));
            RunTo(Told);
            Settle();
            var relay = World.Investigation.Relays.Single();
            Assert.That((relay.Listener, relay.Speaker, relay.At), Is.EqualTo((Passerby, Resident, Told)));
            var learned = Known(Passerby).Single(v => v.Key == Testimony);
            Assert.That((learned.Speaker, learned.Value, learned.Verification, learned.AcquiredAt),
                Is.EqualTo((Resident, TestMysteryContent.TestimonyText, KnowledgeVerification.Reported, Told)));
            Assert.That(Known(Player).Select(v => v.Key), Has.No.Member(Testimony).And.No.Member(Hearsay), "Their talk teaches the player nothing.");
            Assert.That(Count(Investigator, Testimony), Is.Zero);
            Assert.That(new[] { Resident, Passerby, TestShopContent.Keeper, Investigator }.Where(npc => World.Investigation.StatesTestimonyOf(npc, Resident)),
                Is.EqualTo(new[] { Resident, Passerby }), "Nobody else speaks for the resident.");
        }

        [Test] public void Neighbour_IsToldOnce_AlsoAfterThePlayerAskedTheResidentFirst()
        {
            RunTo(GameTime.At(1, 7, 32));
            Ask(Resident);
            RunTo(GameTime.At(1, 8, 0));
            Assert.That(World.Investigation.Relays.Count, Is.EqualTo(1));
            Assert.That(Known(Passerby).Single(v => v.Key == Testimony).ClaimId, Is.EqualTo(Known(Player).Single(v => v.Key == Testimony).ClaimId), "One statement.");
            Assert.That(Count(Resident, Testimony), Is.EqualTo(1));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void Neighbour_IsNeverTold_WhenOneOfThemDiedBefore(bool residentDies)
        {
            RunTo(GameTime.At(1, 7, 32));
            Execute(Loop.Termination.DebugKill(residentDies ? Resident : Passerby));
            RunTo(GameTime.At(1, 8, 0));
            Assert.That(World.Investigation.Relays, Is.Empty);
            Assert.That(Ask(Passerby, false).Violation, Is.EqualTo(residentDies ? WorldRuleViolation.TestimonyUnavailable : WorldRuleViolation.ActorDead));
            Assert.That(Count(Player, Hearsay), Is.Zero);
        }

        [Test] public void Neighbour_StillTells_AfterTheResidentDied()
        {
            RunTo(GameTime.At(1, 7, 34));
            Execute(Loop.Termination.DebugKill(Resident));
            Assert.That(Ask(Resident, false).Violation, Is.EqualTo(WorldRuleViolation.ActorDead));
            Ask(Passerby);
            Report();
            HandIn(Note);
            HandIn(Log);
            Assert.That(Assessment.Outcome, Is.EqualTo(CaseOutcome.Proven));
            SessionSnapshots.Restore(Snapshot(), _session.Definition, _codec).Dispose();
        }

        [Test] public void Hearsay_IsTheNeighboursStatement_HeardWithinReach()
        {
            RunTo(Noon);
            MoveTo(new WorldPosition(1.2f, 0, -27.4f));
            Assert.That(Execute(Loop.Investigation.Talk(Passerby), false).Violation, Is.EqualTo(WorldRuleViolation.InvestigationOutOfReach));
            Ask(Passerby);
            var heard = Known(Player).Single(v => v.Key == Hearsay);
            Assert.That((heard.Speaker, heard.Value, heard.Verification), Is.EqualTo((Passerby, TestMysteryContent.HearsayText, KnowledgeVerification.Reported)));
            Assert.That(Count(Player, Testimony), Is.Zero, "The resident's own words were not heard.");
            Ask(Passerby);
            Assert.That(Count(Player, Hearsay), Is.EqualTo(1));
            Assert.That(Loop.Investigation.HearsayName(Hearsay), Is.EqualTo(TestMysteryContent.PasserbyName));
            Assert.That(Loop.Investigation.HearsayName(Testimony), Is.Null);
            Assert.That(PlayerHudReader.HearsayLabel(TestMysteryContent.PasserbyName), Is.EqualTo("테스트 행인에게 전해 들음 · 직접 들은 말 아님"));
            Assert.That(TestMysteryContent.HearsayText, Does.StartWith("테스트"));
        }

        // ---- the judgement ----

        [Test] public void AfterNoon_WithoutAnyAbility_HearsayAndTwoSources_ProveTheCase()
        {
            RunTo(Noon);
            Ask(Passerby);
            var hud = new PlayerHudReader(Loop, _items, new Application.Abilities.TelekinesisService(Loop.Simulation, _registry));
            Assert.That(hud.AssessorHint(Investigator, 1), Is.EqualTo("[E] 전해 들은 말 알리기"));
            Report();
            Assert.That((Assessment.Outcome, Assessment.Sources), Is.EqualTo((CaseOutcome.Insufficient, 0)), "Hearsay is no source.");
            var told = Known(Investigator).Single(v => v.Key == Hearsay);
            Assert.That(told.Speaker, Is.EqualTo(Passerby), "The investigator knows it came from the neighbour.");
            HandIn(Note);
            Assert.That((Assessment.Outcome, Assessment.Sources), Is.EqualTo((CaseOutcome.Insufficient, 1)));
            HandIn(Log);
            Assert.That((Assessment.Outcome, Assessment.Sources), Is.EqualTo((CaseOutcome.Proven, 2)));
            Assert.That(Count(Player, TestMysteryContent.VerdictKey), Is.EqualTo(1));
            Assert.That(World.Activations.GetUseCount(Player, World.Abilities.Selected), Is.Zero);
        }

        [Test] public void Hearsay_ThatThePlayerDidNotHear_CannotBeReported()
        {
            RunTo(Noon);
            MoveTo(AtInvestigator);
            Assert.That(Loop.Investigation.CanReport, Is.False);
            Assert.That(Execute(Loop.Investigation.Report(), false).Violation, Is.EqualTo(WorldRuleViolation.NoStatementToReport));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void HeardFromBoth_TheResidentsOwnWordsAreReported_AndOnlyOnce(bool residentFirst)
        {
            RunTo(GameTime.At(1, 7, 34));
            Ask(residentFirst ? Resident : Passerby);
            Ask(residentFirst ? Passerby : Resident);
            Assert.That(Loop.Investigation.ReportsHearsay, Is.False);
            Report();
            Assert.That((Count(Investigator, Testimony), Count(Investigator, Hearsay)), Is.EqualTo((1, 0)));
            Assert.That(Loop.Investigation.CanReport, Is.False);
            Assert.That(Execute(Loop.Investigation.Report(), false).Violation, Is.EqualTo(WorldRuleViolation.StatementAlreadyReported));
        }

        [Test] public void ReportedHearsay_IsNotReportedAgain_AsTheResidentsOwnWords()
        {
            RunTo(GameTime.At(1, 7, 34));
            Ask(Passerby);
            Report();
            Ask(Resident);
            Assert.That(Loop.Investigation.CanReport, Is.False);
            MoveTo(AtInvestigator);
            Assert.That(Execute(Loop.Investigation.Report(), false).Violation, Is.EqualTo(WorldRuleViolation.StatementAlreadyReported));
            Assert.That(World.Investigation.Submissions.Count, Is.EqualTo(1));
        }

        // ---- the board, loops and saves ----

        [Test] public void Board_CallsTheTestimonyAndItsHearsay_TheSameInformation_ButNotOtherStatements()
        {
            RunTo(GameTime.At(1, 7, 34));
            Ask(Resident);
            Ask(Passerby);
            MoveTo(new WorldPosition(1.8f, 0, -26f));
            Execute(Loop.Investigation.Read(Note));
            Settle();
            using var journal = _session.OpenJournal(Player);
            NotebookInformation Find(KnowledgeKey key) => journal.Current.Single(i => i.Source.Key == key);
            Assert.That(journal.TryCompare(new[] { Find(Hearsay), Find(Testimony) }, out var both), Is.True);
            Assert.That(both.Notices.Select(n => n.Relation), Is.EqualTo(new[] { BoardRelation.SameInformation }));
            Assert.That(both.Cards.Select(c => c.SpeakerName), Is.EqualTo(new[] { TestMysteryContent.PasserbyName, TestMysteryContent.ResidentName }));
            Assert.That(journal.TryCompare(new[] { Find(Hearsay), Find(TestMysteryContent.NoteKey) }, out var other), Is.True);
            Assert.That(other.Notices, Is.Empty);
        }

        [Test] public void NextLoop_KeepsOnlyTheMemory_AndTheNeighbourKnowsNothingAgain()
        {
            RunTo(Noon);
            Ask(Passerby);
            Execute(Loop.Termination.Restart(Player));
            Assert.That(_session.AdvanceToNextLoop().Succeeded, Is.True);
            Attach(_session);
            Assert.That(World.Investigation.Relays, Is.Empty);
            Assert.That(Known(Passerby).Select(v => v.Key), Has.No.Member(Testimony));
            using (var journal = _session.OpenJournal(Player))
                Assert.That(journal.Past.Select(p => p.Source.Key), Has.Member(Hearsay));
            MoveTo(AtInvestigator);
            Assert.That(Execute(Loop.Investigation.Report(), false).Violation, Is.EqualTo(WorldRuleViolation.NoStatementToReport));
            SessionSnapshots.Restore(Snapshot(), _session.Definition, _codec).Dispose();
        }

        [Test] public void FileRoundTrip_KeepsTheRelay_AndTheCaseGoesOn()
        {
            RunTo(Noon);
            Ask(Passerby);
            Settle();
            var before = SaveJson.ToBytes(WorldSnapshot.Capture(World, _codec));
            var store = new FileSessionSaveStore(_folder, _session.Id);
            Assert.That(new SessionSaveService(store, _codec).Save(_session, SaveReasons.Manual).IsSaved, Is.True);
            var load = SessionSaveService.Load(store, _session.Definition, _codec);
            Assert.That(load.Succeeded, Is.True, load.ToString());
            Attach(load.Session);
            Assert.That(SaveJson.ToBytes(WorldSnapshot.Capture(World, _codec)), Is.EqualTo(before));
            Report();
            HandIn(Note);
            HandIn(Log);
            Assert.That(Assessment.Outcome, Is.EqualTo(CaseOutcome.Proven));
        }

        [Test] public void SaveBeforeTheTelling_IsToldAfterLoading_AtTheSameTime()
        {
            RunTo(GameTime.At(1, 7, 32));
            Attach(SessionSnapshots.Restore(Snapshot(), _session.Definition, _codec));
            RunTo(GameTime.At(1, 7, 34));
            Assert.That(World.Investigation.Relays.Single().At, Is.EqualTo(Told));
        }

        private static IEnumerable<TestCaseData> Tampered()
        {
            TestCaseData Make(string name, Action<WorldSnapshotData> change) => new TestCaseData(change).SetName("Hearsay_Snapshot_IsRefused_When_" + name);
            InvestigationRelayData Relay(WorldSnapshotData w) => w.Investigation.Relays.Single();
            ClaimData Claim(WorldSnapshotData w, KnowledgeKey key) => w.KnowledgeSources.Claims.Single(c => c.Key == key.Value);
            KnowledgeRecordData Learned(WorldSnapshotData w) => w.Knowledge.Records.Single(k => k.Owner == Passerby.Value && k.ClaimId == Claim(w, Testimony).Id);
            void MoveRelay(WorldSnapshotData w, long at)
            {
                Relay(w).At = at; Learned(w).AcquiredTime = at;
                var claim = Claim(w, Testimony); claim.AssertedAt = at;
                w.Knowledge.Records.Single(k => k.Owner == Resident.Value && k.ClaimId == claim.Id).AcquiredTime = at;
            }

            yield return Make("RelaysAreMissing", w => w.Investigation.Relays = null);
            yield return Make("TheRelayIsDropped", w => w.Investigation.Relays = new InvestigationRelayData[0]);
            yield return Make("TheRelayIsListedTwice", w => w.Investigation.Relays = new[] { Relay(w), Relay(w) });
            yield return Make("TheRelayAndItsKnowledgeAreDropped", w =>
            {
                w.Investigation.Relays = new InvestigationRelayData[0];
                var learned = Learned(w);
                w.Knowledge.Records = w.Knowledge.Records.Where(k => k != learned).ToArray();
            });
            yield return Make("TheTimeDiffersFromTheReceipt", w => Relay(w).At += 1);
            yield return Make("AnotherPersonSaidIt", w => Relay(w).Speaker = TestShopContent.Keeper.Value);
            yield return Make("AnotherPersonHeardIt", w => Relay(w).Listener = TestShopContent.Keeper.Value);
            yield return Make("TheNeighbourWasNotTold", w => { var learned = Learned(w); w.Knowledge.Records = w.Knowledge.Records.Where(k => k != learned).ToArray(); });
            yield return Make("ItWasToldInWriting", w => Learned(w).Channel = (int)KnowledgeChannel.Document);
            yield return Make("ItWasToldBeforeItsTime", w => MoveRelay(w, GameTime.At(1, 7, 32).Milliseconds));
            yield return Make("TheNeighbourRepeatedItBeforeBeingTold", w =>
            {
                var early = Told.Milliseconds - 1;
                var claim = Claim(w, Hearsay); claim.AssertedAt = early;
                w.Knowledge.Records.Single(k => k.Owner == Passerby.Value && k.ClaimId == claim.Id).AcquiredTime = early;
            });
        }

        [TestCaseSource(nameof(Tampered))]
        public void TamperedSnapshot_IsRefused(Action<WorldSnapshotData> change)
        {
            RunTo(GameTime.At(1, 7, 34));
            Ask(Passerby);
            SessionSnapshots.Restore(Snapshot(), _session.Definition, _codec).Dispose();
            var data = Snapshot();
            change(data.ActiveLoop.World);
            Assert.That(Failure(() => SessionSnapshots.Restore(data, _session.Definition, _codec)), Is.Not.Null);
        }

        [Test] public void Snapshot_WithATestimonyGivenAfterNoon_IsRefused()
        {
            RunTo(GameTime.At(1, 7, 32));
            Execute(Loop.Termination.DebugKill(Passerby));
            RunTo(new GameTime(Noon.Milliseconds - 1000));
            Ask(Resident);
            RunTo(new GameTime(Noon.Milliseconds + 60_000));
            MoveTo(AtInvestigator); // Something is recorded after noon, so only the testimony itself is wrong.
            SessionSnapshots.Restore(Snapshot(), _session.Definition, _codec).Dispose();
            var data = Snapshot();
            var world = data.ActiveLoop.World;
            var claim = world.KnowledgeSources.Claims.Single(c => c.Key == Testimony.Value);
            claim.AssertedAt = Noon.Milliseconds;
            foreach (var k in world.Knowledge.Records.Where(k => k.ClaimId == claim.Id)) k.AcquiredTime = Noon.Milliseconds;
            var error = Failure(() => SessionSnapshots.Restore(data, _session.Definition, _codec));
            Assert.That(error, Is.Not.Null);
            Assert.That(error.ToString(), Does.Contain("could not have been given"));
        }

        // ---- definitions ----

        [Test] public void Definitions_RefuseHearsayThatCannotBeTold()
        {
            TestimonyDefinition Own(GameTime? until = null) => new TestimonyDefinition(Resident, Testimony, "x", KnowledgeTemporalScope.CurrentLoop, 0, GameTime.At(1, 8, 0), until);
            TestimonyDefinition Repeats(EntityId npc, EntityId from, int hour = 9, long occurrence = 0, string key = "Test.Hearsay") =>
                new TestimonyDefinition(npc, new KnowledgeKey(key), "x", KnowledgeTemporalScope.CurrentLoop, occurrence, GameTime.At(1, hour, 0), heardFrom: from);
            InvestigationDefinition Define(params TestimonyDefinition[] testimonies) => new InvestigationDefinition(null, testimonies, null);
            Assert.That(Failure(() => Define(Own(), Repeats(Passerby, Resident))), Is.Null);
            Assert.That(Failure(() => Own(GameTime.At(1, 8, 0))), Is.InstanceOf<ArgumentException>(), "never available");
            Assert.That(Failure(() => Repeats(Passerby, Passerby)), Is.InstanceOf<ArgumentException>(), "from itself");
            Assert.That(Failure(() => Define(Repeats(Passerby, Resident))), Is.InstanceOf<ArgumentException>(), "nobody said it");
            Assert.That(Failure(() => Define(Own(), Repeats(Passerby, Resident, 7))), Is.InstanceOf<ArgumentException>(), "before it is available");
            Assert.That(Failure(() => Define(Own(GameTime.At(1, 9, 0)), Repeats(Passerby, Resident))), Is.InstanceOf<ArgumentException>(), "after it ended");
            Assert.That(Failure(() => Define(Own(), Repeats(Passerby, Resident, occurrence: 1))), Is.InstanceOf<ArgumentException>(), "about another time");
            Assert.That(Failure(() => Define(Own(), Repeats(Passerby, Resident), Repeats(TestShopContent.Keeper, Passerby, key: "Test.Third"))), Is.InstanceOf<ArgumentException>(), "hearsay of hearsay");
        }
    }
}
