using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Application.Entities;
using PastFuture.Application.Knowledge;
using PastFuture.Application.Loops;
using PastFuture.Application.Persistence;
using PastFuture.Application.Player;
using PastFuture.Application.Prediction;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Investigation;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.Investigation
{
    // ADR-621. Shared Unity/headless source, no Handover ID. The board compares sources and times; it never judges.
    public sealed class InvestigationBoardTests
    {
        private static readonly EntityId Player = MainScenarioContent.Protagonist;
        private static readonly EntityId Resident = TestMysteryContent.Resident;
        private static readonly GameTime AtBench = GameTime.At(1, 7, 15);
        private static readonly GameTime BackHome = GameTime.At(1, 7, 32);
        private static readonly KnowledgeKey OwnKey = new KnowledgeKey("Test.Board.Own");

        private readonly ScheduledEventPayloadCodecs _codec = ScheduledEventPayloadCodecs.CreateDefault();
        private readonly List<IDisposable> _owned = new List<IDisposable>();
        private EntityPresentationRegistry _registry;
        private EntityBinding _player;
        private SessionRuntime _session;
        private LoopRuntime Loop => _session.ActiveLoop;

        private sealed class View : IEntityPresentation
        {
            public EntityId EntityId => Player;
            public string DebugName => "Board player";
        }

        [SetUp]
        public void SetUp()
        {
            _session = SessionRuntime.CreateNew(MainScenarioContent.CreateSessionDefinition());
            _owned.Add(_session);
            _session.StartFirstLoop();
            Bind();
        }

        [TearDown]
        public void TearDown()
        {
            for (var i = _owned.Count - 1; i >= 0; i--) _owned[i].Dispose();
            _owned.Clear();
        }

        private void Bind()
        {
            _registry = new EntityPresentationRegistry();
            Assert.That(_registry.TryBind(Player, new View(), out _player), Is.EqualTo(BindResult.Bound));
            Loop.Simulation.SetTimeScale(1);
        }

        private void Execute(CommandSubmission command)
        {
            Assert.That(command.IsAccepted, Is.True, command.ToString());
            Loop.Simulation.Tick(0);
            Assert.That(Loop.Simulation.TryGetReceipt(command.Id, out var receipt) && receipt.IsCompleted, Is.True, receipt?.ToString());
        }

        /// <summary>105, the monitor, leaves no knowledge of its own.</summary>
        private void Choose(long item = 105)
        {
            Execute(Loop.Abilities.Select(Player, new EntityId(item)));
            for (var i = 0; i < 4; i++) Loop.Simulation.Tick(0);
        }

        private void MoveTo(WorldPosition position)
        {
            var poses = Loop.PlayerPoses;
            Execute(poses.Observe(new PlayerPoseObservation(poses.Context, _player, poses.IssueSequence(), PlayerPose.At(position)), _registry));
        }

        private void RunTo(GameTime time)
        {
            while (Loop.Simulation.Now < time) Loop.Simulation.Tick(Math.Min((time.Milliseconds - Loop.Simulation.Now.Milliseconds) / 1000.0, 30));
        }

        private static WorldPosition Near(WorldPosition place) => new WorldPosition(place.X - 1, 0.05f, place.Z);

        private void Read(EntityId document, WorldPosition place) { MoveTo(Near(place)); Execute(Loop.Investigation.Read(document)); }
        private void ReadNote() => Read(TestMysteryContent.Note, TestMysteryContent.NotePosition);
        private void ReadLog() => Read(TestMysteryContent.Log, TestMysteryContent.LogPosition);
        private void Hear() { RunTo(BackHome); MoveTo(Near(TestMysteryContent.Home)); Execute(Loop.Investigation.Talk(Resident)); }

        private void NextLoop()
        {
            Execute(Loop.Termination.Restart(Player));
            Assert.That(_session.AdvanceToNextLoop().Succeeded, Is.True);
            Bind();
        }

        private JournalWorkspace Open()
        {
            for (var i = 0; i < 10 && !_session.IsAtSafePoint; i++) Loop.Simulation.Tick(0);
            var journal = _session.OpenJournal(Player);
            _owned.Add(journal);
            return journal;
        }

        private static NotebookInformation Find(IEnumerable<NotebookInformation> list, KnowledgeKey key) => list.Single(i => i.Source.Key == key);

        private static InvestigationBoard Compare(JournalWorkspace journal, params NotebookInformation[] cards)
        {
            Assert.That(journal.TryCompare(cards, out var board), Is.True);
            return board;
        }

        private static string[] Notices(InvestigationBoard board) =>
            board.Notices.Select(n => n.Relation + ":" + string.Join(",", n.Cards)).ToArray();

        private byte[] SessionBytes() => SaveJson.ToBytes(SessionSnapshots.Capture(_session, _codec));

        // ---- what a card shows ----

        [Test]
        public void Cards_KeepTheChosenOrder_AndShowWhoStatedEachAndWhen()
        {
            Choose();
            ReadNote();
            ReadLog();
            Hear();
            using var journal = Open();
            var board = Compare(journal, Find(journal.Current, TestMysteryContent.TestimonyKey), Find(journal.Current, TestMysteryContent.LogKey),
                Find(journal.Current, TestMysteryContent.NoteKey));

            Assert.That(board.Cards.Select(c => c.Source.Value),
                Is.EqualTo(new[] { TestMysteryContent.TestimonyText, TestMysteryContent.LogText, TestMysteryContent.NoteText }));
            Assert.That(board.Cards.Select(c => c.SpeakerName),
                Is.EqualTo(new[] { TestMysteryContent.ResidentName, TestShopContent.KeeperName, TestMysteryContent.ResidentName }));
            Assert.That(board.Cards.Select(c => c.TimeKind),
                Is.EqualTo(new[] { BoardTimeKind.Stated, BoardTimeKind.BeforeLoop, BoardTimeKind.BeforeLoop }));
            Assert.That(board.Cards[0].Time, Is.EqualTo(GameTime.At(1, 7, 10)));
            Assert.That(board.Cards.Any(c => c.IsOwn || c.IsPastLoop || c.IsPrediction), Is.False);
        }

        [Test]
        public void TheSightingIsTheOwners_WithItsRecordedTime()
        {
            Choose();
            RunTo(AtBench);
            MoveTo(Near(TestMysteryContent.BenchSpot));
            Loop.Simulation.Tick(1);
            using var journal = Open();
            var card = Compare(journal, Find(journal.Current, TestMysteryContent.SightingKey)).Cards.Single();
            Assert.That((card.IsOwn, card.SpeakerName, card.TimeKind), Is.EqualTo((true, (string)null, BoardTimeKind.Recorded)));
            Assert.That(card.Time.Milliseconds, Is.EqualTo(card.Source.OccurrenceTime));
        }

        [Test]
        public void AMemory_ShowsOnlyTheHour_AndAnOldMemoryNoTimeAtAll()
        {
            Choose(104);
            RunTo(BackHome);
            MoveTo(Near(TestMysteryContent.Home));
            Execute(Loop.MemoryReading.Read(Player, Resident));
            using var journal = Open();
            var board = Compare(journal, Find(journal.Current, TestMysteryContent.BookMemoryKey), Find(journal.Current, TestMysteryContent.HomeMemoryKey));
            Assert.That(board.Cards.Select(c => c.TimeKind), Is.EqualTo(new[] { BoardTimeKind.BeforeLoop, BoardTimeKind.AboutHour }));
            Assert.That(board.Cards[1].Time, Is.EqualTo(GameTime.At(1, 7, 0)));
            Assert.That(board.Cards.Select(c => c.SpeakerName), Is.All.EqualTo(TestMysteryContent.ResidentName));
        }

        [Test]
        public void AnAfterimage_ShowsOnlyTheHour()
        {
            Choose(103);
            RunTo(BackHome);
            MoveTo(Near(TestMysteryContent.BenchSpot));
            Execute(Loop.Retrocognition.Observe(Player));
            using var journal = Open();
            var card = Compare(journal, Find(journal.Current, TestMysteryContent.BenchAfterimageKey)).Cards.Single();
            Assert.That((card.IsOwn, card.TimeKind, card.Time), Is.EqualTo((true, BoardTimeKind.AboutHour, GameTime.At(1, 7, 0))));
        }

        [Test]
        public void ACctvRecord_ShowsItsExactTime()
        {
            Choose();
            RunTo(BackHome);
            MoveTo(new WorldPosition(0, 0.05f, -15f));
            Execute(Loop.Devices.Use(Player, TestDeviceContent.Camera));
            using var journal = Open();
            var card = Compare(journal, Find(journal.Current, TestDeviceContent.BenchRecordKey)).Cards.Single();
            Assert.That((card.TimeKind, card.Time), Is.EqualTo((BoardTimeKind.Recorded, new GameTime(card.Source.OccurrenceTime))));
            Assert.That((card.Time.Hour, card.Time.Minute), Is.EqualTo((7, 11)), "Not reduced to the hour.");
        }

        // ---- shared sources ----

        [Test]
        public void TwoStatementsOfOnePerson_AreMarked_AndDifferentPeopleAreNotCalledIndependent()
        {
            Choose();
            ReadNote();
            ReadLog();
            Hear();
            using var journal = Open();
            var note = Find(journal.Current, TestMysteryContent.NoteKey);
            var log = Find(journal.Current, TestMysteryContent.LogKey);
            var testimony = Find(journal.Current, TestMysteryContent.TestimonyKey);
            Assert.That(Notices(Compare(journal, note, log, testimony)), Is.EqualTo(new[] { "SamePerson:0,2" }));
            Assert.That(Notices(Compare(journal, log, testimony)), Is.Empty, "A contradiction or independence is never reported.");
        }

        [Test]
        public void TheSameNoteInTwoLoops_IsMarkedAsTheSameInformation_AndThePastOneAsPast()
        {
            Choose();
            ReadNote();
            NextLoop();
            Choose();
            ReadNote();
            using var journal = Open();
            var board = Compare(journal, Find(journal.Past, TestMysteryContent.NoteKey), Find(journal.Current, TestMysteryContent.NoteKey));
            Assert.That(board.Cards.Select(c => c.IsPastLoop), Is.EqualTo(new[] { true, false }));
            Assert.That(Notices(board), Is.EqualTo(new[] { "SamePerson:0,1", "SameInformation:0,1" }));
        }

        [Test]
        public void TheOwnersOwnInformation_IsNotMarkedAsOnePerson()
        {
            Choose();
            var agent = Loop.Knowledge.ForActor(Player);
            Execute(agent.Assert(OwnKey, "첫 추측", KnowledgeTemporalScope.CurrentLoop, 0));
            Execute(agent.Assert(new KnowledgeKey("Test.Board.Other"), "둘째 추측", KnowledgeTemporalScope.CurrentLoop, 0));
            using var journal = Open();
            Assert.That(Notices(Compare(journal, journal.Current.ToArray())), Is.Empty);
        }

        [Test]
        public void APrediction_StaysAPrediction_AndIsNotTheSameInformationAsTheRealSighting()
        {
            Choose(107);
            using var preview = new PrecognitionPreviewService(_session, _codec);
            preview.Process();
            RunTo(GameTime.At(1, 7, 2));
            MoveTo(new WorldPosition(0, 0.05f, -10));
            Execute(Loop.Precognition.Activate(Player));
            Assert.That(preview.Process(), Is.True);
            RunTo(AtBench);
            using var journal = Open();
            var predicted = journal.Predictions.Single().Fragments.Single();
            var seen = Find(journal.Current, TestMysteryContent.SightingKey);
            Assert.That((predicted.Source.Key, predicted.Source.Value), Is.EqualTo((seen.Source.Key, seen.Source.Value)), "Same words.");
            var board = Compare(journal, predicted, seen);
            Assert.That(board.Cards.Select(c => c.IsPrediction), Is.EqualTo(new[] { true, false }));
            Assert.That(board.Cards.Select(c => c.TimeKind), Is.EqualTo(new[] { BoardTimeKind.Predicted, BoardTimeKind.Recorded }));
            Assert.That(Notices(board), Is.Empty);
        }

        // ---- limits ----

        [Test]
        public void Compare_TakesOneToFourDifferentPiecesOfThisWorkspaceOnly()
        {
            Choose();
            var agent = Loop.Knowledge.ForActor(Player);
            for (var i = 0; i < 5; i++) Execute(agent.Assert(new KnowledgeKey("Test.Board." + i), "추측 " + i, KnowledgeTemporalScope.CurrentLoop, 0));
            NotebookInformation stale;
            using (var old = Open()) stale = old.Current[0];
            using var journal = Open();
            var all = journal.Current.ToArray();
            Assert.That(Compare(journal, all.Take(4).ToArray()).Cards.Count, Is.EqualTo(4));
            Assert.That(Compare(journal, all[0]).Cards.Count, Is.EqualTo(1));
            foreach (var (cards, reason) in new (NotebookInformation[], string)[]
            {
                (null, "null"), (Array.Empty<NotebookInformation>(), "empty"), (all, "five"), (new[] { all[0], null }, "null card"),
                (new[] { all[0], all[0] }, "twice"), (new[] { all[0], Find(journal.Current, all[0].Source.Key) }, "twice as another handle"), (new[] { stale }, "old workspace"),
            })
            {
                Assert.That(journal.TryCompare(cards, out var board), Is.False, reason);
                Assert.That(board, Is.Null, reason);
            }

            journal.Dispose();
            Assert.That(journal.TryCompare(new[] { all[0] }, out _), Is.False, "closed");
        }

        [Test]
        public void ADeletedPrediction_CanNoLongerBeCompared()
        {
            Choose(107);
            using var preview = new PrecognitionPreviewService(_session, _codec);
            preview.Process();
            RunTo(GameTime.At(1, 7, 2));
            MoveTo(new WorldPosition(0, 0.05f, -10));
            Execute(Loop.Precognition.Activate(Player));
            Assert.That(preview.Process(), Is.True);
            using var journal = Open();
            var fragment = journal.Predictions.Single().Fragments.Single();
            Assert.That(journal.DeletePrediction(journal.Predictions.Single()), Is.EqualTo(JournalEditOutcome.Applied));
            Assert.That(journal.TryCompare(new[] { fragment }, out _), Is.False);
        }

        [Test]
        public void Compare_ChangesNothing_AndItsCardsCanBecomeAHypothesis()
        {
            Choose();
            ReadNote();
            Hear();
            using var journal = Open();
            var before = SessionBytes();
            var cards = new[] { Find(journal.Current, TestMysteryContent.NoteKey), Find(journal.Current, TestMysteryContent.TestimonyKey) };
            var board = Compare(journal, cards);
            Assert.That(SessionBytes(), Is.EqualTo(before));

            var made = journal.Apply(journal.CreateHypothesis("", "둘이 어긋난다", cards, HypothesisStatus.Considering));
            Assert.That(made.Succeeded, Is.True);
            Assert.That(made.Entry.Links, Is.EqualTo(board.Cards.Select(c => c.Source)));
        }

        // ---- names ----

        [Test]
        public void Names_AreAuthoredForEverySourceOfTheTestCase_AndAnUnknownPersonHasNone()
        {
            var definition = TestMysteryContent.CreateInvestigation();
            foreach (var person in definition.Documents.Select(d => d.Author).Concat(definition.Testimonies.Select(t => t.Npc)).Append(definition.Case.Assessor))
                Assert.That(definition.FindPersonName(person), Does.StartWith("테스트"), person.ToString());
            Assert.That(definition.FindPersonName(Player), Is.Null);
            Assert.That(definition.FindPersonName(EntityId.None), Is.Null);
        }

        [Test]
        public void Names_MustBelongToAPersonAndNotBeEmpty()
        {
            Assert.That(Failure(() => WithName(EntityId.None, "이름")), Is.InstanceOf<ArgumentException>());
            Assert.That(Failure(() => WithName(Resident, "")), Is.InstanceOf<ArgumentException>());
            Assert.That(WithName(Resident, "이름").FindPersonName(Resident), Is.EqualTo("이름"));
        }

        private static Exception Failure(Action action) { try { action(); return null; } catch (Exception e) { return e; } }

        private static InvestigationDefinition WithName(EntityId person, string name) =>
            new InvestigationDefinition(null, null, null, personNames: new Dictionary<EntityId, string> { [person] = name });
    }
}
