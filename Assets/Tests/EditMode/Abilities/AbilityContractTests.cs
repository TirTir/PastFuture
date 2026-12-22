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
using PastFuture.Domain.Entities;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.Abilities
{
    // ADR-625. Shared Unity/headless source, no Handover ID: the parts of Handover 16-18 "9능력 공통 selection/initial/
    // activation/.../save/reset" that exist are checked the same way for all nine abilities. Cost, cooldown and interrupt
    // are not defined in the source documents and are not tested here (Blocked, ADR-625).
    [Category("Abilities")]
    public sealed class AbilityContractTests
    {
        private static readonly EntityId Book = new EntityId(104);
        private static readonly EntityId PencilHolder = new EntityId(109);
        private static readonly EntityId Resident = TestMysteryContent.Resident;
        private static readonly WorldPosition Forward = new WorldPosition(0, 0, 1);

        /// <summary>AB_001~009 in ID order, with the start-room object that grants each (GDD 5.1).</summary>
        private static readonly (string Ability, long Item)[] Nine =
        {
            ("AB_001", 101), ("AB_002", 102), ("AB_003", 103), ("AB_004", 104), ("AB_005", 105),
            ("AB_006", 106), ("AB_007", 107), ("AB_008", 108), ("AB_009", 109),
        };

        private readonly ScheduledEventPayloadCodecs _codec = ScheduledEventPayloadCodecs.CreateDefault();
        private readonly List<SessionRuntime> _sessions = new List<SessionRuntime>();
        private readonly Dictionary<EntityId, EntityBinding> _bindings = new Dictionary<EntityId, EntityBinding>();
        private SessionRuntime _session;
        private EntityPresentationRegistry _registry;
        private TelekinesisService _telekinesis;
        private string _folder;

        private LoopRuntime Loop => _session.ActiveLoop;
        private RuntimeWorldState World => Loop.World;
        private EntityId Player => Loop.Protagonist;
        private WorldPosition Feet => World.PlayerPose.Current.Pose.Position;

        private sealed class View : IEntityPresentation
        {
            public View(EntityId id) => EntityId = id;
            public EntityId EntityId { get; }
            public string DebugName => EntityId.ToString();
        }

        private static IEnumerable<TestCaseData> Abilities() =>
            Nine.Select(n => new TestCaseData(n.Ability, n.Item).SetName("{m}(" + n.Ability + ")"));

        private static IEnumerable<TestCaseData> Pairs() =>
            from chosen in Nine from tried in Nine where chosen.Ability != tried.Ability
            select new TestCaseData(chosen.Item, tried.Ability).SetName("{m}(" + chosen.Ability + " chosen, " + tried.Ability + " tried)");

        [SetUp] public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "PastFutureAbilityContract", Guid.NewGuid().ToString("N"));
            Attach(SessionRuntime.CreateNew(MainScenarioContent.CreateSessionDefinition()));
            _session.StartFirstLoop();
            Attach(_session);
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
            if (session.ActiveLoop == null) return;
            _registry = new EntityPresentationRegistry();
            _bindings.Clear();
            foreach (var id in new[] { Player, Book, PencilHolder })
            {
                Assert.That(_registry.TryBind(id, new View(id), out var binding), Is.EqualTo(BindResult.Bound));
                _bindings[id] = binding;
            }

            _telekinesis = new TelekinesisService(Loop.Simulation, _registry);
            Loop.Simulation.SetTimeScale(1);
        }

        private CommandReceipt Execute(CommandSubmission submission)
        {
            Assert.That(submission.IsAccepted, Is.True, submission.ToString());
            Loop.Simulation.Tick(0);
            Assert.That(Loop.Simulation.TryGetReceipt(submission.Id, out var receipt), Is.True);
            return receipt;
        }

        private void Choose(long item)
        {
            Assert.That(Execute(Loop.Abilities.Select(Player, new EntityId(item))).IsCompleted, Is.True);
            Loop.Simulation.Tick(0);
            Assert.That(World.Abilities.Status, Is.EqualTo(AbilitySelectionStatus.Completed));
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

        private void MoveTo(WorldPosition position)
        {
            var service = Loop.PlayerPoses;
            Assert.That(Execute(service.Observe(new PlayerPoseObservation(service.Context, _bindings[Player], service.IssueSequence(), PlayerPose.At(position)), _registry)).IsCompleted, Is.True);
        }

        private void MoveNextTo(EntityId npc)
        {
            Assert.That(World.Npcs.TryGet(npc, out NpcState state), Is.True);
            var at = state.PositionAt(Loop.Simulation.Now);
            MoveTo(new WorldPosition(at.X - 1f, 0.05f, at.Z));
        }

        /// <summary>
        /// What the adapters do after the choice, so that the ability is free to use: the fan's first gust is reported,
        /// the paper's first vision is shown, and the initial stop, sight and invisibility of AB_001, AB_002 and AB_006 run out.
        /// </summary>
        private void FinishInitialEffect()
        {
            if (Loop.Aerokinesis.Pending != null)
                Assert.That(Execute(Loop.Aerokinesis.Complete(Loop.Aerokinesis.Pending.Id, WindBurstStatus.NoTargets, new WindTargetObservation[0], _registry)).IsCompleted, Is.True);
            if (Loop.Precognition.HasPending)
                using (var preview = new PrecognitionPreviewService(_session, _codec))
                    Assert.That(preview.Process(), Is.True, "The paper's first vision is shown.");
            RunTo(Loop.Simulation.Now + GameDuration.FromSeconds(41));
        }

        /// <summary>The ability's own command, as its PlayMode adapter or HUD sends it, from wherever the player stands.</summary>
        private CommandSubmission Attempt(string ability)
        {
            switch (ability)
            {
                case "AB_001": return Loop.TimeControl.Stop(_bindings[Player], Feet, _bindings[Book], 2f, _registry);
                case "AB_002": return Loop.XRay.Begin(Player);
                case "AB_003": return Loop.Retrocognition.Observe(Player);
                case "AB_004": return Loop.MemoryReading.Read(Player, Resident);
                case "AB_005": return Loop.Devices.Use(Player, TestDeviceContent.LaneLight);
                case "AB_006": return Loop.Invisibility.Begin(Player);
                case "AB_007": return Loop.Precognition.Activate(Player);
                case "AB_008": return Loop.Aerokinesis.Activate(_bindings[Player], default, default, Forward, _registry);
                case "AB_009": return _telekinesis.Begin(Player, _bindings[PencilHolder], 1f);
                default: throw new ArgumentException(ability);
            }
        }

        /// <summary>Goes where and when the ability has something to work on (as in each ability's own tests), then uses it.</summary>
        private CommandReceipt UseWhereItWorks(string ability)
        {
            switch (ability)
            {
                case "AB_003": RunTo(GameTime.At(1, 7, 32)); MoveTo(new WorldPosition(TestMysteryContent.BenchSpot.X - 1f, 0.05f, TestMysteryContent.BenchSpot.Z)); break;
                case "AB_004": RunTo(GameTime.At(1, 7, 32)); MoveNextTo(Resident); break;
                case "AB_005": MoveTo(new WorldPosition(-2.9f, 0.05f, -17f)); break;
            }

            return Execute(Attempt(ability));
        }

        private long Uses(string ability) => World.Activations.GetUseCount(Player, new AbilityId(ability));
        private IEnumerable<AbilityActivation> History => World.Activations.Active.Concat(World.Activations.RecentlyEnded);

        private SessionSnapshotData Snapshot()
        {
            for (var i = 0; i < 10 && !_session.IsAtSafePoint; i++) Loop.Simulation.Tick(0);
            Assert.That(_session.IsAtSafePoint, Is.True);
            return SaveJson.FromBytes<SessionSnapshotData>(SaveJson.ToBytes(SessionSnapshots.Capture(_session, _codec)));
        }

        // ---- selection and initial effect ----

        [TestCaseSource(nameof(Abilities))]
        public void Choice_GivesExactlyThatAbility_ItsInitialEffectOnce_AndNoUse(string ability, long item)
        {
            Choose(item);
            var store = World.Abilities;
            Assert.That((store.Selected.Value, store.SelectedItem.Value, store.Selector), Is.EqualTo((ability, item, Player)));
            Assert.That(store.InitialEffectOutcome, Is.EqualTo(InitialAbilityEffectOutcome.Applied), "Every ability has its initial effect (GDD 5.2, ADR-610~618).");
            Assert.That(store.InitialEffectTime, Is.EqualTo(GameTime.Start));
            Assert.That(Nine.Sum(n => Uses(n.Ability)), Is.Zero, "The initial effect is not a use.");

            var effectTime = store.InitialEffectTime;
            var again = Execute(Loop.Abilities.Select(Player, new EntityId(item == 101 ? 102 : 101)));
            Assert.That(again.IsCompleted, Is.False, "One ability per loop.");
            FinishInitialEffect();
            Assert.That((store.Selected.Value, store.InitialEffectTime), Is.EqualTo((ability, effectTime)));
            Assert.That(WorldSnapshot.Validate(World), Is.Empty);
        }

        // ---- one ability per loop ----

        [TestCaseSource(nameof(Pairs))]
        public void OtherAbilities_AreRefused_WithoutAUse(long chosenItem, string tried)
        {
            Choose(chosenItem);
            FinishInitialEffect();
            var receipt = Execute(Attempt(tried));
            Assert.That(receipt.Violation, Is.EqualTo(WorldRuleViolation.AbilityNotAvailable), receipt.ToString());
            Assert.That(Uses(tried), Is.Zero);
            Assert.That(History.Where(a => a.Actor == Player), Is.Empty);
        }

        [TestCaseSource(nameof(Abilities))]
        public void BeforeAnyChoice_NoAbilityCanBeUsed(string ability, long item)
        {
            var receipt = Execute(Attempt(ability));
            Assert.That(receipt.Violation, Is.EqualTo(WorldRuleViolation.AbilityNotAvailable), receipt.ToString());
            Assert.That(Uses(ability), Is.Zero);
            Assert.That(World.Abilities.Status, Is.EqualTo(AbilitySelectionStatus.AwaitingSelection));
        }

        // ---- activation, save and reset ----

        [TestCaseSource(nameof(Abilities))]
        public void OneUse_IsRecorded_KeptBySaving_AndClearedByTheNextLoop(string ability, long item)
        {
            Choose(item);
            FinishInitialEffect();
            var command = UseWhereItWorks(ability);
            Assert.That(command.IsCompleted, Is.True, command.ToString());
            Assert.That(Uses(ability), Is.EqualTo(1));
            Assert.That(Nine.Where(n => n.Ability != ability).Sum(n => Uses(n.Ability)), Is.Zero);
            var use = History.Single(a => a.Actor == Player);
            Assert.That((use.Ability.Value, use.StartCommand), Is.EqualTo((ability, command.CommandId)));
            Assert.That(WorldSnapshot.Validate(World), Is.Empty);

            var store = new FileSessionSaveStore(_folder, _session.Id);
            Assert.That(new SessionSaveService(store, _codec).Save(_session, SaveReasons.Manual).IsSaved, Is.True);
            var before = SaveJson.ToBytes(WorldSnapshot.Capture(World, _codec));
            var load = SessionSaveService.Load(store, _session.Definition, _codec);
            Assert.That(load.Succeeded, Is.True, load.ToString());
            Attach(load.Session);
            Assert.That(SaveJson.ToBytes(WorldSnapshot.Capture(World, _codec)), Is.EqualTo(before));
            Assert.That((World.Abilities.Selected.Value, World.Abilities.InitialEffectOutcome, Uses(ability)), Is.EqualTo((ability, InitialAbilityEffectOutcome.Applied, 1L)));
            var loaded = History.Single(a => a.Actor == Player);
            Assert.That((loaded.Id, loaded.Ability, loaded.Target, loaded.StartCommand, loaded.Status, loaded.EndReason),
                Is.EqualTo((use.Id, use.Ability, use.Target, use.StartCommand, use.Status, use.EndReason)), "The use itself is loaded, not only its count.");

            Execute(Loop.Termination.Restart(Player));
            Assert.That(_session.AdvanceToNextLoop().Succeeded, Is.True);
            Attach(_session);
            Assert.That(World.Abilities.Status, Is.EqualTo(AbilitySelectionStatus.AwaitingSelection), "The choice is made again every loop.");
            Assert.That(World.Abilities.Selected.IsValid, Is.False);
            Assert.That(History, Is.Empty);
            Assert.That(Uses(ability), Is.Zero);
            SessionSnapshots.Restore(Snapshot(), _session.Definition, _codec).Dispose();
        }
    }
}
