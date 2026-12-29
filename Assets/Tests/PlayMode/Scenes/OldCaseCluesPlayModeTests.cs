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
    // ADR-653 (M7 step 5-2-2). Handover ID 없음. Real keys through the Bootstrap scene; the clock runs at the default 20x.
    public sealed class OldCaseCluesPlayModeTests : UnityEngine.InputSystem.InputTestFixture
    {
        private DevelopmentStartup _override;
        private UnityEngine.InputSystem.Keyboard _keyboard;
        private CompositionRoot _root;
        private GameBootstrapper _bootstrap;
        private FirstPersonPlayerRig Rig => UnityEngine.Object.FindFirstObjectByType<FirstPersonPlayerRig>();
        private SliceStreamingHost Host => _bootstrap.Streaming;

        [SetUp]
        public void SetUpOldCaseClues()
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
            var empty = SceneManager.GetSceneByName("OldCaseCluesTestsEmpty"); if (!empty.isLoaded) empty = SceneManager.CreateScene("OldCaseCluesTestsEmpty");
            SceneManager.SetActiveScene(empty);
            for (var i = SceneManager.sceneCount - 1; i >= 0; i--) { var s = SceneManager.GetSceneAt(i); if (s != empty && s.isLoaded) yield return SceneManager.UnloadSceneAsync(s); }
        }

        private IEnumerator Wait(Func<bool> done, float seconds = 10)
        {
            var until = UnityEngine.Time.realtimeSinceStartup + seconds;
            while (!done() && UnityEngine.Time.realtimeSinceStartup < until) yield return null;
            Assert.That(done(), Is.True, "Timed out. " + Host?.Error + " player=" + (Rig != null ? Rig.transform.position.ToString() : "inactive")
                + " town=" + Host?.Policy?.Get(SliceRegions.OldTown).Status + " medical=" + Host?.Policy?.Get(SliceRegions.Medical).Status);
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

        private static readonly EntityId Phone = StartRoomRecordsContent.Phone, Boat = MountainCluesContent.Boat, Record = MountainCluesContent.HuntingRecord, Report = OldCaseCluesContent.InquiryReport, Statement = OldCaseCluesContent.StaffStatement;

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

        private IEnumerator Meet(EntityId person, float x, float z)
        {
            var name = "NPC_" + person.Value;
            yield return Wait(() => UnityEngine.GameObject.Find(name) != null, 10);
            var view = UnityEngine.GameObject.Find(name);
            yield return LookFrom(new UnityEngine.Vector3(x, 0.05f, z), () => view.GetComponentInChildren<UnityEngine.Collider>().bounds.center);
            yield return Wait(() => Hud.Contains("[E]"), 10); // an earlier notice hides the hint for some seconds
            yield return Tap(_keyboard.eKey);
            yield return Wait(() => Talk != null, 5);
        }

        private IEnumerator PickUp(EntityId item, float x, float z)
        {
            yield return Wait(() => ViewOf(item) != null, 10);
            yield return LookFrom(new UnityEngine.Vector3(x, 0.05f, z), () => ViewOf(item).transform.position);
            yield return Tap(_keyboard.eKey);
            yield return Wait(() => Placement(item).Kind == ItemPlacementKind.HeldBy, 5);
        }

        private IEnumerator WithThePhone()
        {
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

        private string SiteOfPlayer() => LocationQueries.TryLocatePlayer(_root.Loop, out var at) ? at.Site : "outside";

        private IEnumerator Say(UnityEngine.InputSystem.Controls.KeyControl key, string topic)
        {
            yield return Tap(key);
            yield return Wait(() => Talk != null && Talk.Contains(Words(topic)), 5);
        }

        [UnityTest]
        public IEnumerator WithRealKeys_FromTheDeathRecordToTheReport()
        {
            yield return Open();
            yield return Go(-323, 45, 270, SliceRegions.Medical);
            yield return Read(OldCaseCluesContent.DeathRecord, -332.2f, 45, OldCaseCluesContent.DeathRecordText);
            yield return Go(-330, 249, 0, SliceRegions.Mountain);
            AdvanceTo(GameTime.At(1, 10, 30));
            yield return Read(Record, -297.4f, 256.8f, MountainCluesContent.HuntingRecordText);
            yield return PickUp(Record, -297.4f, 256.8f);
            yield return Go(-311.5f, -73, 270, SliceRegions.Avenue);
            Assert.That(ViewOf(Report), Is.Null, "he keeps it");
            yield return Meet(WestCityContent.KangTaeseok, -321.6f, -74);
            Assert.That(Talk, Does.Contain("[1] 사망 기록에 대해 묻는다").And.Contain("[2] 사냥 기록을 보여 준다").And.Not.Contain("[3]"));
            yield return Say(_keyboard.digit1Key, OldCaseCluesContent.KangDeath);
            yield return Say(_keyboard.digit2Key, OldCaseCluesContent.KangRecord);
            yield return Say(_keyboard.digit3Key, OldCaseCluesContent.KangDoubts);
            yield return Tap(_keyboard.eKey);
            Assert.That(Talk, Is.Null);
            yield return Wait(() => ViewOf(Report) != null, 10);
            Assert.That(ViewOf(Report).transform.position.y, Is.InRange(1.05f, 1.09f), "on the counter");
            // What is in the hand is read first, so the hunting record has to go before the report can be read.
            yield return LookFrom(new UnityEngine.Vector3(-322, 0.05f, -70), () => new UnityEngine.Vector3(-322, 0.3f, -68));
            yield return Tap(_keyboard.eKey);
            yield return Wait(() => Placement(Record).Kind == ItemPlacementKind.InWorld, 5);
            yield return Read(Report, -320, -75.4f, OldCaseCluesContent.InquiryReportText);
        }

        [UnityTest]
        public IEnumerator WithRealKeys_SixTopicsAtOnce_AndSheGivesTheStatement()
        {
            yield return Open();
            yield return Go(-323, 45, 270, SliceRegions.Medical);
            yield return Read(OldCaseCluesContent.DeathRecord, -332.2f, 45, OldCaseCluesContent.DeathRecordText);
            yield return Read(FormalRecordsContent.ResidentList, -311.5f, 52, FormalRecordsContent.ResidentListText);
            yield return Go(-330, 249, 0, SliceRegions.Mountain);
            yield return Read(Record, -297.4f, 256.8f, MountainCluesContent.HuntingRecordText);
            Place(-1.2f, 0.4f);
            yield return Wait(() => Host.Ready && ViewOf(Phone) != null, 15);
            yield return WithThePhone();
            AdvanceTo(GameTime.At(1, 11, 5));
            yield return Go(-499, -124.5f, 90, SliceRegions.OldTown);
            yield return Meet(OldTownCoastContent.JeongMisuk, -492.5f, -123.5f);
            Assert.That(Talk, Does.Contain("[4] 산에 간 아이들에 대해 묻는다").And.Not.Contain("[5]"));
            yield return Say(_keyboard.digit1Key, FirstCluesContent.JeongHaewon);
            yield return Say(_keyboard.digit2Key, FirstCluesContent.JeongPhoto);
            yield return Say(_keyboard.digit3Key, FirstCluesContent.JeongIhyeon);
            yield return Say(_keyboard.digit4Key, FirstCluesContent.JeongBoth);
            Assert.That(Talk, Does.Contain("[6] 사망 기록에 대해 묻는다").And.Not.Contain("[7]"));
            yield return Say(_keyboard.digit6Key, OldCaseCluesContent.JeongDeath);
            yield return Say(_keyboard.digit5Key, OldCaseCluesContent.JeongChildren);
            yield return Tap(_keyboard.eKey);
            Assert.That(Placement(Statement).Kind, Is.EqualTo(ItemPlacementKind.InWorld));
        }

        [UnityTest]
        public IEnumerator EachNumberKey_IsItsOwnChoice()
        {
            yield return Open();
            yield return Wait(() => Rig.IsInputCaptured, 5);
            var keys = new[] { _keyboard.digit1Key, _keyboard.digit2Key, _keyboard.digit3Key, _keyboard.digit4Key, _keyboard.digit5Key, _keyboard.digit6Key, _keyboard.digit7Key, _keyboard.digit8Key };
            for (var i = 0; i < keys.Length; i++)
            {
                Press(keys[i]);
                yield return null;
                Assert.That(Rig.ChoicePressedThisFrame, Is.EqualTo(i + 1));
                Release(keys[i]);
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator OnFoot_HerHomeIsOpen_AndTheLettersCanBeRead()
        {
            yield return Open();
            yield return Go(-501.5f, -97, 270, SliceRegions.OldTown);
            Press(_keyboard.wKey);
            yield return Wait(() => Rig.transform.position.x < -507, 10);
            Release(_keyboard.wKey); yield return null;
            Assert.That(SiteOfPlayer(), Is.EqualTo(OldTownCoastContent.JeongHomeSite));
            Assert.That(Rig.transform.position.y, Is.InRange(-0.1f, 0.2f));
            Press(_keyboard.wKey); yield return new UnityEngine.WaitForSeconds(1.5f); Release(_keyboard.wKey); yield return null;
            Assert.That(SiteOfPlayer(), Is.EqualTo(OldTownCoastContent.JeongHomeSite), "no way out at the back");
            yield return Read(OldCaseCluesContent.Letters, -508, -95.4f, OldCaseCluesContent.LettersText);
        }
    }
}
