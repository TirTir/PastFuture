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
    // ADR-652 (M7 step 5-2-1). Handover ID 없음. Real keys through the Bootstrap scene; the clock runs at the default 20x.
    public sealed class MountainCluesPlayModeTests : UnityEngine.InputSystem.InputTestFixture
    {
        private DevelopmentStartup _override;
        private UnityEngine.InputSystem.Keyboard _keyboard;
        private CompositionRoot _root;
        private GameBootstrapper _bootstrap;
        private FirstPersonPlayerRig Rig => UnityEngine.Object.FindFirstObjectByType<FirstPersonPlayerRig>();
        private SliceStreamingHost Host => _bootstrap.Streaming;

        [SetUp]
        public void SetUpMountainClues()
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
            var empty = SceneManager.GetSceneByName("MountainCluesTestsEmpty"); if (!empty.isLoaded) empty = SceneManager.CreateScene("MountainCluesTestsEmpty");
            SceneManager.SetActiveScene(empty);
            for (var i = SceneManager.sceneCount - 1; i >= 0; i--) { var s = SceneManager.GetSceneAt(i); if (s != empty && s.isLoaded) yield return SceneManager.UnloadSceneAsync(s); }
        }

        private IEnumerator Wait(Func<bool> done, float seconds = 10)
        {
            var until = UnityEngine.Time.realtimeSinceStartup + seconds;
            while (!done() && UnityEngine.Time.realtimeSinceStartup < until) yield return null;
            Assert.That(done(), Is.True, "Timed out. " + Host?.Error + " player=" + (Rig != null ? Rig.transform.position.ToString() : "inactive")
                + " town=" + Host?.Policy?.Get(SliceRegions.OldTown).Status + " mountain=" + Host?.Policy?.Get(SliceRegions.Mountain).Status);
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

        private static readonly EntityId Boat = MountainCluesContent.Boat, Taesan = OuterCityContent.BaekTaesan;

        private static UnityEngine.GameObject ViewOf(EntityId item) =>
            UnityEngine.Object.FindObjectsByType<ItemView>(UnityEngine.FindObjectsSortMode.None).FirstOrDefault(v => v.Entity.EntityId == item)?.gameObject;

        private ItemPlacement Placement(EntityId item) => _root.Items.TryGetPlacement(item, out var placement) ? placement : throw new AssertionException(item.ToString());
        private PlayerNotebookPanel Panel => Rig.GetComponent<PlayerNotebookPanel>();
        private string Hud => Panel.HudText;
        private string Talk => Panel.ConversationText;
        private string Words(string topic) => _root.Loop.Definition.Investigation.FindTopic(topic).Answer;

        private IEnumerator LookFrom(UnityEngine.Vector3 feet, Func<UnityEngine.Vector3> target)
        {
            var at = new WorldPosition(feet.x, feet.y, feet.z);
            Rig.RestoreWorldPose(PlayerPose.At(at, 0));
            var d = target() - Rig.GetComponentInChildren<UnityEngine.Camera>().transform.position;
            Rig.RestoreWorldPose(PlayerPose.At(at, FirstPersonLookState.WrapYaw(UnityEngine.Mathf.Atan2(d.x, d.z) * UnityEngine.Mathf.Rad2Deg),
                -UnityEngine.Mathf.Atan2(d.y, new UnityEngine.Vector2(d.x, d.z).magnitude) * UnityEngine.Mathf.Rad2Deg));
            yield return null; yield return null;
        }

        private IEnumerator Tap(UnityEngine.InputSystem.Controls.KeyControl key) { PressAndRelease(key); yield return null; yield return null; }

        /// <summary>From the given feet, the crosshair on the document: R, and its text appears.</summary>
        private IEnumerator Read(EntityId item, float x, float z, string text)
        {
            yield return Wait(() => ViewOf(item) != null, 10);
            yield return LookFrom(new UnityEngine.Vector3(x, 0.05f, z), () => ViewOf(item).transform.position);
            yield return Tap(_keyboard.rKey);
            yield return Wait(() => Hud.Contains(text), 5);
        }

        private IEnumerator Meet()
        {
            yield return Wait(() => UnityEngine.GameObject.Find("NPC_5") != null, 10);
            var view = UnityEngine.GameObject.Find("NPC_5");
            var feet = view.transform.position;
            yield return LookFrom(new UnityEngine.Vector3(feet.x + 1.4f, 0.05f, feet.z), () => view.GetComponentInChildren<UnityEngine.Collider>().bounds.center);
            yield return Wait(() => Hud.Contains("[E]"), 10); // an earlier notice hides the hint for some seconds
            yield return Tap(_keyboard.eKey);
            yield return Wait(() => Talk != null, 5);
        }

        private IEnumerator Say(UnityEngine.InputSystem.Controls.KeyControl key, string topic)
        {
            yield return Tap(key);
            yield return Wait(() => Talk != null && Talk.Contains(Words(topic)), 5);
        }

        [UnityTest]
        public IEnumerator WithRealKeys_FromTheOldNewspaperToTheLastAnswer()
        {
            yield return Open();
            yield return Go(-503, -111.5f, 270, SliceRegions.OldTown);
            yield return Read(MountainCluesContent.Newspaper, -503.3f, -111.5f, MountainCluesContent.NewspaperText);
            yield return Go(-330, 249, 0, SliceRegions.Mountain);
            yield return Read(MountainCluesContent.GroupPhoto, -335, 258.4f, MountainCluesContent.GroupPhotoText);
            AdvanceTo(GameTime.At(1, 10, 30));
            // The lodge first: a boat in the hand would be read instead of what lies on the desk.
            yield return Read(MountainCluesContent.HuntingRecord, -297.4f, 256.8f, MountainCluesContent.HuntingRecordText);
            yield return Read(MountainCluesContent.HuntingPhoto, -297.4f, 258, MountainCluesContent.HuntingPhotoText);
            yield return Read(Boat, -338.4f, 255.5f, MountainCluesContent.BoatText);
            Assert.That(ViewOf(Boat).transform.position.y, Is.InRange(0.02f, 0.05f), "on the floor");
            yield return Tap(_keyboard.eKey);
            yield return Wait(() => Placement(Boat).Kind == ItemPlacementKind.HeldBy, 5);

            yield return Meet();
            Assert.That(Talk, Does.Contain("[1] 보호시설에 대해 묻는다").And.Contain("[3] 나무 배를 보여 준다").And.Not.Contain("[4]"));
            yield return Say(_keyboard.digit1Key, MountainCluesContent.TaesanFacility);
            yield return Say(_keyboard.digit3Key, MountainCluesContent.TaesanBoat);
            Assert.That(Talk, Does.Not.Contain("[4]"));
            yield return Say(_keyboard.digit2Key, MountainCluesContent.TaesanRecord);
            yield return Say(_keyboard.digit4Key, MountainCluesContent.TaesanDay);
            yield return Tap(_keyboard.eKey);
            Assert.That(Talk, Is.Null);
            Assert.That(Placement(Boat).Kind, Is.EqualTo(ItemPlacementKind.HeldBy));
        }

        [UnityTest]
        public IEnumerator SavedWithTheBoatInHand_InTheLodge_ItGoesOnThere()
        {
            yield return Open();
            yield return Go(-330, 249, 0, SliceRegions.Mountain);
            AdvanceTo(GameTime.At(1, 10, 30));
            yield return Read(MountainCluesContent.HuntingRecord, -297.4f, 256.8f, MountainCluesContent.HuntingRecordText);
            yield return Read(Boat, -338.4f, 255.5f, MountainCluesContent.BoatText);
            yield return Tap(_keyboard.eKey);
            yield return Wait(() => Placement(Boat).Kind == ItemPlacementKind.HeldBy, 5);
            yield return Meet();
            yield return Say(_keyboard.digit2Key, MountainCluesContent.TaesanBoat);
            PressAndRelease(_keyboard.f5Key);
            yield return Wait(() => _root.LastSave?.IsSaved == true, 5);
            var before = _root.Session;
            PressAndRelease(_keyboard.f8Key);
            yield return Wait(() => _root.Session != before && Host.Ready && Rig != null && Status(SliceRegions.Mountain) == RegionStatus.Active, 20);
            Assert.That(LocationQueries.TryLocatePlayer(_root.Loop, out var at) ? at.Site : null, Is.EqualTo(OuterCityContent.LodgeSite));
            Assert.That(Placement(Boat).Kind, Is.EqualTo(ItemPlacementKind.HeldBy));
            yield return Meet();
            Assert.That(Talk, Does.Contain("[2] 나무 배를 보여 준다 (물어봄)"));
            yield return Say(_keyboard.digit1Key, MountainCluesContent.TaesanRecord);
            yield return Say(_keyboard.digit3Key, MountainCluesContent.TaesanDay);
        }
    }
}
