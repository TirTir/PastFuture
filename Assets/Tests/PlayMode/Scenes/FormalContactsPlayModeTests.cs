using System;
using System.Collections;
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
using PastFuture.UnityAdapters.Items;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace PastFuture.Tests.PlayMode.Scenes
{
    // ADR-648 (M7 step 4-2). Handover ID 없음. Real keys through the Bootstrap scene; the clock runs at the default 20x.
    public sealed class FormalContactsPlayModeTests : UnityEngine.InputSystem.InputTestFixture
    {
        private DevelopmentStartup _override;
        private UnityEngine.InputSystem.Keyboard _keyboard;
        private CompositionRoot _root;
        private GameBootstrapper _bootstrap;
        private FirstPersonPlayerRig Rig => UnityEngine.Object.FindFirstObjectByType<FirstPersonPlayerRig>();
        private SliceStreamingHost Host => _bootstrap.Streaming;

        [SetUp]
        public void SetUpFormalContacts()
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
            var empty = SceneManager.GetSceneByName("FormalContactsTestsEmpty"); if (!empty.isLoaded) empty = SceneManager.CreateScene("FormalContactsTestsEmpty");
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
            _root.Loop.Abilities.Select(_root.Loop.Protagonist, new EntityId(102));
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

        [UnityTest]
        public IEnumerator TheGuestHouse_IsShut_AndXRaySightShowsNobodyInIt()
        {
            yield return Open();
            var person = FormalContactsContent.YoonHaewon;
            yield return Go(-303, -236.5f, 0, SliceRegions.Coast);
            yield return Wait(() => UnityEngine.GameObject.Find("NPC_" + person.Value) != null, 5);
            Press(_keyboard.wKey); yield return new UnityEngine.WaitForSeconds(1.5f); Release(_keyboard.wKey); yield return null;
            Assert.That(Rig.transform.position.z, Is.LessThan(-235), "the door is shut");
            Assert.That(SiteOfPlayer(), Is.EqualTo(OldTownCoastContent.PromenadeSite));

            var sight = Rig.GetComponent<PlayerXRay>();
            var camera = Rig.GetComponentInChildren<UnityEngine.Camera>();
            foreach (var (x, z) in new[] { (-303f, -235.5f), (-303f, -238f), (-308f, -235.5f), (-298f, -235.5f), (-303f, -240f) })
            {
                Place(x, z, 0);
                yield return new UnityEngine.WaitForFixedUpdate();
                if (_root.Loop.XRay.Active == null) { Press(_keyboard.fKey); yield return null; Release(_keyboard.fKey); }
                yield return Wait(() => _root.Loop.XRay.Active != null, 5);
                for (var i = 0; i < 5; i++)
                {
                    yield return null;
                    Assert.That(_root.Loop.XRay.Active, Is.Not.Null, "the sight ran out before it was looked at");
                    Assert.That(sight.Outlined.Contains(person), Is.False, $"seen from {x}, {z}");
                }

                var body = UnityEngine.GameObject.Find("NPC_" + person.Value).transform;
                Assert.That(XRayProbe.IsSeenThrough(camera.transform.position, new UnityEngine.Vector3(-303, 1, -232), body, Rig.transform), Is.True,
                    $"the ground floor behind the thin wall would be seen from {x}, {z}: the sight does reach");
            }
        }
    }
}
