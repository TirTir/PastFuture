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
using PastFuture.Application.Prediction;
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
    // ADR-605. Handover ID 없음 (16-10 투자 계약의 축소 사례; E_001~035·M_001~007 계약은 NotRun). Shared Unity/headless source.
    public sealed class TestMysteryTests
    {
        private static readonly EntityId Player = MainScenarioContent.Protagonist;
        private static readonly EntityId Resident = TestMysteryContent.Resident;
        private static readonly EntityId Note = TestMysteryContent.Note;
        private static readonly EntityId Book = new EntityId(104);
        private static readonly WorldPosition InRoom = new WorldPosition(0, 0.05f, -0.6f);
        private static readonly WorldPosition InLane = new WorldPosition(0, 0, -10f);
        private static readonly WorldPosition NearNote = new WorldPosition(1.8f, 0, -26f);
        private static readonly WorldPosition NearHome = new WorldPosition(0.5f, 0, -32f);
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
            _folder = Path.Combine(Path.GetTempPath(), "PastFutureMystery", Guid.NewGuid().ToString("N"));
            _session = Start();
        }

        [TearDown] public void TearDown()
        {
            foreach (var session in _sessions) session.Dispose();
            _sessions.Clear();
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        private SessionRuntime Start(bool choose = true)
        {
            var session = SessionRuntime.CreateNew(MainScenarioContent.CreateSessionDefinition());
            _sessions.Add(session);
            session.StartFirstLoop();
            Attach(session, choose);
            return session;
        }

        private void Attach(SessionRuntime session, bool choose = true)
        {
            _registry = new EntityPresentationRegistry();
            Assert.That(_registry.TryBind(Player, new View(Player), out _playerBinding), Is.EqualTo(BindResult.Bound));
            var loop = session.ActiveLoop;
            loop.Simulation.SetTimeScale(1);
            if (!choose || loop.World.Abilities.Status == Domain.Abilities.AbilitySelectionStatus.Completed) return;
            // AB_005 only makes the room light flicker (ADR-618), so no physical effect waits for a view.
            Execute(loop, loop.Abilities.Select(Player, new EntityId(105)));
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

        private static void RunTo(LoopRuntime loop, GameTime time)
        {
            var guard = 0;
            while (loop.Simulation.Now < time && !loop.Simulation.IsFinal)
            {
                loop.Simulation.Tick(Math.Min((time.Milliseconds - loop.Simulation.Now.Milliseconds) / 1000.0, 30));
                Assert.That(++guard, Is.LessThan(10000), "Clock did not advance.");
            }
        }

        private static void Settle(SessionRuntime session)
        {
            for (var i = 0; i < 10 && !session.IsAtSafePoint; i++) session.ActiveLoop.Simulation.Tick(0);
            Assert.That(session.IsAtSafePoint, Is.True);
        }

        private static IReadOnlyList<KnownClaimView> Known(LoopRuntime loop, EntityId actor) => loop.Knowledge.ForActor(actor).Reader.GetAll();
        private static IReadOnlyList<KnownClaimView> Mystery(LoopRuntime loop, EntityId actor) =>
            Known(loop, actor).Where(v => v.Key.Value.StartsWith("TestMystery.", StringComparison.Ordinal)).ToList();
        private static KnownClaimView KnownOne(LoopRuntime loop, KnowledgeKey key) => Known(loop, Player).Single(v => v.Key == key);
        private static Exception Failure(Action action) { try { action(); return null; } catch (Exception e) { return e; } }
        private byte[] WorldBytes(LoopRuntime loop = null) => SaveJson.ToBytes(WorldSnapshot.Capture((loop ?? Loop).World, _codec));

        private void Restart(SessionRuntime session = null)
        {
            var s = session ?? _session;
            Execute(s.ActiveLoop, s.ActiveLoop.Termination.Restart(Player));
            var advanced = s.AdvanceToNextLoop(); Assert.That(advanced.Succeeded, Is.True, advanced.ToString());
            Attach(s);
        }

        // ---- content and initial world ----

        [Test] public void Content_UsesTestIds_AndTheInitialWorldHoldsTheNoteButNobodyKnowsAnything()
        {
            _session = Start(choose: false);
            Assert.That(MainScenarioContent.Version, Is.EqualTo(new ContentVersion("PastFuture.Main", 36)));
            Assert.That(EntityIdRanges.Classify(Resident) == EntityIdRange.TestFixture && EntityIdRanges.Classify(Note) == EntityIdRange.TestFixture, Is.True);
            var definition = Loop.Definition.Investigation;
            Assert.That(definition.Documents.Where(d => d.EvidenceId.StartsWith("TEST_", StringComparison.Ordinal)).Select(d => d.EvidenceId), Is.EqualTo(new[] { "TEST_EV_001", "TEST_EV_002", "TEST_EV_003" }));
            foreach (var key in new[] { TestMysteryContent.NoteKey, TestMysteryContent.TestimonyKey, TestMysteryContent.SightingKey })
                Assert.That(key.Value, Does.StartWith("TestMystery."));
            Assert.That(InitialWorldBuilder.Validate(Loop.World, _session.Definition), Is.Empty);
            Assert.That(Loop.World.Items.TryGetPlacement(Note, out var placement) && placement.Kind == ItemPlacementKind.InWorld, Is.True);
            Assert.That(Loop.World.Items.TryGetMass(Note, out var mass) && mass.Grams == 10, Is.True);
            Assert.That(Loop.World.Items.TryGetSpatial(Note, out var spatial) && spatial.Pose.Position.Equals(TestMysteryContent.NotePosition), Is.True);
            Assert.That(Loop.World.Investigation.Documents.Count, Is.EqualTo(16), "Three test documents, the start room's four records (ADR-642), the foundation's two (ADR-650) and the first clues' two (ADR-651), and the five of the mountains (ADR-652).");
            Assert.That(Loop.World.Investigation.Testimonies.Count + Loop.World.Investigation.Sightings.Count, Is.Zero);
            Assert.That(Known(Loop, Player).Count, Is.Zero);
            Assert.That(Known(Loop, Resident).Count, Is.Zero, "Writing the note before the loop is a claim in the world, not knowledge.");
        }

        [Test] public void LoopDefinition_RejectsInvestigationsThatDoNotMatchItsActorsRoutinesOrItems()
        {
            var routine = TestMysteryContent.CreateRoutine();
            var abilities = MainScenarioContent.CreateAbilities();
            LoopDefinition Make(InvestigationDefinition investigation, EntityId[] actors, NpcRoutineDefinitionList npcs) =>
                new LoopDefinition("Test.Mystery.Invalid", Player, AbilitySelectionPolicy.ChooseOne, abilities, null, actors, npcs.Items,
                    investigation: investigation);
            var full = TestMysteryContent.CreateInvestigation();
            Assert.That(Failure(() => Make(full, new EntityId[0], new NpcRoutineDefinitionList())), Is.InstanceOf<ArgumentException>(), "author not an actor");
            Assert.That(Failure(() => Make(full, new[] { Resident }, new NpcRoutineDefinitionList())), Is.InstanceOf<ArgumentException>(), "testimony without routine");
            var badStep = new InvestigationDefinition(null, null, new[] { new SightingDefinition(Resident, 5, new KnowledgeKey("TestMystery.X"), "x", TestMysteryContent.SightingProfile) });
            Assert.That(Failure(() => Make(badStep, new[] { Resident }, new NpcRoutineDefinitionList(routine))), Is.InstanceOf<ArgumentException>(), "step out of range");
            var clash = new InvestigationDefinition(new[] { new DocumentDefinition("TEST_EV_X", "x", new EntityId(101), new ItemMass(5), Resident,
                new KnowledgeKey("TestMystery.Y"), "y", 0) }, null, null);
            Assert.That(Failure(() => Make(clash, new[] { Resident }, new NpcRoutineDefinitionList(routine))), Is.InstanceOf<ArgumentException>(), "document reuses a selection item");
            Assert.That(Failure(() => new TestimonyDefinition(Resident, new KnowledgeKey("TestMystery.Z"), "z", KnowledgeTemporalScope.Predictive, 0, GameTime.At(1, 8, 0))),
                Is.InstanceOf<ArgumentException>());
            Assert.That(Failure(() => new InvestigationDefinition(null, new[]
            {
                new TestimonyDefinition(Resident, new KnowledgeKey("TestMystery.A"), "a", KnowledgeTemporalScope.CurrentLoop, 0, GameTime.At(1, 8, 0)),
                new TestimonyDefinition(Resident, new KnowledgeKey("TestMystery.B"), "b", KnowledgeTemporalScope.CurrentLoop, 0, GameTime.At(1, 8, 0)),
            }, null)), Is.InstanceOf<ArgumentException>(), "one testimony per NPC");
        }

        private sealed class NpcRoutineDefinitionList
        {
            public NpcRoutineDefinitionList(params Domain.Npcs.NpcRoutineDefinition[] items) => Items = items;
            public Domain.Npcs.NpcRoutineDefinition[] Items { get; }
        }

        // ---- reading the note ----

        [Test] public void Read_WithinReach_TeachesTheNoteAsAReportedDocument_AndRereadingChangesNothing()
        {
            MoveTo(NearNote);
            Execute(Loop, Loop.Investigation.Read(Note));
            var view = KnownOne(Loop, TestMysteryContent.NoteKey);
            Assert.That(view.Value, Is.EqualTo(TestMysteryContent.NoteText));
            Assert.That(view.Verification, Is.EqualTo(KnowledgeVerification.Reported));
            Assert.That(view.Speaker, Is.EqualTo(Resident));
            Assert.That(view.Scope, Is.EqualTo(KnowledgeTemporalScope.Historical));
            Assert.That(Loop.World.Knowledge.GetKnowledgeOf(Player).Single().Channel, Is.EqualTo(KnowledgeChannel.Document));
            var revision = Loop.World.Revision;
            Execute(Loop, Loop.Investigation.Read(Note));
            Assert.That(Loop.World.Revision, Is.EqualTo(revision));
            Assert.That(Known(Loop, Player).Count, Is.EqualTo(1));
        }

        [Test] public void Read_OutOfReach_OrUnknownItem_IsRefusedAndTeachesNothing()
        {
            var far = Execute(Loop, Loop.Investigation.Read(Note), false);
            Assert.That(far.Violation, Is.EqualTo(WorldRuleViolation.InvestigationOutOfReach));
            var book = Execute(Loop, Loop.Investigation.Read(Book), false);
            Assert.That(book.Rejection, Is.EqualTo(CommandRejection.InvalidPayload));
            Assert.That(Known(Loop, Player).Count, Is.Zero);
        }

        [Test] public void Read_HeldNote_WorksAwayFromTheBench_AndTheNotebookShowsWhetherItIsHeld()
        {
            using (var journal = _session.OpenJournal(Player)) Assert.That(journal.Evidence.Count, Is.Zero, "Unread documents are never listed.");
            Assert.That(_registry.TryBind(Note, new View(Note), out var note), Is.EqualTo(BindResult.Bound));
            var items = new ItemInteractionService(Loop.Simulation, _registry);
            MoveTo(NearNote);
            var pick = items.PickUp(new PickUpItemRequest(Player, note, 1f)); Loop.Simulation.Tick(0);
            Assert.That(items.Refresh(pick).IsCompleted, Is.True);
            MoveTo(InLane);
            Execute(Loop, Loop.Investigation.Read(Note));
            using (var journal = _session.OpenJournal(Player))
            {
                var evidence = journal.Evidence.Single();
                Assert.That(evidence.Name, Is.EqualTo(TestMysteryContent.NoteName));
                Assert.That(evidence.Status, Is.EqualTo(NotebookEvidenceStatus.HeldNow));
            }
            var drop = items.Drop(new DropItemRequest(Player, Note)); Loop.Simulation.Tick(0);
            Assert.That(items.Refresh(drop).IsCompleted, Is.True);
            using (var journal = _session.OpenJournal(Player)) Assert.That(journal.Evidence.Single().Status, Is.EqualTo(NotebookEvidenceStatus.ReadNotHeld));
        }

        // ---- testimony ----

        [Test] public void Talk_BeforeTheResidentReturns_GetsNoAnswer_AfterwardsAReportedTestimonyOnce()
        {
            RunTo(Loop, GameTime.At(1, 7, 5));
            MoveTo(NearHome);
            var early = Execute(Loop, Loop.Investigation.Talk(Resident), false);
            Assert.That(early.Violation, Is.EqualTo(WorldRuleViolation.TestimonyUnavailable));
            Assert.That(Known(Loop, Player).Count, Is.Zero);

            RunTo(Loop, GameTime.At(1, 7, 32));
            MoveTo(NearHome);
            Execute(Loop, Loop.Investigation.Talk(Resident));
            var said = KnownOne(Loop, TestMysteryContent.TestimonyKey);
            Assert.That(said.Value, Is.EqualTo(TestMysteryContent.TestimonyText));
            Assert.That(said.Verification, Is.EqualTo(KnowledgeVerification.Reported), "Someone else's claim, heard face to face.");
            Assert.That(said.Speaker, Is.EqualTo(Resident));
            Assert.That(said.OccurrenceTime, Is.EqualTo(TestMysteryContent.LeavesHome.Milliseconds));
            var own = Mystery(Loop, Resident).Single();
            Assert.That(own.Key, Is.EqualTo(TestMysteryContent.TestimonyKey), "The resident knows only what it said.");
            Assert.That(own.Verification, Is.EqualTo(KnowledgeVerification.Unverified), "Its own assertion.");
            var claims = Loop.World.KnowledgeSources.NextClaimId; var revision = Loop.World.Revision;
            Execute(Loop, Loop.Investigation.Talk(Resident));
            Assert.That(Loop.World.KnowledgeSources.NextClaimId, Is.EqualTo(claims));
            Assert.That(Loop.World.Revision, Is.EqualTo(revision));
        }

        [Test] public void Talk_OutOfReach_DeadOrUnknownTarget_IsRefused()
        {
            RunTo(Loop, GameTime.At(1, 7, 32));
            MoveTo(InLane);
            Assert.That(Execute(Loop, Loop.Investigation.Talk(Resident), false).Violation, Is.EqualTo(WorldRuleViolation.InvestigationOutOfReach));
            Assert.That(Execute(Loop, Loop.Investigation.Talk(Book), false).Rejection, Is.EqualTo(CommandRejection.InvalidPayload));
            MoveTo(NearHome);
            Execute(Loop, Loop.Termination.DebugKill(Resident));
            Assert.That(Execute(Loop, Loop.Investigation.Talk(Resident), false).Violation, Is.EqualTo(WorldRuleViolation.ActorDead));
            Assert.That(Known(Loop, Player).Count, Is.Zero);
        }

        // ---- sighting ----

        [Test] public void Sighting_IsNotRecordedFromTheRoomBehindTheWall()
        {
            MoveTo(InRoom);
            RunTo(Loop, GameTime.At(1, 7, 35));
            Assert.That(Loop.World.Npcs.TryGet(Resident, out var npc) && npc.StepIndex == 1, Is.True, "The resident did its bench step.");
            Assert.That(Loop.World.Investigation.Sightings.Count, Is.Zero);
            Assert.That(Known(Loop, Player).Count, Is.Zero);
        }

        [Test] public void Sighting_InTheLane_IsOneDirectObservationAtTheActualTime()
        {
            MoveTo(InLane);
            RunTo(Loop, GameTime.At(1, 7, 10, 30));
            Assert.That(Loop.World.Investigation.Sightings.Count, Is.Zero, "Walking to the bench is not the sighted activity.");
            RunTo(Loop, GameTime.At(1, 7, 32)); // Before it talks to its neighbour (ADR-624).
            var seen = KnownOne(Loop, TestMysteryContent.SightingKey);
            Assert.That(seen.Verification, Is.EqualTo(KnowledgeVerification.DirectObservation));
            Assert.That(seen.Value, Is.EqualTo(TestMysteryContent.SightingText));
            Assert.That(seen.AcquiredAt, Is.GreaterThanOrEqualTo(GameTime.At(1, 7, 11)).And.LessThan(GameTime.At(1, 7, 12)));
            Assert.That(Loop.World.Investigation.Sightings.Count, Is.EqualTo(1));
            Assert.That(Mystery(Loop, Resident), Is.Empty, "Being seen teaches the resident nothing.");
        }

        [Test] public void Sighting_WhenThePlayerArrivesLate_HappensAtArrival_NotRetroactively()
        {
            MoveTo(InRoom);
            RunTo(Loop, GameTime.At(1, 7, 20));
            Assert.That(Loop.World.Investigation.Sightings.Count, Is.Zero);
            MoveTo(InLane);
            Loop.Simulation.Tick(1);
            var seen = KnownOne(Loop, TestMysteryContent.SightingKey);
            Assert.That(seen.AcquiredAt, Is.GreaterThanOrEqualTo(GameTime.At(1, 7, 20)));
        }

        // ---- the contradiction ----

        private SessionRuntime Play(bool read, bool see, bool talk)
        {
            var session = Start();
            var loop = session.ActiveLoop;
            // The note is read before the resident leaves home (07:10), so reading never implies seeing the bench.
            RunTo(loop, GameTime.At(1, 7, 5));
            if (read) { MoveTo(NearNote, session); Execute(loop, loop.Investigation.Read(Note)); }
            MoveTo(see ? InLane : InRoom, session);
            RunTo(loop, GameTime.At(1, 7, 32));
            if (talk) { MoveTo(NearHome, session); Execute(loop, loop.Investigation.Talk(Resident)); }
            RunTo(loop, GameTime.At(1, 7, 40));
            return session;
        }

        [TestCase(false, false, false)]
        [TestCase(true, false, false)]
        [TestCase(false, true, false)]
        [TestCase(false, false, true)]
        [TestCase(true, true, true)]
        public void Contradiction_EachSourceIsLearnedOnlyByItsOwnAction_AndNothingJudgesWhichIsTrue(bool read, bool see, bool talk)
        {
            var session = Play(read, see, talk);
            var loop = session.ActiveLoop;
            var keys = Known(loop, Player).Select(v => v.Key).ToList();
            Assert.That(keys.Contains(TestMysteryContent.NoteKey), Is.EqualTo(read));
            Assert.That(keys.Contains(TestMysteryContent.SightingKey), Is.EqualTo(see));
            Assert.That(keys.Contains(TestMysteryContent.TestimonyKey), Is.EqualTo(talk));
            Assert.That(keys.Count, Is.EqualTo((read ? 1 : 0) + (see ? 1 : 0) + (talk ? 1 : 0)), "No extra verdict, truth or hint key.");
            using var journal = session.OpenJournal(Player);
            Assert.That(journal.Current.Count, Is.EqualTo(keys.Count));
            Assert.That(journal.Current.All(i => i.Source.Key.Value.StartsWith("TestMystery.", StringComparison.Ordinal)), Is.True);
            if (read && see && talk)
            {
                var sources = journal.Current.ToDictionary(i => i.Source.Key, i => i.Source);
                Assert.That(sources[TestMysteryContent.SightingKey].Verification, Is.EqualTo(KnowledgeVerification.DirectObservation));
                Assert.That(sources[TestMysteryContent.NoteKey].Verification, Is.EqualTo(KnowledgeVerification.Reported));
                Assert.That(sources[TestMysteryContent.TestimonyKey].Verification, Is.EqualTo(KnowledgeVerification.Reported));
                Assert.That(sources[TestMysteryContent.SightingKey].Speaker, Is.EqualTo(Player));
                Assert.That(sources[TestMysteryContent.NoteKey].Scope, Is.EqualTo(KnowledgeTemporalScope.Historical));
            }
            // The world's actual routine is the same whatever the player learned.
            Assert.That(loop.World.Npcs.TryGet(Resident, out var npc) && npc.StepIndex == 1, Is.True);
        }

        // ---- loops ----

        [Test] public void Restart_KeepsWhatWasLearnedAsPastOnly_AndResetsTheNoteTestimonyAndSighting()
        {
            Assert.That(_registry.TryBind(Note, new View(Note), out var note), Is.EqualTo(BindResult.Bound));
            var items = new ItemInteractionService(Loop.Simulation, _registry);
            MoveTo(InLane);
            RunTo(Loop, GameTime.At(1, 7, 25));
            MoveTo(NearNote);
            var pick = items.PickUp(new PickUpItemRequest(Player, note, 1f)); Loop.Simulation.Tick(0);
            Assert.That(items.Refresh(pick).IsCompleted, Is.True);
            Execute(Loop, Loop.Investigation.Read(Note));
            RunTo(Loop, GameTime.At(1, 7, 32));
            MoveTo(NearHome); Execute(Loop, Loop.Investigation.Talk(Resident));
            Assert.That(Known(Loop, Player).Count, Is.EqualTo(3));

            Restart();
            Assert.That(Loop.Id.Sequence, Is.EqualTo(2));
            Assert.That(Known(Loop, Player).Count, Is.Zero, "Past knowledge is not current confirmation.");
            Assert.That(Mystery(Loop, Resident), Is.Empty, "The resident does not remember having said it.");
            var past = Loop.Knowledge.ForActor(Player).Past.GetAll();
            Assert.That(past.Select(v => v.Key), Is.EquivalentTo(new[] { TestMysteryContent.NoteKey, TestMysteryContent.SightingKey, TestMysteryContent.TestimonyKey }));
            Assert.That(Loop.World.Items.TryGetPlacement(Note, out var placement) && placement.Kind == ItemPlacementKind.InWorld, Is.True, "The actual note is back.");
            Assert.That(Loop.World.Investigation.Testimonies.Count + Loop.World.Investigation.Sightings.Count, Is.Zero);
            using var journal = _session.OpenJournal(Player);
            Assert.That(journal.Evidence.Single().Status, Is.EqualTo(NotebookEvidenceStatus.RememberedOnly));
        }

        // ---- save/load ----

        [Test] public void SaveLoad_BeforeAndAfterEachDiscovery_RestoresTheSameInvestigationAndContinuesTheSame()
        {
            var store = new FileSessionSaveStore(_folder, _session.Id); var saver = new SessionSaveService(store, _codec);
            MoveTo(InLane);
            // 07:08, not 07:09: that minute NPC_008 sets out (ADR-643), and a decision made at the clock's stop waits for the next heartbeat.
            RunTo(Loop, GameTime.At(1, 7, 8));
            Settle(_session);
            Assert.That(saver.Save(_session, SaveReasons.Manual).IsSaved, Is.True);
            RunTo(Loop, GameTime.At(1, 7, 25));
            MoveTo(NearNote); Execute(Loop, Loop.Investigation.Read(Note));
            RunTo(Loop, GameTime.At(1, 7, 32));
            MoveTo(NearHome); Execute(Loop, Loop.Investigation.Talk(Resident));
            Settle(_session);
            var after = WorldBytes();
            var load = SessionSaveService.Load(store, _session.Definition, _codec);
            Assert.That(load.Succeeded, Is.True, load.ToString());
            using (var restored = load.Session)
            {
                Assert.That(restored.ActiveLoop.World.Investigation.Sightings.Count, Is.Zero, "Saved before the sighting.");
                Attach(restored);
                MoveTo(InLane, restored);
                RunTo(restored.ActiveLoop, GameTime.At(1, 7, 25));
                Assert.That(KnownOne(restored.ActiveLoop, TestMysteryContent.SightingKey).AcquiredAt,
                    Is.EqualTo(KnownOne(Loop, TestMysteryContent.SightingKey).AcquiredAt), "Same rule, same moment after loading.");
            }

            Attach(_session);
            Assert.That(saver.Save(_session, SaveReasons.Manual).IsSaved, Is.True);
            var second = SessionSaveService.Load(store, _session.Definition, _codec);
            Assert.That(second.Succeeded, Is.True, second.ToString());
            using (var restored = second.Session)
            {
                Assert.That(WorldBytes(restored.ActiveLoop), Is.EqualTo(after));
                Assert.That(Known(restored.ActiveLoop, Player).Count, Is.EqualTo(3));
                Assert.That(restored.ActiveLoop.World.Investigation.Testimonies.Single().Npc, Is.EqualTo(Resident));
            }
        }

        [Test] public void Snapshot_RejectsAMissingOrInconsistentInvestigation()
        {
            MoveTo(InLane);
            RunTo(Loop, GameTime.At(1, 7, 32));
            MoveTo(NearHome); Execute(Loop, Loop.Investigation.Talk(Resident));
            var data = WorldSnapshot.Capture(Loop.World, _codec);
            Assert.That(WorldSnapshot.Validate(WorldSnapshot.Restore(SaveJson.FromBytes<WorldSnapshotData>(SaveJson.ToBytes(data)), _codec)), Is.Empty);

            var missing = SaveJson.FromBytes<WorldSnapshotData>(SaveJson.ToBytes(data)); missing.Investigation = null;
            Assert.That(Failure(() => WorldSnapshot.Restore(missing, _codec)), Is.InstanceOf<SnapshotException>());
            var swapped = SaveJson.FromBytes<WorldSnapshotData>(SaveJson.ToBytes(data));
            swapped.Investigation.Testimonies[0].Claim = swapped.Investigation.Documents.Single(d => d.Item == Note.Value).Claim;
            Assert.That(Failure(() => WorldSnapshot.Restore(swapped, _codec)), Is.InstanceOf<SnapshotException>());
            var fakeSighting = SaveJson.FromBytes<WorldSnapshotData>(SaveJson.ToBytes(data));
            fakeSighting.Investigation.Sightings = new[] { new InvestigationSightingData { Npc = Resident.Value, Step = 0, Observation = 1, Claim = fakeSighting.Investigation.Sightings[0].Claim } };
            Assert.That(Failure(() => WorldSnapshot.Restore(fakeSighting, _codec)), Is.InstanceOf<SnapshotException>());
            // The protagonist's Reported testimony needs the testimony record: without it, it is hearsay from nowhere.
            var noRecord = SaveJson.FromBytes<WorldSnapshotData>(SaveJson.ToBytes(data));
            noRecord.Investigation.Testimonies = new InvestigationTestimonyData[0];
            Assert.That(Failure(() => WorldSnapshot.Restore(noRecord, _codec)), Is.InstanceOf<SnapshotException>());
            var otherEvidence = SaveJson.FromBytes<WorldSnapshotData>(SaveJson.ToBytes(data));
            otherEvidence.Investigation.Documents.Single(d => d.Item == Note.Value).EvidenceId = "TEST_EV_999";
            var world = WorldSnapshot.Restore(otherEvidence, _codec);
            Assert.That(Failure(() => new Application.Investigation.InvestigationService(new Application.Simulation.SimulationCoordinator(world, new GameClock()),
                Player, Loop.Definition.Investigation)), Is.InstanceOf<ArgumentException>(), "A saved document that is not the defined one is refused.");
        }

        [Test] public void PastKnowledge_ReportedWithoutAMessage_OnlyForSomeoneElsesRootClaimHeardOrRead()
        {
            var key = new KnowledgeKey("TestMystery.Persistent");
            var theirs = new ClaimRecord(1, key, "v", Resident, GameTime.Start, KnowledgeTemporalScope.CurrentLoop, 0, 0, 0, 1);
            var mine = new ClaimRecord(1, key, "v", Player, GameTime.Start, KnowledgeTemporalScope.CurrentLoop, 0, 0, 0, 1);
            PersistentClaimSnapshot Make(ClaimRecord claim, KnowledgeChannel channel) =>
                new PersistentClaimSnapshot(Player, new[] { claim }, null, GameTime.Start, channel, KnowledgeVerification.Reported);
            Assert.That(Make(theirs, KnowledgeChannel.Communication).Channel, Is.EqualTo(KnowledgeChannel.Communication));
            Assert.That(Make(theirs, KnowledgeChannel.Document).Channel, Is.EqualTo(KnowledgeChannel.Document));
            Assert.That(Failure(() => Make(mine, KnowledgeChannel.Document)), Is.InstanceOf<ArgumentException>(), "One's own claim is not reported.");
            Assert.That(Failure(() => Make(theirs, KnowledgeChannel.Observation)), Is.InstanceOf<ArgumentException>());
            Assert.That(Failure(() => Make(theirs, KnowledgeChannel.Ability)), Is.InstanceOf<ArgumentException>());
        }

        // ---- prediction ----

        [Test] public void Prediction_RunsTheSameRules_WithoutTouchingTheRealWorld()
        {
            MoveTo(InLane);
            RunTo(Loop, GameTime.At(1, 7, 5));
            Settle(_session);
            var before = WorldBytes();
            var result = new PredictionSandbox(_codec).Predict(_session, GameDuration.FromSeconds(600));
            Assert.That(result, Is.Not.Null);
            Assert.That(WorldBytes(), Is.EqualTo(before));
            Assert.That(Loop.World.Investigation.Sightings.Count, Is.Zero);
            Assert.That(Known(Loop, Player).Count, Is.Zero);
        }

        // ---- hypotheses (session v4) ----

        private SessionRuntime Discovered()
        {
            MoveTo(InLane);
            RunTo(Loop, GameTime.At(1, 7, 32));
            MoveTo(NearHome); Execute(Loop, Loop.Investigation.Talk(Resident));
            Settle(_session);
            return _session;
        }

        [Test] public void Hypothesis_LinksTwoToFourKnownPieces_KeepsThePlayersStatus_AndChangesNoWorldState()
        {
            Discovered();
            using var journal = _session.OpenJournal(Player);
            var before = WorldBytes();
            var links = journal.Current.ToList();
            Assert.That(links.Count, Is.EqualTo(2));
            var one = journal.Apply(journal.CreateHypothesis("", "한 개만", links.Take(1), HypothesisStatus.Considering));
            Assert.That(one.Outcome, Is.EqualTo(JournalEditOutcome.Invalid));
            var duplicate = journal.Apply(journal.CreateHypothesis("", "같은 것 두 번", new[] { links[0], links[0] }, HypothesisStatus.Considering));
            Assert.That(duplicate.Outcome, Is.EqualTo(JournalEditOutcome.Invalid));
            var created = journal.Apply(journal.CreateHypothesis("거짓말?", "봤는데 집에 있었다고 한다", links, HypothesisStatus.Supported));
            Assert.That(created.Succeeded, Is.True, created.Outcome.ToString());
            Assert.That(created.Entry.Kind, Is.EqualTo(JournalEntryKind.Hypothesis));
            Assert.That(created.Entry.Status, Is.EqualTo(HypothesisStatus.Supported));
            Assert.That(created.Entry.Links.Count, Is.EqualTo(2));
            var rejected = journal.Apply(journal.UpdateHypothesis(created.Entry.Id, created.Entry.Revision, "거짓말?", "다시 생각", HypothesisStatus.Rejected));
            Assert.That(rejected.Succeeded, Is.True);
            Assert.That(rejected.Entry.Links.Select(l => l.Key), Is.EqualTo(created.Entry.Links.Select(l => l.Key)), "Links stay as created.");
            Assert.That(journal.Apply(journal.Update(created.Entry.Id, rejected.Entry.Revision, "", "메모로 바꾸기")).Outcome, Is.EqualTo(JournalEditOutcome.Invalid));
            var memo = journal.Apply(journal.Create("", "메모"));
            Assert.That(journal.Apply(journal.UpdateHypothesis(memo.Entry.Id, memo.Entry.Revision, "", "가설로 바꾸기", HypothesisStatus.Supported)).Outcome,
                Is.EqualTo(JournalEditOutcome.Invalid));
            Assert.That(WorldBytes(), Is.EqualTo(before), "A hypothesis is not knowledge, a claim or evidence.");
            Assert.That(Known(Loop, Player).Count, Is.EqualTo(2));
        }

        [Test] public void Hypothesis_OtherWorkspaceOrUnknownLinks_AreStale()
        {
            Discovered();
            using var other = SessionRuntime.CreateNew(MainScenarioContent.CreateSessionDefinition());
            other.StartFirstLoop();
            using var mine = _session.OpenJournal(Player);
            using var theirs = other.OpenJournal(Player);
            var foreign = new[] { mine.Current[0], mine.Current[1] };
            Assert.That(theirs.Apply(theirs.CreateHypothesis("", "남의 정보", foreign, HypothesisStatus.Considering)).Outcome, Is.EqualTo(JournalEditOutcome.Stale));
        }

        [Test] public void Hypothesis_SurvivesRestartAndFileRoundTrip_WithPastLinksAndSessionV4()
        {
            Discovered();
            using (var journal = _session.OpenJournal(Player))
                Assert.That(journal.Apply(journal.CreateHypothesis("가설", "두 정보", journal.Current, HypothesisStatus.Considering)).Succeeded, Is.True);
            Restart();
            using (var journal = _session.OpenJournal(Player))
            {
                var entry = journal.Entries.Single();
                Assert.That(entry.Links.All(l => l.Loop.Sequence == 1), Is.True);
                Assert.That(journal.Past.Count, Is.EqualTo(2));
                Assert.That(journal.Apply(journal.CreateHypothesis("이전 기억", "과거 두 정보", journal.Past, HypothesisStatus.Rejected)).Succeeded, Is.True);
            }
            Settle(_session);
            var store = new FileSessionSaveStore(_folder, _session.Id);
            Assert.That(new SessionSaveService(store, _codec).Save(_session, SaveReasons.Manual).IsSaved, Is.True);
            var load = SessionSaveService.Load(store, _session.Definition, _codec);
            Assert.That(load.Succeeded, Is.True, load.ToString());
            using var restored = load.Session;
            Assert.That(restored.Journal.Entries.Count, Is.EqualTo(2));
            Assert.That(restored.Journal.Entries.All(e => e.Kind == JournalEntryKind.Hypothesis), Is.True);
            Assert.That(restored.Journal.Entries[1].Status, Is.EqualTo(HypothesisStatus.Rejected));
            var modules = SaveModules.Split(SessionSnapshots.Capture(restored, _codec));
            Assert.That(modules.Single(m => m.Module == "session").SchemaVersion, Is.EqualTo(6));
            Assert.That(modules.Single(m => m.Module == "world").SchemaVersion, Is.EqualTo(32));
        }

        [Test] public void Hypothesis_SnapshotWithAnUnacquiredLinkOrBadStatus_IsRejected()
        {
            Discovered();
            using (var journal = _session.OpenJournal(Player))
                Assert.That(journal.Apply(journal.CreateHypothesis("가설", "두 정보", journal.Current, HypothesisStatus.Considering)).Succeeded, Is.True);
            var data = SessionSnapshots.Capture(_session, _codec);
            var badLink = SaveJson.FromBytes<SessionSnapshotData>(SaveJson.ToBytes(data));
            badLink.Journal.Entries[0].Links[0].Value = "지어낸 정보";
            Assert.That(Failure(() => SessionSnapshots.Restore(badLink, _session.Definition, _codec)), Is.Not.Null);
            var badStatus = SaveJson.FromBytes<SessionSnapshotData>(SaveJson.ToBytes(data));
            badStatus.Journal.Entries[0].Status = 9;
            Assert.That(Failure(() => SessionSnapshots.Restore(badStatus, _session.Definition, _codec)), Is.Not.Null);
            var memoWithLinks = SaveJson.FromBytes<SessionSnapshotData>(SaveJson.ToBytes(data));
            memoWithLinks.Journal.Entries[0].Kind = (int)JournalEntryKind.Memo;
            Assert.That(Failure(() => SessionSnapshots.Restore(memoWithLinks, _session.Definition, _codec)), Is.Not.Null);
        }
    }
}
