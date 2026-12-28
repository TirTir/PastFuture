using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Content;
using PastFuture.Application.Spatial;
using PastFuture.Application.Streaming;
using PastFuture.Bootstrap;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Presentation.Player;
using PastFuture.UnityAdapters.Items;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace PastFuture.Tests.PlayMode.Scenes
{
    // ADR-650 (M7 step 4-4). Handover ID 없음. Real keys through the Bootstrap scene; the clock runs at the default 20x.
    public sealed class FormalRecordsPlayModeTests : UnityEngine.InputSystem.InputTestFixture
    {
        private DevelopmentStartup _override;
        private UnityEngine.InputSystem.Keyboard _keyboard;
        private CompositionRoot _root;
        private GameBootstrapper _bootstrap;
        private FirstPersonPlayerRig Rig => UnityEngine.Object.FindFirstObjectByType<FirstPersonPlayerRig>();
        private SliceStreamingHost Host => _bootstrap.Streaming;

        [SetUp]
        public void SetUpFormalRecords()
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
            var empty = SceneManager.GetSceneByName("FormalRecordsTestsEmpty"); if (!empty.isLoaded) empty = SceneManager.CreateScene("FormalRecordsTestsEmpty");
            SceneManager.SetActiveScene(empty);
            for (var i = SceneManager.sceneCount - 1; i >= 0; i--) { var s = SceneManager.GetSceneAt(i); if (s != empty && s.isLoaded) yield return SceneManager.UnloadSceneAsync(s); }
        }

        private IEnumerator Wait(Func<bool> done, float seconds = 10)
        {
            var until = UnityEngine.Time.realtimeSinceStartup + seconds;
            while (!done() && UnityEngine.Time.realtimeSinceStartup < until) yield return null;
            Assert.That(done(), Is.True, "Timed out. " + Host?.Error + " player=" + (Rig != null ? Rig.transform.position.ToString() : "inactive")
                + " medical=" + Host?.Policy?.Get(SliceRegions.Medical).Status + " estate=" + Host?.Policy?.Get(SliceRegions.Estate).Status + " lane=" + Host?.Policy?.Get(SliceRegions.Lane).Status);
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

        private string SiteOfPlayer() => LocationQueries.TryLocatePlayer(_root.Loop, out var at) ? at.Site : "outside";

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

        /// <summary>Runs the logical clock forward; one heartbeat takes at most a game minute.</summary>
        private void AdvanceTo(GameTime time)
        {
            var guard = 0;
            while (_root.Simulation.Now < time)
            {
                _root.Simulation.Tick(Math.Min(60, (time.Milliseconds - _root.Simulation.Now.Milliseconds) / 1000.0) / 20);
                Assert.That(++guard, Is.LessThan(5000), "The clock did not advance.");
            }
        }

        private static readonly EntityId List = FormalRecordsContent.ResidentList, Costs = FormalRecordsContent.OperatingCosts;
        private static readonly UnityEngine.Vector3 AtShelf = new UnityEngine.Vector3(-311.6f, 0.05f, 52);

        private static UnityEngine.GameObject ViewOf(EntityId item) =>
            UnityEngine.Object.FindObjectsByType<ItemView>(UnityEngine.FindObjectsSortMode.None).FirstOrDefault(v => v.Entity.EntityId == item)?.gameObject;

        private ItemPlacement Placement(EntityId item) => _root.Items.TryGetPlacement(item, out var placement) ? placement : throw new AssertionException(item.ToString());
        private string Hud => Rig.GetComponent<PlayerNotebookPanel>().HudText;

        private IEnumerator LookAt(UnityEngine.Vector3 feet, EntityId item)
        {
            var at = new WorldPosition(feet.x, feet.y, feet.z);
            Rig.RestoreWorldPose(PlayerPose.At(at, 0));
            var d = ViewOf(item).transform.position - Rig.GetComponentInChildren<UnityEngine.Camera>().transform.position;
            Rig.RestoreWorldPose(PlayerPose.At(at, FirstPersonLookState.WrapYaw(UnityEngine.Mathf.Atan2(d.x, d.z) * UnityEngine.Mathf.Rad2Deg),
                -UnityEngine.Mathf.Atan2(d.y, new UnityEngine.Vector2(d.x, d.z).magnitude) * UnityEngine.Mathf.Rad2Deg));
            yield return null; yield return null;
        }

        private IEnumerator InTheArchive()
        {
            yield return Open();
            Assert.That(Status(SliceRegions.Medical), Is.EqualTo(RegionStatus.Unloaded), "nothing keeps it loaded from afar");
            yield return Go(AtShelf.x, AtShelf.z, 90, SliceRegions.Medical);
            yield return Wait(() => ViewOf(List) != null && ViewOf(Costs) != null, 10);
            yield return new UnityEngine.WaitForSeconds(1);
        }

        [UnityTest]
        public IEnumerator OnFoot_TheArchiveIsOpen_AndBothRecordsAreRead()
        {
            yield return InTheArchive();
            Assert.That(ViewOf(List).transform.position.y, Is.InRange(0.9f, 0.95f), "on the shelf");
            Assert.That(ViewOf(Costs).transform.position.y, Is.InRange(0.75f, 0.8f), "on the table");
            Place(-321, 53, 90);
            yield return null;
            Assert.That(SiteOfPlayer(), Is.EqualTo(MedicalEstateContent.MedicalStreetSite));
            yield return WalkUntil(p => p.x > -313, 15);
            Assert.That(SiteOfPlayer(), Is.EqualTo(FormalRecordsContent.ArchiveSite));
            foreach (var (x, z, yaw) in new[] { (-313f, 50f, 180f), (-313f, 56f, 0f), (-312f, 53f, 90f) })
            {
                Place(x, z, yaw);
                Press(_keyboard.wKey); yield return new UnityEngine.WaitForSeconds(1.5f); Release(_keyboard.wKey); yield return null;
                Assert.That(SiteOfPlayer(), Is.EqualTo(FormalRecordsContent.ArchiveSite), $"a wall at ({x}, {z})");
            }

            foreach (var (item, feet, text) in new[] { (List, AtShelf, FormalRecordsContent.ResidentListText), (Costs, new UnityEngine.Vector3(-311.4f, 0.05f, 22.5f), FormalRecordsContent.OperatingCostsText) })
            {
                yield return LookAt(feet, item);
                yield return Wait(() => Hud.Contains("[R] 읽기"), 5);
                Assert.That(Hud, Does.Not.Contain("백정헌"));
                PressAndRelease(_keyboard.rKey);
                yield return Wait(() => Hud.Contains(text), 5);
            }
        }

        [UnityTest]
        public IEnumerator LeftOnTheShelf_ItVanishesAt16_AndDoesNotComeBackWithTheRegionOrASave()
        {
            yield return InTheArchive();
            AdvanceTo(GameTime.At(2, 15, 59));
            yield return Wait(() => UnityEngine.GameObject.Find("NPC_3") != null, 10);
            Assert.That(ViewOf(List), Is.Not.Null);
            AdvanceTo(GameTime.At(2, 16, 0));
            Assert.That(Placement(List), Is.EqualTo(ItemPlacement.Destroyed));
            PressAndRelease(_keyboard.f5Key); // in the same frame, before its view is gone
            yield return Wait(() => ViewOf(List) == null, 5);
            yield return Wait(() => _root.LastSave?.IsSaved == true, 5);
            Assert.That(Hud, Does.Not.Contain("명단").And.Not.Contain("소실"));
            Assert.That(ViewOf(Costs), Is.Not.Null);

            yield return Go(-501, -20, 180, SliceRegions.Estate);
            yield return Wait(() => Status(SliceRegions.Medical) != RegionStatus.Active, 20);
            yield return Go(AtShelf.x, AtShelf.z, 90, SliceRegions.Medical);
            yield return Wait(() => ViewOf(Costs) != null, 10);
            yield return new UnityEngine.WaitForSeconds(0.5f);
            Assert.That(ViewOf(List), Is.Null, "the region was loaded again");

            PressAndRelease(_keyboard.f8Key); yield return new UnityEngine.WaitForSeconds(1);
            _bootstrap = UnityEngine.Object.FindFirstObjectByType<GameBootstrapper>(); _root = _bootstrap.Root;
            yield return Wait(() => Host.Ready && Rig != null && Status(SliceRegions.Medical) == RegionStatus.Active && ViewOf(Costs) != null, 20);
            Assert.That(ViewOf(List), Is.Null, "loaded");
            Assert.That(Placement(List), Is.EqualTo(ItemPlacement.Destroyed));
        }

        [UnityTest]
        public IEnumerator TakenByHandBefore16_ItStaysWithThePlayer_AndCanBePutDown()
        {
            yield return InTheArchive();
            yield return LookAt(AtShelf, List);
            PressAndRelease(_keyboard.eKey);
            yield return Wait(() => Placement(List).Kind == ItemPlacementKind.HeldBy, 5);
            AdvanceTo(GameTime.At(2, 16, 5));
            Assert.That(Placement(List), Is.EqualTo(ItemPlacement.HeldBy(_root.Loop.Protagonist)), "even inside the archive");
            PressAndRelease(_keyboard.eKey);
            yield return Wait(() => Placement(List).Kind == ItemPlacementKind.InWorld, 5);
            AdvanceTo(GameTime.At(2, 17, 0));
            yield return new UnityEngine.WaitForSeconds(0.5f);
            Assert.That(ViewOf(List), Is.Not.Null);
        }
    }
}
