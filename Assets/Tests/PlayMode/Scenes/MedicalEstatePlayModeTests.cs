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
using PastFuture.Domain.Loops;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Presentation.Player;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace PastFuture.Tests.PlayMode.Scenes
{
    // ADR-645 (M7 step 3-3). Handover ID 없음. Real keys through the Bootstrap scene; the clock runs at the default 20x.
    public sealed class MedicalEstatePlayModeTests : UnityEngine.InputSystem.InputTestFixture
    {
        private DevelopmentStartup _override;
        private UnityEngine.InputSystem.Keyboard _keyboard;
        private CompositionRoot _root;
        private GameBootstrapper _bootstrap;
        private FirstPersonPlayerRig Rig => UnityEngine.Object.FindFirstObjectByType<FirstPersonPlayerRig>();
        private SliceStreamingHost Host => _bootstrap.Streaming;

        [SetUp]
        public void SetUpMedicalEstate()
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
            var empty = SceneManager.GetSceneByName("MedicalEstateTestsEmpty"); if (!empty.isLoaded) empty = SceneManager.CreateScene("MedicalEstateTestsEmpty");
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

        [UnityTest]
        public IEnumerator OnFoot_TheResidentialRoadGoesOnToTheMedicalDistrict_AndTheFoundationIsOpen()
        {
            yield return Open();
            var guard = UnityEngine.GameObject.Find("RegionBoundaryGuard_" + SliceRegions.WestRoad + "_" + SliceRegions.EstateRoad);
            Assert.That(guard != null && guard.activeSelf, Is.True, "not loaded yet");
            yield return Go(-308, -8, 270, SliceRegions.WestRoad);
            yield return Wait(() => Status(SliceRegions.EstateRoad) == RegionStatus.Active, 15);
            yield return WalkUntil(p => p.x < -322, 15);
            Assert.That(SiteOfPlayer(), Is.EqualTo(MedicalEstateContent.RoadSite));
            Place(-322, -4, 0);
            yield return Wait(() => Status(SliceRegions.Medical) == RegionStatus.Active, 15);
            yield return WalkUntil(p => p.z > 10, 15);
            Assert.That(SiteOfPlayer(), Is.EqualTo(MedicalEstateContent.MedicalStreetSite));
            AdvanceTo(GameTime.At(1, 9, 10));
            Place(-321, 20, 90);
            yield return WalkUntil(p => p.x > -314, 15);
            Assert.That(SiteOfPlayer(), Is.EqualTo(MedicalEstateContent.FoundationSite));
            Assert.That(UnityEngine.GameObject.Find("NPC_3"), Is.Not.Null, "at work");

            foreach (var (x, z, yaw) in new[] { (-324.5f, 38f, 270f), (-324.5f, 55f, 270f), (-319.5f, 57f, 90f) })
            {
                Place(x, z, yaw);
                Press(_keyboard.wKey); yield return new UnityEngine.WaitForSeconds(1.5f); Release(_keyboard.wKey); yield return null;
                Assert.That(SiteOfPlayer(), Is.EqualTo(MedicalEstateContent.MedicalStreetSite), $"shut at ({x}, {z})");
            }

            // One room of the hospital is open (ADR-653).
            Place(-323, 45, 270);
            yield return WalkUntil(p => p.x < -330, 10);
            Assert.That(SiteOfPlayer(), Is.EqualTo(OldCaseCluesContent.HospitalSite));
            Assert.That(Rig.transform.position.y, Is.InRange(-0.1f, 0.2f));
            Press(_keyboard.wKey); yield return new UnityEngine.WaitForSeconds(1.5f); Release(_keyboard.wKey); yield return null;
            Assert.That(SiteOfPlayer(), Is.EqualTo(OldCaseCluesContent.HospitalSite), "the rest of the building stays shut");
        }

        [UnityTest]
        public IEnumerator OnFoot_TheEstateStreetJoinsTheRoadAndTheOldTown_AndOnlyTheMansionsLivingRoomIsOpen()
        {
            yield return Open();
            yield return Go(-474, -8, 270, SliceRegions.EstateRoad);
            yield return Wait(() => Status(SliceRegions.Estate) == RegionStatus.Active, 15);
            yield return WalkUntil(p => p.x < -500, 15);
            Assert.That(SiteOfPlayer(), Is.EqualTo(MedicalEstateContent.StreetSite));
            Assert.That(Rig.transform.position.y, Is.InRange(-0.1f, 0.2f));
            foreach (var (x, z, yaw) in new[] { (-503.5f, 14f, 270f), (-503.5f, -60f, 270f), (-503.5f, -80f, 270f), (-501f, 20f, 0f) })
            {
                Place(x, z, yaw);
                Press(_keyboard.wKey); yield return new UnityEngine.WaitForSeconds(1.5f); Release(_keyboard.wKey); yield return null;
                Assert.That(SiteOfPlayer(), Is.EqualTo(MedicalEstateContent.StreetSite), $"shut at ({x}, {z})");
            }

            // The living room is open (ADR-654).
            Place(-502, 8, 270);
            yield return WalkUntil(p => p.x < -508, 10);
            Assert.That(SiteOfPlayer(), Is.EqualTo(MedicalEstateContent.MansionSite));
            Assert.That(Rig.transform.position.y, Is.InRange(-0.1f, 0.2f));
            Press(_keyboard.wKey); yield return new UnityEngine.WaitForSeconds(2); Release(_keyboard.wKey); yield return null;
            Assert.That(SiteOfPlayer(), Is.EqualTo(MedicalEstateContent.MansionSite), "the rest of the building stays shut");

            Place(-500, -40, 90);
            yield return WalkUntil(p => p.x > -494, 15);
            Assert.That(SiteOfPlayer(), Is.EqualTo(MedicalEstateContent.WildlifeSite));
            Place(-501, -86, 180);
            yield return Wait(() => Status(SliceRegions.OldTown) == RegionStatus.Active, 15);
            yield return WalkUntil(p => p.z < -98, 15);
            Assert.That(SiteOfPlayer(), Is.EqualTo(OldTownCoastContent.StreetSite));
            Place(-501, -98, 0);
            yield return WalkUntil(p => p.z > -86, 15);
            Assert.That(SiteOfPlayer(), Is.EqualTo(MedicalEstateContent.StreetSite), "and back");
        }

        [UnityTest]
        public IEnumerator F5F8InTheEstate_PutsThePlayerBackThere_AndTheTwoGoOn()
        {
            yield return Open();
            yield return Go(-501, -20, 180, SliceRegions.Estate);
            AdvanceTo(GameTime.At(1, 9, 30));
            yield return Wait(() => UnityEngine.GameObject.Find("NPC_6") != null, 10);
            PressAndRelease(_keyboard.f5Key); yield return new UnityEngine.WaitForSeconds(1);
            Place(-501, 10);
            yield return null;
            PressAndRelease(_keyboard.f8Key); yield return new UnityEngine.WaitForSeconds(1);
            _bootstrap = UnityEngine.Object.FindFirstObjectByType<GameBootstrapper>(); _root = _bootstrap.Root;
            yield return Wait(() => Host.Ready && Rig != null && Status(SliceRegions.Estate) == RegionStatus.Active, 20);
            Assert.That(Rig.transform.position.z, Is.EqualTo(-20).Within(0.5f));
            Assert.That(_root.Loop.World.Npcs.TryGet(new EntityId(6), out var seojin), Is.True);
            Assert.That(seojin.PositionAt(_root.Simulation.Now), Is.EqualTo(MedicalEstateContent.WildlifePost));
        }

        [UnityTest]
        public IEnumerator PeopleWalkClearOfWallsAndFurniture_ExceptThroughTheirClosedHomeDoors()
        {
            yield return Open();
            var seen = new HashSet<string>(); var blocked = new SortedSet<string>();
            foreach (var (region, x, z) in new[] { (SliceRegions.EstateRoad, -400f, -8f), (SliceRegions.Medical, -322f, 40f), (SliceRegions.Estate, -501f, -20f) })
            {
                yield return Go(x, z, 180, region);
                foreach (var npc in _root.Loop.Definition.Npcs.Where(n => n.Actor.Value == 3 || n.Actor.Value == 6))
                {
                    var points = new List<WorldPosition> { npc.InitialPosition };
                    foreach (var step in npc.Steps.Take(8))
                    {
                        Assert.That(_root.Loop.Definition.City.TryFindWalkingRoute(points[points.Count - 1], step.Destination, out var route), Is.True);
                        points.AddRange(route.Waypoints); points.Add(step.Destination);
                    }

                    for (var i = 1; i < points.Count; i++)
                    {
                        var a = new UnityEngine.Vector3(points[i - 1].X, 0, points[i - 1].Z); var b = new UnityEngine.Vector3(points[i].X, 0, points[i].Z);
                        var count = UnityEngine.Mathf.CeilToInt(UnityEngine.Vector3.Distance(a, b) / 0.2f);
                        for (var k = 0; k <= count; k++)
                        {
                            var p = UnityEngine.Vector3.Lerp(a, b, count == 0 ? 0 : (float)k / count);
                            if (SliceRegions.At(new WorldPosition(p.x, 0, p.z)) != region) continue;
                            if (p.x < -504.2f && p.z < 0) continue; // through the closed door of the home; the mansion is open (ADR-654)
                            seen.Add(npc.Actor + region);
                            foreach (var hit in UnityEngine.Physics.OverlapCapsule(p + UnityEngine.Vector3.up * 0.5f, p + UnityEngine.Vector3.up * 1.65f, 0.35f, ~0, UnityEngine.QueryTriggerInteraction.Ignore))
                                if (hit.attachedRigidbody == null && !hit.transform.root.name.StartsWith("FacilityDoor_") &&  hit.GetComponentInParent<FirstPersonPlayerRig>() == null && !hit.name.StartsWith("RegionBoundaryGuard"))
                                    blocked.Add($"{npc.Id} {hit.name} at {p}");
                        }
                    }
                }
            }

            Assert.That(seen.Count, Is.EqualTo(4), "one in all three regions, one in the estate");
            Assert.That(blocked, Is.Empty, string.Join("\n", blocked.Take(20)));
        }
    }
}
