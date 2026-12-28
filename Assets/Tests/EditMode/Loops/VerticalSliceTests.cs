using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Abilities;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Application.Entities;
using PastFuture.Application.Items;
using PastFuture.Application.Knowledge;
using PastFuture.Application.Loops;
using PastFuture.Application.Persistence;
using PastFuture.Application.Player;
using PastFuture.Domain.Commerce;
using PastFuture.Domain.Endings;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.Loops
{
    // ADR-608. Main content and real file generations. Physics and input run separately in PlayMode.
    public sealed class VerticalSliceTests
    {
        private static readonly EntityId Player = MainScenarioContent.Protagonist;
        private static readonly EntityId Note = TestMysteryContent.Note;
        private static readonly EntityId Product = TestShopContent.Product;
        private static readonly GameTime Accident = GameTime.At(2, 19, 0);
        private static readonly WorldPosition NearNote = new WorldPosition(2, 0, -25);
        private readonly ScheduledEventPayloadCodecs _codecs = ScheduledEventPayloadCodecs.CreateDefault();
        private string _folder;
        private SessionRuntime _session;
        private SessionSaveService _saves;
        private LoopRuntime Loop => _session.ActiveLoop;
        private EntityPresentationRegistry _views;
        private EntityBinding _player;

        private sealed class View : IEntityPresentation
        {
            public View(EntityId id) => EntityId = id;
            public EntityId EntityId { get; }
            public string DebugName => EntityId.ToString();
        }

        private sealed class UnavailableSecondLoop : ILoopWorldFactory
        {
            public RuntimeWorldState Build(SessionId session, LoopId loop, SessionDefinition definition)
            {
                if (loop.Sequence == 2) throw new InvalidOperationException("Test interruption after A");
                return InitialWorldBuilder.Build(session, loop, definition);
            }
        }

        [SetUp]
        public void Start()
        {
            _folder = Path.Combine(Path.GetTempPath(), "PastFutureSlice", Guid.NewGuid().ToString("N"));
            _session = SessionRuntime.CreateNew(PastFuture.Tests.EditMode.Endings.TestAccidentLoop.Create());
            _session.StartFirstLoop();
            _saves = new SessionSaveService(new FileSessionSaveStore(_folder, _session.Id), _codecs);
            Bind();
        }

        [TearDown]
        public void CleanUp()
        {
            _session?.Dispose();
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        private void Bind()
        {
            _views = new EntityPresentationRegistry();
            Assert.That(_views.TryBind(Player, new View(Player), out _player), Is.EqualTo(BindResult.Bound));
        }

        private void Execute(CommandSubmission submission)
        {
            Assert.That(submission.IsAccepted, Is.True, submission.ToString());
            Loop.Simulation.Tick(0);
            Assert.That(Loop.Simulation.TryGetReceipt(submission.Id, out var receipt), Is.True);
            Assert.That(receipt.IsCompleted, Is.True, receipt.ToString());
        }

        private void Choose()
        {
            Assert.That(Loop.Lifecycle, Is.EqualTo(LoopLifecycleState.AwaitingAbilitySelection));
            Assert.That(Loop.Simulation.Now, Is.EqualTo(LoopDefinition.StartTime));
            Loop.Simulation.SetTimeScale(1);
            Execute(Loop.Abilities.Select(Player, new EntityId(109)));
            Loop.Simulation.Tick(0);
            Assert.That(Loop.World.Abilities.Selected, Is.EqualTo(TelekinesisAbility.Id));
            Assert.That(Loop.Simulation.Clock.IsHeld, Is.False);
        }

        private void Move(WorldPosition position)
        {
            var poses = Loop.PlayerPoses;
            Execute(poses.Observe(new PlayerPoseObservation(poses.Context, _player, poses.IssueSequence(),
                PlayerPose.At(position)), _views));
        }

        private void PickUp(EntityId id)
        {
            Assert.That(_views.TryBind(id, new View(id), out var item), Is.EqualTo(BindResult.Bound));
            var items = new ItemInteractionService(Loop.Simulation, _views);
            var result = items.PickUp(new PickUpItemRequest(Player, item, 1f));
            Loop.Simulation.Tick(0);
            Assert.That(items.Refresh(result).IsCompleted, Is.True);
        }

        private void Until(GameTime time)
        {
            var clock = Loop.Simulation;
            Assert.That(clock.Clock.Scale, Is.EqualTo(1));
            for (var ticks = 0; clock.Now < time && !clock.IsFinal && ticks < 5000; ticks++)
                clock.Tick(Math.Min(60, (time.Milliseconds - clock.Now.Milliseconds) / 1000.0));
            Assert.That(clock.Now, Is.EqualTo(time), "Missed the requested boundary.");
        }

        private void Save()
        {
            var result = _saves.Save(_session, SaveReasons.Manual);
            Assert.That(result.IsSaved, Is.True, result.ToString());
        }

        private void Reload(ILoopWorldFactory factory = null)
        {
            var generation = _saves.CommittedGeneration;
            var store = new FileSessionSaveStore(_folder, _session.Id);
            var load = SessionSaveService.Load(store, PastFuture.Tests.EditMode.Endings.TestAccidentLoop.Create(), _codecs, factory);
            Assert.That(load.Succeeded, Is.True, load.ToString());
            _session.Dispose();
            _session = load.Session;
            _saves = SessionSaveService.Continue(store, _codecs, load);
            Bind();
            Assert.That(load.Read.Generation, Is.EqualTo(generation), "Must load the requested generation without fallback.");
        }

        private void Work(int day)
        {
            Until(GameTime.At(day, 7, 6));
            Move(TestShopContent.Workplace);
            Execute(Loop.Commerce.StartWork());
            Until(GameTime.At(day, 7, 17));
            Assert.That(Loop.Commerce.Work, Is.EqualTo(WorkStatus.Paid));
            Assert.That(Loop.Commerce.CanStartWork, Is.False);
        }

        private JournalSource[] Investigate()
        {
            Move(NearNote);
            Execute(Loop.Investigation.Read(Note));
            Until(GameTime.At(1, 7, 32));
            Move(new WorldPosition(0, 0, -32));
            Execute(Loop.Investigation.Talk(TestMysteryContent.Resident));
            using var journal = _session.OpenJournal(Player);
            var sources = journal.Current.Select(i => i.Source).ToArray();
            Assert.That(sources.Select(s => s.Key), Is.EquivalentTo(new[]
                { TestMysteryContent.NoteKey, TestMysteryContent.SightingKey, TestMysteryContent.TestimonyKey }));
            Assert.That(sources.Single(s => s.Key == TestMysteryContent.SightingKey).Verification,
                Is.EqualTo(KnowledgeVerification.DirectObservation));
            Assert.That(sources.Count(s => s.Verification == KnowledgeVerification.Reported), Is.EqualTo(2));
            var revision = Loop.World.Revision;
            var draft = journal.CreateHypothesis("Morning", "Compare the three sources.", journal.Current, HypothesisStatus.Considering);
            Assert.That(journal.Apply(draft).Succeeded, Is.True);
            Assert.That(Loop.World.Revision, Is.EqualTo(revision));
            return sources;
        }

        private void CheckHypothesis(JournalSource[] sources)
        {
            var entry = _session.Journal.Entries.Single();
            Assert.That(entry.CreatedLoop, Is.EqualTo(LoopId.First));
            Assert.That(entry.Kind, Is.EqualTo(JournalEntryKind.Hypothesis));
            Assert.That(entry.Status, Is.EqualTo(HypothesisStatus.Considering));
            Assert.That(entry.Body, Is.EqualTo("Compare the three sources."));
            Assert.That(entry.Links, Is.EqualTo(sources));
        }

        private void CheckNewLoop(JournalSource[] sources)
        {
            Assert.That(Loop.Id.Sequence, Is.EqualTo(2));
            Assert.That(Loop.World.PlayerPose.Current.Pose, Is.EqualTo(Loop.Definition.PlayerStart));
            Assert.That(Loop.Simulation.Clock.IsHeld, Is.True);
            Assert.That(Loop.Commerce.Balance, Is.EqualTo(1000));
            Assert.That(Loop.World.Commerce.Transactions, Is.Empty);
            Assert.That(Loop.Commerce.IsForSale(Product), Is.True);
            Assert.That(Loop.World.Items.GetHeldItems(Player), Is.Empty);
            Assert.That(Loop.World.Investigation.Testimonies, Is.Empty);
            Assert.That(Loop.World.Investigation.Sightings, Is.Empty);
            Assert.That(Loop.World.Endings.Records, Is.Empty);
            Assert.That(_session.Archive.Single().Death.Time, Is.EqualTo(Accident));
            Assert.That(_session.ExperiencedEndings.Single().Id, Is.EqualTo(TestEndings.AccidentDeath));
            using var journal = _session.OpenJournal(Player);
            Assert.That(journal.Current, Is.Empty);
            Assert.That(journal.Past.Select(i => i.Source), Is.EquivalentTo(sources));
            Assert.That(journal.Evidence.Single().Status, Is.EqualTo(NotebookEvidenceStatus.RememberedOnly));
            CheckHypothesis(sources);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void T_016_TwoLoops_ManualAndTransitionSavesKeepTheRightHistoryAndAssets(bool resumeFromA)
        {
            Choose();
            Work(1);
            Execute(Loop.Commerce.Buy(Product));
            PickUp(Product);
            var sources = Investigate();
            Save();
            Move(TestShopContent.Workplace);
            Reload(resumeFromA ? new UnavailableSecondLoop() : null);
            Assert.That(Loop.World.PlayerPose.Current.Pose.Position, Is.EqualTo(TestAccidentContent.Point));
            Assert.That(Loop.World.Items.GetHeldItems(Player).Single(), Is.EqualTo(Product));
            Assert.That(Loop.Commerce.Balance, Is.EqualTo(6000));
            Assert.That(Loop.Commerce.IsForSale(Product), Is.False);
            Assert.That(Loop.World.Commerce.Transactions.Select(e => e.Kind), Is.EqualTo(new[] { LedgerKind.Wage, LedgerKind.Purchase }));
            Assert.That(_session.AllEndings, Is.Empty);
            CheckHypothesis(sources);

            Until(Accident);
            Assert.That(Loop.IsTerminationRequested, Is.True);
            var transition = _saves.AdvanceToNextLoop(_session);
            Assert.That(_saves.LastEndedSave?.IsSaved, Is.True, _saves.LastEndedSave?.ToString());
            Assert.That(_saves.LastEndedSave.Commit.Generation, Is.EqualTo(2));
            if (resumeFromA)
            {
                Assert.That(transition.Succeeded, Is.False);
                Assert.That(_saves.LastStartedSave, Is.Null);
                var pending = _session.PendingTransition;
                Reload();
                Assert.That(_session.IsLoopEnding, Is.True);
                Assert.That(_session.PendingTransition.TransitionId, Is.EqualTo(pending.TransitionId));
                Assert.That(_session.PendingTransition.TargetLoop.Sequence, Is.EqualTo(2));
                Assert.That(_session.Archive, Is.Empty);
                Assert.That(_session.ExperiencedEndings, Is.Empty);
                Assert.That(_session.AllEndings.Single().Id, Is.EqualTo(TestEndings.AccidentDeath));
                CheckHypothesis(sources);
                transition = _saves.AdvanceToNextLoop(_session);
                Assert.That(_saves.LastEndedSave, Is.Null, "Resuming A must not write A twice.");
            }
            Assert.That(transition.Succeeded, Is.True, transition.ToString());
            Assert.That(_saves.LastStartedSave?.IsSaved, Is.True, _saves.LastStartedSave?.ToString());
            Assert.That(_saves.LastStartedSave.Commit.Generation, Is.EqualTo(3));
            CheckNewLoop(sources);
            Reload();
            CheckNewLoop(sources);

            Choose();
            Until(Accident);
            Assert.That(Loop.IsTerminationRequested, Is.False);
            Work(3);
            Save();
            Reload();
            Assert.That(Loop.Id.Sequence, Is.EqualTo(2));
            Assert.That(Loop.Simulation.Now, Is.EqualTo(GameTime.At(3, 7, 17)));
            Assert.That(Loop.Commerce.Balance, Is.EqualTo(11000));
            Assert.That(Loop.World.Commerce.Transactions.Single(e => e.Kind != LedgerKind.Payroll).Time.Day, Is.EqualTo(3), "the shed keeper's payroll is in the same ledger (ADR-631)");
            Assert.That(Loop.Commerce.CanStartWork, Is.False);
            Assert.That(_session.ExperiencedEndings.Single().Id, Is.EqualTo(TestEndings.AccidentDeath));
            Assert.That(Loop.World.Endings.Records.Single().Id, Is.EqualTo(TestEndings.SurvivedAccident));
            using var journal = _session.OpenJournal(Player);
            Assert.That(journal.Endings.Select(e => (e.Loop.Sequence, e.Id, e.Time)), Is.EqualTo(new[]
                { (1, TestEndings.AccidentDeath, Accident), (2, TestEndings.SurvivedAccident, Accident) }));
            Assert.That(journal.Current, Is.Empty);
            Assert.That(journal.Past.Select(i => i.Source), Is.EquivalentTo(sources));
            CheckHypothesis(sources);
            Assert.That(WorldSnapshot.Validate(Loop.World), Is.Empty);
        }

        [Test]
        public void T_002_ManualRestart_KeepsDiscoveriesButDoesNotAwardAnEndingOrCarryTheHeldNote()
        {
            Choose();
            var sources = Investigate();
            Move(NearNote);
            PickUp(Note);
            Execute(Loop.Termination.Restart(Player));
            Assert.That(_saves.AdvanceToNextLoop(_session).Succeeded, Is.True);
            Reload();
            Assert.That(_session.AllEndings, Is.Empty);
            Assert.That(Loop.World.Items.GetHeldItems(Player), Is.Empty);
            Assert.That(Loop.World.Items.TryGetSpatial(Note, out var pose), Is.True);
            Assert.That(pose.Pose.Position, Is.EqualTo(TestMysteryContent.NotePosition));
            using var journal = _session.OpenJournal(Player);
            Assert.That(journal.Current, Is.Empty);
            Assert.That(journal.Past.Select(i => i.Source), Is.EquivalentTo(sources));
            CheckHypothesis(sources);
            Choose();
        }

        [Test]
        public void T_007_Reduced_ReadingTheSameNoteAgain_DistinguishesPastFromNewEvidenceAcrossReload()
        {
            Choose();
            using (var initial = _session.OpenJournal(Player))
            {
                Assert.That(initial.Evidence, Is.Empty);
                Assert.That(initial.Current, Is.Empty);
            }
            var sources = Investigate();
            Execute(Loop.Termination.Restart(Player));
            Assert.That(_saves.AdvanceToNextLoop(_session).Succeeded, Is.True);
            Reload();
            Choose();
            using (var journal = _session.OpenJournal(Player))
            {
                Assert.That(journal.Evidence.Single().Status, Is.EqualTo(NotebookEvidenceStatus.RememberedOnly));
                Assert.That(journal.Current, Is.Empty);
                Move(NearNote);
                Execute(Loop.Investigation.Read(Note));
                Assert.That(journal.Evidence.Single().Status, Is.EqualTo(NotebookEvidenceStatus.ReadNotHeld));
                PickUp(Note);
            }
            Save();
            Reload();
            using var restored = _session.OpenJournal(Player);
            Assert.That(restored.Evidence.Single().Status, Is.EqualTo(NotebookEvidenceStatus.HeldNow));
            var actual = restored.Current.Single().Source;
            Assert.That((actual.Key, actual.Loop.Sequence), Is.EqualTo((TestMysteryContent.NoteKey, 2)));
            Assert.That(restored.Past.Select(i => i.Source), Is.EquivalentTo(sources));
            CheckHypothesis(sources);
        }

        [Test]
        public void T_003_Survival_TheDayOneEmployeeCanEarnAnotherWageOnDayThreeInTheSameLoop()
        {
            Choose();
            Work(1);
            Until(Accident);
            Assert.That(Loop.World.Endings.Records.Single().Id, Is.EqualTo(TestEndings.SurvivedAccident));
            Save();
            Reload();
            Work(3);
            Assert.That(Loop.Id, Is.EqualTo(LoopId.First));
            Assert.That(_session.Archive, Is.Empty);
            Assert.That(Loop.World.Commerce.Transactions.Where(e => e.Kind != LedgerKind.Payroll).Select(e => e.Time.Day), Is.EqualTo(new[] { 1, 3 }));
            Assert.That(Loop.Commerce.Balance, Is.EqualTo(21000));
            Assert.That(_session.AllEndings.Count, Is.EqualTo(1));
        }

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void T_004_Reduced_OnlyTheFinalPositionChangesTheTestAccident(bool investigate, bool atPoint)
        {
            Choose();
            if (investigate) Investigate();
            Until(GameTime.At(2, 18, 55));
            Move(atPoint ? TestAccidentContent.Point : TestShopContent.Workplace);
            Save();
            Reload();
            Assert.That(_session.AllEndings, Is.Empty);
            using (var journal = _session.OpenJournal(Player))
                Assert.That(journal.Current.Count, Is.EqualTo(investigate ? 3 : 0));
            Until(Accident);
            Assert.That(Loop.IsTerminationRequested, Is.EqualTo(atPoint));
            var ending = _session.AllEndings.Single();
            Assert.That(ending.Time, Is.EqualTo(Accident));
            Assert.That(ending.Id, Is.EqualTo(atPoint ? TestEndings.AccidentDeath : TestEndings.SurvivedAccident));
            Assert.That(_session.Journal.Entries.Count, Is.EqualTo(investigate ? 1 : 0));
        }
    }
}
