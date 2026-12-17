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
using PastFuture.Domain.Investigation;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.Abilities
{
    // AB_006 rules, what people notice, expiry and saves (ADR-617). The same source runs in Unity and headless; collision,
    // input and the HUD are tested in PlayMode.
    public sealed class InvisibilityTests
    {
        private static readonly WorldPosition Bench = TestMysteryContent.BenchSpot;

        /// <summary>The resident stands at the bench; the passerby is far up the lane.</summary>
        private static readonly GameTime ResidentWaits = GameTime.At(1, 7, 13);

        private readonly ScheduledEventPayloadCodecs _codec = ScheduledEventPayloadCodecs.CreateDefault();
        private readonly List<SessionRuntime> _sessions = new List<SessionRuntime>();
        private SessionRuntime _session;
        private EntityPresentationRegistry _registry;
        private EntityBinding _player;
        private string _folder;

        private LoopRuntime Loop => _session.ActiveLoop;
        private RuntimeWorldState World => Loop.World;
        private InvisibilityService Invisibility => Loop.Invisibility;
        private EntityId Player => Loop.Protagonist;
        private long Uses => World.Activations.GetUseCount(Player, InvisibilityAbility.Id);

        [SetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "PastFutureInvisibility", Guid.NewGuid().ToString("N"));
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
        public void ChoosingTheCurtain_GivesAShortMoment_WithoutCountingAUse()
        {
            Choose();

            Assert.That(World.Abilities.InitialEffectOutcome, Is.EqualTo(InitialAbilityEffectOutcome.Applied));
            Assert.That((Invisibility.Active.IsInitial, Invisibility.Active.Id, Uses), Is.EqualTo((true, 1L, 0L)));
            Assert.That(World.Activations.Active, Is.Empty);
            Assert.That(WorldSnapshot.Validate(World), Is.Empty);
            Assert.That(Execute(Invisibility.Stop(Player, 1)).Violation, Is.EqualTo(WorldRuleViolation.NotActivationOwner));
            Assert.That(Execute(Invisibility.Begin(Player)).Violation, Is.EqualTo(WorldRuleViolation.ActivationLimitReached));

            Advance(InvisibilityAbility.InitialDuration);
            Assert.That(Invisibility.Active, Is.Null);
            Assert.That(Uses, Is.Zero);
            Assert.That(World.Activations.RecentlyEnded, Is.Empty);
            Assert.That(WorldSnapshot.Validate(World), Is.Empty);
        }

        [Test]
        public void Use_LastsItsDuration_AndEndsByItself()
        {
            Ready();
            var command = Invisibility.Begin(Player);
            Assert.That(Execute(command).IsCompleted, Is.True);
            var start = Loop.Simulation.Now;
            var use = World.Activations.Active.Single();
            Assert.That((use.Ability, use.Target, use.StartCommand, Uses), Is.EqualTo((InvisibilityAbility.Id, Player, command.Id, 1L)));
            Assert.That(WorldSnapshot.Validate(World), Is.Empty);

            Advance(GameDuration.FromSeconds(119));
            Assert.That(Invisibility.Remaining, Is.EqualTo(GameDuration.FromSeconds(1)));
            Advance(GameDuration.FromSeconds(1));
            Assert.That(Invisibility.Active, Is.Null);
            var ended = World.Activations.RecentlyEnded.Single();
            Assert.That((ended.EndReason, ended.EndTime), Is.EqualTo((AbilityActivationEndReason.DurationElapsed, start + InvisibilityAbility.Duration)));
            Assert.That(WorldSnapshot.Validate(World), Is.Empty);
        }

        [Test]
        public void Use_StartedBetweenHeartbeats_EndsAtItsExactTime()
        {
            Ready();
            var start = Loop.Simulation.Now + new GameDuration(500);
            Assert.That(World.Commit(World.BeginChange(start).Add(InvisibilityOperations.Begin(Player, new CommandId(999_999))).Build()).IsCommitted, Is.True);

            Advance(GameDuration.FromSeconds(122));

            Assert.That(World.Activations.RecentlyEnded.Single().EndTime, Is.EqualTo(start + InvisibilityAbility.Duration));
        }

        [Test]
        public void Stop_EndsItEarly_AndTheNextUseIsCounted()
        {
            Ready();
            Execute(Invisibility.Begin(Player));
            Assert.That(Execute(Invisibility.Begin(Player)).Violation, Is.EqualTo(WorldRuleViolation.ActivationLimitReached));
            var first = Invisibility.Active.Id;
            Assert.That(Execute(Invisibility.Stop(Player, first)).IsCompleted, Is.True);
            Assert.That(Invisibility.Active, Is.Null);
            Assert.That(World.Activations.RecentlyEnded.Single().EndReason, Is.EqualTo(AbilityActivationEndReason.Released));
            Assert.That(Execute(Invisibility.Stop(Player, first)).Violation, Is.EqualTo(WorldRuleViolation.UnknownActivation));

            Execute(Invisibility.Begin(Player));
            Assert.That((Invisibility.Active.Id, Uses), Is.EqualTo((first + 1, 2L)));
            Assert.That(WorldSnapshot.Validate(World), Is.Empty);
        }

        [Test]
        public void OtherActors_OtherAbilities_AndOtherEnds_AreRefused()
        {
            Assert.That(Execute(Invisibility.Begin(Player)).IsCompleted, Is.False, "Nothing is chosen yet.");
            Ready();
            Assert.That(Execute(Invisibility.Begin(TestMysteryContent.Resident)).Violation, Is.EqualTo(WorldRuleViolation.NotAbilityOwner));
            Execute(Invisibility.Begin(Player));
            Assert.That(Execute(Invisibility.Stop(TestMysteryContent.Resident, Invisibility.Active.Id)).Violation, Is.EqualTo(WorldRuleViolation.NotActivationOwner));
            var early = World.Commit(World.BeginChange(Loop.Simulation.Now).Add(InvisibilityOperations.Expire(Invisibility.Active.Id)).Build());
            Assert.That(early.Violation, Is.EqualTo(WorldRuleViolation.InvisibilityNotExpired));
            var telekinesis = new TelekinesisService(Loop.Simulation, _registry);
            Assert.That(Execute(telekinesis.End(Player, Invisibility.Active.Activation, AbilityActivationEndReason.Released)).IsCompleted, Is.False);
            Assert.That(Invisibility.Active, Is.Not.Null);

            var other = SessionRuntime.CreateNew(MainScenarioContent.CreateSessionDefinition());
            _sessions.Add(other);
            var loop = other.StartFirstLoop();
            loop.Abilities.Select(loop.Protagonist, new EntityId(104));
            loop.Simulation.Tick(0);
            loop.Simulation.Tick(0);
            loop.Invisibility.Begin(loop.Protagonist);
            loop.Simulation.Tick(0);
            Assert.That(loop.World.Invisibility.NextId, Is.EqualTo(1));
            Assert.That(loop.Invisibility.IsAvailable, Is.False);
        }

        // ---------- what the others notice ----------

        [Test]
        public void StandingStillAndInvisible_ShowsTheResidentsPrivateMoment_OnceAsADirectObservation()
        {
            Ready();
            MoveTo(Near(Bench, 2f));
            RunTo(ResidentWaits);
            Assert.That(Keys(), Has.Member(TestMysteryContent.SightingKey), "The ordinary activity is in plain view.");
            Assert.That(Keys(), Has.No.Member(TestMysteryContent.BenchPrivateKey), "The resident sees the protagonist.");

            Execute(Invisibility.Begin(Player));
            Loop.Simulation.Tick(1);
            var seen = Known().Single(k => k.Key == TestMysteryContent.BenchPrivateKey);
            Assert.That((seen.Value, seen.Verification, seen.Speaker),
                Is.EqualTo((TestMysteryContent.BenchPrivateText, KnowledgeVerification.DirectObservation, Player)));
            Assert.That(Loop.Investigation.LatestPrivateMoment(out var count), Is.EqualTo(TestMysteryContent.BenchPrivateText));
            Assert.That(count, Is.EqualTo(1));
            Assert.That(WorldSnapshot.Validate(World), Is.Empty);

            Execute(Invisibility.Stop(Player, Invisibility.Active.Id));
            Execute(Invisibility.Begin(Player));
            Loop.Simulation.Tick(1);
            Loop.Investigation.LatestPrivateMoment(out count);
            Assert.That(count, Is.EqualTo(1));
        }

        /// <summary>Handover UNITY_T032 "AB_006 → 충돌/청각 유지", the hearing half (the collision is in PlayMode).</summary>
        [TestCase(2f, 2f, false)]
        [TestCase(2f, 0.2f, false)]
        [TestCase(2f, 0.05f, true)]
        [TestCase(2f, 0f, true)]
        public void Steps_AreStillHeard_WhileInvisible(float distance, float speed, bool seen)
        {
            Ready();
            MoveTo(Near(Bench, distance), speed);
            RunTo(ResidentWaits);
            Execute(Invisibility.Begin(Player));
            Loop.Simulation.Tick(1);
            Assert.That(Keys().Contains(TestMysteryContent.BenchPrivateKey), Is.EqualTo(seen));
            Assert.That(Invisibility.IsMakingSteps, Is.EqualTo(!seen));

            MoveTo(Near(Bench, distance));
            Loop.Simulation.Tick(1);
            Assert.That(Keys(), Has.Member(TestMysteryContent.BenchPrivateKey), "Standing still again.");
        }

        [Test]
        public void NoticesNobody_UsesSightWithinFiveMetres_AndStepsWithinThree()
        {
            Ready();
            MoveTo(Near(Bench, 6f));
            RunTo(ResidentWaits);
            Assert.That(Unnoticed(), Is.True, "Too far away to be noticed.");
            MoveTo(Near(Bench, 4f));
            Assert.That(Unnoticed(), Is.False);
            Execute(Invisibility.Begin(Player));
            Assert.That(Unnoticed(), Is.True);
            MoveTo(Near(Bench, 3.1f), 4f);
            Assert.That(Unnoticed(), Is.True, "Too far away to be heard.");
            MoveTo(Near(Bench, 2.9f), 4f);
            Assert.That(Unnoticed(), Is.False);
        }

        [Test]
        public void PrivateMoment_IsNotMadeOutFromAfar_NorAfterTheInvisibilityEnds()
        {
            Ready();
            MoveTo(Near(Bench, 3.5f));
            RunTo(ResidentWaits);
            Execute(Invisibility.Begin(Player));
            Loop.Simulation.Tick(1);
            Assert.That(Keys(), Has.No.Member(TestMysteryContent.BenchPrivateKey));
            Execute(Invisibility.Stop(Player, Invisibility.Active.Id));
            MoveTo(Near(Bench, 2f));
            Advance(GameDuration.FromSeconds(30));
            Assert.That(Keys(), Has.No.Member(TestMysteryContent.BenchPrivateKey));
        }

        [Test]
        public void AnotherPersonNearby_AlsoKeepsTheResidentFromIt()
        {
            Ready();
            MoveTo(Near(Bench, 2f));
            // The passerby walks south past the bench from 07:20: at 07:21:55 it is beside the resident.
            RunTo(GameTime.At(1, 7, 21, 50));
            Execute(Invisibility.Begin(Player));
            Advance(GameDuration.FromSeconds(5));
            Assert.That(Keys(), Has.No.Member(TestMysteryContent.BenchPrivateKey));
            Advance(GameDuration.FromSeconds(100));
            Assert.That(Keys(), Has.Member(TestMysteryContent.BenchPrivateKey), "The passerby is gone.");
        }

        [Test]
        public void TheKeepersPrivateMoment_IsAnotherOne_AndTalkingAndWorkStayPossible()
        {
            Ready();
            MoveTo(new WorldPosition(-0.6f, 0.05f, -12.6f));
            RunTo(GameTime.At(1, 7, 12));
            Execute(Invisibility.Begin(Player));
            Loop.Simulation.Tick(1);
            Assert.That(Keys(), Has.Member(TestMysteryContent.CounterPrivateKey));
            Assert.That(Execute(Loop.Commerce.StartWork()).IsCompleted, Is.True, "User decision (ADR-617): trade is unchanged.");
        }

        [Test]
        public void Invisibility_ChangesNoItem_NoPerson_AndNoPosition()
        {
            Ready();
            MoveTo(Near(Bench, 6f));
            var before = Snapshot().ActiveLoop.World;
            Execute(Invisibility.Begin(Player));
            var after = Snapshot().ActiveLoop.World;
            Assert.That(SaveJson.ToBytes(after.Items), Is.EqualTo(SaveJson.ToBytes(before.Items)));
            Assert.That(SaveJson.ToBytes(after.Npcs), Is.EqualTo(SaveJson.ToBytes(before.Npcs)));
            Assert.That(SaveJson.ToBytes(after.PlayerPose), Is.EqualTo(SaveJson.ToBytes(before.PlayerPose)));
        }

        [Test]
        public void Definition_RefusesTheSamePrivateMomentTwice()
        {
            SightingDefinition Moment(string key) => new SightingDefinition(TestMysteryContent.Resident, 0, new KnowledgeKey(key), "x",
                TestMysteryContent.PrivateProfile, TestMysteryContent.PrivateAwareness);
            Assert.That(Failure(() => new InvestigationDefinition(null, null, new[] { Moment("A.A"), Moment("A.B") })), Is.InstanceOf<ArgumentException>());
        }

        [Test]
        public void Hud_ShowsTheUseAndItsRemainingTime()
        {
            var hud = new PlayerHudReader(Loop, new ItemInteractionService(Loop.Simulation, _registry), new TelekinesisService(Loop.Simulation, _registry));
            Choose();
            Assert.That(hud.AbilityHint, Does.Contain("첫 투명화 중"));
            Advance(InvisibilityAbility.InitialDuration);
            Assert.That(hud.AbilityHint, Is.EqualTo("[F] 투명화 · 발소리는 남음"));
            Execute(Invisibility.Begin(Player));
            Assert.That(hud.AbilityHint, Is.EqualTo("투명화 중 · [F] 끄기 · 남은 게임 시간 120초"));
        }

        [Test]
        public void File_KeepsTheRunningInvisibilityAndItsRemainingTime_AndTheNextLoopStartsWithoutIt()
        {
            Ready();
            MoveTo(Near(Bench, 2f), 1f);
            RunTo(ResidentWaits);
            Execute(Invisibility.Begin(Player));
            Advance(GameDuration.FromSeconds(10));
            SaveAndLoad();
            Assert.That((Invisibility.Remaining, Uses), Is.EqualTo((GameDuration.FromSeconds(110), 1L)));
            Assert.That(Keys(), Has.No.Member(TestMysteryContent.BenchPrivateKey), "Walking.");
            MoveTo(Near(Bench, 2f));
            Loop.Simulation.Tick(1);
            Assert.That(Keys(), Has.Member(TestMysteryContent.BenchPrivateKey), "Seen during the restored invisibility.");
            Assert.That(World.Investigation.Sightings.Count(s => s.IsPrivate), Is.EqualTo(1));
            SaveAndLoad();
            Assert.That(World.Investigation.Sightings.Count(s => s.IsPrivate), Is.EqualTo(1));
            Advance(InvisibilityAbility.Duration);
            Assert.That(Invisibility.Active, Is.Null);
            Assert.That(World.Activations.RecentlyEnded.Single().EndReason, Is.EqualTo(AbilityActivationEndReason.DurationElapsed));

            Execute(Invisibility.Begin(Player));
            Execute(Loop.Termination.Restart(Player));
            Assert.That(_session.AdvanceToNextLoop().Succeeded, Is.True);
            Assert.That((World.Invisibility.Active, World.Invisibility.NextId, Uses), Is.EqualTo(((InvisibilityState)null, 1L, 0L)));
        }

        private void SaveAndLoad()
        {
            var store = new FileSessionSaveStore(Path.Combine(_folder, _sessions.Count.ToString()), _session.Id);
            var save = new SessionSaveService(store, _codec).Save(_session, SaveReasons.Manual);
            Assert.That(save.IsSaved, Is.True, save.ToString());
            var loaded = SessionSaveService.Load(store, _session.Definition, _codec);
            Assert.That(loaded.Succeeded, Is.True, loaded.ToString());
            _sessions.Add(loaded.Session);
            _session = loaded.Session;
            _registry = new EntityPresentationRegistry();
            _registry.TryBind(Player, new View(Player), out _player);
        }

        [Test]
        public void PrivateSightingSavedAsAnOrdinaryOne_IsRejected()
        {
            Ready();
            MoveTo(Near(Bench, 2f));
            RunTo(ResidentWaits);
            Execute(Invisibility.Begin(Player));
            Loop.Simulation.Tick(1);
            foreach (var isPrivate in new[] { true, false })
            {
                var data = Snapshot();
                var sightings = data.ActiveLoop.World.Investigation.Sightings;
                data.ActiveLoop.World.Investigation.Sightings = sightings.Where(s => s.IsPrivate == isPrivate).ToArray();
                data.ActiveLoop.World.Investigation.Sightings.Single(s => s.Npc == TestMysteryContent.Resident.Value).IsPrivate = !isPrivate;
                Assert.That(Failure(() => Restore(data)), Is.InstanceOf<SnapshotException>());
            }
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
            Execute(Invisibility.Begin(Player));
            var data = Snapshot();
            Assert.That(Failure(() => Restore(Snapshot())), Is.Null);
            var world = data.ActiveLoop.World;
            var state = world.Invisibility.Active;
            switch (field)
            {
                case "missing": world.Invisibility = null; break;
                case "nextId": world.Invisibility.NextId++; break;
                case "id": state.Id++; break;
                case "actor": state.Actor = TestMysteryContent.Resident.Value; break;
                case "initial": state.IsInitial = true; break;
                case "activation": state.Activation++; break;
                case "startedAt": state.StartedAt++; state.ExpiresAt++; break;
                case "expiresAt": state.ExpiresAt += 1000; break;
                case "removed": world.Invisibility.Active = null; break;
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
            Execute(Invisibility.Begin(Player));
            Advance(GameDuration.FromSeconds(1));
            Execute(Invisibility.Stop(Player, Invisibility.Active.Id));
            foreach (var reason in new[] { AbilityActivationEndReason.DurationElapsed, AbilityActivationEndReason.OutOfRange, AbilityActivationEndReason.InstantUse })
            {
                var data = Snapshot();
                data.ActiveLoop.World.Activations.RecentlyEnded.Single().EndReason = (int)reason;
                Assert.That(Failure(() => Restore(data)), Is.InstanceOf<SnapshotException>(), reason.ToString());
            }
        }

        [Test]
        public void StrictJson_RequiresTheInvisibilityStore()
        {
            Ready();
            var json = Encoding.UTF8.GetString(SaveJson.ToBytes(Snapshot()));
            var changed = json.Replace("\"Invisibility\"", "\"RemovedInvisibility\"");
            Assert.That(changed, Is.Not.EqualTo(json));
            Assert.That(Failure(() => SaveJson.FromBytes<SessionSnapshotData>(Encoding.UTF8.GetBytes(changed))), Is.TypeOf<SaveFormatException>());
        }

        private static Exception Failure(Action action)
        {
            try { action(); return null; }
            catch (Exception error) { return error; }
        }

        private sealed class View : IEntityPresentation
        {
            public View(EntityId id) => EntityId = id;

            public EntityId EntityId { get; }

            public string DebugName => "Invisibility test";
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
            Assert.That(Execute(Loop.Abilities.Select(Player, new EntityId(106))).IsCompleted, Is.True);
            Loop.Simulation.Tick(0);
            Assert.That(World.Abilities.Status, Is.EqualTo(AbilitySelectionStatus.Completed));
        }

        /// <summary>The curtain is chosen and its initial moment is over.</summary>
        private void Ready()
        {
            Choose();
            Advance(InvisibilityAbility.InitialDuration);
            Assert.That(Invisibility.Active, Is.Null);
        }

        private static WorldPosition Near(WorldPosition place, float metres) => new WorldPosition(place.X, 0.05f, place.Z + metres);

        private IEnumerable<KnowledgeKey> Keys() => Known().Select(k => k.Key);

        private bool Unnoticed()
        {
            Assert.That(World.Npcs.TryGet(TestMysteryContent.Resident, out var resident), Is.True);
            return InvestigationOperations.NoticesNobody(World, Player, resident, TestMysteryContent.PrivateAwareness, Loop.Simulation.Now);
        }

        private void MoveTo(WorldPosition position, float speed = 0)
        {
            var poses = Loop.PlayerPoses;
            Assert.That(Execute(poses.Observe(new PlayerPoseObservation(poses.Context, _player, poses.IssueSequence(), new PlayerPose(position, 0, 0, new WorldPosition(speed, 0, 0))), _registry)).IsCompleted, Is.True);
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
