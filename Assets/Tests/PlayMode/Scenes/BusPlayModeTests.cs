using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
using PastFuture.Domain.Transit;
using PastFuture.Presentation.Player;
using PastFuture.UnityAdapters.Entities;
using PastFuture.UnityAdapters.Items;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace PastFuture.Tests.PlayMode.Scenes
{
    // ADR-634 (M6 step 8). Handover ID 없음. Through the Bootstrap scene: E at the open door boards the bus, the body rides with
    // it at the real 20x speed while the regions stream, and stands on the stop of 01; the way on foot is open too.
    public sealed class BusPlayModeTests : UnityEngine.InputSystem.InputTestFixture
    {
        private static readonly TransitDefinition Line = HarborBusContent.Create();
        private DevelopmentStartup _override;
        private UnityEngine.InputSystem.Keyboard _keyboard;
        private CompositionRoot _root;
        private GameBootstrapper _bootstrap;
        private SliceStreamingHost _manual;
        private string _folder;
        private FirstPersonPlayerRig Rig => UnityEngine.Object.FindFirstObjectByType<FirstPersonPlayerRig>();
        private SliceStreamingHost Host => _bootstrap != null ? _bootstrap.Streaming : _manual;

        [SetUp]
        public void SetUpBus()
        {
            _bootstrap = null; _root = null; _manual = null; _folder = null;
            _override = GameBootstrapper.BootstrapSceneStartupOverride; GameBootstrapper.BootstrapSceneStartupOverride = null;
            _keyboard = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            GameBootstrapper.BootstrapSceneStartupOverride = _override;
            if (_manual != null) { _manual.Close(); yield return Wait(() => _manual.PollClose(), 10, false); _manual = null; _root.Dispose(); _root = null; }
            foreach (var b in UnityEngine.Object.FindObjectsByType<GameBootstrapper>(UnityEngine.FindObjectsSortMode.None)) UnityEngine.Object.Destroy(b.gameObject);
            yield return null;
            yield return Wait(() => UnityEngine.Object.FindObjectsByType<StreamingCleanup>(UnityEngine.FindObjectsSortMode.None).Length == 0, 10, false);
            var empty = SceneManager.GetSceneByName("BusTestsEmpty"); if (!empty.isLoaded) empty = SceneManager.CreateScene("BusTestsEmpty");
            SceneManager.SetActiveScene(empty);
            // The runner's own first scene stays: unloading it before any other scene replaced it stops the runner.
            for (var i = SceneManager.sceneCount - 1; i >= 0; i--) { var s = SceneManager.GetSceneAt(i); if (s != empty && s.isLoaded && !s.name.StartsWith("InitTestScene", StringComparison.Ordinal)) yield return SceneManager.UnloadSceneAsync(s); }
            if (_folder != null && Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        private IEnumerator Wait(Func<bool> done, float seconds = 10, bool pump = true)
        {
            var until = UnityEngine.Time.realtimeSinceStartup + seconds;
            while (!done() && UnityEngine.Time.realtimeSinceStartup < until)
            {
                if (pump && _manual != null) { _root.Simulation.Tick(UnityEngine.Time.unscaledDeltaTime); _manual.Step(); }
                yield return null;
            }

            if (done()) yield break;
            Assert.Fail("Timed out. " + Host?.Error + " player=" + (Rig != null ? Rig.transform.position.ToString() : "inactive")
                + " now=" + _root?.Simulation.Now + " rides=" + _root?.Loop.World.Transit.Rides.Count
                + " regions=" + string.Join(",", Host?.Policy?.Regions.Select(r => r.Definition.Id + ":" + r.Status) ?? new string[0]));
        }

        private IEnumerator Open()
        {
            yield return SceneManager.LoadSceneAsync("Bootstrap", LoadSceneMode.Single);
            _bootstrap = UnityEngine.Object.FindFirstObjectByType<GameBootstrapper>(); _root = _bootstrap.Root;
            yield return Wait(() => Host.Ready && Rig != null);
            yield return Choose();
        }

        private IEnumerator Choose()
        {
            _root.Loop.Abilities.Select(_root.Loop.Protagonist, new EntityId(109));
            yield return Wait(() => _root.Loop.Lifecycle == LoopLifecycleState.Running);
        }

        private RegionStatus Status(string region) => Host.Policy.Get(region).Status;
        private TransitStore Rides => _root.Loop.World.Transit;
        private RideRecord Ride => Rides.RideOf(_root.Loop.Protagonist);

        /// <summary>Waits on the pavement of the harbor stop, facing the road, until the bus stands there open; then presses E.</summary>
        private IEnumerator BoardAtTheHarbor()
        {
            Rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(-4, 0.05f, -118.5f), 180));
            yield return Wait(() => Status(SliceRegions.BusRoad) == RegionStatus.Active, 15);
            _root.Simulation.SetTimeScale(1200);
            yield return Wait(() => _root.Simulation.Now >= GameTime.At(1, 7, 28), 20);
            _root.Simulation.SetTimeScale(20);
            yield return Wait(() => _root.Loop.Transit.BoardingTrip != null, 20);
            yield return null;
            Assert.That(Rig.GetComponent<PlayerTransit>().ClaimsInteract, Is.True, "looking at the open bus from " + Rig.transform.position);
            PressAndRelease(_keyboard.eKey);
            yield return Wait(() => Ride != null, 3);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Ride_AtRealSpeed_KeepsTheBodyInTheBus_OnLoadedGround_AndStandsItOnTheStopOf01()
        {
            yield return Open();
            yield return BoardAtTheHarbor();
            Assert.That(_root.Loop.Commerce.Balance, Is.EqualTo(500));
            var panel = Rig.GetComponent<PlayerNotebookPanel>();
            yield return null;
            Assert.That(panel.HudText, Does.Contain("중심 시가지 테스트 정류장 07:45 도착 예정"));

            var transit = Rig.GetComponent<PlayerTransit>();
            var arrives = Ride.Arrives;
            Press(_keyboard.wKey);
            var frames = 0; var worstLag = 0.0; var backwards = 0f; var lastX = Rig.transform.position.x; var centralReady = double.NaN;
            var start = UnityEngine.Time.realtimeSinceStartupAsDouble; double departed = -1;
            while (Ride != null)
            {
                Assert.That(UnityEngine.Time.realtimeSinceStartupAsDouble - start, Is.LessThan(70), "the ride takes 36 s and at most 9 s of standing");
                var body = Rig.transform.position;
                var seat = Line.SeatAt(Line.FindTrip(Ride.From, Ride.Departs), _root.Simulation.Now);
                worstLag = Math.Max(worstLag, Math.Abs(body.x - seat.X));
                backwards = Math.Max(backwards, body.x - lastX);
                lastX = body.x;
                Assert.That((body.y, body.z), Is.EqualTo((seat.Y, seat.Z)), "seated, though W is held");
                Assert.That(Status(SliceRegions.At(new WorldPosition(body.x, body.y, body.z))), Is.EqualTo(RegionStatus.Active), "the ground here is loaded at " + body);
                if (departed < 0 && _root.Simulation.Now >= Ride.Departs) departed = UnityEngine.Time.realtimeSinceStartupAsDouble;
                if (double.IsNaN(centralReady) && Status(SliceRegions.Central) == RegionStatus.Active) centralReady = body.x;
                frames++;
                yield return null;
            }

            Release(_keyboard.wKey);
            var seconds = UnityEngine.Time.realtimeSinceStartupAsDouble - departed;
            UnityEngine.Debug.Log($"[PastFuture.Measure] bus 300 m real={seconds:F2}s frames={frames} worstLag={worstLag:F2}m centralActiveAtX={centralReady:F1}");
            Assert.That(seconds, Is.EqualTo(36).Within(2), "300 m at 30 km/h");
            Assert.That(worstLag, Is.LessThan(2), "the view follows the timetable");
            Assert.That(backwards, Is.LessThan(0.02f), "it glides one way");
            Assert.That(centralReady, Is.GreaterThan(-200.0), "the stop of 01 is loaded long before the arrival");
            Assert.That(Rides.Rides.Single().Status, Is.EqualTo(RideStatus.Arrived));
            yield return new UnityEngine.WaitForSeconds(0.5f);
            var at = Rig.transform.position;
            Assert.That(at.y, Is.InRange(-0.1f, 0.2f), "standing on the ground");
            Assert.That(LocationQueries.TryLocatePlayer(_root.Loop, out var where), Is.True);
            Assert.That((where.District, where.Site), Is.EqualTo((MainCityContent.Central, MainCityContent.CentralStopSite)));
            Assert.That(panel.HudText, Does.Not.Contain("도착 예정"));
            yield return Wait(() => Status(SliceRegions.Harbor) == RegionStatus.Unloaded, 10);

            // The body walks again.
            Rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(at.x, 0.05f, at.z), 0));
            Press(_keyboard.wKey);
            yield return Wait(() => Rig.transform.position.z > at.z + 3, 5);
            Release(_keyboard.wKey);
            Assert.That(transit.Bus, Is.Not.Null);
        }

        // ADR-638: the world moves in heartbeats of 50 ms, but the bus and its passenger move on in every drawn frame.
        [UnityTest]
        public IEnumerator Ride_MovesEvenlyInEveryFrame_AtCommonFrameRates()
        {
            yield return Open();
            yield return BoardAtTheHarbor();
            yield return Wait(() => Rig.transform.position.x < -30, 25);
            var metresPerSecond = 300.0 / 36;
            var rate = UnityEngine.Application.targetFrameRate; var sync = UnityEngine.QualitySettings.vSyncCount;
            var report = new List<string>(); var worst = 0.0;
            try
            {
                UnityEngine.QualitySettings.vSyncCount = 0;
                foreach (var fps in new[] { 30, 60, 144 })
                {
                    UnityEngine.Application.targetFrameRate = fps;
                    for (var i = 0; i < 5; i++) yield return null;
                    // A coroutine runs before LateUpdate, so it sees the body where the previous frame put it.
                    var x = Rig.transform.position.x; var time = (double)UnityEngine.Time.unscaledDeltaTime; var off = 0.0; var still = 0;
                    for (var i = 0; i < 2 * fps; i++)
                    {
                        yield return null;
                        var step = x - Rig.transform.position.x;
                        x = Rig.transform.position.x;
                        off = Math.Max(off, Math.Abs(step - (time * metresPerSecond)));
                        time = UnityEngine.Time.unscaledDeltaTime;
                        if (step <= 0) still++;
                    }

                    report.Add($"{fps} fps: still {still}/{2 * fps}, off by at most {off * 1000:F1} mm");
                    worst = Math.Max(worst, off);
                }
            }
            finally
            {
                UnityEngine.Application.targetFrameRate = rate; UnityEngine.QualitySettings.vSyncCount = sync;
            }

            UnityEngine.Debug.Log("[PastFuture.Measure] bus frames " + string.Join("; ", report));
            Assert.That(worst, Is.LessThan(0.005), "each frame moves the bus as far as its time allows: " + string.Join("; ", report));
        }

        /// <summary>Stands there and looks at the item.</summary>
        private IEnumerator LookAt(WorldPosition feet, EntityId item)
        {
            Rig.RestoreWorldPose(PlayerPose.At(feet));
            yield return null;
            var view = UnityEngine.Object.FindObjectsByType<ItemView>(UnityEngine.FindObjectsSortMode.None).Single(v => v.Entity.IsBound && v.Entity.EntityId == item);
            var to = view.transform.position - Rig.GetComponentInChildren<UnityEngine.Camera>().transform.position;
            Rig.RestoreWorldPose(PlayerPose.At(feet, FirstPersonLookState.WrapYaw(UnityEngine.Mathf.Atan2(to.x, to.z) * UnityEngine.Mathf.Rad2Deg),
                -UnityEngine.Mathf.Atan2(to.y, new UnityEngine.Vector2(to.x, to.z).magnitude) * UnityEngine.Mathf.Rad2Deg));
            yield return new UnityEngine.WaitForSeconds(0.2f);
            Assert.That(InView(item), Is.True, "looking at the item from " + Rig.transform.position);
        }

        private bool InView(EntityId item)
        {
            var eye = Rig.GetComponentInChildren<UnityEngine.Camera>().transform;
            return InteractionProbe.TryFindItem(eye.position, eye.forward, 6, out var seen, out _) && seen.Entity.EntityId == item;
        }

        // ADR-639: the object held up by telekinesis hangs between the eye and the bus, but E still means the bus.
        [UnityTest]
        public IEnumerator LiftedItemInFrontOfTheBus_EExplainsWhyItCannotBoard_AndKeepsTheControl()
        {
            var holder = new EntityId(109);
            yield return Open();
            yield return new UnityEngine.WaitForSeconds(2); // The chosen object hops and settles.
            yield return LookAt(new WorldPosition(-0.55f, 0.05f, 0.6f), holder);
            PressAndRelease(_keyboard.eKey);
            yield return Wait(() => _root.Loop.World.Items.GetHeldItems(_root.Loop.Protagonist).Contains(holder), 3);
            yield return null;
            Rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(-2, 0.05f, -118), 270));
            yield return Wait(() => Status(SliceRegions.BusRoad) == RegionStatus.Active, 15);
            PressAndRelease(_keyboard.eKey);
            yield return Wait(() => _root.Loop.World.Items.GetHeldItems(_root.Loop.Protagonist).Count == 0, 3);
            yield return new UnityEngine.WaitForSeconds(1);
            yield return LookAt(new WorldPosition(-1.2f, 0.05f, -118), holder);
            PressAndRelease(_keyboard.fKey);
            bool Controlling() => _root.Loop.World.Activations.GetActiveBy(_root.Loop.Protagonist).Any();
            yield return Wait(Controlling, 3);

            Rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(-4, 0.05f, -117.8f), 180));
            _root.Simulation.SetTimeScale(1200);
            yield return Wait(() => _root.Simulation.Now >= GameTime.At(1, 7, 28), 20);
            _root.Simulation.SetTimeScale(20);
            yield return Wait(() => _root.Loop.Transit.BoardingTrip != null && InView(holder), 20);
            var transit = Rig.GetComponent<PlayerTransit>(); var panel = Rig.GetComponent<PlayerNotebookPanel>();
            yield return new UnityEngine.WaitForSeconds(0.5f);
            var eye = Rig.GetComponentInChildren<UnityEngine.Camera>().transform;
            Assert.That(Controlling() && InView(holder), Is.True, "the lifted item is in view");
            Assert.That(transit.Bus.IsAimedAt(new UnityEngine.Ray(eye.position, eye.forward), out var toBus), Is.True);
            Assert.That(InteractionProbe.TryFindItem(eye.position, eye.forward, toBus, out _, out _), Is.True, "and hangs in front of the bus");
            Assert.That(transit.ClaimsInteract, Is.True, "E means the bus");
            PressAndRelease(_keyboard.eKey);
            yield return Wait(() => transit.LastNotice != null, 3);
            yield return null; yield return null;
            Assert.That(transit.LastNotice, Is.EqualTo("염력을 놓아야 버스에 탈 수 있습니다."));
            Assert.That(panel.HudText, Does.Contain("염력을 놓아야 버스에 탈 수 있습니다."));
            Assert.That(Controlling(), Is.True, "still lifted");
            Assert.That(_root.Loop.World.Items.GetHeldItems(_root.Loop.Protagonist).Count, Is.Zero, "not taken into the hand");
            Assert.That((Ride, _root.Loop.Commerce.Balance), Is.EqualTo(((RideRecord)null, TestShopContent.OpeningMoney)));

            // Let go: anything else in the way still hides the bus; without it E boards.
            PressAndRelease(_keyboard.fKey);
            yield return Wait(() => !Controlling() && !InView(holder), 3);
            var box = UnityEngine.GameObject.CreatePrimitive(UnityEngine.PrimitiveType.Cube);
            box.transform.localScale = UnityEngine.Vector3.one * 0.2f; box.transform.position = eye.position + eye.forward * 0.8f;
            UnityEngine.Physics.SyncTransforms();
            Assert.That(transit.ClaimsInteract, Is.False, "something else is in the way");
            UnityEngine.Object.Destroy(box);
            yield return new UnityEngine.WaitForFixedUpdate(); yield return null;
            PressAndRelease(_keyboard.eKey);
            yield return Wait(() => Ride != null, 3);
            Assert.That(_root.Loop.Commerce.Balance, Is.EqualTo(500));
        }

        [UnityTest]
        public IEnumerator OnFoot_TheSquareOpensToTheStop_AndThePavementLeadsInto01()
        {
            yield return Open();
            Rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(0, 0.05f, -112), 180));
            yield return Wait(() => Status(SliceRegions.Harbor) == RegionStatus.Active && Status(SliceRegions.BusRoad) == RegionStatus.Active, 15);
            yield return null;
            Press(_keyboard.wKey);
            yield return Wait(() => Rig.transform.position.z < -117.5f, 10);
            yield return new UnityEngine.WaitForSeconds(1.5f);
            Assert.That(Rig.transform.position.z, Is.GreaterThan(-119.2f), "the fence keeps walkers off the road");
            PressAndRelease(_keyboard.spaceKey);
            yield return new UnityEngine.WaitForSeconds(1.5f);
            Assert.That(Rig.transform.position.z, Is.GreaterThan(-119.2f), "also when jumping");
            Release(_keyboard.wKey);

            Rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(-280, 0.05f, -117.7f), 270));
            var guard = UnityEngine.GameObject.Find("RegionBoundaryGuard_" + SliceRegions.BusRoad + "_" + SliceRegions.Central);
            Assert.That(guard, Is.Not.Null);
            Assert.That(guard.activeSelf, Is.True, "01 is not loaded yet");
            Press(_keyboard.wKey);
            yield return Wait(() => Rig.transform.position.x < -297, 15);
            Release(_keyboard.wKey);
            yield return new UnityEngine.WaitForSeconds(0.3f);
            Assert.That(Rig.transform.position.y, Is.InRange(-0.1f, 0.2f));
            Assert.That(LocationQueries.TryLocatePlayer(_root.Loop, out var where) && where.District == MainCityContent.Central, Is.True);
        }

        [UnityTest]
        public IEnumerator F5F8OnTheRoad_PutsTheBodyBackInTheBus_AndF9StartsTheNextLoopWithoutARide()
        {
            yield return Open();
            yield return BoardAtTheHarbor();
            yield return Wait(() => Rig.transform.position.x < -40, 25);
            // The bus drives on after the save, so the pose is taken in the frame of the save itself.
            var probe = Rig.gameObject.AddComponent<PastFuture.Tests.PlayMode.Persistence.SavedFramePoseProbe>(); probe.Root = _root; probe.Rig = Rig;
            Assert.That(_root.LastSave, Is.Null, "the probe must not take an earlier save");
            PressAndRelease(_keyboard.f5Key);
            yield return Wait(() => _root.LastSave != null && _root.LastSave.IsSaved && probe.Pose != null);
            var saved = probe.Pose.Position; var session = _root.Session; var rig = Rig;
            yield return new UnityEngine.WaitForSeconds(2);
            PressAndRelease(_keyboard.f8Key);
            yield return Wait(() => _root.Session != session && Host.Ready && Rig != null && Rig != rig, 15);
            Assert.That(Ride, Is.Not.Null);
            yield return null;
            Assert.That(Rig.transform.position.x, Is.EqualTo(saved.X).Within(3), "in the bus where it was saved");
            Assert.That(UnityEngine.Object.FindObjectsByType<PastFuture.UnityAdapters.Transit.BusView>(UnityEngine.FindObjectsSortMode.None).Length, Is.EqualTo(1));
            var x = Rig.transform.position.x;
            yield return Wait(() => Rig.transform.position.x < x - 10, 5);
            Assert.That(Rig.transform.position.y, Is.Zero, "still seated");

            var loop = _root.Loop; rig = Rig;
            PressAndRelease(_keyboard.f9Key);
            yield return Wait(() => _root.Loop != loop && Host.Ready && Rig != null && Rig != rig, 15);
            Assert.That((Rides.Rides.Count, _root.Loop.Commerce.Balance), Is.EqualTo((0, TestShopContent.OpeningMoney)));
            Assert.That(UnityEngine.Vector3.Distance(Rig.transform.position, new UnityEngine.Vector3(0, 0.05f, -0.6f)), Is.LessThan(0.15f));
            yield return Choose();
            var z = Rig.transform.position.z;
            Rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(0, 0.05f, z), 0));
            Press(_keyboard.wKey);
            yield return Wait(() => Rig.transform.position.z > z + 0.5f, 5);
            Release(_keyboard.wKey);
        }

        private sealed class NoCentralBackend : IRegionSceneBackend
        {
            private readonly UnityRegionSceneBackend _inner = new UnityRegionSceneBackend();
            public bool Fail = true;
            private sealed class Failed : IRegionSceneOperation { public bool IsDone => true; public string Error => "Injected local scene failure"; }
            public IRegionSceneOperation Load(string scene) => scene == "CentralTest" && Fail ? new Failed() : _inner.Load(scene);
            public IRegionSceneOperation Unload(string scene) => _inner.Unload(scene);
            public bool Activate(string scene) => _inner.Activate(scene);
            public void Close() => _inner.Close();
            public bool PollClose() => _inner.PollClose();
        }

        [UnityTest]
        public IEnumerator ArrivalWhereLoadingFailed_DoesNotDropTheBodyThroughTheMissingGround_AndRetryRestoresIt()
        {
            LogAssert.ignoreFailingMessages = true;
            _root = new CompositionRoot(DevelopmentContent.StartupFor("StartRoom"));
            _folder = Path.Combine(Path.GetTempPath(), "PastFutureBusStreaming", Guid.NewGuid().ToString("N")); _root.UseSaveDirectory(_folder); _root.StartSceneBindings();
            var backend = new NoCentralBackend();
            _manual = new SliceStreamingHost(_root, () => backend);
            yield return Wait(() => Host.Ready && Rig != null);
            yield return Choose();
            Rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(-4, 0.05f, -118.5f), 180));
            yield return Wait(() => Status(SliceRegions.BusRoad) == RegionStatus.Active, 15);
            _root.Simulation.SetTimeScale(600);
            yield return Wait(() => _root.Loop.Transit.BoardingTrip != null, 20);
            _root.Loop.Transit.Board();
            yield return Wait(() => Ride != null, 3);
            yield return Wait(() => Ride == null, 20);
            _root.Simulation.SetTimeScale(20);
            Assert.That(Host.Error, Is.Not.Null);
            var until = UnityEngine.Time.realtimeSinceStartup + 1.5f;
            yield return Wait(() => UnityEngine.Time.realtimeSinceStartup > until, 3);
            Assert.That(Rig.transform.position.y, Is.InRange(-0.1f, 0.2f), "it waits where it got off");
            backend.Fail = false;
            Host.Retry();
            yield return Wait(() => Status(SliceRegions.Central) == RegionStatus.Active, 10);
            until = UnityEngine.Time.realtimeSinceStartup + 0.5f;
            yield return Wait(() => UnityEngine.Time.realtimeSinceStartup > until, 3);
            Assert.That(Rig.transform.position.y, Is.InRange(-0.1f, 0.2f), "and stands on the loaded ground");
        }
    }
}
