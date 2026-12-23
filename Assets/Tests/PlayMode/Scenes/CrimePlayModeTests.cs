using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Content;
using PastFuture.Application.Streaming;
using PastFuture.Bootstrap;
using PastFuture.Domain.Crime;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Presentation.Player;
using PastFuture.UnityAdapters.Facilities;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace PastFuture.Tests.PlayMode.Scenes
{
    // ADR-632 (M6 step 6). Handover ID 없음. Through the Bootstrap scene: the protagonist inside the locked shed before
    // business is a trespasser, the keeper who comes in reports it, and the test officer's body walks to the shed's door.
    // ADR-633 (M6 step 7): the officer arrests the named trespasser it sees near the door, the rig is put in the cell, the
    // cell door blocks the way out while held and opens at the release.
    public sealed class CrimePlayModeTests : UnityEngine.InputSystem.InputTestFixture
    {
        private static readonly EntityId Officer = HarborPoliceContent.Officer;
        private DevelopmentStartup _override;
        private CompositionRoot _root;
        private GameBootstrapper _bootstrap;
        private FirstPersonPlayerRig Rig => UnityEngine.Object.FindFirstObjectByType<FirstPersonPlayerRig>();
        private SliceStreamingHost Host => _bootstrap.Streaming;

        [SetUp]
        public void SetUpCrime()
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
            var empty = SceneManager.GetSceneByName("CrimeTestsEmpty"); if (!empty.isLoaded) empty = SceneManager.CreateScene("CrimeTestsEmpty");
            SceneManager.SetActiveScene(empty);
            for (var i = SceneManager.sceneCount - 1; i >= 0; i--) { var s = SceneManager.GetSceneAt(i); if (s != empty && s.isLoaded) yield return SceneManager.UnloadSceneAsync(s); }
        }

        private IEnumerator Wait(Func<bool> done, float seconds = 10)
        {
            var until = UnityEngine.Time.realtimeSinceStartup + seconds;
            while (!done() && UnityEngine.Time.realtimeSinceStartup < until) yield return null;
            Assert.That(done(), Is.True, "Timed out. " + Host?.Error + " player=" + (Rig != null ? Rig.transform.position.ToString() : "inactive")
                + " harbor=" + Host?.Policy?.Get(SliceRegions.Harbor).Status + " now=" + _root?.Simulation.Now
                + " crimes=" + _root?.Loop.World.Crime.Crimes.Count + " cases=" + _root?.Loop.World.Crime.Cases.Count
                + " dispatch=" + (_root != null && _root.Loop.World.Crime.Dispatches.Count > 0 ? _root.Loop.World.Crime.Dispatches[0].Phase.ToString() : "-")
                + " spotted=" + (_root != null && _root.Loop.World.Crime.Cases.Count > 0 ? _root.Loop.World.Crime.Cases[0].Spotted.ToString() : "-")
                + " custodies=" + _root?.Loop.World.Crime.Custodies.Count);
        }

        private IEnumerator Open()
        {
            yield return SceneManager.LoadSceneAsync("Bootstrap", LoadSceneMode.Single);
            _bootstrap = UnityEngine.Object.FindFirstObjectByType<GameBootstrapper>(); _root = _bootstrap.Root;
            yield return Wait(() => Host.Ready && Rig != null);
            _root.Loop.Abilities.Select(_root.Loop.Protagonist, new EntityId(109));
            yield return Wait(() => _root.Loop.Lifecycle == LoopLifecycleState.Running);
        }

        private CrimeStore Crime => _root.Loop.World.Crime;
        private UnityEngine.GameObject OfficerBody => UnityEngine.GameObject.Find("NPC_" + Officer.Value);

        [UnityTest]
        public IEnumerator TrespasserInsideTheShed_IsReportedByTheKeeper_AndTheOfficerWalksToTheDoor()
        {
            yield return Open();
            Rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(14, 0.05f, -110), 0));
            yield return Wait(() => Host.Policy.Get(SliceRegions.Harbor).Status == RegionStatus.Active, 15);
            yield return Wait(() => Crime.Crimes.Count == 1, 5);
            Assert.That(Crime.Crimes[0].Actor, Is.EqualTo(_root.Loop.Protagonist), "inside the locked shed before business");

            // Hurry the clock until the call has reached the officer (development scale; the rules are the same at any scale).
            _root.Simulation.SetTimeScale(1200);
            yield return Wait(() => Crime.Dispatches.Count == 1, 20);
            _root.Simulation.SetTimeScale(20);
            var witness = Crime.Witnesses.Single();
            var report = Crime.Cases.Single();
            Assert.That((witness.Witness, witness.Perceived), Is.EqualTo((HarborShedContent.Keeper, _root.Loop.Protagonist)));
            Assert.That((report.Suspect, report.Place), Is.EqualTo((_root.Loop.Protagonist, HarborShedContent.Facility)));
            Assert.That(report.OpenedAt.Milliseconds - witness.Time.Milliseconds, Is.InRange(600_000L, 602_000L), "the call takes 10 minutes");

            _root.Simulation.SetTimeScale(1200);
            yield return Wait(() => Crime.Dispatches[0].Phase == DispatchPhase.Inspecting, 20);
            _root.Simulation.SetTimeScale(20);
            // The body follows the logical position in FixedUpdate (NpcBodyAdapter): let physics step twice.
            yield return new UnityEngine.WaitForFixedUpdate();
            yield return new UnityEngine.WaitForFixedUpdate();
            var body = OfficerBody;
            Assert.That(body, Is.Not.Null, "the officer is in the active harbor");
            var scene = HarborPoliceContent.ShedScene;
            var at = body.GetComponent<UnityEngine.Rigidbody>().position;
            Assert.That(Math.Sqrt(Math.Pow(at.x - scene.X, 2) + Math.Pow(at.z - scene.Z, 2)), Is.LessThan(0.5), "the body stands where the officer looks around: " + at);
            Assert.That(_root.Loop.World.Npcs.TryGet(Officer, out var state) && state.Status == NpcRoutineStatus.Responding, Is.True);
            Assert.That(_root.Simulation.Now < GameTime.At(1, 9, 0), Is.True);
        }

        /// <summary>Whether a ray at chest height from inside the cell towards the square passes the doorway.</summary>
        private static bool DoorwayBlocked()
        {
            UnityEngine.Physics.SyncTransforms();
            return UnityEngine.Physics.Raycast(new UnityEngine.Vector3(-11.5f, 1f, -102f), UnityEngine.Vector3.right, 2.5f);
        }

        [UnityTest]
        public IEnumerator NamedTrespasserSeenNearTheDoor_IsPutInTheCell_AndTheCellDoorOpensAtRelease()
        {
            yield return Open();
            Rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(14, 0.05f, -110), 0));
            yield return Wait(() => Host.Policy.Get(SliceRegions.Harbor).Status == RegionStatus.Active, 15);
            yield return Wait(() => Crime.Crimes.Count == 1, 5);
            _root.Simulation.SetTimeScale(1200);
            yield return Wait(() => Crime.Dispatches.Count == 1 && Crime.Dispatches[0].Phase == DispatchPhase.Inspecting, 30);
            _root.Simulation.SetTimeScale(20);
            // The body follows the logical position in FixedUpdate: nobody may be put where it is still catching up.
            yield return new UnityEngine.WaitForFixedUpdate();
            yield return new UnityEngine.WaitForFixedUpdate();
            var door = UnityEngine.GameObject.Find("CellDoor");
            Assert.That(door, Is.Not.Null, "the cell door is a view of the active harbor");
            Assert.That((door.GetComponent<CellDoorView>().ShowsOpen, DoorwayBlocked()), Is.EqualTo((true, false)), "nobody is held yet");

            // Out of the shed, 1.5 m from where the officer looks around.
            Rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(7, 0.05f, -107), 270));
            yield return Wait(() => Crime.Custodies.Count == 1, 15);
            var custody = Crime.Custodies[0];
            Assert.That((custody.Actor, custody.IsHeld), Is.EqualTo((_root.Loop.Protagonist, true)));
            yield return null;
            yield return new UnityEngine.WaitForFixedUpdate();
            yield return null;
            var cell = HarborPoliceContent.Cell.Position;
            var at = Rig.CaptureWorldPose().Position;
            Assert.That(Math.Sqrt(Math.Pow(at.X - cell.X, 2) + Math.Pow(at.Z - cell.Z, 2)), Is.LessThan(0.3), "the rig is in the cell: " + at);
            yield return new UnityEngine.WaitForSeconds(0.5f);
            Assert.That(MainCityContent.Create().TryLocate(_root.Loop.World.PlayerPose.Current.Pose.Position, out var where) && where.Site == MainCityContent.HarborCellSite,
                Is.True, "the reported pose stays in the cell: " + _root.Loop.World.PlayerPose.Current.Pose.Position);
            Assert.That((door.GetComponent<CellDoorView>().ShowsOpen, DoorwayBlocked()), Is.EqualTo((false, true)), "the door is shut while held");
            Assert.That(_root.Loop.IsTerminationRequested, Is.False);

            _root.Simulation.SetTimeScale(1200);
            yield return Wait(() => !Crime.Custodies[0].IsHeld, 30);
            _root.Simulation.SetTimeScale(20);
            yield return null;
            Assert.That((door.GetComponent<CellDoorView>().ShowsOpen, DoorwayBlocked()), Is.EqualTo((true, false)), "released: the way out is open");
            Assert.That(Crime.Custodies[0].ReleasedAt, Is.EqualTo(Crime.Custodies[0].ReleaseAt));
        }
    }
}
