using System.Collections;
using NUnit.Framework;
using PastFuture.Application.Items;
using PastFuture.Bootstrap;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Presentation.Player;
using PastFuture.UnityAdapters.Entities;
using PastFuture.UnityAdapters.Items;
using UnityEngine.TestTools;

namespace PastFuture.Tests.PlayMode.Items
{
    /// <summary>
    /// Pick up and drop in the M1 test room through the real path (ADR-574): virtual E key and mouse →
    /// rig → PlayerItemInteraction → InteractionProbe → ItemInteractionService → Command queue → next Tick of the
    /// SimulationCoordinator (ADR-579) → Domain store → ItemView. The room is opened after the Bootstrap scene, so the
    /// composition root wires everything.
    /// Handover ID 없음.
    /// </summary>
    [Category("Items")]
    public sealed class ItemPickUpPlayModeTests : UnityEngine.InputSystem.InputTestFixture
    {
        private const string TestRoomPath = "Assets/PastFuture/Scenes/Test/M1_TestRoom.unity";
        private static readonly EntityId Player = new EntityId(900001);
        private static readonly EntityId Box = new EntityId(900202);
        private static readonly UnityEngine.Vector3 BoxPosition = new UnityEngine.Vector3(-1.5f, 0.15f, 0.8f);
        private const float BoxHalf = 0.15f;

        private UnityEngine.InputSystem.Keyboard _keyboard;
        private UnityEngine.InputSystem.Mouse _mouse;
        private ItemInteractionService _items;
        private PlayerItemInteraction _interaction;
        private FirstPersonPlayerRig _rig;

        [UnityTearDown]
        public IEnumerator CleanUp()
        {
            foreach (var bootstrapper in UnityEngine.Object.FindObjectsByType<GameBootstrapper>(UnityEngine.FindObjectsSortMode.None))
            {
                UnityEngine.Object.Destroy(bootstrapper.gameObject);
            }

            yield return null;
            var empty = UnityEngine.SceneManagement.SceneManager.CreateScene("ItemTestsEmpty");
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
        public IEnumerator PressE_OnBoxInReach_HoldsIt_ThenPressE_DropsItOntoTheFloor()
        {
            yield return OpenRoomThroughBootstrap();
            yield return StandAndLookAt(new UnityEngine.Vector3(-1.5f, 0.05f, 0.05f), BoxTop());

            PressAndRelease(_keyboard.eKey);
            yield return WaitFrames(HasFinalResult);

            Assert.That(_interaction.LastResult.HasValue && _interaction.LastResult.Value.IsCompleted, Is.True,
                $"Pick-up did not complete: {_interaction.LastResult}");
            Assert.That(Placement(Box), Is.EqualTo(ItemPlacement.HeldBy(Player)));
            var box = BoxView();
            Assert.That(box.IsShownHeld, Is.True);
            Assert.That(box.transform.parent.name, Is.EqualTo("HoldAnchor"));
            Assert.That(box.GetComponent<UnityEngine.Rigidbody>().isKinematic, Is.True);
            Assert.That(box.GetComponent<UnityEngine.Collider>().enabled, Is.False);

            PressAndRelease(_keyboard.eKey);
            yield return WaitFrames(() => !box.IsShownHeld);

            Assert.That(Placement(Box), Is.EqualTo(ItemPlacement.InWorld));
            Assert.That(box.IsShownHeld, Is.False);
            Assert.That(box.transform.parent, Is.Null);
            Assert.That(box.GetComponent<UnityEngine.Rigidbody>().isKinematic, Is.False);
            Assert.That(box.GetComponent<UnityEngine.Collider>().enabled, Is.True);

            yield return new UnityEngine.WaitForSeconds(1.5f);
            Assert.That(box.transform.position.y, Is.InRange(0.05f, 0.4f), "The dropped box did not come to rest on the floor.");
        }

        [UnityTest]
        public IEnumerator PressE_OnBoxOutOfReach_IsRejected_AndNothingMoves()
        {
            yield return OpenRoomThroughBootstrap();
            // About 3 m away; the ray passes over the table and the cup.
            yield return StandAndLookAt(new UnityEngine.Vector3(-1.5f, 0.05f, -2.4f), BoxTop());

            PressAndRelease(_keyboard.eKey);
            yield return WaitFrames(HasFinalResult);

            Assert.That(_interaction.LastResult.HasValue, Is.True, "The probe did not see the box.");
            Assert.That(_interaction.LastResult.Value.Status, Is.EqualTo(ItemInteractionStatus.OutOfReach));
            Assert.That(Placement(Box), Is.EqualTo(ItemPlacement.InWorld));
            Assert.That(BoxView().IsShownHeld, Is.False);
        }

        [UnityTest]
        public IEnumerator HeldBox_SurvivesSceneReload_AndIsShownHeldOnTheNewRig()
        {
            yield return OpenRoomThroughBootstrap();
            yield return StandAndLookAt(new UnityEngine.Vector3(-1.5f, 0.05f, 0.05f), BoxTop());
            PressAndRelease(_keyboard.eKey);
            yield return WaitFrames(HasFinalResult);
            Assume.That(Placement(Box), Is.EqualTo(ItemPlacement.HeldBy(Player)));

            yield return LoadTestRoom();
            yield return null;

            // A scene reload is not a world reset: the Domain still says held, and the new views show it.
            Assert.That(Placement(Box), Is.EqualTo(ItemPlacement.HeldBy(Player)));
            var box = BoxView();
            Assert.That(box.IsShownHeld, Is.True);
            Assert.That(box.transform.IsChildOf(FindRig().transform), Is.True, "The box must hang on the reloaded rig.");
        }

        private IEnumerator OpenRoomThroughBootstrap()
        {
            _keyboard = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
            _mouse = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();

            yield return UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(
                "Bootstrap", UnityEngine.SceneManagement.LoadSceneMode.Single);
            var bootstrappers = UnityEngine.Object.FindObjectsByType<GameBootstrapper>(UnityEngine.FindObjectsSortMode.None);
            Assert.That(bootstrappers, Has.Length.EqualTo(1));
            _items = bootstrappers[0].Root.Items;

            yield return LoadTestRoom();
            Assert.That(_items.IsItem(Box), Is.True, "The scene's items were not declared to the item service.");
            Assert.That(_interaction.IsInitialized, Is.True, "PlayerItemInteraction was not initialized.");
        }

        private IEnumerator LoadTestRoom()
        {
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                TestRoomPath,
                new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
#else
            Assert.Ignore("The M1 test room is not in the build scene list; Editor only.");
            yield break;
#endif
            _rig = FindRig();
            _interaction = _rig.GetComponent<PlayerItemInteraction>();
            Assert.That(_interaction, Is.Not.Null);
        }

        /// <summary>Puts the player at <paramref name="feet"/> facing +Z and pitches the view onto <paramref name="target"/>.</summary>
        private IEnumerator StandAndLookAt(UnityEngine.Vector3 feet, UnityEngine.Vector3 target)
        {
            var controller = _rig.GetComponent<UnityEngine.CharacterController>();
            controller.enabled = false;
            _rig.transform.position = feet;
            controller.enabled = true;
            yield return new UnityEngine.WaitForSeconds(0.3f);

            var eye = _rig.GetComponentInChildren<UnityEngine.Camera>().transform.position;
            var horizontal = UnityEngine.Mathf.Abs(target.z - eye.z);
            var pitch = UnityEngine.Mathf.Atan2(eye.y - target.y, horizontal) * UnityEngine.Mathf.Rad2Deg;
            var sensitivity = 0.1f; // LookSettings default
            Set(_mouse.delta, new UnityEngine.Vector2(0f, -pitch / sensitivity));
            yield return null;
            yield return null;
            Assert.That(_rig.LookState.Pitch, Is.EqualTo(pitch).Within(0.5f));
        }

        private bool HasFinalResult() => _interaction.LastResult.HasValue && !_interaction.LastResult.Value.IsPending;

        /// <summary>
        /// Waits until <paramref name="done"/> or at most <paramref name="maxFrames"/> frames: the request runs as a
        /// Command at the next frame's Tick (ADR-579). The caller's assertions decide pass or fail.
        /// </summary>
        private static IEnumerator WaitFrames(System.Func<bool> done, int maxFrames = 10)
        {
            for (var frame = 0; frame < maxFrames; frame++)
            {
                yield return null;
                if (done())
                {
                    yield break;
                }
            }
        }

        private static UnityEngine.Vector3 BoxTop() => BoxPosition + new UnityEngine.Vector3(0f, BoxHalf - 0.01f, 0f);

        private ItemPlacement Placement(EntityId item)
        {
            Assert.That(_items.TryGetPlacement(item, out var placement), Is.True);
            return placement;
        }

        private static ItemView BoxView()
        {
            foreach (var view in UnityEngine.Object.FindObjectsByType<ItemView>(UnityEngine.FindObjectsSortMode.None))
            {
                if (view.GetComponent<EntityView>().EntityId == Box)
                {
                    return view;
                }
            }

            Assert.Fail("Box view not found.");
            return null;
        }

        private static FirstPersonPlayerRig FindRig()
        {
            var rigs = UnityEngine.Object.FindObjectsByType<FirstPersonPlayerRig>(UnityEngine.FindObjectsSortMode.None);
            Assert.That(rigs, Has.Length.EqualTo(1));
            return rigs[0];
        }
    }
}
