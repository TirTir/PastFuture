using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Abilities;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Application.Entities;
using PastFuture.Application.Items;
using PastFuture.Application.Loops;
using PastFuture.Application.Persistence;
using PastFuture.Application.Player;
using PastFuture.Application.Prediction;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Investigation;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.Investigation
{
    // ADR-625. Shared Unity/headless source. Handover 16-11 "실제 일반 조사 루트(능력 선택 후 미사용) 존재 검증" and
    // T_009 "초능력 없이 조사 → 일반 조사 경로", reduced to the test case (Reduced): with each of the nine choices and its
    // real initial effect, the case is proven by every general route without one use of the ability.
    public sealed class GeneralRouteTests
    {
        private static readonly EntityId Player = MainScenarioContent.Protagonist;
        private static readonly EntityId Resident = TestMysteryContent.Resident;
        private static readonly EntityId Passerby = TestShopContent.Passerby;
        private static readonly EntityId Note = TestMysteryContent.Note;
        private static readonly EntityId Log = TestMysteryContent.Log;
        private static readonly EntityId Card = TestDeviceContent.Card;
        private static readonly WorldPosition AtInvestigator = new WorldPosition(-1.2f, 0, -4.5f);
        private static readonly WorldPosition NearHome = new WorldPosition(0.5f, 0, -32f);
        private static readonly WorldPosition NearPasserby = new WorldPosition(1.2f, 0, -29f);
        private static readonly WorldPosition AtRecorder = new WorldPosition(-1.5f, 0, -16.5f);
        private static readonly string[] Routes = { "testimony", "hearsay", "card" };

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

        private static IEnumerable<TestCaseData> Cases() =>
            from item in Enumerable.Range(101, 9) from route in Routes
            select new TestCaseData((long)item, route).SetName("{m}(AB_00" + (item - 100) + ", " + route + ")");

        [SetUp] public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "PastFutureGeneralRoute", Guid.NewGuid().ToString("N"));
            var session = SessionRuntime.CreateNew(MainScenarioContent.CreateSessionDefinition());
            session.StartFirstLoop();
            Attach(session);
        }

        [TearDown] public void TearDown()
        {
            foreach (var session in _sessions) session.Dispose();
            _sessions.Clear();
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        private void Attach(SessionRuntime session)
        {
            if (!_sessions.Contains(session)) _sessions.Add(session);
            _session = session;
            _registry = new EntityPresentationRegistry();
            _bindings.Clear();
            foreach (var id in new[] { Player, Card }.Concat(Loop.Definition.Investigation.Documents.Select(d => d.Item).Distinct()))
            {
                Assert.That(_registry.TryBind(id, new View(id), out var binding), Is.EqualTo(BindResult.Bound));
                _bindings[id] = binding;
            }

            _items = new ItemInteractionService(Loop.Simulation, _registry);
            Loop.Simulation.SetTimeScale(1);
        }

        private CommandReceipt Execute(CommandSubmission submission)
        {
            Assert.That(submission.IsAccepted, Is.True, submission.ToString());
            Loop.Simulation.Tick(0);
            Assert.That(Loop.Simulation.TryGetReceipt(submission.Id, out var receipt), Is.True);
            Assert.That(receipt.IsCompleted, Is.True, receipt.ToString());
            return receipt;
        }

        /// <summary>Chooses, and does what the adapters and HUD do after it: report the fan's first gust, show the paper's first vision.</summary>
        private void Choose(long item)
        {
            Execute(Loop.Abilities.Select(Player, new EntityId(item)));
            Loop.Simulation.Tick(0);
            Assert.That(World.Abilities.Status, Is.EqualTo(AbilitySelectionStatus.Completed));
            Assert.That(World.Abilities.InitialEffectOutcome, Is.EqualTo(InitialAbilityEffectOutcome.Applied));
            if (Loop.Aerokinesis.Pending != null)
                Execute(Loop.Aerokinesis.Complete(Loop.Aerokinesis.Pending.Id, WindBurstStatus.NoTargets, new WindTargetObservation[0], _registry));
            if (Loop.Precognition.HasPending)
                using (var preview = new PrecognitionPreviewService(_session, _codec))
                    Assert.That(preview.Process(), Is.True);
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

        private SessionSnapshotData Snapshot()
        {
            for (var i = 0; i < 10 && !_session.IsAtSafePoint; i++) Loop.Simulation.Tick(0);
            Assert.That(_session.IsAtSafePoint, Is.True);
            return SaveJson.FromBytes<SessionSnapshotData>(SaveJson.ToBytes(SessionSnapshots.Capture(_session, _codec)));
        }

        private void Report() { MoveTo(AtInvestigator); Execute(Loop.Investigation.Report()); }
        private void HandIn(EntityId item) { PickUp(item); MoveTo(AtInvestigator); Execute(Loop.Investigation.Submit(item)); }
        private void HearResident() { RunTo(GameTime.At(1, 7, 32)); MoveTo(NearHome); Execute(Loop.Investigation.Talk(Resident)); }
        private void HearPasserby() { RunTo(TestMysteryContent.AnswersUntil); MoveTo(NearPasserby); Execute(Loop.Investigation.Talk(Passerby)); }
        private void CopyCard() { RunTo(GameTime.At(1, 7, 33)); PickUp(Card); MoveTo(AtRecorder); Execute(Loop.Devices.CopyRecord(Player, TestDeviceContent.Recorder)); }

        private long AllUses() => World.Abilities.Options.Sum(o => World.Activations.GetUseCount(Player, o.Ability));

        private void Walk(string route)
        {
            switch (route)
            {
                case "testimony": HearResident(); Report(); HandIn(Note); HandIn(Log); break;
                case "hearsay": HearPasserby(); Report(); HandIn(Note); HandIn(Log); break;
                case "card": HearResident(); Report(); CopyCard(); MoveTo(AtInvestigator); Execute(Loop.Investigation.Submit(Card)); HandIn(Note); break;
                default: throw new ArgumentException(route);
            }
        }

        [TestCaseSource(nameof(Cases))]
        public void T_009_Reduced_EveryChoice_ProvesTheCase_ByEveryGeneralRoute_WithoutUsingIt(long item, string route)
        {
            Choose(item);
            var selected = World.Abilities.Selected;
            Walk(route);

            Assert.That((Assessment.Outcome, Assessment.Sources), Is.EqualTo((CaseOutcome.Proven, 2)), route);
            Assert.That(Loop.Knowledge.ForActor(Player).Reader.GetAll().Count(v => v.Key == TestMysteryContent.VerdictKey), Is.EqualTo(1));
            Assert.That(AllUses(), Is.Zero, "The chosen ability was never used.");
            Assert.That(World.Activations.Active.Concat(World.Activations.RecentlyEnded).Where(a => a.Actor == Player), Is.Empty);
            Assert.That(World.Abilities.Selected, Is.EqualTo(selected));
            Assert.That(WorldSnapshot.Validate(World), Is.Empty);
            SessionSnapshots.Restore(Snapshot(), _session.Definition, _codec).Dispose();
        }

        /// <summary>A save halfway along the route (after hearing, before handing anything in) is finished after loading.</summary>
        [TestCase(101L)]
        [TestCase(105L)]
        [TestCase(108L)]
        public void GeneralRoute_SavedHalfway_IsFinishedAfterLoading(long item)
        {
            Choose(item);
            HearResident();
            var store = new FileSessionSaveStore(_folder, _session.Id);
            Assert.That(new SessionSaveService(store, _codec).Save(_session, SaveReasons.Manual).IsSaved, Is.True);
            var load = SessionSaveService.Load(store, _session.Definition, _codec);
            Assert.That(load.Succeeded, Is.True, load.ToString());
            Attach(load.Session);
            Report();
            HandIn(Note);
            HandIn(Log);
            Assert.That(Assessment.Outcome, Is.EqualTo(CaseOutcome.Proven));
            Assert.That(AllUses(), Is.Zero);
        }
    }
}
