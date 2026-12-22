using System;
using System.Collections;
using NUnit.Framework;
using PastFuture.Application.Content;
using PastFuture.Application.Spatial;
using PastFuture.Application.Streaming;
using PastFuture.Bootstrap;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Facilities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
using PastFuture.Presentation.Player;
using PastFuture.UnityAdapters.Facilities;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace PastFuture.Tests.PlayMode.Scenes
{
    // ADR-629 (M6 step 3). Handover ID 없음. Real keys through the Bootstrap scene: the shed door is a real body that follows
    // the loop's state, and E works it only through the loop.
    public sealed class FacilityPlayModeTests : UnityEngine.InputSystem.InputTestFixture
    {
        private static readonly EntityId Shed = HarborShedContent.Facility;
        private DevelopmentStartup _override;
        private UnityEngine.InputSystem.Keyboard _keyboard;
        private CompositionRoot _root;
        private GameBootstrapper _bootstrap;
        private FirstPersonPlayerRig Rig => UnityEngine.Object.FindFirstObjectByType<FirstPersonPlayerRig>();
        private SliceStreamingHost Host => _bootstrap.Streaming;

        [SetUp]
        public void SetUpFacility()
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
            var empty = SceneManager.GetSceneByName("FacilityTestsEmpty"); if (!empty.isLoaded) empty = SceneManager.CreateScene("FacilityTestsEmpty");
            SceneManager.SetActiveScene(empty);
            for (var i = SceneManager.sceneCount - 1; i >= 0; i--) { var s = SceneManager.GetSceneAt(i); if (s != empty && s.isLoaded) yield return SceneManager.UnloadSceneAsync(s); }
        }

        private IEnumerator Wait(Func<bool> done, float seconds = 10)
        {
            var until = UnityEngine.Time.realtimeSinceStartup + seconds;
            while (!done() && UnityEngine.Time.realtimeSinceStartup < until) yield return null;
            Assert.That(done(), Is.True, "Timed out. " + Host?.Error + " player=" + (Rig != null ? Rig.transform.position.ToString() : "inactive")
                + " harbor=" + Host?.Policy?.Get(SliceRegions.Harbor).Status + " now=" + _root?.Simulation.Now);
        }

        private IEnumerator Open()
        {
            yield return SceneManager.LoadSceneAsync("Bootstrap", LoadSceneMode.Single);
            _bootstrap = UnityEngine.Object.FindFirstObjectByType<GameBootstrapper>(); _root = _bootstrap.Root;
            yield return Wait(() => Host.Ready && Rig != null);
            _root.Loop.Abilities.Select(_root.Loop.Protagonist, new EntityId(109));
            yield return Wait(() => _root.Loop.Lifecycle == LoopLifecycleState.Running);
            yield return new UnityEngine.WaitForSeconds(1);
        }

        /// <summary>Stands west of the door in the square, facing it (+x).</summary>
        private IEnumerator StandBeforeTheDoor()
        {
            Rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(8.6f, 0.05f, -108), 90));
            yield return Wait(() => Host.Policy.Get(SliceRegions.Harbor).Status == RegionStatus.Active && Door != null, 15);
            yield return null;
            yield return null;
        }

        private FacilityDoorView Door
        {
            get
            {
                var door = UnityEngine.GameObject.Find("FacilityDoor_" + Shed.Value);
                return door == null ? null : door.GetComponent<FacilityDoorView>();
            }
        }

        private PlayerFacilities Facilities => Rig.GetComponentInChildren<PlayerFacilities>() ?? UnityEngine.Object.FindFirstObjectByType<PlayerFacilities>();

        private IEnumerator WalkEast(float seconds)
        {
            Press(_keyboard.wKey);
            yield return new UnityEngine.WaitForSeconds(seconds);
            Release(_keyboard.wKey);
            yield return null;
        }

        private IEnumerator PressE()
        {
            var sequence = Facilities.NoticeSequence;
            Press(_keyboard.eKey);
            yield return null;
            Release(_keyboard.eKey);
            yield return Wait(() => Facilities.NoticeSequence != sequence, 5);
        }

        [UnityTest]
        public IEnumerator TheLockedDoorBlocksTheWay_UntilTheKeeperUnlocksIt_ThenEClosesAndOpensIt()
        {
            yield return Open();
            yield return StandBeforeTheDoor();
            Assert.That(_root.Loop.Facilities.IsLocked(Shed), Is.True);
            Assert.That(Door.ShowsOpen, Is.False);
            Assert.That(Facilities.TryGetTarget(out var aimed) && aimed == Shed, Is.True, "the door is aimed at");
            Assert.That(Facilities.ClaimsInteract, Is.True);

            yield return WalkEast(2);
            Assert.That(Rig.transform.position.x, Is.LessThan(10f), "a closed door is a wall");
            yield return PressE();
            Assert.That(Facilities.LastReceipt.Violation, Is.EqualTo(WorldRuleViolation.FacilityLocked));
            Assert.That(_root.Loop.Facilities.IsLocked(Shed), Is.True);

            // Hurry the clock until the keeper has unlocked and gone inside (development scale; the rules are the same at any
            // scale). Stand off the keeper's way meanwhile: an NPC body pushes the player, and the keeper stops at (9, -108).
            Rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(3, 0.05f, -100), 90));
            yield return null;
            _root.Simulation.SetTimeScale(1200);
            yield return Wait(() => !_root.Loop.Facilities.IsLocked(Shed) && _root.Simulation.Now >= GameTime.At(1, 7, 53), 20);
            _root.Simulation.SetTimeScale(20);
            yield return null;
            Assert.That(Door.ShowsOpen, Is.True, "the keeper opened it");

            // E closes it, and the way is shut again; E opens it, and the way is free.
            yield return StandBeforeTheDoor();
            Assert.That(Rig.transform.position.x, Is.EqualTo(8.6f).Within(0.2f));
            yield return PressE();
            Assert.That(_root.Loop.Facilities.IsDoorOpen(Shed), Is.False);
            Assert.That(_root.Loop.Facilities.IsLocked(Shed), Is.False);
            yield return null;
            Assert.That(Door.ShowsOpen, Is.False);
            yield return WalkEast(1.5f);
            Assert.That(Rig.transform.position.x, Is.LessThan(10f));
            yield return PressE();
            Assert.That(_root.Loop.Facilities.IsDoorOpen(Shed), Is.True);
            yield return WalkEast(2);
            Assert.That(Rig.transform.position.x, Is.GreaterThan(11f), "through the open door");
            yield return Wait(() => LocationQueries.TryLocatePlayer(_root.Loop, out var at) && at.Site == MainCityContent.HarborShedSite, 5);
        }
    }
}
