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
    // ADR-654 (M7 step 5-2-3). Handover ID 없음. Real keys through the Bootstrap scene; the clock runs at the default 20x.
    public sealed class FamilyBusinessPlayModeTests : UnityEngine.InputSystem.InputTestFixture
    {
        private DevelopmentStartup _override;
        private UnityEngine.InputSystem.Keyboard _keyboard;
        private CompositionRoot _root;
        private GameBootstrapper _bootstrap;
        private FirstPersonPlayerRig Rig => UnityEngine.Object.FindFirstObjectByType<FirstPersonPlayerRig>();
        private SliceStreamingHost Host => _bootstrap.Streaming;

        [SetUp]
        public void SetUpFamilyBusiness()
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
            var empty = SceneManager.GetSceneByName("FamilyBusinessTestsEmpty"); if (!empty.isLoaded) empty = SceneManager.CreateScene("FamilyBusinessTestsEmpty");
            SceneManager.SetActiveScene(empty);
            for (var i = SceneManager.sceneCount - 1; i >= 0; i--) { var s = SceneManager.GetSceneAt(i); if (s != empty && s.isLoaded) yield return SceneManager.UnloadSceneAsync(s); }
        }

        private IEnumerator Wait(Func<bool> done, float seconds = 10)
        {
            var until = UnityEngine.Time.realtimeSinceStartup + seconds;
            while (!done() && UnityEngine.Time.realtimeSinceStartup < until) yield return null;
            Assert.That(done(), Is.True, "Timed out. " + Host?.Error + " player=" + (Rig != null ? Rig.transform.position.ToString() : "inactive")
                + " estate=" + Host?.Policy?.Get(SliceRegions.Estate).Status + " harbor=" + Host?.Policy?.Get(SliceRegions.HarborEast).Status);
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

        private static readonly EntityId Ledger = FamilyBusinessContent.Ledger, Freight = FamilyBusinessContent.FreightRecord, Report = FamilyBusinessContent.FoundationReport, Notes = FamilyBusinessContent.InquiryNotes;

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

        private string SiteOfPlayer() => LocationQueries.TryLocatePlayer(_root.Loop, out var at) ? at.Site : "outside";

        private IEnumerator Say(UnityEngine.InputSystem.Controls.KeyControl key, string topic)
        {
            yield return Tap(key);
            yield return Wait(() => Talk != null && Talk.Contains(Words(topic)), 5);
        }

        [UnityTest]
        public IEnumerator WithRealKeys_FromTheReportAndTheLedger_ToTheNotes()
        {
            yield return Open();
            yield return Go(-501, -30, 0, SliceRegions.Estate);
            AdvanceTo(GameTime.At(1, 10, 0));
            yield return Read(Report, -488.4f, -38.6f, FamilyBusinessContent.FoundationReportText);
            yield return Read(Ledger, -511.6f, 11.2f, FamilyBusinessContent.LedgerText);
            yield return PickUp(Ledger, -511.6f, 11.2f);
            Assert.That(ViewOf(Notes), Is.Null, "kept");
            yield return Meet(MedicalEstateContent.BaekSeojin, -490.5f, -40);
            Assert.That(Talk, Does.Contain("[1] 재단이 하는 일을 묻는다").And.Contain("[2] 내부 보고서에 대해 묻는다").And.Contain("[3] 장부를 보여 준다").And.Not.Contain("[4]"));
            yield return Say(_keyboard.digit1Key, FamilyBusinessContent.SeojinWork);
            yield return Say(_keyboard.digit2Key, FamilyBusinessContent.SeojinReport);
            yield return Say(_keyboard.digit3Key, FamilyBusinessContent.SeojinLedger);
            yield return Say(_keyboard.digit4Key, FamilyBusinessContent.SeojinInquiry);
            yield return Tap(_keyboard.eKey);
            Assert.That(Talk, Is.Null);
            yield return Wait(() => ViewOf(Notes) != null, 10);
            Assert.That(ViewOf(Notes).transform.position.y, Is.InRange(0.74f, 0.8f), "on the desk");
            // What is in the hand is read first.
            yield return LookFrom(new UnityEngine.Vector3(-492, 0.05f, -43), () => new UnityEngine.Vector3(-492, 0.3f, -44.5f));
            yield return Tap(_keyboard.eKey);
            yield return Wait(() => Placement(Ledger).Kind == ItemPlacementKind.InWorld, 5);
            yield return Read(Notes, -488.4f, -41.4f, FamilyBusinessContent.InquiryNotesText);
        }

        [UnityTest]
        public IEnumerator WithRealKeys_TheFreightRecord_AndThePresidentsAnswers()
        {
            yield return Open();
            yield return Go(40, -121, 180, SliceRegions.HarborEast);
            AdvanceTo(GameTime.At(1, 11, 0));
            yield return Read(Freight, 37.4f, -131, FamilyBusinessContent.FreightRecordText);
            yield return PickUp(Freight, 37.4f, -131);
            yield return Meet(OuterCityContent.BaekDohyeon, 40, -133.5f);
            Assert.That(Talk, Does.Contain("[1] 회사가 하는 일을 묻는다").And.Contain("[2] 화물 기록을 보여 준다").And.Not.Contain("[3]"));
            yield return Say(_keyboard.digit1Key, FamilyBusinessContent.DohyeonWork);
            yield return Say(_keyboard.digit2Key, FamilyBusinessContent.DohyeonFreight);
            yield return Say(_keyboard.digit3Key, FamilyBusinessContent.DohyeonWeight);
            Assert.That(Placement(Freight).Kind, Is.EqualTo(ItemPlacementKind.HeldBy));
        }

        [UnityTest]
        public IEnumerator InTheMansion_TheQuarrelIsSeen_AndNotWrittenDown()
        {
            yield return Open();
            yield return Go(-501, 8, 270, SliceRegions.Estate);
            AdvanceTo(GameTime.At(1, 16, 50));
            yield return LookFrom(new UnityEngine.Vector3(-506, 0.05f, 11.5f), () => new UnityEngine.Vector3(-509, 1.2f, 8));
            AdvanceTo(GameTime.At(1, 17, 5));
            var father = MedicalEstateContent.BaekJeongheon; var child = MedicalEstateContent.BaekSeojin;
            yield return Wait(() => _root.Loop.World.Knowledge.Knows(father, FormalMeetingsContent.QuarrelMemory), 10);
            foreach (var (who, at) in new[] { (father, MedicalEstateContent.Mansion), (child, MedicalEstateContent.MansionGuest) })
            {
                var name = "NPC_" + who.Value;
                yield return Wait(() => UnityEngine.GameObject.Find(name) != null, 10);
                var body = UnityEngine.GameObject.Find(name).GetComponentInChildren<UnityEngine.Collider>().bounds.center;
                Assert.That(UnityEngine.Vector2.Distance(new UnityEngine.Vector2(body.x, body.z), new UnityEngine.Vector2(at.X, at.Z)), Is.LessThan(0.5f), name);
            }

            Assert.That(SiteOfPlayer(), Is.EqualTo(MedicalEstateContent.MansionSite));
            Assert.That(_root.Loop.World.Knowledge.Knows(_root.Loop.Protagonist, FormalMeetingsContent.QuarrelMemory), Is.False);
        }
    }
}
