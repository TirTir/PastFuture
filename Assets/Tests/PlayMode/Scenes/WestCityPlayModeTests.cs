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
    // ADR-643 (M7 step 3-1). Handover ID 없음. Real keys through the Bootstrap scene; the clock runs at the default 20x.
    public sealed class WestCityPlayModeTests : UnityEngine.InputSystem.InputTestFixture
    {
        private DevelopmentStartup _override;
        private UnityEngine.InputSystem.Keyboard _keyboard;
        private CompositionRoot _root;
        private GameBootstrapper _bootstrap;
        private FirstPersonPlayerRig Rig => UnityEngine.Object.FindFirstObjectByType<FirstPersonPlayerRig>();
        private SliceStreamingHost Host => _bootstrap.Streaming;

        [SetUp]
        public void SetUpWestCity()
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
            var empty = SceneManager.GetSceneByName("WestCityTestsEmpty"); if (!empty.isLoaded) empty = SceneManager.CreateScene("WestCityTestsEmpty");
            SceneManager.SetActiveScene(empty);
            for (var i = SceneManager.sceneCount - 1; i >= 0; i--) { var s = SceneManager.GetSceneAt(i); if (s != empty && s.isLoaded) yield return SceneManager.UnloadSceneAsync(s); }
        }

        private IEnumerator Wait(Func<bool> done, float seconds = 10)
        {
            var until = UnityEngine.Time.realtimeSinceStartup + seconds;
            while (!done() && UnityEngine.Time.realtimeSinceStartup < until) yield return null;
            Assert.That(done(), Is.True, "Timed out. " + Host?.Error + " player=" + (Rig != null ? Rig.transform.position.ToString() : "inactive")
                + " west=" + Host?.Policy?.Get(SliceRegions.WestRoad).Status + " avenue=" + Host?.Policy?.Get(SliceRegions.Avenue).Status + " lane=" + Host?.Policy?.Get(SliceRegions.Lane).Status);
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
        public IEnumerator OnFoot_TheLaneOpensToTheRoad_TheRoadToTheAvenue_AndTheAvenueToTheStop()
        {
            yield return Open();
            var guard = UnityEngine.GameObject.Find("RegionBoundaryGuard_" + SliceRegions.WestRoad + "_" + SliceRegions.Avenue);
            Assert.That(guard, Is.Not.Null);
            Assert.That(guard.activeSelf, Is.True, "the avenue is not loaded yet");
            yield return Go(-1, -8, 270, SliceRegions.WestRoad);
            yield return WalkUntil(p => p.x < -22, 15);
            Assert.That(SiteOfPlayer(), Is.EqualTo(WestCityContent.RoadSite));
            yield return Wait(() => Status(SliceRegions.Room) == RegionStatus.Unloaded && Status(SliceRegions.Lane) == RegionStatus.Unloaded, 15);

            Place(-180, -9, 0);
            yield return WalkUntil(p => p.z > -3.5f, 10);
            Assert.That(SiteOfPlayer(), Is.EqualTo(WestCityContent.ApartmentLobbySite));
            Press(_keyboard.wKey); yield return new UnityEngine.WaitForSeconds(1.5f); Release(_keyboard.wKey); yield return null;
            Assert.That(Rig.transform.position.z, Is.LessThan(-1.1f), "the way to the flats stays shut");

            yield return Go(-296.5f, -8, 180, SliceRegions.Avenue);
            yield return WalkUntil(p => p.z < -20, 15);
            Assert.That(SiteOfPlayer(), Is.EqualTo(WestCityContent.AvenueEastSite));

            yield return Go(-296.5f, -100, 180, SliceRegions.Central);
            yield return WalkUntil(p => p.z < -110, 15);
            Assert.That(SiteOfPlayer(), Is.EqualTo(MainCityContent.CentralStopSite));
            Assert.That(Rig.transform.position.y, Is.InRange(-0.1f, 0.2f));
            Assert.That(UnityEngine.Object.FindObjectsByType<FirstPersonPlayerRig>(UnityEngine.FindObjectsSortMode.None).Length, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator OnFoot_FromTheCompanyOverTheCrosswalkIntoThePoliceStation()
        {
            yield return Open();
            yield return Go(-288, -53, 270, SliceRegions.Avenue);
            Assert.That(SiteOfPlayer(), Is.EqualTo(WestCityContent.CompanySite));
            yield return WalkUntil(p => p.x < -296, 10);
            Assert.That(SiteOfPlayer(), Is.EqualTo(WestCityContent.AvenueEastSite));
            Place(-297, -63, 270);
            yield return WalkUntil(p => p.x < -304, 10);
            Assert.That(SiteOfPlayer(), Is.EqualTo(WestCityContent.CrosswalkRoadSite));
            yield return WalkUntil(p => p.x < -311, 10);
            Assert.That(SiteOfPlayer(), Is.EqualTo(WestCityContent.AvenueWestSite), "up the kerb again");
            Assert.That(Rig.transform.position.y, Is.InRange(-0.02f, 0.2f));
            Place(-311.5f, -73, 270);
            yield return WalkUntil(p => p.x < -317, 10);
            Assert.That(SiteOfPlayer(), Is.EqualTo(WestCityContent.PoliceSite));
        }

        [UnityTest]
        public IEnumerator PeopleWalkClearOfWallsAndFurniture_ExceptThroughTheirClosedHomeDoors()
        {
            yield return Open();
            var seen = new HashSet<string>(); var blocked = new SortedSet<string>();
            foreach (var (region, x, z) in new[] { (SliceRegions.WestRoad, -100f, -8f), (SliceRegions.Avenue, -304f, -40f) })
            {
                yield return Go(x, z, 180, region);
                foreach (var npc in _root.Loop.Definition.Npcs.Where(n => n.Actor.Value < 900000))
                {
                    var points = new List<WorldPosition> { npc.InitialPosition };
                    foreach (var step in npc.Steps.Take(2))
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
                            if (p.z > -5.8f && p.x > -40) continue; // through the closed door of the house nearest the lane
                            if (p.z > -5.8f && p.x < -200) continue; // through the closed door of NPC_007's house (ADR-647)
                            if (p.z > -1.8f && p.x < -160) continue; // through the closed door to the flats
                            seen.Add(npc.Actor + region);
                            foreach (var hit in UnityEngine.Physics.OverlapCapsule(p + UnityEngine.Vector3.up * 0.5f, p + UnityEngine.Vector3.up * 1.65f, 0.35f, ~0, UnityEngine.QueryTriggerInteraction.Ignore))
                                if (hit.attachedRigidbody == null && hit.GetComponentInParent<FirstPersonPlayerRig>() == null && !hit.name.StartsWith("RegionBoundaryGuard"))
                                    blocked.Add($"{npc.Id} {hit.name} at {p}");
                        }
                    }
                }
            }

            Assert.That(seen.Count, Is.EqualTo(11), "every person walks in both regions, NPC_007 (ADR-647) too; NPC_009 (ADR-649) only on the avenue");
            Assert.That(blocked, Is.Empty, string.Join("\n", blocked.Take(20)));
        }

        [UnityTest]
        public IEnumerator PeopleAreSeenAtWork_AndF5F8AndF9KeepTheirDay()
        {
            yield return Open();
            yield return Go(-311, -90, 0, SliceRegions.Avenue);
            Assert.That(UnityEngine.GameObject.Find("NPC_8"), Is.Null, "still at home, out of the loaded regions");
            AdvanceTo(GameTime.At(1, 9, 3));
            yield return null; yield return null;
            foreach (var (id, place) in new[] { (8, WestCityContent.KangPost), (12, WestCityContent.LeePost), (13, WestCityContent.KimPost) })
            {
                var body = UnityEngine.GameObject.Find("NPC_" + id);
                Assert.That(body, Is.Not.Null, "NPC_" + id);
                Assert.That(UnityEngine.Vector3.Distance(body.transform.position, new UnityEngine.Vector3(place.X, place.Y, place.Z)), Is.LessThan(0.1f), "NPC_" + id);
            }

            Assert.That(UnityEngine.GameObject.Find("NPC_14"), Is.Null, "goes out in the afternoon");
            PressAndRelease(_keyboard.f5Key);
            yield return Wait(() => _root.LastSave != null && _root.LastSave.IsSaved);
            var session = _root.Session; var rig = Rig;
            PressAndRelease(_keyboard.f8Key);
            yield return Wait(() => _root.Session != session && Host.Ready && Rig != null && Rig != rig, 15);
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("CentralAvenue"));
            yield return Wait(() => UnityEngine.GameObject.Find("NPC_8") != null && UnityEngine.GameObject.Find("NPC_13") != null, 5);

            var loop = _root.Loop; rig = Rig;
            PressAndRelease(_keyboard.f9Key);
            yield return Wait(() => _root.Loop != loop && Host.Ready && Rig != null && Rig != rig, 15);
            Assert.That(_root.World.Npcs.TryGet(WestCityContent.KangTaeseok, out var kang) && kang.PositionAt(_root.Simulation.Now).Equals(WestCityContent.KangHome), Is.True);
        }
    }
}
