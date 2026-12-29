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
    // ADR-646 (M7 step 3-4). Handover ID 없음. Real keys through the Bootstrap scene; the clock runs at the default 20x.
    public sealed class OuterCityPlayModeTests : UnityEngine.InputSystem.InputTestFixture
    {
        private DevelopmentStartup _override;
        private UnityEngine.InputSystem.Keyboard _keyboard;
        private CompositionRoot _root;
        private GameBootstrapper _bootstrap;
        private FirstPersonPlayerRig Rig => UnityEngine.Object.FindFirstObjectByType<FirstPersonPlayerRig>();
        private SliceStreamingHost Host => _bootstrap.Streaming;

        [SetUp]
        public void SetUpOuterCity()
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
            var empty = SceneManager.GetSceneByName("OuterCityTestsEmpty"); if (!empty.isLoaded) empty = SceneManager.CreateScene("OuterCityTestsEmpty");
            SceneManager.SetActiveScene(empty);
            for (var i = SceneManager.sceneCount - 1; i >= 0; i--) { var s = SceneManager.GetSceneAt(i); if (s != empty && s.isLoaded) yield return SceneManager.UnloadSceneAsync(s); }
        }

        private IEnumerator Wait(Func<bool> done, float seconds = 10)
        {
            var until = UnityEngine.Time.realtimeSinceStartup + seconds;
            while (!done() && UnityEngine.Time.realtimeSinceStartup < until) yield return null;
            Assert.That(done(), Is.True, "Timed out. " + Host?.Error + " player=" + (Rig != null ? Rig.transform.position.ToString() : "inactive")
                + " harborEast=" + Host?.Policy?.Get(SliceRegions.HarborEast).Status + " mountain=" + Host?.Policy?.Get(SliceRegions.Mountain).Status + " outskirts=" + Host?.Policy?.Get(SliceRegions.Outskirts).Status);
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

        /// <summary>Walks at a wall or a closed door for a while; the player must still be in the site.</summary>
        private IEnumerator StaysIn(string site, params (float x, float z, float yaw)[] tries)
        {
            foreach (var (x, z, yaw) in tries)
            {
                Place(x, z, yaw);
                Press(_keyboard.wKey); yield return new UnityEngine.WaitForSeconds(1.5f); Release(_keyboard.wKey); yield return null;
                Assert.That(SiteOfPlayer(), Is.EqualTo(site), $"shut at ({x}, {z})");
                Assert.That(Rig.transform.position.y, Is.InRange(-0.1f, 0.2f), $"on the ground at ({x}, {z})");
            }
        }

        [UnityTest]
        public IEnumerator OnFoot_ThePavementGoesOnToTheShippingCompany_ButTheCarriagewayStaysShut()
        {
            yield return Open();
            yield return Go(2, -117.7f, 90, SliceRegions.BusRoad);
            yield return Wait(() => Status(SliceRegions.HarborEast) == RegionStatus.Active, 15);
            yield return WalkUntil(p => p.x > 16, 15);
            Assert.That(SiteOfPlayer(), Is.EqualTo(OuterCityContent.QuayStreetSite));
            Assert.That(Rig.transform.position.y, Is.InRange(-0.1f, 0.2f));
            AdvanceTo(GameTime.At(1, 10, 10));
            Place(40, -122, 180);
            yield return WalkUntil(p => p.z < -130, 15);
            Assert.That(SiteOfPlayer(), Is.EqualTo(OuterCityContent.ShippingSite));
            Assert.That(UnityEngine.GameObject.Find("NPC_11"), Is.Not.Null, "at work");
            // The warehouse door, the water's edge, and the wall between the street and the carriageway.
            yield return StaysIn(OuterCityContent.QuayStreetSite, (22, -124.5f, 180), (60.5f, -121, 90), (12, -122.5f, 270));
            // Jumping at the rail does not help.
            Place(60.8f, -121, 90);
            Press(_keyboard.wKey); PressAndRelease(_keyboard.spaceKey); yield return new UnityEngine.WaitForSeconds(1.5f); Release(_keyboard.wKey); yield return null;
            Assert.That(SiteOfPlayer(), Is.EqualTo(OuterCityContent.QuayStreetSite));
            Place(14, -117.7f, 270);
            yield return WalkUntil(p => p.x < 6, 15);
            Assert.That(SiteOfPlayer(), Is.EqualTo(MainCityContent.HarborStopSite), "and back");
        }

        [UnityTest]
        public IEnumerator OnFoot_TheMedicalStreetGoesOnToTheMountains_AndOnlyTheOpenDoorsLetThePlayerIn()
        {
            yield return Open();
            yield return Go(-322, 64, 0, SliceRegions.Medical);
            yield return Wait(() => Status(SliceRegions.MountainRoad) == RegionStatus.Active, 15);
            yield return WalkUntil(p => p.z > 76, 15);
            Assert.That(SiteOfPlayer(), Is.EqualTo(OuterCityContent.MountainRoadSite));
            Place(-322, 194, 0);
            yield return Wait(() => Status(SliceRegions.Mountain) == RegionStatus.Active, 15);
            yield return WalkUntil(p => p.z > 206, 15);
            Assert.That(SiteOfPlayer(), Is.EqualTo(OuterCityContent.MountainSite));
            yield return StaysIn(OuterCityContent.MountainSite, (-335, 250, 0), (-337.5f, 250, 0), (-315, 250, 0), (-343, 225, 270), (-267, 230, 90), (-290, 202, 180));
            // The lodge and the broken side entrance of the facility are open (ADR-652), but lead no further.
            AdvanceTo(GameTime.At(1, 8, 30));
            // Along lines that do not graze a corner of the furniture: the body may climb onto it.
            foreach (var (x, z, site) in new[] { (-299f, 255.5f, OuterCityContent.LodgeSite), (-330f, 257f, MountainCluesContent.FacilitySite) })
            {
                Place(x, 250, 0);
                yield return WalkUntil(p => p.z > 254, 15);
                Assert.That(SiteOfPlayer(), Is.EqualTo(site));
                yield return StaysIn(site, (x, z, 0), (x, z, 90), (x, z, 270));
                Place(x, 254, 180);
                yield return WalkUntil(p => p.z < 250, 15);
                Assert.That(SiteOfPlayer(), Is.EqualTo(OuterCityContent.MountainSite), "and out again");
            }

            yield return Wait(() => UnityEngine.GameObject.Find("NPC_5") != null, 10);
            Place(-322, 206, 180);
            yield return WalkUntil(p => p.z < 194, 15);
            Assert.That(SiteOfPlayer(), Is.EqualTo(OuterCityContent.MountainRoadSite), "and back");
        }

        [UnityTest]
        public IEnumerator OnFoot_TheOldTownGoesOnToTheOutskirts_AndTheHouseAndStationStayShut()
        {
            yield return Open();
            yield return Go(-501, -128, 270, SliceRegions.OldTown);
            yield return WalkUntil(p => p.x < -510, 15);
            Assert.That(SiteOfPlayer(), Is.EqualTo(OuterCityContent.OutskirtsEntrySite));
            Place(-524, -128, 270);
            yield return Wait(() => Status(SliceRegions.OutskirtsRoad) == RegionStatus.Active, 15);
            yield return WalkUntil(p => p.x < -536, 15);
            Assert.That(SiteOfPlayer(), Is.EqualTo(OuterCityContent.OutskirtsRoadSite));
            Place(-664, -128, 270);
            yield return Wait(() => Status(SliceRegions.Outskirts) == RegionStatus.Active, 15);
            yield return WalkUntil(p => p.x < -676, 15);
            yield return StaysIn(OuterCityContent.OutskirtsStreetSite, (-689, -123.5f, 0), (-716, -132.5f, 180), (-730.5f, -128, 270), (-672, -133, 90));
            Place(-676, -128, 90);
            yield return WalkUntil(p => p.x > -664, 15);
            Assert.That(SiteOfPlayer(), Is.EqualTo(OuterCityContent.OutskirtsRoadSite), "and back");
        }

        [UnityTest]
        public IEnumerator F5F8InTheMountains_PutsThePlayerBackThere_AndTheTwoGoOn()
        {
            yield return Open();
            yield return Go(-300, 230, 180, SliceRegions.Mountain);
            AdvanceTo(GameTime.At(1, 10, 30));
            yield return null;
            var before = _root.Session;
            PressAndRelease(_keyboard.f5Key);
            yield return Wait(() => _root.LastSave != null && _root.LastSave.IsSaved);
            Place(-280, 240);
            yield return null;
            PressAndRelease(_keyboard.f8Key);
            yield return Wait(() => _root.Session != before && Host.Ready && Rig != null && Status(SliceRegions.Mountain) == RegionStatus.Active, 20);
            Assert.That(Rig.transform.position.x, Is.EqualTo(-300).Within(0.5f));
            Assert.That(Rig.transform.position.z, Is.EqualTo(230).Within(0.5f));
            foreach (var (id, place) in new[] { (5, OuterCityContent.Lodge), (11, OuterCityContent.ShippingPost) })
            {
                Assert.That(_root.Loop.World.Npcs.TryGet(new EntityId(id), out var state), Is.True);
                Assert.That(state.PositionAt(_root.Simulation.Now), Is.EqualTo(place), "NPC " + id);
            }
        }

        [UnityTest]
        public IEnumerator PeopleWalkClearOfWallsAndFurniture_ExceptThroughTheirClosedHomeDoors()
        {
            yield return Open();
            var seen = new HashSet<string>(); var blocked = new SortedSet<string>();
            foreach (var (region, x, z) in new[]
                     {
                         (SliceRegions.Estate, -501f, -60f), (SliceRegions.OldTown, -501f, -114f), (SliceRegions.OldTownRoad, -400f, -114f), (SliceRegions.Central, -304f, -114f),
                         (SliceRegions.BusRoad, -150f, -117.7f), (SliceRegions.HarborEast, 30f, -121f), (SliceRegions.Mountain, -300f, 230f),
                     })
            {
                yield return Go(x, z, 180, region);
                foreach (var npc in _root.Loop.Definition.Npcs.Where(n => n.Actor.Value == 5 || n.Actor.Value == 11))
                {
                    var points = new List<WorldPosition> { npc.InitialPosition };
                    foreach (var step in npc.Steps.Take(4))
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
                            if (p.x < -504.2f && p.z > -92 && p.z < 0) continue; // through the closed door of the home; the mansion is open (ADR-654)
                            seen.Add(npc.Actor + region);
                            foreach (var hit in UnityEngine.Physics.OverlapCapsule(p + UnityEngine.Vector3.up * 0.5f, p + UnityEngine.Vector3.up * 1.65f, 0.35f, ~0, UnityEngine.QueryTriggerInteraction.Ignore))
                                if (hit.attachedRigidbody == null && !hit.transform.root.name.StartsWith("FacilityDoor_") &&  hit.GetComponentInParent<FirstPersonPlayerRig>() == null && !hit.name.StartsWith("RegionBoundaryGuard"))
                                    blocked.Add($"{npc.Id} {hit.name} at {p}");
                        }
                    }
                }
            }

            Assert.That(seen.Count, Is.EqualTo(7), "one in six regions, one in the mountains");
            Assert.That(blocked, Is.Empty, string.Join("\n", blocked.Take(20)));
        }
    }
}
