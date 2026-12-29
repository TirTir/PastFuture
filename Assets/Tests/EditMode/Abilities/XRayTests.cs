using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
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
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Perception;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.Abilities
{
    // AB_002 rules, the sighting through a wall, expiry and saves (ADR-614). The same source runs in Unity and headless;
    // the drawn silhouettes are tested in PlayMode. No Handover ID.
    public sealed class XRayTests
    {
        /// <summary>In the room at its south wall, 3.4 m from where the passerby waits outside.</summary>
        private static readonly WorldPosition AtWall = new WorldPosition(1.2f, 0.05f, -1.6f);
        private static readonly WorldPosition FarInRoom = new WorldPosition(1.2f, 0.05f, 1f);
        private static readonly GameTime PasserbyWaits = GameTime.At(1, 7, 9);

        private readonly ScheduledEventPayloadCodecs _codec = ScheduledEventPayloadCodecs.CreateDefault();
        private readonly List<SessionRuntime> _sessions = new List<SessionRuntime>();
        private SessionRuntime _session;
        private EntityPresentationRegistry _registry;
        private EntityBinding _player;
        private string _folder;

        private LoopRuntime Loop => _session.ActiveLoop;
        private RuntimeWorldState World => Loop.World;
        private XRayService XRay => Loop.XRay;
        private EntityId Player => Loop.Protagonist;
        private long Uses => World.Activations.GetUseCount(Player, XRayAbility.Id);

        [SetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "PastFutureXRay", Guid.NewGuid().ToString("N"));
            _session = SessionRuntime.CreateNew(MainScenarioContent.CreateSessionDefinition());
            _sessions.Add(_session);
            _session.StartFirstLoop().Simulation.SetTimeScale(1);
            _registry = new EntityPresentationRegistry();
            _registry.TryBind(Player, new View(Player), out _player);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var session in _sessions)
            {
                session.Dispose();
            }

            _sessions.Clear();
            if (Directory.Exists(_folder))
            {
                Directory.Delete(_folder, true);
            }
        }

        [Test]
        public void ChoosingTheGlasses_GivesAShortSight_WithoutCountingAUse()
        {
            Choose();

            Assert.That(World.Abilities.InitialEffectOutcome, Is.EqualTo(InitialAbilityEffectOutcome.Applied));
            Assert.That((XRay.Active.IsInitial, XRay.Active.Id, Uses), Is.EqualTo((true, 1L, 0L)));
            Assert.That(World.Activations.Active, Is.Empty);
            Assert.That(WorldSnapshot.Validate(World), Is.Empty);
            Assert.That(Execute(XRay.Stop(Player, 1)).Violation, Is.EqualTo(WorldRuleViolation.NotActivationOwner));
            Assert.That(Execute(XRay.Begin(Player)).Violation, Is.EqualTo(WorldRuleViolation.ActivationLimitReached));

            Advance(XRayAbility.InitialDuration);
            Assert.That(XRay.Active, Is.Null);
            Assert.That(Uses, Is.Zero);
            Assert.That(World.Activations.RecentlyEnded, Is.Empty);
            Assert.That(WorldSnapshot.Validate(World), Is.Empty);
        }

        [Test]
        public void Use_LastsItsDuration_AndEndsByItself()
        {
            Ready();
            var command = XRay.Begin(Player);
            Assert.That(Execute(command).IsCompleted, Is.True);
            var start = Loop.Simulation.Now;
            var use = World.Activations.Active.Single();
            Assert.That((use.Ability, use.Target, use.StartCommand, Uses), Is.EqualTo((XRayAbility.Id, Player, command.Id, 1L)));
            Assert.That(WorldSnapshot.Validate(World), Is.Empty);

            Advance(GameDuration.FromSeconds(119));
            Assert.That(XRay.Remaining, Is.EqualTo(GameDuration.FromSeconds(1)));
            Advance(GameDuration.FromSeconds(1));
            Assert.That(XRay.Active, Is.Null);
            var ended = World.Activations.RecentlyEnded.Single();
            Assert.That((ended.EndReason, ended.EndTime), Is.EqualTo((AbilityActivationEndReason.DurationElapsed, start + XRayAbility.Duration)));
            Assert.That(WorldSnapshot.Validate(World), Is.Empty);
        }

        [Test]
        public void Use_StartedBetweenHeartbeats_EndsAtItsExactTime()
        {
            Ready();
            var start = Loop.Simulation.Now + new GameDuration(500);
            Assert.That(World.Commit(World.BeginChange(start).Add(XRayOperations.Begin(Player, new CommandId(999_999))).Build()).IsCommitted, Is.True);

            Advance(GameDuration.FromSeconds(122));

            Assert.That(World.Activations.RecentlyEnded.Single().EndTime, Is.EqualTo(start + XRayAbility.Duration));
        }

        [Test]
        public void Stop_EndsItEarly_AndTheNextUseIsCounted()
        {
            Ready();
            Execute(XRay.Begin(Player));
            Assert.That(Execute(XRay.Begin(Player)).Violation, Is.EqualTo(WorldRuleViolation.ActivationLimitReached));
            var first = XRay.Active.Id;
            Assert.That(Execute(XRay.Stop(Player, first)).IsCompleted, Is.True);
            Assert.That(XRay.Active, Is.Null);
            Assert.That(World.Activations.RecentlyEnded.Single().EndReason, Is.EqualTo(AbilityActivationEndReason.Released));
            Assert.That(Execute(XRay.Stop(Player, first)).Violation, Is.EqualTo(WorldRuleViolation.UnknownActivation));

            Execute(XRay.Begin(Player));
            Assert.That((XRay.Active.Id, Uses), Is.EqualTo((first + 1, 2L)));
            Assert.That(WorldSnapshot.Validate(World), Is.Empty);
        }

        [Test]
        public void OtherActors_OtherAbilities_AndOtherEnds_AreRefused()
        {
            Assert.That(Execute(XRay.Begin(Player)).IsCompleted, Is.False, "Nothing is chosen yet.");
            Ready();
            Assert.That(Execute(XRay.Begin(TestMysteryContent.Resident)).Violation, Is.EqualTo(WorldRuleViolation.NotAbilityOwner));
            Execute(XRay.Begin(Player));
            Assert.That(Execute(XRay.Stop(TestMysteryContent.Resident, XRay.Active.Id)).Violation, Is.EqualTo(WorldRuleViolation.NotActivationOwner));
            var early = World.Commit(World.BeginChange(Loop.Simulation.Now).Add(XRayOperations.Expire(XRay.Active.Id)).Build());
            Assert.That(early.Violation, Is.EqualTo(WorldRuleViolation.XRayNotExpired));
            var telekinesis = new TelekinesisService(Loop.Simulation, _registry);
            Assert.That(Execute(telekinesis.End(Player, XRay.Active.Activation, AbilityActivationEndReason.Released)).IsCompleted, Is.False);
            Assert.That(XRay.Active, Is.Not.Null);

            var other = SessionRuntime.CreateNew(MainScenarioContent.CreateSessionDefinition());
            _sessions.Add(other);
            var loop = other.StartFirstLoop();
            loop.Abilities.Select(loop.Protagonist, new EntityId(104));
            loop.Simulation.Tick(0);
            loop.Simulation.Tick(0);
            loop.XRay.Begin(loop.Protagonist);
            loop.Simulation.Tick(0);
            Assert.That(loop.World.XRay.NextId, Is.EqualTo(1));
            Assert.That(loop.XRay.IsAvailable, Is.False);
        }

        [Test]
        public void Wall_HidesThePasserby_UntilTheSightIsOn_ThenItIsOneDirectObservation()
        {
            Ready();
            MoveTo(AtWall);
            RunTo(PasserbyWaits);
            Assert.That(Known(), Is.Empty);

            Execute(XRay.Begin(Player));
            Loop.Simulation.Tick(1);
            var seen = Known().Single();
            Assert.That((seen.Key, seen.Value, seen.Verification, seen.Speaker),
                Is.EqualTo((TestMysteryContent.PasserbyKey, TestMysteryContent.PasserbyText, KnowledgeVerification.DirectObservation, Player)));
            Assert.That(seen.AcquiredAt, Is.GreaterThanOrEqualTo(PasserbyWaits));
            Assert.That(WorldSnapshot.Validate(World), Is.Empty);

            Execute(XRay.Stop(Player, XRay.Active.Id));
            Execute(XRay.Begin(Player));
            Loop.Simulation.Tick(1);
            Assert.That(Known().Count, Is.EqualTo(1));
        }

        [Test]
        public void Sight_DoesNotReachBeyondTheSightingsOwnDistance_NorAfterItEnds()
        {
            Ready();
            MoveTo(FarInRoom);
            RunTo(PasserbyWaits);
            Execute(XRay.Begin(Player));
            Loop.Simulation.Tick(1);
            Assert.That(Known(), Is.Empty, "Six metres away: an outline, but nobody recognisable.");

            Execute(XRay.Stop(Player, XRay.Active.Id));
            MoveTo(AtWall);
            Loop.Simulation.Tick(1);
            Assert.That(Known(), Is.Empty);
        }

        [Test]
        public void Sight_ReadsNoDocument_AndChangesNoItem()
        {
            Ready();
            MoveTo(AtWall);
            var items = SaveJson.ToBytes(Snapshot().ActiveLoop.World.Items);
            Execute(XRay.Begin(Player));
            Advance(XRayAbility.Duration);
            Assert.That(Known(), Is.Empty);
            Assert.That(World.Investigation.Documents.Count, Is.EqualTo(24));
            Assert.That(SaveJson.ToBytes(Snapshot().ActiveLoop.World.Items), Is.EqualTo(items));
        }

        [TestCase(9.9f, 0.4f, 0f, true)]
        [TestCase(10.1f, 0.4f, 0f, false)]
        [TestCase(5f, 0.5f, 0f, true)]
        [TestCase(5f, 0.51f, 0f, false)]
        [TestCase(5f, 0.3f, 0.3f, false)]
        [TestCase(5f, 0.2f, 0.2f, true)]
        public void SeesThrough_LimitsDistanceAndTheSumOfThickness(float distance, float first, float second, bool expected)
        {
            var walls = new List<OccluderBox> { Wall(1, first) };
            if (second > 0)
            {
                walls.Add(Wall(3, second));
            }

            Assert.That(XRayAbility.SeesThrough(default, new WorldPosition(0, 0, distance), walls), Is.EqualTo(expected));
        }

        [Test]
        public void Thickness_FollowsTheSlantedLine_AndCountsOverlapsOnce()
        {
            Assert.That(XRayAbility.SeesThrough(default, new WorldPosition(0, 0, 4), new[] { Wall(1, 0.4f), Wall(1.1f, 0.3f) }), Is.True);
            Assert.That(XRayAbility.SeesThrough(default, new WorldPosition(0, 0, 4), new[] { Wall(1, 0.4f) }), Is.True);
            Assert.That(XRayAbility.SeesThrough(default, new WorldPosition(4, 0, 4), new[] { Wall(1, 0.4f) }), Is.False, "0.57 m along the diagonal.");
        }

        [Test]
        public void Hud_ShowsTheUseAndItsRemainingTime()
        {
            var hud = new PlayerHudReader(Loop, new ItemInteractionService(Loop.Simulation, _registry), new TelekinesisService(Loop.Simulation, _registry));
            Choose();
            Assert.That(hud.AbilityHint, Does.Contain("첫 투시 중"));
            Advance(XRayAbility.InitialDuration);
            Assert.That(hud.AbilityHint, Is.EqualTo("[F] 투시 · 10 m 이내"));
            Execute(XRay.Begin(Player));
            Assert.That(hud.AbilityHint, Is.EqualTo("투시 중 · [F] 끄기 · 남은 게임 시간 120초"));
        }

        [Test]
        public void File_KeepsTheRunningSightAndItsRemainingTime_AndTheNextLoopStartsWithoutIt()
        {
            Ready();
            MoveTo(AtWall);
            RunTo(GameTime.At(1, 7, 7, 30));
            Execute(XRay.Begin(Player));
            Advance(GameDuration.FromSeconds(10));
            var store = new FileSessionSaveStore(_folder, _session.Id);
            var save = new SessionSaveService(store, _codec).Save(_session, SaveReasons.Manual);
            Assert.That(save.IsSaved, Is.True, save.ToString());
            var loaded = SessionSaveService.Load(store, _session.Definition, _codec);
            Assert.That(loaded.Succeeded, Is.True, loaded.ToString());
            _sessions.Add(loaded.Session);
            _session = loaded.Session;

            Assert.That((XRay.Remaining, Uses), Is.EqualTo((GameDuration.FromSeconds(110), 1L)));
            RunTo(GameTime.At(1, 7, 10));
            Assert.That(XRay.Active, Is.Null);
            Assert.That(World.Activations.RecentlyEnded.Single().EndReason, Is.EqualTo(AbilityActivationEndReason.DurationElapsed));
            Assert.That(World.Investigation.Sightings.Single().Npc, Is.EqualTo(TestShopContent.Passerby), "Seen during the restored sight.");

            Execute(XRay.Begin(Player));
            Execute(Loop.Termination.Restart(Player));
            Assert.That(_session.AdvanceToNextLoop().Succeeded, Is.True);
            Assert.That((World.XRay.Active, World.XRay.NextId, Uses), Is.EqualTo(((XRayVision)null, 1L, 0L)));
        }

        [TestCase("missing")]
        [TestCase("nextId")]
        [TestCase("id")]
        [TestCase("actor")]
        [TestCase("initial")]
        [TestCase("activation")]
        [TestCase("startedAt")]
        [TestCase("expiresAt")]
        [TestCase("removed")]
        [TestCase("target")]
        [TestCase("ability")]
        [TestCase("useCount")]
        public void CorruptSnapshot_IsRejected(string field)
        {
            Ready();
            Execute(XRay.Begin(Player));
            var data = Snapshot();
            Assert.That(Failure(() => Restore(Snapshot())), Is.Null);
            var world = data.ActiveLoop.World;
            var vision = world.XRay.Active;
            switch (field)
            {
                case "missing": world.XRay = null; break;
                case "nextId": world.XRay.NextId++; break;
                case "id": vision.Id++; break;
                case "actor": vision.Actor = TestMysteryContent.Resident.Value; break;
                case "initial": vision.IsInitial = true; break;
                case "activation": vision.Activation++; break;
                case "startedAt": vision.StartedAt++; vision.ExpiresAt++; break;
                case "expiresAt": vision.ExpiresAt += 1000; break;
                case "removed": world.XRay.Active = null; break;
                case "target": world.Activations.Active.Single().Target = 104; break;
                case "ability": world.Activations.Active.Single().Ability = "AB_009"; break;
                case "useCount": world.Activations.Usage.Single().Count++; break;
            }

            Assert.That(Failure(() => Restore(data)), Is.InstanceOf<SnapshotException>(), field);
        }

        [Test]
        public void EndReasonOfAnotherAbility_OrAnImpossibleEndTime_IsRejected()
        {
            Ready();
            Execute(XRay.Begin(Player));
            Advance(GameDuration.FromSeconds(1));
            Execute(XRay.Stop(Player, XRay.Active.Id));
            foreach (var reason in new[] { AbilityActivationEndReason.DurationElapsed, AbilityActivationEndReason.OutOfRange, AbilityActivationEndReason.InstantUse })
            {
                var data = Snapshot();
                data.ActiveLoop.World.Activations.RecentlyEnded.Single().EndReason = (int)reason;
                Assert.That(Failure(() => Restore(data)), Is.InstanceOf<SnapshotException>(), reason.ToString());
            }
        }

        [Test]
        public void StrictJson_RequiresTheXRayStore()
        {
            Ready();
            var json = Encoding.UTF8.GetString(SaveJson.ToBytes(Snapshot()));
            var changed = json.Replace("\"XRay\"", "\"RemovedXRay\"");
            Assert.That(changed, Is.Not.EqualTo(json));
            Assert.That(Failure(() => SaveJson.FromBytes<SessionSnapshotData>(Encoding.UTF8.GetBytes(changed))), Is.TypeOf<SaveFormatException>());
        }

        private static OccluderBox Wall(float from, float thickness) =>
            new OccluderBox(new WorldPosition(-20, -5, from), new WorldPosition(20, 5, from + thickness));

        private static Exception Failure(Action action)
        {
            try { action(); return null; }
            catch (Exception error) { return error; }
        }

        private sealed class View : IEntityPresentation
        {
            public View(EntityId id) => EntityId = id;

            public EntityId EntityId { get; }

            public string DebugName => "X-ray test";
        }

        private CommandReceipt Execute(CommandSubmission command)
        {
            Assert.That(command.IsAccepted, Is.True, command.ToString());
            Loop.Simulation.Tick(0);
            Assert.That(Loop.Simulation.TryGetReceipt(command.Id, out var receipt), Is.True);
            return receipt;
        }

        private void Choose()
        {
            Assert.That(Execute(Loop.Abilities.Select(Player, new EntityId(102))).IsCompleted, Is.True);
            Loop.Simulation.Tick(0);
            Assert.That(World.Abilities.Status, Is.EqualTo(AbilitySelectionStatus.Completed));
        }

        /// <summary>The glasses are chosen and their initial sight is over.</summary>
        private void Ready()
        {
            Choose();
            Advance(XRayAbility.InitialDuration);
            Assert.That(XRay.Active, Is.Null);
        }

        private void MoveTo(WorldPosition position)
        {
            var poses = Loop.PlayerPoses;
            Assert.That(Execute(poses.Observe(new PlayerPoseObservation(poses.Context, _player, poses.IssueSequence(), PlayerPose.At(position)), _registry)).IsCompleted, Is.True);
        }

        private void Advance(GameDuration duration) => RunTo(Loop.Simulation.Now + duration);

        private void RunTo(GameTime time)
        {
            while (Loop.Simulation.Now < time)
            {
                Loop.Simulation.Tick(Math.Min(time.Milliseconds - Loop.Simulation.Now.Milliseconds, 1000) / 1000.0);
            }
        }

        private IReadOnlyList<KnownClaimView> Known() => Loop.Knowledge.ForActor(Player).Reader.GetAll();

        private SessionSnapshotData Snapshot() => SessionSnapshots.Capture(_session, _codec);

        private SessionRuntime Restore(SessionSnapshotData data)
        {
            var session = SessionSnapshots.Restore(data, _session.Definition, _codec);
            _sessions.Add(session);
            return session;
        }
    }
}
