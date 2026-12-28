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
    // ADR-651 (M7 step 5-1). Handover ID 없음. Real keys through the Bootstrap scene; the clock runs at the default 20x.
    public sealed class FirstCluesPlayModeTests : UnityEngine.InputSystem.InputTestFixture
    {
        private DevelopmentStartup _override;
        private UnityEngine.InputSystem.Keyboard _keyboard;
        private CompositionRoot _root;
        private GameBootstrapper _bootstrap;
        private FirstPersonPlayerRig Rig => UnityEngine.Object.FindFirstObjectByType<FirstPersonPlayerRig>();
        private SliceStreamingHost Host => _bootstrap.Streaming;

        [SetUp]
        public void SetUpFirstClues()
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
            var empty = SceneManager.GetSceneByName("FirstCluesTestsEmpty"); if (!empty.isLoaded) empty = SceneManager.CreateScene("FirstCluesTestsEmpty");
            SceneManager.SetActiveScene(empty);
            for (var i = SceneManager.sceneCount - 1; i >= 0; i--) { var s = SceneManager.GetSceneAt(i); if (s != empty && s.isLoaded) yield return SceneManager.UnloadSceneAsync(s); }
        }

        private IEnumerator Wait(Func<bool> done, float seconds = 10)
        {
            var until = UnityEngine.Time.realtimeSinceStartup + seconds;
            while (!done() && UnityEngine.Time.realtimeSinceStartup < until) yield return null;
            Assert.That(done(), Is.True, "Timed out. " + Host?.Error + " player=" + (Rig != null ? Rig.transform.position.ToString() : "inactive")
                + " town=" + Host?.Policy?.Get(SliceRegions.OldTown).Status + " coast=" + Host?.Policy?.Get(SliceRegions.Coast).Status + " lane=" + Host?.Policy?.Get(SliceRegions.Lane).Status);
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

        private static readonly EntityId Phone = StartRoomRecordsContent.Phone, Staff = FirstCluesContent.StaffList, First = FirstCluesContent.FirstResidentList,
            Choi = OldTownCoastContent.ChoiEunju, Jang = OldTownCoastContent.JangHyeonwoo, Jeong = OldTownCoastContent.JeongMisuk;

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

        /// <summary>With both records of the phone read and the phone in hand, by keys.</summary>
        private IEnumerator WithThePhone()
        {
            yield return Open();
            yield return LookFrom(new UnityEngine.Vector3(-1.2f, 0.05f, 0.4f), () => ViewOf(Phone).transform.position);
            foreach (var text in new[] { StartRoomRecordsContent.PhotoText, StartRoomRecordsContent.ConversationText })
            {
                yield return Tap(_keyboard.rKey);
                yield return Wait(() => Hud.Contains(text), 5);
            }

            yield return Tap(_keyboard.eKey);
            yield return Wait(() => Placement(Phone).Kind == ItemPlacementKind.HeldBy, 5);
            Place(-331, -200);
            AdvanceTo(GameTime.At(1, 12, 0));
        }

        /// <summary>In front of a keeper at work, the crosshair on them.</summary>
        private IEnumerator Meet(EntityId npc, float x, float z, string region)
        {
            yield return Go(x, z, 90, region);
            yield return Wait(() => UnityEngine.GameObject.Find("NPC_" + npc.Value) != null, 10);
            var view = UnityEngine.GameObject.Find("NPC_" + npc.Value);
            yield return new UnityEngine.WaitForSeconds(0.5f);
            var feet = view.transform.position;
            yield return LookFrom(new UnityEngine.Vector3(feet.x - 1.4f, 0.05f, feet.z), () => view.GetComponentInChildren<UnityEngine.Collider>().bounds.center);
            yield return Wait(() => Hud.Contains("[E]"), 10); // an earlier notice hides the hint for some seconds
        }

        private IEnumerator Say(UnityEngine.InputSystem.Controls.KeyControl key, string topic)
        {
            yield return Tap(key);
            yield return Wait(() => Talk != null && Talk.Contains(Words(topic)), 5);
        }

        [UnityTest]
        public IEnumerator WithRealKeys_FromTheCafeToTheFirstList()
        {
            yield return WithThePhone();
            Assert.That(ViewOf(First), Is.Null);
            yield return Meet(Choi, -286, -240.5f, SliceRegions.Coast);
            yield return Tap(_keyboard.eKey);
            yield return Wait(() => Talk != null, 5);
            Assert.That(Talk, Is.EqualTo("[1] 사진을 보여 준다"));
            Assert.That(Hud, Does.Contain("[E] 대화 끝내기"));
            yield return Say(_keyboard.digit1Key, FirstCluesContent.ChoiPhoto);
            yield return Tap(_keyboard.eKey);
            Assert.That(Talk, Is.Null);
            Assert.That(Placement(Phone).Kind, Is.EqualTo(ItemPlacementKind.HeldBy), "E ended the conversation and dropped nothing");

            yield return Meet(Jang, -493, -104.5f, SliceRegions.OldTown);
            yield return Tap(_keyboard.eKey);
            yield return Wait(() => Talk != null, 5);
            Assert.That(Talk, Does.Contain("[2] 윤해원이라는 이름을 묻는다").And.Not.Contain("[3]").And.Not.Contain("서이현"));
            yield return Tap(_keyboard.digit3Key); // nothing there yet
            Assert.That(Talk, Does.StartWith("[1]"));
            yield return Say(_keyboard.digit1Key, FirstCluesContent.JangPhoto);
            Assert.That(Talk, Does.Contain("[1] 사진을 보여 준다 (물어봄)").And.Contain("[3] 어디 있을지 묻는다"));
            yield return Say(_keyboard.digit3Key, FirstCluesContent.JangWhere);
            yield return Tap(_keyboard.eKey);

            yield return Meet(Jeong, -493, -124.5f, SliceRegions.OldTown);
            Assert.That(ViewOf(First), Is.Null, "she keeps it");
            yield return Tap(_keyboard.eKey);
            yield return Wait(() => Talk != null, 5);
            yield return Say(_keyboard.digit1Key, FirstCluesContent.JeongHaewon);
            yield return Say(_keyboard.digit2Key, FirstCluesContent.JeongPhoto);
            Assert.That(Talk, Does.Not.Contain("[4]"));
            yield return Say(_keyboard.digit3Key, FirstCluesContent.JeongIhyeon);
            yield return Say(_keyboard.digit4Key, FirstCluesContent.JeongBoth);
            yield return Wait(() => ViewOf(First) != null, 5);
            yield return Tap(_keyboard.eKey);
            yield return Tap(_keyboard.eKey); // still in front of her: it opens again
            yield return Wait(() => Talk != null, 5);
            yield return Tap(_keyboard.eKey);

            Place(-493, -122.5f, 200);
            yield return null; yield return null;
            yield return Tap(_keyboard.eKey);
            yield return Wait(() => Placement(Phone).Kind == ItemPlacementKind.InWorld, 5);
            yield return LookFrom(new UnityEngine.Vector3(-493, 0.05f, -121.5f), () => ViewOf(First).transform.position);
            Assert.That(ViewOf(First).transform.position.y, Is.InRange(0.75f, 0.8f), "on the table");
            yield return Tap(_keyboard.rKey);
            yield return Wait(() => Hud.Contains(FirstCluesContent.FirstResidentListText), 5);
            yield return Tap(_keyboard.eKey);
            yield return Wait(() => Placement(First).Kind == ItemPlacementKind.HeldBy, 5);
        }

        [UnityTest]
        public IEnumerator WalkingAway_EndsIt_AndTimeNeverStops()
        {
            yield return WithThePhone();
            yield return Meet(Jang, -493, -104.5f, SliceRegions.OldTown);
            yield return Tap(_keyboard.eKey);
            yield return Wait(() => Talk != null, 5);
            var began = _root.Simulation.Now;
            yield return new UnityEngine.WaitForSeconds(0.5f);
            Assert.That(_root.Simulation.Now, Is.GreaterThan(began));
            Press(_keyboard.sKey);
            yield return Wait(() => Talk == null, 5);
            Release(_keyboard.sKey);
            yield return null;
            Assert.That(Placement(Phone).Kind, Is.EqualTo(ItemPlacementKind.HeldBy));

            // Ended with E while looking the other way: the phone stays in the hand.
            yield return Meet(Jang, -493, -104.5f, SliceRegions.OldTown);
            yield return Tap(_keyboard.eKey);
            yield return Wait(() => Talk != null, 5);
            var feet = Rig.transform.position;
            Place(feet.x, feet.z, 270);
            yield return null; yield return null;
            Assert.That(Talk, Is.Not.Null);
            yield return Tap(_keyboard.eKey);
            Assert.That(Talk, Is.Null);
            yield return new UnityEngine.WaitForSeconds(0.3f);
            Assert.That(Placement(Phone).Kind, Is.EqualTo(ItemPlacementKind.HeldBy));

            // The staff list lies on the counter in reach of the hand. Facing him within arm's length E would still be for talking.
            Place(-493.5f, -104.5f, 270);
            yield return null; yield return null;
            yield return Tap(_keyboard.eKey);
            yield return Wait(() => Placement(Phone).Kind == ItemPlacementKind.InWorld, 5);
            yield return LookFrom(new UnityEngine.Vector3(-491.2f, 0.05f, -106.5f), () => ViewOf(Staff).transform.position);
            Assert.That(ViewOf(Staff).transform.position.y, Is.InRange(0.95f, 1f), "on the counter");
            yield return Tap(_keyboard.rKey);
            yield return Wait(() => Hud.Contains(FirstCluesContent.StaffListText), 5);
        }

        [UnityTest]
        public IEnumerator SavedAfterShePutItDown_ItLiesThereAgain_AndTheConversationIsOver()
        {
            yield return WithThePhone();
            var ask = _root.Loop.Investigation;
            yield return Meet(Jang, -493, -104.5f, SliceRegions.OldTown);
            yield return Tap(_keyboard.eKey); yield return Wait(() => Talk != null, 5);
            yield return Say(_keyboard.digit1Key, FirstCluesContent.JangPhoto);
            yield return Tap(_keyboard.eKey);
            yield return Meet(Jeong, -493, -124.5f, SliceRegions.OldTown);
            yield return Tap(_keyboard.eKey); yield return Wait(() => Talk != null, 5);
            yield return Say(_keyboard.digit3Key, FirstCluesContent.JeongIhyeon);
            yield return Say(_keyboard.digit2Key, FirstCluesContent.JeongPhoto);
            yield return Say(_keyboard.digit1Key, FirstCluesContent.JeongHaewon);
            yield return Say(_keyboard.digit4Key, FirstCluesContent.JeongBoth);
            PressAndRelease(_keyboard.f5Key);
            yield return Wait(() => _root.LastSave?.IsSaved == true, 5);
            PressAndRelease(_keyboard.f8Key); yield return new UnityEngine.WaitForSeconds(1);
            _bootstrap = UnityEngine.Object.FindFirstObjectByType<GameBootstrapper>(); _root = _bootstrap.Root;
            yield return Wait(() => Host.Ready && Rig != null && Status(SliceRegions.OldTown) == RegionStatus.Active && ViewOf(First) != null, 20);
            Assert.That(_root.Loop.Investigation, Is.Not.SameAs(ask));
            Assert.That(Talk, Is.Null);
            Assert.That(Placement(First), Is.EqualTo(ItemPlacement.InWorld));
            Assert.That(_root.Loop.World.Investigation.Dialogues.Count, Is.EqualTo(5));
        }
    }
}
