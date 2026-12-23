using System;
using System.Collections;
using NUnit.Framework;
using PastFuture.Application.Content;
using PastFuture.Application.Streaming;
using PastFuture.Bootstrap;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Presentation.Player;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace PastFuture.Tests.PlayMode.Scenes
{
    // ADR-630 (M6 step 4). Handover ID 없음. Through the Bootstrap scene: the shed keeper's body exists exactly while the
    // keeper is in an active region (SLOD0), leaves when the keeper walks out of them and comes back at its place on the
    // route when the region loads. The walk itself never changes.
    public sealed class NpcLodPlayModeTests : UnityEngine.InputSystem.InputTestFixture
    {
        private static readonly EntityId Keeper = HarborShedContent.Keeper;
        private DevelopmentStartup _override;
        private CompositionRoot _root;
        private GameBootstrapper _bootstrap;
        private FirstPersonPlayerRig Rig => UnityEngine.Object.FindFirstObjectByType<FirstPersonPlayerRig>();
        private SliceStreamingHost Host => _bootstrap.Streaming;

        [SetUp]
        public void SetUpLod()
        {
            _bootstrap = null; _root = null;
            _override = GameBootstrapper.BootstrapSceneStartupOverride; GameBootstrapper.BootstrapSceneStartupOverride = null;
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            GameBootstrapper.BootstrapSceneStartupOverride = _override;
            foreach (var b in UnityEngine.Object.FindObjectsByType<GameBootstrapper>(UnityEngine.FindObjectsSortMode.None)) UnityEngine.Object.Destroy(b.gameObject);
            yield return null;
            yield return Wait(() => UnityEngine.Object.FindObjectsByType<StreamingCleanup>(UnityEngine.FindObjectsSortMode.None).Length == 0, 10);
            var empty = SceneManager.GetSceneByName("NpcLodTestsEmpty"); if (!empty.isLoaded) empty = SceneManager.CreateScene("NpcLodTestsEmpty");
            SceneManager.SetActiveScene(empty);
            for (var i = SceneManager.sceneCount - 1; i >= 0; i--) { var s = SceneManager.GetSceneAt(i); if (s != empty && s.isLoaded) yield return SceneManager.UnloadSceneAsync(s); }
        }

        private IEnumerator Wait(Func<bool> done, float seconds = 10)
        {
            var until = UnityEngine.Time.realtimeSinceStartup + seconds;
            while (!done() && UnityEngine.Time.realtimeSinceStartup < until) yield return null;
            Assert.That(done(), Is.True, "Timed out. " + Host?.Error + " keeper=" + (_root != null ? Logical().ToString() : "?")
                + " lane=" + Host?.Policy?.Get(SliceRegions.Lane).Status + " harbor=" + Host?.Policy?.Get(SliceRegions.Harbor).Status + " now=" + _root?.Simulation.Now);
        }

        private IEnumerator Open()
        {
            yield return SceneManager.LoadSceneAsync("Bootstrap", LoadSceneMode.Single);
            _bootstrap = UnityEngine.Object.FindFirstObjectByType<GameBootstrapper>(); _root = _bootstrap.Root;
            yield return Wait(() => Host.Ready && Rig != null);
            _root.Loop.Abilities.Select(_root.Loop.Protagonist, new EntityId(109));
            yield return Wait(() => _root.Loop.Lifecycle == LoopLifecycleState.Running);
        }

        private NpcState State { get { _root.Loop.World.Npcs.TryGet(Keeper, out var s); return s; } }
        private WorldPosition Logical() => State.PositionAt(_root.Simulation.Now);
        private UnityEngine.GameObject Body => UnityEngine.GameObject.Find("NPC_" + Keeper.Value);
        private RegionStatus Status(string region) => Host.Policy.Get(region).Status;

        private int Bodies()
        {
            var count = 0;
            foreach (var t in UnityEngine.Object.FindObjectsByType<UnityEngine.Transform>(UnityEngine.FindObjectsSortMode.None))
                if (t.name == "NPC_" + Keeper.Value) count++;
            return count;
        }

        [UnityTest]
        public IEnumerator TheKeeperLosesItsBodyWalkingOutOfTheLane_AndGetsItBackOnTheRoadWhenTheHarborLoads()
        {
            yield return Open();
            Rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(0, 0.05f, -8), 180));
            yield return Wait(() => Status(SliceRegions.Lane) == RegionStatus.Active && Status(SliceRegions.Harbor) == RegionStatus.Unloaded, 15);
            yield return Wait(() => Body != null);
            Assert.That(NpcSimulationLod.For(_root.Loop, Host.Policy, Keeper), Is.EqualTo(NpcSimulationLevel.Detailed), "at home in the lane");

            // Hurry until the keeper has walked out of the lane through its south door.
            _root.Simulation.SetTimeScale(600);
            yield return Wait(() => State.Status == NpcRoutineStatus.Moving && Logical().Z < -37f, 30);
            _root.Simulation.SetTimeScale(20);
            yield return null;
            yield return null;
            Assert.That(Status(SliceRegions.Harbor), Is.EqualTo(RegionStatus.Unloaded));
            Assert.That(NpcSimulationLod.For(_root.Loop, Host.Policy, Keeper), Is.EqualTo(NpcSimulationLevel.Logical));
            Assert.That(Body, Is.Null, "no body outside the active regions");
            var walk = State;

            // Go to the square: the harbor loads while the keeper is still on the road.
            Rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(-6, 0.05f, -100), 0));
            yield return Wait(() => Status(SliceRegions.Harbor) == RegionStatus.Active, 15);
            yield return Wait(() => Body != null, 5);
            yield return new UnityEngine.WaitForFixedUpdate();
            Assert.That(State.Status, Is.EqualTo(NpcRoutineStatus.Moving), "still walking: " + _root.Simulation.Now);
            Assert.That((State.StepIndex, State.StartedAt, State.EndsAt), Is.EqualTo((walk.StepIndex, walk.StartedAt, walk.EndsAt)), "the walk is the same walk");
            var p = Body.transform.position;
            var at = Logical();
            Assert.That(new UnityEngine.Vector3(p.x - at.X, p.y - at.Y, p.z - at.Z).magnitude, Is.LessThan(0.2f), "the body is where the walk is");
            Assert.That(at.Z, Is.InRange(-96f, -36f), "on the harbor road, not at either end of the walk");
            Assert.That(Bodies(), Is.EqualTo(1));
            Assert.That(NpcSimulationLod.For(_root.Loop, Host.Policy, Keeper), Is.EqualTo(NpcSimulationLevel.Detailed));
        }
    }
}
