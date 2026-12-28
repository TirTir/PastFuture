using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Content;
using PastFuture.Application.Streaming;
using PastFuture.Bootstrap;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
using PastFuture.Presentation.Player;
using PastFuture.UnityAdapters.Entities;
using Unity.Profiling;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace PastFuture.Tests.PlayMode.Load
{
    /// <summary>
    /// Frame times of the greybox city (ADR-636, M6 step 9). A measurement, not a pass or fail: a slow frame never fails it, only a
    /// place or crowd that could not be set up. Explicit, so the ordinary test runs skip it; run it by name in a Mac Development
    /// Player (<c>-testPlatform StandaloneOSX -testFilter PastFuture.Tests.PlayMode.Load.FrameLoadMeasurements</c>). Numbers go to the
    /// log as "[PastFuture.Measure] frame …". The frame rate is not capped. Keep the player window in front: macOS makes a covered window wait
    /// about a second for a frame now and then, so a run with unfocusedFrames above 0 does not count.
    /// </summary>
    [Explicit("Load measurement, run by name (ADR-636).")]
    public sealed class FrameLoadMeasurements : UnityEngine.InputSystem.InputTestFixture
    {
        private const long FirstWalker = 920_000;
        private DevelopmentStartup _override;
        private bool _runInBackground;
        private int _targetFrameRate, _vSync;
        private UnityEngine.InputSystem.Keyboard _keyboard;
        private GameBootstrapper _bootstrap;
        private CompositionRoot _root;
        private FirstPersonPlayerRig _rig;

        [SetUp]
        public void SetUpMeasurement()
        {
            _override = GameBootstrapper.BootstrapSceneStartupOverride;
            _runInBackground = UnityEngine.Application.runInBackground; UnityEngine.Application.runInBackground = true;
            _targetFrameRate = UnityEngine.Application.targetFrameRate; UnityEngine.Application.targetFrameRate = -1;
            _vSync = UnityEngine.QualitySettings.vSyncCount; UnityEngine.QualitySettings.vSyncCount = 0;
            _keyboard = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            GameBootstrapper.BootstrapSceneStartupOverride = _override;
            UnityEngine.Application.runInBackground = _runInBackground;
            UnityEngine.Application.targetFrameRate = _targetFrameRate;
            UnityEngine.QualitySettings.vSyncCount = _vSync;
            foreach (var b in UnityEngine.Object.FindObjectsByType<GameBootstrapper>(UnityEngine.FindObjectsSortMode.None)) UnityEngine.Object.Destroy(b.gameObject);
            yield return null;
            yield return Wait(() => UnityEngine.Object.FindObjectsByType<StreamingCleanup>(UnityEngine.FindObjectsSortMode.None).Length == 0, 10);
            var empty = SceneManager.GetSceneByName("FrameLoadEmpty"); if (!empty.isLoaded) empty = SceneManager.CreateScene("FrameLoadEmpty");
            SceneManager.SetActiveScene(empty);
            for (var i = SceneManager.sceneCount - 1; i >= 0; i--) { var s = SceneManager.GetSceneAt(i); if (s != empty && s.isLoaded && !s.name.StartsWith("InitTestScene", StringComparison.Ordinal)) yield return SceneManager.UnloadSceneAsync(s); }
        }

        private IEnumerator Wait(Func<bool> done, float seconds)
        {
            var until = UnityEngine.Time.realtimeSinceStartup + seconds;
            while (!done() && UnityEngine.Time.realtimeSinceStartup < until) yield return null;
            Assert.That(done(), Is.True, "Timed out at " + (_rig != null ? _rig.transform.position.ToString() : "no rig") + " " + _root?.Simulation.Now + " " + _bootstrap?.Streaming?.Error);
        }

        private IEnumerator Open(SessionDefinition definition)
        {
            if (!UnityEngine.Application.isEditor)
            {
                UnityEngine.Screen.SetResolution(1920, 1080, UnityEngine.FullScreenMode.Windowed);
                yield return new UnityEngine.WaitForSecondsRealtime(1);
            }

            GameBootstrapper.BootstrapSceneStartupOverride = definition == null ? null : new DevelopmentStartup("Main", definition, null, "StartRoom");
            yield return SceneManager.LoadSceneAsync("Bootstrap", LoadSceneMode.Single);
            _bootstrap = UnityEngine.Object.FindFirstObjectByType<GameBootstrapper>(); _root = _bootstrap.Root;
            yield return Wait(() => _bootstrap.Streaming.Ready, 20);
            _rig = UnityEngine.Object.FindFirstObjectByType<FirstPersonPlayerRig>();
            _root.Loop.Abilities.Select(_root.Loop.Protagonist, new EntityId(109));
            yield return Wait(() => _root.Loop.Lifecycle == LoopLifecycleState.Running, 10);
        }

        private void Place(float x, float z, float yaw) => _rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(x, 0.05f, z), yaw));
        private bool Active(string region) => _bootstrap.Streaming.Policy.Get(region).Status == RegionStatus.Active;

        /// <summary>Records every frame until <paramref name="done"/>; frames with a region loading or unloading are also counted apart.
        /// <paramref name="begin"/> runs once the recorders are ready.</summary>
        private IEnumerator Measure(string name, Func<bool> done, float timeout, Action begin = null)
        {
            var all = new List<double>(200_000); var loading = new List<double>(20_000); var main = new List<double>(200_000); var gpu = new List<double>(200_000);
            var timings = new UnityEngine.FrameTiming[1];
            using (var allocated = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame"))
            using (var draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count"))
            using (var triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count"))
            using (var used = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Total Used Memory"))
            using (var system = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "System Used Memory"))
            {
                yield return null; yield return null;
                begin?.Invoke();
                var start = UnityEngine.Time.realtimeSinceStartupAsDouble; var collections = GC.CollectionCount(0); long bytes = 0; var unfocused = 0;
                var busy = _bootstrap.Streaming.Policy.InFlight != null;
                while (!done())
                {
                    Assert.That(UnityEngine.Time.realtimeSinceStartupAsDouble - start, Is.LessThan(timeout), name + " did not end; at " + _rig.transform.position + " " + _root.Simulation.Now);
                    UnityEngine.FrameTimingManager.CaptureFrameTimings();
                    yield return null;
                    var ms = UnityEngine.Time.unscaledDeltaTime * 1000.0;
                    all.Add(ms);
                    if (!UnityEngine.Application.isFocused) unfocused++;
                    var now = _bootstrap.Streaming.Policy.InFlight != null;
                    if (busy || now) loading.Add(ms);
                    busy = now;
                    bytes += allocated.LastValue;
                    if (UnityEngine.FrameTimingManager.GetLatestTimings(1, timings) == 1)
                    {
                        main.Add(timings[0].cpuMainThreadFrameTime);
                        if (timings[0].gpuFrameTime > 0) gpu.Add(timings[0].gpuFrameTime);
                    }
                }

                var seconds = UnityEngine.Time.realtimeSinceStartupAsDouble - start;
                var bodies = UnityEngine.Object.FindObjectsByType<PastFuture.UnityAdapters.Physics.NpcBodyAdapter>(UnityEngine.FindObjectsSortMode.None).Length;
                UnityEngine.Debug.Log($"[PastFuture.Measure] frame {name} {seconds:F1}s {Spread(all)} over16.7ms={all.Count(x => x > 16.67)} | main thread {Spread(main)} | gpu {Spread(gpu)} | "
                    + $"streaming {Spread(loading)} | alloc/frame={bytes / Math.Max(1, all.Count)}B gc={GC.CollectionCount(0) - collections} draws={draws.LastValue} tris={triangles.LastValue} "
                    + $"unityMem={used.LastValue / 1048576}MB systemMem={system.LastValue / 1048576}MB npcBodies={bodies} unfocusedFrames={unfocused}");
            }
        }

        private static string Spread(List<double> values)
        {
            if (values.Count == 0) return "n=0";
            var v = values.OrderBy(x => x).ToArray();
            double At(double q) => v[Math.Min(v.Length - 1, (int)(v.Length * q))];
            return $"n={v.Length} p50={At(.5):F2} p95={At(.95):F2} p99={At(.99):F2} max={v[v.Length - 1]:F2}ms";
        }

        private Func<bool> For(float seconds)
        {
            var until = UnityEngine.Time.realtimeSinceStartup + seconds;
            return () => UnityEngine.Time.realtimeSinceStartup >= until;
        }

        /// <summary>Half a second after the region became active, so the frames that show it for the first time are included.</summary>
        private Func<bool> LoadedAndSettled(string region)
        {
            var since = -1f;
            return () =>
            {
                if (since < 0 && Active(region)) since = UnityEngine.Time.realtimeSinceStartup;
                return since >= 0 && UnityEngine.Time.realtimeSinceStartup >= since + 0.5f;
            };
        }

        private static void LogDevice() => UnityEngine.Debug.Log($"[PastFuture.Measure] frame device={UnityEngine.SystemInfo.deviceModel} cpu={UnityEngine.SystemInfo.processorType} "
            + $"gpu={UnityEngine.SystemInfo.graphicsDeviceName}/{UnityEngine.SystemInfo.graphicsDeviceType} editor={UnityEngine.Application.isEditor} debug={UnityEngine.Debug.isDebugBuild} "
            + $"screen={UnityEngine.Screen.width}x{UnityEngine.Screen.height} {UnityEngine.Screen.fullScreenMode} quality={UnityEngine.QualitySettings.names[UnityEngine.QualitySettings.GetQualityLevel()]} "
            + $"focused={UnityEngine.Application.isFocused} unity={UnityEngine.Application.unityVersion}");

        [UnityTest]
        [Timeout(300_000)]
        public IEnumerator Route_RoomLaneHarborAndBus()
        {
            yield return Open(null);
            LogDevice();
            yield return new UnityEngine.WaitForSecondsRealtime(2);
            yield return Measure("room", For(8), 20);
            Place(0.5f, -0.8f, 180);
            Press(_keyboard.leftShiftKey); Press(_keyboard.wKey);
            yield return Measure("lane sprint", () => _rig.transform.position.z < -24, 30);
            Release(_keyboard.wKey);
            // The test resident stands in front of the south door until 07:10, so the walk goes on from just past it.
            Assert.That(Active(SliceRegions.Harbor), Is.False);
            yield return Measure("load harbor", LoadedAndSettled(SliceRegions.Harbor), 15, () => Place(0, -34.8f, 180));
            Press(_keyboard.wKey);
            yield return Measure("harbor sprint", () => _rig.transform.position.z < -106, 40);
            Release(_keyboard.wKey); Release(_keyboard.leftShiftKey);
            yield return Measure("harbor square", For(8), 20);

            // The bus road is already loading or loaded in the square, so its load is among the streaming frames of the parts above.
            Place(-4, -118.5f, 180);
            yield return Wait(() => Active(SliceRegions.BusRoad), 15);
            if (_root.Simulation.Now < GameTime.At(1, 7, 28))
            {
                _root.Simulation.SetTimeScale(1200);
                yield return Wait(() => _root.Simulation.Now >= GameTime.At(1, 7, 28), 20);
                _root.Simulation.SetTimeScale(20);
            }

            yield return Wait(() => _root.Loop.Transit.BoardingTrip != null, 60);
            yield return null;
            UnityEngine.Debug.Log("[PastFuture.Measure] frame before boarding, 01 region is " + _bootstrap.Streaming.Policy.Get(SliceRegions.Central).Status);
            PressAndRelease(_keyboard.eKey);
            yield return Wait(() => _root.Loop.Transit.Ride != null, 3);
            yield return Measure("bus ride", () => _root.Loop.Transit.Ride == null, 70);
        }

        [UnityTest]
        [Timeout(120_000)]
        public IEnumerator Crowd_InTheSquare([Values(0, 10, 30, 60)] int walkers)
        {
            yield return Open(MainWithWalkers(walkers));
            Place(0, -114.5f, 0);
            yield return Wait(() => Active(SliceRegions.Harbor), 15);
            yield return new UnityEngine.WaitForSecondsRealtime(4);
            var bodies = Enumerable.Range(0, walkers).Count(i => UnityEngine.GameObject.Find("NPC_" + (FirstWalker + i)) != null);
            Assert.That(bodies, Is.EqualTo(walkers), "everyone is in the square");
            LogDevice();
            yield return Measure("crowd " + walkers, For(12), 30);
        }

        /// <summary>Main as it is, plus people walking to and fro across the harbor square from 07:00 on.</summary>
        private static SessionDefinition MainWithWalkers(int walkers)
        {
            var main = MainScenarioContent.CreateSessionDefinition().Loop;
            var actors = main.InitialActors.ToList();
            var routines = main.Npcs.ToList();
            for (var i = 0; i < walkers; i++)
            {
                var id = new EntityId(FirstWalker + i);
                var x = -7.5f + ((i % 10) * 1.5f);
                var north = new WorldPosition(x, 0, -98.5f - ((i / 10) * 0.7f)); var south = new WorldPosition(x + 0.5f, 0, -108 - ((i / 10) * 0.7f));
                var steps = new List<NpcRoutineStep>();
                for (var leg = 0; leg < 40; leg++)
                    steps.Add(new NpcRoutineStep("Load.Walk", new GameTime(GameTime.Start.Milliseconds + ((leg * 180L) + i + 1) * 1000), leg % 2 == 0 ? south : north,
                        GameDuration.FromSeconds(150), GameDuration.FromSeconds(10)));
                actors.Add(id);
                routines.Add(new NpcRoutineDefinition("Load.Walker." + i, id, north, steps));
            }

            return new SessionDefinition(new ContentVersion("Test.FrameLoad." + walkers, 1), new LoopDefinition("Test.FrameLoad", main.Protagonist, main.SelectionPolicy, main.Abilities,
                main.InitialEvents, actors, routines, playerStart: main.PlayerStart, spatialItems: main.SpatialItems, investigation: main.Investigation, commerce: main.Commerce,
                devices: main.Devices, city: main.City, facilities: main.Facilities, npcPace: main.NpcPace, economy: main.Economy, crime: main.Crime, transit: main.Transit, vehicleRun: main.VehicleRun));
        }
    }
}
