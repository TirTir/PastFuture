using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Content;
using PastFuture.Application.Streaming;
using PastFuture.Bootstrap;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Presentation.Player;
using PastFuture.UnityAdapters.Transit;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace PastFuture.Tests.PlayMode.Scenes
{
    // ADR-649 (M7 step 4-3). Handover ID 없음. Real keys through the Bootstrap scene; the clock runs at the default 20x.
    public sealed class FormalAccidentPlayModeTests : UnityEngine.InputSystem.InputTestFixture
    {
        private DevelopmentStartup _override;
        private UnityEngine.InputSystem.Keyboard _keyboard;
        private CompositionRoot _root;
        private GameBootstrapper _bootstrap;
        private FirstPersonPlayerRig Rig => UnityEngine.Object.FindFirstObjectByType<FirstPersonPlayerRig>();
        private SliceStreamingHost Host => _bootstrap.Streaming;
        private CarView Car => Rig != null ? Rig.GetComponent<PlayerTraffic>()?.Car : null;
        private PlayerNotebookPanel Panel => Rig.GetComponent<PlayerNotebookPanel>();

        [SetUp]
        public void SetUpFormalAccident()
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
            var empty = SceneManager.GetSceneByName("FormalAccidentTestsEmpty"); if (!empty.isLoaded) empty = SceneManager.CreateScene("FormalAccidentTestsEmpty");
            SceneManager.SetActiveScene(empty);
            for (var i = SceneManager.sceneCount - 1; i >= 0; i--) { var s = SceneManager.GetSceneAt(i); if (s != empty && s.isLoaded) yield return SceneManager.UnloadSceneAsync(s); }
        }

        private IEnumerator Wait(Func<bool> done, float seconds = 10)
        {
            var until = UnityEngine.Time.realtimeSinceStartup + seconds;
            while (!done() && UnityEngine.Time.realtimeSinceStartup < until) yield return null;
            Assert.That(done(), Is.True, "Timed out. " + Host?.Error + " player=" + (Rig != null ? Rig.transform.position.ToString() : "inactive")
                + " avenue=" + Host?.Policy?.Get(SliceRegions.Avenue).Status + " now=" + _root?.Simulation.Now + " car=" + (Car != null ? Car.transform.position.ToString() : "none"));
        }

        private IEnumerator Open()
        {
            yield return SceneManager.LoadSceneAsync("Bootstrap", LoadSceneMode.Single);
            _bootstrap = UnityEngine.Object.FindFirstObjectByType<GameBootstrapper>(); _root = _bootstrap.Root;
            yield return Wait(() => Host.Ready && Rig != null);
            _root.Loop.Abilities.Select(_root.Loop.Protagonist, new EntityId(102));
            yield return Wait(() => _root.Loop.Lifecycle == LoopLifecycleState.Running);
            yield return new UnityEngine.WaitForSeconds(2);
        }

        private void Place(float x, float z, float yaw = 180) => Rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(x, 0.05f, z), yaw));
        private RegionStatus Status(string region) => Host.Policy.Get(region).Status;

        private IEnumerator WalkUntil(Func<UnityEngine.Vector3, bool> there, float seconds)
        {
            Press(_keyboard.wKey);
            yield return Wait(() => there(Rig.transform.position), seconds);
            Release(_keyboard.wKey);
            yield return null;
        }

        private IEnumerator Go(float x, float z, float yaw, string region)
        {
            Place(x, z, yaw);
            yield return Wait(() => Status(region) == RegionStatus.Active, 15);
            Place(x, z, yaw);
            yield return new UnityEngine.WaitForFixedUpdate(); yield return null;
        }

        /// <summary>F4 until Day 2 18:55, standing on the pavement beside the crosswalk; then the clock crawls.</summary>
        private IEnumerator OpenBesideTheCrosswalk()
        {
            yield return Open();
            yield return GoBesideTheCrosswalk();
        }

        private IEnumerator GoBesideTheCrosswalk()
        {
            yield return Go(-309.8f, -63, 90, SliceRegions.Avenue);
            _root.FastForward.MaxScale = 1_000_000;
            PressAndRelease(_keyboard.f4Key);
            yield return Wait(() => _root.IsFastForwarding);
            yield return Wait(() => !_root.IsFastForwarding, 120);
            yield return Wait(() => _root.Simulation.Now >= GameTime.At(2, 18, 55), 60);
            Assert.That(_root.Simulation.Now, Is.LessThan(GameTime.At(2, 18, 57)));
            _root.Simulation.SetTimeScale(1);
        }

        private IEnumerator Until(GameTime time)
        {
            _root.Simulation.SetTimeScale(60);
            yield return Wait(() => _root.Simulation.Now >= time, 10);
            _root.Simulation.SetTimeScale(20);
        }

        [UnityTest]
        public IEnumerator TheCar_StandsAtTheNorthEndFromDay1_Solid_AndSaysNothing()
        {
            yield return Open();
            Assert.That(Car, Is.Not.Null);
            yield return Go(-304, -20, 0, SliceRegions.Avenue);
            Assert.That(UnityEngine.Object.FindObjectsByType<CarView>(UnityEngine.FindObjectsSortMode.None).Length, Is.EqualTo(1));
            Assert.That(Car.IsSolid, Is.True);
            Assert.That(Car.transform.position, Is.EqualTo(new UnityEngine.Vector3(-304, 0, -13)));
            Press(_keyboard.wKey); yield return new UnityEngine.WaitForSeconds(2.5f); Release(_keyboard.wKey); yield return null;
            Assert.That(Rig.transform.position.z, Is.InRange(-15.8f, -15.1f), "it stands in the way");
            PressAndRelease(_keyboard.eKey);
            yield return new UnityEngine.WaitForSeconds(0.3f);
            foreach (var word in new[] { "박진수", "자동차", "차량", "EVT_010" }) Assert.That(Panel.HudText, Does.Not.Contain(word));
        }

        [UnityTest]
        public IEnumerator FromThePavement_ItPassesSmoothly_WhereTheRuleHasIt_AndNothingIsTold()
        {
            yield return OpenBesideTheCrosswalk();
            var run = _root.Loop.VehicleRun;
            yield return Until(GameTime.At(2, 18, 57));
            yield return Wait(() => run.Position.Z < -13.5f, 15);
            Assert.That(Car.IsSolid, Is.False);
            var frames = 0; var still = 0; var worst = 0f; var told = false;
            var last = Car.transform.position.z; var lastTime = UnityEngine.Time.time;
            while (run.Position.Z > -95)
            {
                yield return null;
                Car.Step(); // the test runs between the clock and the view's LateUpdate
                var z = Car.transform.position.z; var dt = UnityEngine.Time.time - lastTime;
                Assert.That(z, Is.LessThanOrEqualTo(run.Position.Z + 0.01f).And.GreaterThan(run.Position.Z - 0.45f), "at most a heartbeat ahead of the rule");
                Assert.That(z, Is.LessThanOrEqualTo(last + 0.001f), "never back");
                if (last - z < 0.0001f) still++;
                worst = UnityEngine.Mathf.Max(worst, UnityEngine.Mathf.Abs((last - z) - (8 * dt)));
                told |= Panel.HudText.Contains("기록: ");
                last = z; lastTime = UnityEngine.Time.time; frames++;
            }

            UnityEngine.Debug.Log($"[PastFuture.Measure] car frames={frames} still={still} worst step error={worst:F3} m");
            Assert.That(frames, Is.GreaterThan(60));
            Assert.That(still, Is.LessThan(frames / 10), "it does not stop and go");
            yield return Wait(() => Car.IsSolid, 5);
            Assert.That(Car.transform.position, Is.EqualTo(new UnityEngine.Vector3(-304, 0, -97)));
            Assert.That(told, Is.False);
            Assert.That(_root.Loop.IsTerminationRequested, Is.False);
            Assert.That(_root.Loop.World.Endings.Records, Is.Empty);
        }

        [UnityTest]
        public IEnumerator WalkingOntoTheCrosswalkInFrontOfIt_IsThePredestinedDeath_AndTheNextLoopHasTheCarBack()
        {
            yield return OpenBesideTheCrosswalk();
            yield return Until(GameTime.At(2, 18, 59));
            var loop = _root.Loop; var rig = Rig;
            yield return WalkUntil(p => p.x > -304.3f, 10);
            Assert.That(_root.Loop, Is.SameAs(loop), "the car has not come yet");
            yield return Wait(() => _root.Loop != loop && Host.Ready && Rig != null && Rig != rig, 20);
            var ending = _root.Session.ExperiencedEndings.Single();
            Assert.That(ending.Id, Is.EqualTo("END_001"));
            Assert.That(Math.Abs(ending.Time.Milliseconds - GameTime.At(2, 19, 0).Milliseconds), Is.LessThanOrEqualTo(5000), ending.Time.ToString());
            yield return null;
            Assert.That(UnityEngine.Object.FindObjectsByType<CarView>(UnityEngine.FindObjectsSortMode.None).Length, Is.EqualTo(1));
            Assert.That(Car.transform.position.z, Is.EqualTo(-13));
        }

        [UnityTest]
        public IEnumerator F5F8WhileItDrives_GoesOnFromTheSamePlace_Once()
        {
            yield return OpenBesideTheCrosswalk();
            yield return Until(GameTime.At(2, 18, 59));
            var before = _root.Loop.VehicleRun.Position.Z;
            PressAndRelease(_keyboard.f5Key);
            yield return Wait(() => _root.LastSave != null, 10);
            Assert.That(_root.LastSave.IsSaved, Is.True);
            var saved = _root.Loop.VehicleRun.Position.Z; var session = _root.Session; var rig = Rig;
            yield return Wait(() => _root.Loop.VehicleRun.Position.Z < -90, 15);
            PressAndRelease(_keyboard.f8Key);
            yield return Wait(() => _root.Session != session && Host.Ready && Rig != null && Rig != rig, 15);
            yield return null;
            Assert.That(UnityEngine.Object.FindObjectsByType<CarView>(UnityEngine.FindObjectsSortMode.None).Length, Is.EqualTo(1));
            Assert.That(Car.transform.position.z, Is.LessThan(before + 0.001f).And.GreaterThan(saved - 8), "back where it was saved, less than a second further");
            yield return Wait(() => Car.IsSolid && Car.transform.position.z < -96.9f, 20);
            Assert.That(_root.Loop.IsTerminationRequested, Is.False);
        }

        [UnityTest]
        public IEnumerator XRaySight_ShowsNobody_AtHomeOrInTheWaitingCar()
        {
            yield return Open();
            yield return Go(-689, -123.5f, 0, SliceRegions.Outskirts);
            yield return LookInto(new[] { (-689f, -123.5f, 0f), (-685f, -123f, 0f), (-689f, -126f, 0f) });
            yield return GoBesideTheCrosswalk();
            yield return LookInto(new[] { (-306f, -13f, 90f), (-302f, -13f, 270f), (-304f, -17f, 0f) });
            Assert.That(_root.Simulation.Now, Is.LessThan(GameTime.At(2, 18, 58)), "he still waits");
        }

        private IEnumerator LookInto((float, float, float)[] places)
        {
            var person = FormalAccidentContent.ParkJinsu;
            var sight = Rig.GetComponent<PlayerXRay>();
            foreach (var (x, z, yaw) in places)
            {
                Place(x, z, yaw);
                yield return new UnityEngine.WaitForFixedUpdate();
                yield return Wait(() => UnityEngine.GameObject.Find("NPC_" + person.Value) != null, 5);
                if (_root.Loop.XRay.Active == null) { Press(_keyboard.fKey); yield return null; Release(_keyboard.fKey); }
                yield return Wait(() => _root.Loop.XRay.Active != null, 5);
                for (var i = 0; i < 5; i++)
                {
                    yield return null;
                    Assert.That(sight.Outlined.Contains(person), Is.False, $"seen from {x}, {z}");
                }
            }
        }
    }
}
