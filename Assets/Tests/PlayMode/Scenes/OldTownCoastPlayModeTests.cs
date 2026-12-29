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
    // ADR-644 (M7 step 3-2). Handover ID 없음. Real keys through the Bootstrap scene; the clock runs at the default 20x.
    public sealed class OldTownCoastPlayModeTests : UnityEngine.InputSystem.InputTestFixture
    {
        private DevelopmentStartup _override;
        private UnityEngine.InputSystem.Keyboard _keyboard;
        private CompositionRoot _root;
        private GameBootstrapper _bootstrap;
        private FirstPersonPlayerRig Rig => UnityEngine.Object.FindFirstObjectByType<FirstPersonPlayerRig>();
        private SliceStreamingHost Host => _bootstrap.Streaming;

        [SetUp]
        public void SetUpOldTownCoast()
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
            var empty = SceneManager.GetSceneByName("OldTownCoastTestsEmpty"); if (!empty.isLoaded) empty = SceneManager.CreateScene("OldTownCoastTestsEmpty");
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
        public IEnumerator OnFoot_TheAlleyLeadsToTheClosedHouse()
        {
            yield return Open();
            yield return Go(-12, -8, 0, SliceRegions.WestRoad);
            yield return Wait(() => Status(SliceRegions.NorthAlley) == RegionStatus.Active, 15);
            yield return WalkUntil(p => p.z > 10, 15);
            Assert.That(SiteOfPlayer(), Is.EqualTo(OldTownCoastContent.AlleyNorthSite));
            Place(-12.5f, 90, 90);
            Press(_keyboard.wKey); yield return new UnityEngine.WaitForSeconds(1.5f); Release(_keyboard.wKey); yield return null;
            Assert.That(Rig.transform.position.x, Is.LessThan(-10.2f), "the house stays shut");
        }

        [UnityTest]
        public IEnumerator OnFoot_TheStopOpensToTheOldTownRoad_WhichForksToTheCoast()
        {
            yield return Open();
            var guard = UnityEngine.GameObject.Find("RegionBoundaryGuard_" + SliceRegions.Central + "_" + SliceRegions.OldTownRoad);
            Assert.That(guard != null && guard.activeSelf, Is.True, "not loaded yet");
            yield return Go(-310, -114, 270, SliceRegions.Central);
            yield return Wait(() => Status(SliceRegions.OldTownRoad) == RegionStatus.Active, 15);
            yield return WalkUntil(p => p.x < -331, 15);
            Assert.That(SiteOfPlayer(), Is.EqualTo(OldTownCoastContent.RoadSite));

            Place(-331, -121, 180);
            yield return Wait(() => Status(SliceRegions.Coast) == RegionStatus.Active, 15);
            yield return WalkUntil(p => p.z < -135, 15);
            Assert.That(SiteOfPlayer(), Is.EqualTo(OldTownCoastContent.CoastRoadSite));
            Place(-331, -230, 180);
            yield return WalkUntil(p => p.z < -250, 15);
            Assert.That(SiteOfPlayer(), Is.EqualTo(OldTownCoastContent.SandSite));
            Place(-310, -282, 180);
            Press(_keyboard.wKey); yield return new UnityEngine.WaitForSeconds(1.5f);
            PressAndRelease(_keyboard.spaceKey); yield return new UnityEngine.WaitForSeconds(1.5f); Release(_keyboard.wKey); yield return null;
            Assert.That(Rig.transform.position.z, Is.GreaterThan(-285), "nobody walks into the water");
            Assert.That(SiteOfPlayer(), Is.EqualTo(OldTownCoastContent.SandSite));

            yield return Go(-474, -114, 270, SliceRegions.OldTownRoad);
            yield return Wait(() => Status(SliceRegions.OldTown) == RegionStatus.Active, 15);
            yield return WalkUntil(p => p.x < -500, 15);
            Assert.That(SiteOfPlayer(), Is.EqualTo(OldTownCoastContent.StreetSite));
            Assert.That(Rig.transform.position.y, Is.InRange(-0.1f, 0.2f));
        }

        [UnityTest]
        public IEnumerator EachShop_IsShutUntilItsKeeperComes_ThenLetsThePlayerIn()
        {
            yield return Open();
            foreach (var (shop, x, z, region) in new[]
                     {
                         (OldTownCoastContent.Bookshop, -497f, -104.5f, SliceRegions.OldTown), (OldTownCoastContent.Restaurant, -497f, -124.5f, SliceRegions.OldTown),
                         (OldTownCoastContent.Cafe, -290f, -240.5f, SliceRegions.Coast),
                     })
            {
                yield return Go(x - 2, z, 90, region);
                yield return Wait(() => UnityEngine.GameObject.Find("FacilityDoor_" + shop.Value) != null, 5);
                Press(_keyboard.wKey); yield return new UnityEngine.WaitForSeconds(1.5f); Release(_keyboard.wKey); yield return null;
                Assert.That(Rig.transform.position.x, Is.LessThan(x), shop + " is locked");
            }

            Place(-331, -200);
            AdvanceTo(GameTime.At(1, 12, 0));
            foreach (var (shop, x, z, region, site) in new[]
                     {
                         (OldTownCoastContent.Cafe, -290f, -240.5f, SliceRegions.Coast, OldTownCoastContent.CafeSite),
                         (OldTownCoastContent.Bookshop, -497f, -104.5f, SliceRegions.OldTown, OldTownCoastContent.BookshopSite),
                         (OldTownCoastContent.Restaurant, -497f, -124.5f, SliceRegions.OldTown, OldTownCoastContent.RestaurantSite),
                     })
            {
                yield return Go(x - 2, z, 90, region);
                yield return Wait(() => UnityEngine.GameObject.Find("FacilityDoor_" + shop.Value) != null, 5);
                yield return null; yield return null;
                yield return WalkUntil(p => p.x > x + 2, 10);
                Assert.That(SiteOfPlayer(), Is.EqualTo(site));
                var keeper = _root.Loop.Definition.FindFacility(shop).Keeper;
                Assert.That(UnityEngine.GameObject.Find("NPC_" + keeper.Value), Is.Not.Null, "the keeper is at work");
            }
        }

        [UnityTest]
        public IEnumerator PeopleWalkClearOfWallsAndFurniture_ExceptThroughTheirClosedHomeDoors()
        {
            yield return Open();
            var seen = new HashSet<string>(); var blocked = new SortedSet<string>();
            foreach (var (region, x, z) in new[] { (SliceRegions.OldTown, -501f, -114f), (SliceRegions.Coast, -320f, -240f) })
            {
                yield return Go(x, z, 180, region);
                foreach (var npc in _root.Loop.Definition.Npcs.Where(n => n.Actor.Value == 10 || n.Actor.Value == 15 || n.Actor.Value == 16))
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
                            if ((p.x < -504.2f && npc.Actor != OldTownCoastContent.JeongMisuk) || (p.x > -400 && p.z > -235.8f)) continue; // through the closed doors of their homes; 정미숙's is open (ADR-653)
                            seen.Add(npc.Actor + region);
                            foreach (var hit in UnityEngine.Physics.OverlapCapsule(p + UnityEngine.Vector3.up * 0.5f, p + UnityEngine.Vector3.up * 1.65f, 0.35f, ~0, UnityEngine.QueryTriggerInteraction.Ignore))
                                if (hit.attachedRigidbody == null && !hit.transform.root.name.StartsWith("FacilityDoor_") &&  hit.GetComponentInParent<FirstPersonPlayerRig>() == null && !hit.name.StartsWith("RegionBoundaryGuard"))
                                    blocked.Add($"{npc.Id} {hit.name} at {p}");
                        }
                    }
                }
            }

            Assert.That(seen.Count, Is.EqualTo(3), "each keeper in their own region");
            Assert.That(blocked, Is.Empty, string.Join("\n", blocked.Take(20)));
        }
    }
}
