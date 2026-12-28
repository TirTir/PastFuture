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
    // ADR-647 (M7 step 4-1). Handover ID 없음. Real keys through the Bootstrap scene; the clock runs at the default 20x.
    public sealed class FormalMeetingsPlayModeTests : UnityEngine.InputSystem.InputTestFixture
    {
        private DevelopmentStartup _override;
        private UnityEngine.InputSystem.Keyboard _keyboard;
        private CompositionRoot _root;
        private GameBootstrapper _bootstrap;
        private FirstPersonPlayerRig Rig => UnityEngine.Object.FindFirstObjectByType<FirstPersonPlayerRig>();
        private SliceStreamingHost Host => _bootstrap.Streaming;

        [SetUp]
        public void SetUpFormalMeetings()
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
            var empty = SceneManager.GetSceneByName("FormalMeetingsTestsEmpty"); if (!empty.isLoaded) empty = SceneManager.CreateScene("FormalMeetingsTestsEmpty");
            SceneManager.SetActiveScene(empty);
            for (var i = SceneManager.sceneCount - 1; i >= 0; i--) { var s = SceneManager.GetSceneAt(i); if (s != empty && s.isLoaded) yield return SceneManager.UnloadSceneAsync(s); }
        }

        private IEnumerator Wait(Func<bool> done, float seconds = 10)
        {
            var until = UnityEngine.Time.realtimeSinceStartup + seconds;
            while (!done() && UnityEngine.Time.realtimeSinceStartup < until) yield return null;
            Assert.That(done(), Is.True, "Timed out. " + Host?.Error + " player=" + (Rig != null ? Rig.transform.position.ToString() : "inactive")
                + " avenue=" + Host?.Policy?.Get(SliceRegions.Avenue).Status + " coast=" + Host?.Policy?.Get(SliceRegions.Coast).Status);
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
        public IEnumerator TheReportAndTheContact_CanBeSeen_ButSayNothing()
        {
            yield return Open();
            yield return Go(-317, -70, 225, SliceRegions.Avenue);
            AdvanceTo(GameTime.At(1, 11, 5));
            yield return Wait(() => UnityEngine.GameObject.Find("NPC_7") != null && UnityEngine.GameObject.Find("NPC_8") != null, 10);
            Assert.That(FormalMeetingsContent.InvestigationLevel(_root.Loop), Is.EqualTo(1));
            Assert.That(UnityEngine.Vector3.Distance(UnityEngine.GameObject.Find("NPC_7").transform.position, UnityEngine.GameObject.Find("NPC_8").transform.position), Is.InRange(1.5f, 5f));
            yield return Go(-293, -240.5f, 90, SliceRegions.Coast);
            AdvanceTo(GameTime.At(1, 14, 5));
            yield return Wait(() => UnityEngine.GameObject.Find("NPC_7") != null && UnityEngine.GameObject.Find("NPC_301") != null, 10);
            Assert.That(_root.Loop.Knowledge.ForActor(FormalMeetingsContent.Reporter).Reader.GetClaims(FormalMeetingsContent.DisclosureClaim).Count, Is.EqualTo(1));
            Assert.That(_root.Loop.Knowledge.ForActor(_root.Loop.Protagonist).Reader.GetAll().Any(v => v.Key.Value.StartsWith("Main.Facility.")), Is.False);
        }

        [UnityTest]
        public IEnumerator F5F8WhileHeIsOnTheRoadAtNight_PutsHimBackThere_AndHeStillReachesTheStation()
        {
            yield return Open();
            yield return Go(-250, -8, 270, SliceRegions.WestRoad);
            AdvanceTo(GameTime.At(1, 21, 10));
            yield return null;
            var before = _root.Session;
            PressAndRelease(_keyboard.f5Key);
            yield return Wait(() => _root.LastSave != null && _root.LastSave.IsSaved);
            AdvanceTo(GameTime.At(1, 22, 0));
            PressAndRelease(_keyboard.f8Key);
            yield return Wait(() => _root.Session != before && Host.Ready && Rig != null && Status(SliceRegions.WestRoad) == RegionStatus.Active, 20);
            Assert.That(_root.Simulation.Now, Is.LessThan(GameTime.At(1, 21, 30)));
            Assert.That(_root.Loop.World.Npcs.TryGet(FormalMeetingsContent.HanJaewook, out var state) && state.Status == NpcRoutineStatus.Moving, Is.True);
            AdvanceTo(GameTime.At(2, 0, 30));
            _root.Loop.World.Npcs.TryGet(FormalMeetingsContent.HanJaewook, out state);
            Assert.That(state.PositionAt(_root.Simulation.Now), Is.EqualTo(FormalMeetingsContent.Station));
            Assert.That(FormalMeetingsContent.InvestigationLevel(_root.Loop), Is.EqualTo(1), "the report was saved");
        }

        [UnityTest]
        public IEnumerator PeopleWalkClearOfWallsAndFurniture_ExceptThroughTheirClosedHomeDoors()
        {
            yield return Open();
            var seen = new HashSet<string>(); var blocked = new SortedSet<string>();
            foreach (var (region, x, z) in new[]
                     {
                         (SliceRegions.WestRoad, -210f, -8f), (SliceRegions.Avenue, -311.5f, -50f), (SliceRegions.Central, -311f, -114f), (SliceRegions.OldTownRoad, -400f, -114f),
                         (SliceRegions.OldTown, -501f, -114f), (SliceRegions.Coast, -317f, -240f), (SliceRegions.OutskirtsRoad, -600f, -128f), (SliceRegions.Outskirts, -700f, -128f),
                     })
            {
                yield return Go(x, z, 180, region);
                foreach (var npc in _root.Loop.Definition.Npcs.Where(n => n.Actor.Value == 7 || n.Actor.Value == 301))
                {
                    var points = new List<WorldPosition> { npc.InitialPosition };
                    foreach (var step in npc.Steps)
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
                            if (p.z > -5.7f || (p.x < -504.2f && p.x > -512 && p.z > -118) || (p.x < -700 && p.z < -133.2f)) continue; // through the closed doors of the house, the newspaper and the station
                            seen.Add(npc.Actor + region);
                            foreach (var hit in UnityEngine.Physics.OverlapCapsule(p + UnityEngine.Vector3.up * 0.5f, p + UnityEngine.Vector3.up * 1.65f, 0.35f, ~0, UnityEngine.QueryTriggerInteraction.Ignore))
                                if (hit.attachedRigidbody == null && !hit.transform.root.name.StartsWith("FacilityDoor_") &&  hit.GetComponentInParent<FirstPersonPlayerRig>() == null && !hit.name.StartsWith("RegionBoundaryGuard"))
                                    blocked.Add($"{npc.Id} {hit.name} at {p}");
                        }
                    }
                }
            }

            Assert.That(seen.Count, Is.EqualTo(11), "한재욱 in all eight, the reporter in four less the avenue");
            Assert.That(blocked, Is.Empty, string.Join("\n", blocked.Take(20)));
        }
    }
}
