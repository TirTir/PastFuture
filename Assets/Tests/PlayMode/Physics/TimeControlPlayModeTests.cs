using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Application.Entities;
using PastFuture.Application.Knowledge;
using PastFuture.Application.Loops;
using PastFuture.Application.Persistence;
using PastFuture.Bootstrap;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Perception;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Physics;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
using PastFuture.UnityAdapters.Entities;
using PastFuture.UnityAdapters.Items;
using PastFuture.UnityAdapters.Physics;
using UnityEngine.TestTools;

namespace PastFuture.Tests.PlayMode.Physics
{
    /// <summary>
    /// AB_001 on real bodies in local physics scenes (ADR-613): a stopped body stays in the air while everything else goes
    /// on, loses the forces it receives and resumes its own motion, also across pause, a replaced view and a file.
    /// UNITY_T027 "AB_001 → 대상별 시간 정책" is the Handover ID; the other tests have none.
    /// </summary>
    public sealed class TimeControlPlayModeTests
    {
        private static readonly EntityId Clock = new EntityId(101);
        private static readonly EntityId Book = new EntityId(104);
        private static readonly UnityEngine.Vector3 Start = new UnityEngine.Vector3(0f, 3f, 2f);
        private static readonly UnityEngine.Vector3 Velocity = new UnityEngine.Vector3(1f, -2f, 0.5f);
        private static readonly UnityEngine.Vector3 Spin = new UnityEngine.Vector3(0.5f, 1f, -0.25f);

        private readonly List<Rig> _rigs = new List<Rig>();
        private readonly ScheduledEventPayloadCodecs _codec = ScheduledEventPayloadCodecs.CreateDefault();
        private string _folder;

        private sealed class Pause : IGameplayPauseState
        {
            public bool IsPaused { get; set; }
        }

        private sealed class Rig
        {
            public SessionRuntime Session;
            public UnityEngine.SceneManagement.Scene Scene;
            public UnityEngine.PhysicsScene Physics;
            public EntityPresentationRegistry Registry = new EntityPresentationRegistry();
            public Pause Pause = new Pause();
            public TimeStopApplier Applier;
            public EntityView Actor;
            public FallingHazardAdapter Hazard;
            public NpcBodyAdapter[] Npcs = Array.Empty<NpcBodyAdapter>();
            public LoopRuntime Loop => Session.ActiveLoop;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (var rig in _rigs)
            {
                rig.Session.Dispose();
                yield return UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(rig.Scene);
            }

            _rigs.Clear();
            if (_folder != null && Directory.Exists(_folder))
            {
                Directory.Delete(_folder, true);
            }
        }

        [UnityTest]
        public IEnumerator UNITY_T027_StoppedBody_StaysInTheAir_LosesImpacts_AndResumesItsOwnMotion()
        {
            var rig = Create();
            var book = Flying(rig);
            var body = Rigid(book);
            var rotation = body.rotation;
            var other = Loose(rig, new UnityEngine.Vector3(5f, 3f, 2f), Velocity);
            var missile = Loose(rig, Start + UnityEngine.Vector3.left, UnityEngine.Vector3.right * 5f);

            Stop(rig, book);
            Step(rig, 50);

            Assert.That(rig.Loop.TimeControl.Active.IsFrozen, Is.True);
            Assert.That(body.position, Is.EqualTo(Start));
            Assert.That(body.rotation, Is.EqualTo(rotation));
            Assert.That(missile.linearVelocity.x, Is.LessThan(0.5f), "The stopped body is an obstacle.");
            Assert.That(other.position.x, Is.EqualTo(6f).Within(0.01), "Only the target's time stops.");
            body.AddForce(UnityEngine.Vector3.up * 1000f, UnityEngine.ForceMode.Impulse);

            Release(rig);
            rig.Applier.Step();
            Assert.That(body.linearVelocity, Is.EqualTo(Velocity), "The impact and the force were not stored.");
            Assert.That(body.angularVelocity, Is.EqualTo(Spin));
            missile.position = new UnityEngine.Vector3(-20f, 0f, 0f);
            Step(rig, 10);
            Assert.That(body.position.y, Is.EqualTo(Start.y - 0.4f).Within(0.01));
            yield return null;
        }

        [UnityTest]
        public IEnumerator Stop_EndsByItself_AfterItsGameTime_AndTheBodyGoesOn()
        {
            var rig = Create();
            var book = Flying(rig);
            Stop(rig, book);
            Step(rig, 2);
            rig.Loop.Simulation.Tick(59);
            Step(rig, 1);
            Assert.That(Rigid(book).position, Is.EqualTo(Start));

            rig.Loop.Simulation.Tick(1);
            Assert.That(rig.Loop.TimeControl.Active, Is.Null);
            rig.Applier.Step();
            Assert.That(Rigid(book).linearVelocity, Is.EqualTo(Velocity));
            Assert.That(book.IsTimeStopped, Is.False);
            yield return null;
        }

        [UnityTest]
        public IEnumerator WhilePaused_NeitherAStopNorItsEnd_ReachesTheBody()
        {
            var rig = Create();
            var book = Flying(rig);
            Stop(rig, book);
            rig.Pause.IsPaused = true;
            rig.Applier.Step();
            Assert.That(book.IsTimeStopped, Is.False);

            rig.Pause.IsPaused = false;
            Step(rig, 2);
            Assert.That(book.IsTimeStopped, Is.True);
            Release(rig);
            rig.Pause.IsPaused = true;
            rig.Applier.Step();
            Assert.That(book.IsTimeStopped, Is.True);

            rig.Pause.IsPaused = false;
            rig.Applier.Step();
            Assert.That(Rigid(book).linearVelocity, Is.EqualTo(Velocity));
            yield return null;
        }

        [UnityTest]
        public IEnumerator ReplacedView_IsFrozenAgain_AndResumesTheFirstMotion()
        {
            var rig = Create();
            var first = Flying(rig);
            Stop(rig, first);
            Step(rig, 2);
            var frozen = rig.Loop.TimeControl.Active.Frozen;
            rig.Registry.Unbind(first.Entity.Binding);
            UnityEngine.Object.DestroyImmediate(first.gameObject);

            var second = Body(rig, Book.Value);
            Step(rig, 10);
            Assert.That(second.IsTimeStopped, Is.True);
            Assert.That(Rigid(second).position, Is.EqualTo(Start));
            Assert.That(rig.Loop.TimeControl.Active.Frozen, Is.EqualTo(frozen), "The motion is reported once.");

            Release(rig);
            rig.Applier.Step();
            Assert.That(Rigid(second).linearVelocity, Is.EqualTo(Velocity));
            Assert.That(Rigid(second).angularVelocity, Is.EqualTo(Spin));
            yield return null;
        }

        [UnityTest]
        public IEnumerator FileSave_RightAfterTheStop_RestoresTheFrozenBodyAndItsRemainingTime()
        {
            var rig = Create();
            var book = Flying(rig);
            Stop(rig, book);
            rig.Loop.TimeControl.PrepareSave(); // no physics step ran since the Command
            Assert.That(book.IsTimeStopped && rig.Loop.TimeControl.Active.IsFrozen, Is.True);
            rig.Loop.Simulation.Tick(20);

            var restored = SaveAndLoad(rig);
            Assert.That(restored.Loop.TimeControl.Remaining, Is.EqualTo(GameDuration.FromSeconds(40)));
            var again = Body(restored, Book.Value);
            Step(restored, 10);
            Assert.That(again.IsTimeStopped, Is.True);
            Assert.That(Rigid(again).position, Is.EqualTo(Start));

            restored.Loop.Simulation.Tick(40);
            restored.Applier.Step();
            Assert.That(Rigid(again).linearVelocity, Is.EqualTo(Velocity));
            Assert.That(Rigid(again).angularVelocity, Is.EqualTo(Spin));
            yield return null;
        }

        [UnityTest]
        public IEnumerator StoppedFallingPot_LetsTheNpcWalkAway_AndOnlyThenLands()
        {
            var rig = CreateFall(walksAway: true);
            Fall(rig, 25);
            var pot = rig.Hazard.GetComponent<ItemView>();
            var height = Rigid(pot).position.y;
            var speed = Rigid(pot).linearVelocity.y;
            Assert.That(speed, Is.LessThan(-3f), "The pot must really be falling.");

            Stop(rig, pot);
            Step(rig, 300);
            Assert.That(Rigid(pot).position.y, Is.EqualTo(height).Within(0.0001));
            Assert.That(Status(rig), Is.EqualTo(FallingHazardStatus.Falling));
            Assert.That(rig.Npcs[0].GetComponent<UnityEngine.Rigidbody>().position.x, Is.LessThan(-2f), "NPCs are not stopped.");

            Release(rig);
            rig.Applier.Step();
            Assert.That(Rigid(pot).linearVelocity.y, Is.EqualTo(speed).Within(0.0001));
            Step(rig, 200);
            Assert.That(Rigid(pot).position.y, Is.LessThan(0.5f));
            Assert.That(Status(rig), Is.EqualTo(FallingHazardStatus.Settled));
            Assert.That(rig.Loop.World.Health.InjuryCount, Is.Zero);
            Assert.That(rig.Loop.World.Perception.Witnesses.Any(w => rig.Loop.World.Perception.TryGetStimulus(w.Stimulus, out var s)
                && s.Kind == StimulusKind.AnomalousMotion), Is.True, "A pot hanging in the air is seen.");
            Assert.That(WorldSnapshot.Validate(rig.Loop.World), Is.Empty);
            yield return null;
        }

        [UnityTest]
        public IEnumerator StoppedFallingPot_StillInjuresTheNpcWhoStayed()
        {
            var rig = CreateFall(walksAway: false);
            Fall(rig, 25);
            Stop(rig, rig.Hazard.GetComponent<ItemView>());
            Step(rig, 100);
            Assert.That(rig.Loop.World.Health.InjuryCount, Is.Zero);

            Release(rig);
            Step(rig, 100);
            Assert.That(rig.Loop.World.Health.InjuryCount, Is.EqualTo(1), "A stop delays the fall; it does not decide a rescue.");
            Assert.That(WorldSnapshot.Validate(rig.Loop.World), Is.Empty);
            yield return null;
        }

        [UnityTest]
        public IEnumerator PotStoppedBeforeItsRelease_FallsWhenItsTimeGoesOn()
        {
            var rig = CreateFall(walksAway: false);
            rig.Loop.Simulation.Tick(4);
            Step(rig, 1);
            var pot = rig.Hazard.GetComponent<ItemView>();
            Stop(rig, pot);
            Step(rig, 100);
            Assert.That(Status(rig), Is.EqualTo(FallingHazardStatus.ReleaseRequested));
            Assert.That(Rigid(pot).position.y, Is.EqualTo(5f).Within(0.0001));

            Release(rig);
            Step(rig, 25);
            Assert.That(Status(rig), Is.EqualTo(FallingHazardStatus.Falling));
            Assert.That(Rigid(pot).position.y, Is.LessThan(4.5f));
            yield return null;
        }

        private Rig Create(SessionRuntime session = null, SessionDefinition definition = null)
        {
            var rig = new Rig { Session = session ?? SessionRuntime.CreateNew(definition ?? MainScenarioContent.CreateSessionDefinition()) };
            _rigs.Add(rig);
            rig.Scene = UnityEngine.SceneManagement.SceneManager.CreateScene("TimePhysics-" + Guid.NewGuid().ToString("N"),
                new UnityEngine.SceneManagement.CreateSceneParameters(UnityEngine.SceneManagement.LocalPhysicsMode.Physics3D));
            rig.Physics = UnityEngine.PhysicsSceneExtensions.GetPhysicsScene(rig.Scene);
            if (rig.Session.ActiveLoop == null)
            {
                rig.Session.StartFirstLoop();
            }

            rig.Loop.Simulation.SetTimeScale(1);
            rig.Actor = Entity(rig, new UnityEngine.GameObject("Time actor"), rig.Loop.Protagonist);
            if (rig.Loop.World.Abilities.Status != AbilitySelectionStatus.Completed)
            {
                Execute(rig, rig.Loop.Abilities.Select(rig.Loop.Protagonist, Clock));
                for (var i = 0; i < 4 && rig.Loop.World.Abilities.Status != AbilitySelectionStatus.Completed; i++)
                {
                    rig.Loop.Simulation.Tick(0);
                }

                rig.Loop.Simulation.Tick(TimeControlAbility.InitialDuration.Milliseconds / 1000.0);
                Assert.That(rig.Loop.TimeControl.IsAvailable && rig.Loop.TimeControl.Active == null, Is.True);
            }

            rig.Applier = new TimeStopApplier(rig.Loop.TimeControl, rig.Registry, rig.Pause);
            return rig;
        }

        /// <summary>The falling-pot fixture with AB_001, and optionally an NPC who leaves the spot at 6 s.</summary>
        private Rig CreateFall(bool walksAway)
        {
            var original = FallingPotTestContent.CreateSession().Loop;
            var walk = new List<NpcRoutineStep>(original.Npcs[0].Steps);
            if (walksAway)
            {
                walk = new List<NpcRoutineStep>
                {
                    new NpcRoutineStep("Test.Leave", new GameTime(6000), new WorldPosition(-3f, 0f, 0f), new GameDuration(3000), new GameDuration(1000))
                };
            }

            var npcs = new[] { new NpcRoutineDefinition("Test.Pot.Walk", FallingPotTestContent.Npc, new WorldPosition(0f, 0f, 0f), walk.ToArray()), original.Npcs[1] };
            var rig = Create(definition: new SessionDefinition(new ContentVersion("PastFuture.Test.TimeFall", walksAway ? 1 : 2),
                new LoopDefinition("Loop.Test.TimeFall", original.Protagonist, AbilitySelectionPolicy.PreselectedTestOnly,
                    new[] { new AbilityDefinition(TimeControlAbility.Id, new EntityId(900101), "Test Clock", "Time") }, null,
                    original.InitialActors, npcs, original.FallingHazards,
                    perception: new PerceptionProfile(15, 1.6f, 1, Array.Empty<OccluderBox>(), 5))));
            rig.Npcs = original.InitialActors.Select(id => Npc(rig, id)).ToArray();
            var floor = UnityEngine.GameObject.CreatePrimitive(UnityEngine.PrimitiveType.Cube);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(floor, rig.Scene);
            floor.transform.position = new UnityEngine.Vector3(0f, -0.25f, 0f);
            floor.transform.localScale = new UnityEngine.Vector3(30f, 0.5f, 30f);
            rig.Hazard = Body(rig, FallingPotTestContent.Pot.Value).gameObject.AddComponent<FallingHazardAdapter>();
            rig.Hazard.enabled = false;
            rig.Hazard.Initialize(rig.Loop.FallingHazards, rig.Registry);
            return rig;
        }

        private static NpcBodyAdapter Npc(Rig rig, EntityId id)
        {
            var go = new UnityEngine.GameObject("Time NPC " + id.Value);
            Entity(rig, go, id);
            var collider = go.AddComponent<UnityEngine.CapsuleCollider>();
            collider.height = 2f;
            collider.radius = 0.35f;
            collider.center = new UnityEngine.Vector3(0f, 1f, 0f);
            go.AddComponent<UnityEngine.Rigidbody>();
            var adapter = go.AddComponent<NpcBodyAdapter>();
            adapter.enabled = false;
            adapter.Initialize(rig.Loop);
            return adapter;
        }

        private static void Fall(Rig rig, int steps)
        {
            rig.Loop.Simulation.Tick(5);
            Step(rig, steps);
            Assert.That(Status(rig), Is.EqualTo(FallingHazardStatus.Falling));
        }

        private static FallingHazardStatus Status(Rig rig) => rig.Loop.World.FallingHazards.GetAll().Single().Status;

        private static void Step(Rig rig, int count)
        {
            for (var i = 0; i < count; i++)
            {
                foreach (var npc in rig.Npcs)
                {
                    npc.Step();
                }

                rig.Applier.Step();
                rig.Hazard?.Step();
                UnityEngine.Physics.SyncTransforms();
                rig.Physics.Simulate(0.02f);
                rig.Loop.Simulation.Tick(0.02);
            }
        }

        private Rig SaveAndLoad(Rig rig)
        {
            _folder = Path.Combine(Path.GetTempPath(), "PastFutureTimeStop", Guid.NewGuid().ToString("N"));
            var store = SessionSaveStoreFactory.Create(_folder, rig.Session.Id);
            Assert.That(new SessionSaveService(store, _codec).Save(rig.Session, SaveReasons.Manual).IsSaved, Is.True);
            var load = SessionSaveService.Load(store, rig.Session.Definition, _codec);
            Assert.That(load.Succeeded, Is.True, load.ToString());
            return Create(load.Session);
        }

        private static ItemView Flying(Rig rig)
        {
            var item = Body(rig, Book.Value);
            var body = Rigid(item);
            body.position = Start;
            body.linearVelocity = Velocity;
            body.angularVelocity = Spin;
            return item;
        }

        private static ItemView Body(Rig rig, long id)
        {
            var go = UnityEngine.GameObject.CreatePrimitive(UnityEngine.PrimitiveType.Cube);
            go.transform.localScale = UnityEngine.Vector3.one * 0.4f;
            var entity = Entity(rig, go, new EntityId(id));
            var body = go.AddComponent<UnityEngine.Rigidbody>();
            Assert.That(rig.Loop.World.Items.TryGetMass(entity.EntityId, out var mass), Is.True);
            body.mass = (float)mass.Kilograms;
            body.useGravity = false;
            body.linearDamping = 0f;
            body.angularDamping = 0f;
            var item = go.AddComponent<ItemView>();
            if (rig.Loop.World.Items.TryGetSpatial(entity.EntityId, out var state))
            {
                body.position = Vector(state.Pose.Position);
                body.linearVelocity = Vector(state.Pose.Velocity);
                var reporter = go.AddComponent<ItemSpatialReporter>();
                reporter.enabled = false;
                reporter.Initialize(rig.Loop.ItemSpatial, rig.Registry);
            }

            return item;
        }

        /// <summary>A body without an Entity, so nothing can stop it.</summary>
        private static UnityEngine.Rigidbody Loose(Rig rig, UnityEngine.Vector3 position, UnityEngine.Vector3 velocity)
        {
            var go = UnityEngine.GameObject.CreatePrimitive(UnityEngine.PrimitiveType.Cube);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, rig.Scene);
            go.transform.localScale = UnityEngine.Vector3.one * 0.2f;
            go.transform.position = position;
            var body = go.AddComponent<UnityEngine.Rigidbody>();
            body.useGravity = false;
            body.linearDamping = 0f;
            body.linearVelocity = velocity;
            return body;
        }

        private static EntityView Entity(Rig rig, UnityEngine.GameObject go, EntityId id)
        {
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, rig.Scene);
            var entity = go.AddComponent<EntityView>();
            entity.SetUnboundEntityId(id);
            Assert.That(entity.BindTo(rig.Registry), Is.EqualTo(BindResult.Bound));
            return entity;
        }

        private static void Stop(Rig rig, ItemView item)
        {
            var feet = rig.Loop.World.PlayerPose.Current?.Pose.Position ?? new WorldPosition(0f, 0f, 3f);
            var receipt = Execute(rig, rig.Loop.TimeControl.Stop(rig.Actor.Binding, feet, item.Entity.Binding, 4f, rig.Registry));
            Assert.That(receipt.IsCompleted, Is.True, receipt.ToString());
        }

        private static void Release(Rig rig)
        {
            var receipt = Execute(rig, rig.Loop.TimeControl.Release(rig.Loop.Protagonist, rig.Loop.TimeControl.Active.Id));
            Assert.That(receipt.IsCompleted, Is.True, receipt.ToString());
        }

        private static CommandReceipt Execute(Rig rig, CommandSubmission command)
        {
            Assert.That(command.IsAccepted, Is.True, command.ToString());
            rig.Loop.Simulation.Tick(0);
            Assert.That(rig.Loop.Simulation.TryGetReceipt(command.Id, out var receipt), Is.True);
            return receipt;
        }

        private static UnityEngine.Rigidbody Rigid(ItemView item) => item.GetComponent<UnityEngine.Rigidbody>();

        private static UnityEngine.Vector3 Vector(WorldPosition p) => new UnityEngine.Vector3(p.X, p.Y, p.Z);
    }
}
