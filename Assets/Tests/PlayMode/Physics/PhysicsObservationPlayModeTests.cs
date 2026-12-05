using System.Collections;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Items;
using PastFuture.Application.Physics;
using PastFuture.Bootstrap;
using PastFuture.Domain.Entities;
using PastFuture.UnityAdapters.Entities;
using PastFuture.UnityAdapters.Items;
using PastFuture.UnityAdapters.Physics;
using UnityEngine.TestTools;

namespace PastFuture.Tests.PlayMode.Physics
{
    /// <summary>
    /// Physics results reach the Domain in the M1 test room (ADR-575): Unity physics → PhysicsObservationReporter →
    /// PhysicsObservationProcessor → phase-1 Command at the next Tick (ADR-579) → item resting position. Opened after the Bootstrap scene. Handover ID 없음.
    /// </summary>
    [Category("Physics")]
    public sealed class PhysicsObservationPlayModeTests
    {
        private const string TestRoomPath = "Assets/PastFuture/Scenes/Test/M1_TestRoom.unity";
        private static readonly EntityId Player = new EntityId(900001);
        private static readonly EntityId Cup = new EntityId(900201);
        private static readonly EntityId Box = new EntityId(900202);

        private CompositionRoot _root;

        [UnityTearDown]
        public IEnumerator CleanUp()
        {
            foreach (var bootstrapper in UnityEngine.Object.FindObjectsByType<GameBootstrapper>(UnityEngine.FindObjectsSortMode.None))
            {
                UnityEngine.Object.Destroy(bootstrapper.gameObject);
            }

            yield return null;
            var empty = UnityEngine.SceneManagement.SceneManager.CreateScene("PhysicsTestsEmpty");
            UnityEngine.SceneManagement.SceneManager.SetActiveScene(empty);
            for (var i = UnityEngine.SceneManagement.SceneManager.sceneCount - 1; i >= 0; i--)
            {
                var scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
                if (scene != empty && scene.isLoaded)
                {
                    yield return UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(scene);
                }
            }
        }

        [UnityTest]
        public IEnumerator SceneItems_ReportTheirFirstRest_AndTheDomainKnowsWhereTheyLie()
        {
            yield return OpenRoomThroughBootstrap();
            yield return new UnityEngine.WaitForSeconds(1f);

            foreach (var id in new[] { Cup, Box })
            {
                var view = ItemViewOf(id);
                Assert.That(view.GetComponent<PhysicsObservationReporter>().IsInitialized, Is.True);
                Assert.That(_root.Items.TryGetRestingPosition(id, out var resting), Is.True, $"{id} has no resting position.");
                var actual = view.transform.position;
                Assert.That(UnityEngine.Vector3.Distance(new UnityEngine.Vector3(resting.X, resting.Y, resting.Z), actual), Is.LessThan(0.01f),
                    $"{id}: Domain {resting} vs scene {actual}");
            }
        }

        [UnityTest]
        public IEnumerator DroppedBox_ReportsOneFloorContactEpisode_AndANewRestingPosition()
        {
            yield return OpenRoomThroughBootstrap();
            yield return new UnityEngine.WaitForSeconds(1f);
            var box = ItemViewOf(Box);
            var reporter = box.GetComponent<PhysicsObservationReporter>();
            Assume.That(_root.Items.TryGetRestingPosition(Box, out var before), Is.True);

            // Pick up through the service and show it held, as PlayerItemInteraction does (the Command runs at the next Tick).
            var pickUp = _root.Items.PickUp(new PickUpItemRequest(Player, box.Entity.Binding, 1f));
            yield return WaitForResult(pickUp);
            Assert.That(_root.Items.Refresh(pickUp).IsCompleted, Is.True, _root.Items.Refresh(pickUp).ToString());
            box.ShowHeld(HoldAnchor());
            yield return new UnityEngine.WaitForSeconds(0.5f);
            Assert.That(_root.Items.TryGetRestingPosition(Box, out _), Is.False, "A held item has no resting position.");
            Assert.That(reporter.OpenContactCount, Is.EqualTo(0), "Contacts must be closed while held.");
            var submittedWhileHeld = reporter.SubmittedCount;
            yield return new UnityEngine.WaitForSeconds(0.3f);
            Assert.That(reporter.SubmittedCount, Is.EqualTo(submittedWhileHeld), "A held item must not report physics.");

            var acceptedBeforeDrop = _root.PhysicsObservations.AcceptedCount;
            var drop = _root.Items.Drop(new DropItemRequest(Player, Box));
            yield return WaitForResult(drop);
            Assert.That(_root.Items.Refresh(drop).IsCompleted, Is.True, _root.Items.Refresh(drop).ToString());
            var dropAt = new UnityEngine.Vector3(0.5f, 1.2f, -0.5f);
            box.ShowInWorld(dropAt, UnityEngine.Quaternion.identity);
            yield return new UnityEngine.WaitForSeconds(2f);

            var sinceDrop = _root.PhysicsObservations.RecentAccepted
                .Where(o => o.Id > acceptedBeforeDrop && o.Observation.SourceEntity == Box)
                .Select(o => o.Observation)
                .ToList();
            var floorContacts = sinceDrop.Count(o => o.Type == PhysicsObservationType.ContactBegan && o.Target.IsNone);
            Assert.That(floorContacts, Is.GreaterThanOrEqualTo(1), "No floor contact was reported.");
            Assert.That(sinceDrop.Count(o => o.Type == PhysicsObservationType.CameToRest), Is.EqualTo(1), "Exactly one rest per fall.");
            Assert.That(reporter.LastStatus, Is.Not.EqualTo(PhysicsObservationStatus.DuplicateEpisode));
            Assert.That(_root.PhysicsObservations.OpenEpisodeCount, Is.EqualTo(OpenContactsOfAllReporters()),
                "Processor and reporters disagree on open contacts.");

            Assert.That(_root.Items.TryGetRestingPosition(Box, out var after), Is.True);
            var actual = box.transform.position;
            Assert.That(UnityEngine.Vector3.Distance(new UnityEngine.Vector3(after.X, after.Y, after.Z), actual), Is.LessThan(0.01f));
            Assert.That(after.Y, Is.InRange(0.1f, 0.25f), "The box should lie on the floor.");
            Assert.That(after.DistanceTo(before), Is.GreaterThan(1f), "The resting position did not move to the drop point.");
        }

        [UnityTest]
        public IEnumerator SceneReload_LeavesNoEpisodeOfTheOldViews()
        {
            yield return OpenRoomThroughBootstrap();
            yield return new UnityEngine.WaitForSeconds(1f);
            Assume.That(_root.PhysicsObservations.OpenEpisodeCount, Is.GreaterThan(0), "Items should be touching the floor and table.");

            yield return LoadTestRoom();
            yield return new UnityEngine.WaitForSeconds(1f);

            Assert.That(_root.PhysicsObservations.OpenEpisodeCount, Is.EqualTo(OpenContactsOfAllReporters()),
                "Episodes of destroyed views must be pruned; only the new contacts stay open.");
        }

        private IEnumerator OpenRoomThroughBootstrap()
        {
            yield return UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(
                "Bootstrap", UnityEngine.SceneManagement.LoadSceneMode.Single);
            var bootstrappers = UnityEngine.Object.FindObjectsByType<GameBootstrapper>(UnityEngine.FindObjectsSortMode.None);
            Assert.That(bootstrappers, Has.Length.EqualTo(1));
            _root = bootstrappers[0].Root;
            yield return LoadTestRoom();
        }

        private static IEnumerator LoadTestRoom()
        {
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                TestRoomPath,
                new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
#else
            Assert.Ignore("The M1 test room is not in the build scene list; Editor only.");
            yield break;
#endif
        }

        /// <summary>Waits at most 10 frames for the request's Command to be processed by the bootstrapper's Tick (ADR-579).</summary>
        private IEnumerator WaitForResult(ItemInteractionResult submitted)
        {
            for (var frame = 0; frame < 10 && _root.Items.Refresh(submitted).IsPending; frame++)
            {
                yield return null;
            }
        }

        private static int OpenContactsOfAllReporters() =>
            UnityEngine.Object.FindObjectsByType<PhysicsObservationReporter>(UnityEngine.FindObjectsSortMode.None).Sum(r => r.OpenContactCount);

        private static ItemView ItemViewOf(EntityId id) =>
            UnityEngine.Object.FindObjectsByType<ItemView>(UnityEngine.FindObjectsSortMode.None).Single(v => v.GetComponent<EntityView>().EntityId == id);

        private static UnityEngine.Transform HoldAnchor()
        {
            var anchors = UnityEngine.Object.FindObjectsByType<UnityEngine.Transform>(UnityEngine.FindObjectsSortMode.None)
                .Where(t => t.name == "HoldAnchor").ToArray();
            Assert.That(anchors, Has.Length.EqualTo(1));
            return anchors[0];
        }
    }
}
