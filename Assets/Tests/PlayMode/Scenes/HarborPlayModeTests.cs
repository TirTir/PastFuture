using System;
using System.Collections;
using NUnit.Framework;
using PastFuture.Application.Content;
using PastFuture.Application.Spatial;
using PastFuture.Application.Streaming;
using PastFuture.Bootstrap;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Presentation.Player;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace PastFuture.Tests.PlayMode.Scenes
{
    // ADR-628 (M6 step 2). Handover ID 없음. Real keys through the Bootstrap scene; the clock runs at the default 20x.
    public sealed class HarborPlayModeTests : UnityEngine.InputSystem.InputTestFixture
    {
        private const double Walk = 3.0, Sprint = 5.5, Scale = 20.0;
        private DevelopmentStartup _override;
        private UnityEngine.InputSystem.Keyboard _keyboard;
        private CompositionRoot _root;
        private GameBootstrapper _bootstrap;
        private FirstPersonPlayerRig Rig => UnityEngine.Object.FindFirstObjectByType<FirstPersonPlayerRig>();
        private SliceStreamingHost Host => _bootstrap.Streaming;

        [SetUp]
        public void SetUpHarbor()
        {
            _bootstrap = null; _root = null;
            _override = GameBootstrapper.BootstrapSceneStartupOverride; GameBootstrapper.BootstrapSceneStartupOverride = null;
            _keyboard = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            GameBootstrapper.BootstrapSceneStartupOverride = _override;
            foreach (var b in UnityEngine.Object.FindObjectsByType<GameBootstrapper>(UnityEngine.FindObjectsSortMode.None)) UnityEngine.Object.Destroy(b.gameObject);
            yield return null;
            yield return Wait(() => UnityEngine.Object.FindObjectsByType<StreamingCleanup>(UnityEngine.FindObjectsSortMode.None).Length == 0, 10);
            var empty = SceneManager.GetSceneByName("HarborTestsEmpty"); if (!empty.isLoaded) empty = SceneManager.CreateScene("HarborTestsEmpty");
            SceneManager.SetActiveScene(empty);
            for (var i = SceneManager.sceneCount - 1; i >= 0; i--) { var s = SceneManager.GetSceneAt(i); if (s != empty && s.isLoaded) yield return SceneManager.UnloadSceneAsync(s); }
        }

        private IEnumerator Wait(Func<bool> done, float seconds = 10)
        {
            var until = UnityEngine.Time.realtimeSinceStartup + seconds;
            while (!done() && UnityEngine.Time.realtimeSinceStartup < until) yield return null;
            Assert.That(done(), Is.True, "Timed out. " + Host?.Error + " player=" + (Rig != null ? Rig.transform.position.ToString() : "inactive")
                + " harbor=" + Host?.Policy?.Get(SliceRegions.Harbor).Status + " lane=" + Host?.Policy?.Get(SliceRegions.Lane).Status);
        }

        private IEnumerator Open()
        {
            yield return SceneManager.LoadSceneAsync("Bootstrap", LoadSceneMode.Single);
            _bootstrap = UnityEngine.Object.FindFirstObjectByType<GameBootstrapper>(); _root = _bootstrap.Root;
            yield return Wait(() => Host.Ready && Rig != null);
            _root.Loop.Abilities.Select(_root.Loop.Protagonist, new EntityId(109));
            yield return Wait(() => _root.Loop.Lifecycle == LoopLifecycleState.Running);
            yield return new UnityEngine.WaitForSeconds(2);
        }

        private void Place(float x, float z, float yaw = 180) => Rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(x, 0.05f, z), yaw));
        private RegionStatus Status(string region) => Host.Policy.Get(region).Status;

        /// <summary>Holds the keys until the player passes <paramref name="targetZ"/>; returns real seconds and game time spent.</summary>
        private IEnumerator Measure(float targetZ, bool sprint, float timeout, double[] result)
        {
            var startReal = UnityEngine.Time.realtimeSinceStartupAsDouble; var startGame = _root.Simulation.Now;
            if (sprint) Press(_keyboard.leftShiftKey);
            Press(_keyboard.wKey);
            yield return Wait(() => Rig.transform.position.z < targetZ, timeout);
            Release(_keyboard.wKey); if (sprint) Release(_keyboard.leftShiftKey);
            result[0] = UnityEngine.Time.realtimeSinceStartupAsDouble - startReal;
            result[1] = (_root.Simulation.Now.Milliseconds - startGame.Milliseconds) / 1000.0;
            yield return null;
        }

        [UnityTest]
        public IEnumerator WalkingFromTheLaneThroughTheDoorToTheHarborSquare_TakesTheRouteTimeAndStreamsTheHarborIn()
        {
            yield return Open();
            // The test resident stands at home (0, -33.5) in front of the door until 07:10; start just south of it so a
            // straight walk is measured (the full room-to-square length is checked in WalkingRouteTests).
            Place(0, -34.8f);
            yield return Wait(() => Status(SliceRegions.Harbor) == RegionStatus.Active);
            yield return null;
            var start = new WorldPosition(0, 0.05f, -34.8f);
            var measured = new double[2];
            yield return Measure(-100, false, 60, measured);
            var p = Rig.transform.position;
            var end = new WorldPosition(p.x, 0.05f, p.z);
            Assert.That(_root.Loop.Definition.City.TryFindWalkingRoute(start, end, out var route), Is.True);
            Assert.That(route.Sites, Is.EqualTo(new[]
                { MainCityContent.ResidentialLaneSite, MainCityContent.HarborRoadSite, MainCityContent.HarborSquareSite }));
            UnityEngine.Debug.Log($"[PastFuture.Measure] walk lane->square metres={route.Metres:F2} real={measured[0]:F2}s game={measured[1]:F0}s "
                + $"expectedReal={route.RealSeconds(Walk):F2}s expectedGame={route.EstimateGameDuration(Walk, Scale).Milliseconds / 1000.0:F0}s");
            Assert.That(measured[0], Is.EqualTo(route.RealSeconds(Walk)).Within(route.RealSeconds(Walk) * 0.1), "real walking time");
            Assert.That(measured[1], Is.EqualTo(measured[0] * Scale).Within(measured[0] * Scale * 0.1), "the clock runs 20x while walking");
            Assert.That(measured[1], Is.EqualTo(route.EstimateGameDuration(Walk, Scale).Milliseconds / 1000.0).Within(route.EstimateGameDuration(Walk, Scale).Milliseconds / 1000.0 * 0.15));
            Assert.That(Status(SliceRegions.Harbor), Is.EqualTo(RegionStatus.Active));
            yield return Wait(() => Status(SliceRegions.Room) == RegionStatus.Unloaded && Status(SliceRegions.Lane) == RegionStatus.Unloaded, 15);
            Assert.That(LocationQueries.TryLocatePlayer(_root.Loop, out var at), Is.True);
            Assert.That((at.District, at.Site), Is.EqualTo((MainCityContent.Harbor, MainCityContent.HarborSquareSite)));
            Assert.That(UnityEngine.Object.FindObjectsByType<FirstPersonPlayerRig>(UnityEngine.FindObjectsSortMode.None).Length, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator SprintingDownTheHarborRoad_IsFasterInRealAndGameTime()
        {
            yield return Open();
            Place(0, -34.8f);
            yield return Wait(() => Status(SliceRegions.Harbor) == RegionStatus.Active && Status(SliceRegions.Lane) == RegionStatus.Active);
            yield return null;
            var measured = new double[2];
            yield return Measure(-96, true, 30, measured);
            var metres = 96.0 - 34.8;
            UnityEngine.Debug.Log($"[PastFuture.Measure] sprint lane->square metres={metres:F2} real={measured[0]:F2}s game={measured[1]:F0}s expectedReal={metres / Sprint:F2}s");
            Assert.That(measured[0], Is.EqualTo(metres / Sprint).Within(metres / Sprint * 0.1));
            Assert.That(measured[1], Is.EqualTo(measured[0] * Scale).Within(measured[0] * Scale * 0.1));
        }

        [UnityTest]
        public IEnumerator TheLaneDoor_StaysClosedUntilTheHarborIsLoaded()
        {
            yield return Open();
            Assert.That(Status(SliceRegions.Harbor), Is.EqualTo(RegionStatus.Unloaded));
            var guard = UnityEngine.GameObject.Find("RegionBoundaryGuard_" + SliceRegions.Lane + "_" + SliceRegions.Harbor);
            Assert.That(guard, Is.Not.Null);
            Assert.That(guard.activeSelf, Is.True, "harbor not loaded yet");
            Place(0, -30);
            yield return Wait(() => Status(SliceRegions.Harbor) == RegionStatus.Active && Status(SliceRegions.Lane) == RegionStatus.Active);
            yield return null;
            Assert.That(guard.activeSelf, Is.False);
            Assert.That(UnityEngine.GameObject.Find("RegionBoundaryGuard"), Is.Not.Null, "the room door guard keeps its name");
        }

        [UnityTest]
        public IEnumerator F5F8InTheHarborSquare_RestoresThePlayerThere_AndF9StartsTheNextLoopInTheStartRoom()
        {
            yield return Open();
            Place(0, -30);
            yield return Wait(() => Status(SliceRegions.Harbor) == RegionStatus.Active);
            Place(-4, -108, 90);
            yield return Wait(() => Status(SliceRegions.Lane) == RegionStatus.Unloaded && Status(SliceRegions.Room) == RegionStatus.Unloaded, 15);
            PressAndRelease(_keyboard.f5Key);
            yield return Wait(() => _root.LastSave != null && _root.LastSave.IsSaved);
            var saved = _root.World.PlayerPose.Current.Pose; var session = _root.Session; var rig = Rig;
            Assert.That(saved.Position.Z, Is.EqualTo(-108).Within(0.2f));
            Place(-4, -100, 0);
            PressAndRelease(_keyboard.f8Key);
            yield return Wait(() => _root.Session != session && Host.Ready && Rig != null && Rig != rig, 15);
            Assert.That(_root.World.PlayerPose.Current.Pose, Is.EqualTo(saved));
            Assert.That(UnityEngine.Vector3.Distance(Rig.transform.position, new UnityEngine.Vector3(saved.Position.X, saved.Position.Y, saved.Position.Z)), Is.LessThan(0.2f));
            Assert.That(Status(SliceRegions.Harbor), Is.EqualTo(RegionStatus.Active));
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("HarborTest"));
            Assert.That(LocationQueries.TryLocatePlayer(_root.Loop, out var at) && at.Site == MainCityContent.HarborSquareSite, Is.True);

            var loop = _root.Loop; rig = Rig;
            PressAndRelease(_keyboard.f9Key);
            yield return Wait(() => _root.Loop != loop && Host.Ready && Rig != null && Rig != rig, 15);
            Assert.That(_root.Loop.Id, Is.EqualTo(new LoopId(2)));
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("StartRoom"));
            Assert.That(UnityEngine.Vector3.Distance(Rig.transform.position, new UnityEngine.Vector3(0, 0.05f, -0.6f)), Is.LessThan(0.15f));
            Assert.That(Status(SliceRegions.Harbor), Is.EqualTo(RegionStatus.Unloaded));
            Assert.That(LocationQueries.TryLocatePlayer(_root.Loop, out var next) && next.Site == MainCityContent.StartRoomSite, Is.True);
        }
    }
}
