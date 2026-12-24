using System.Collections;
using NUnit.Framework;
using PastFuture.Bootstrap;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Loops;
using PastFuture.Domain.World;
using PastFuture.Presentation.Player;
using PastFuture.UnityAdapters.Entities;
using UnityEngine.TestTools;

namespace PastFuture.Tests.PlayMode.Loops
{
    /// <summary>
    /// Death and restart in the M1 test room through the real path (ADR-585, ADR-587): virtual F9 / F10 + Y / N → rig →
    /// PlayerLoopControls → LoopTerminationService → Command at the next Tick → the loop ends → GameBootstrapper starts the
    /// next loop → the scene reloads and its views bind to the new loop. The restart-cancel test covers LOOP_T017
    /// (Handover ID); the others have none. In the Loops namespace so that it sorts after Bootstrap (see
    /// TelekinesisPlayModeTests).
    /// </summary>
    [Category("Loops")]
    public sealed class LoopControlsPlayModeTests : UnityEngine.InputSystem.InputTestFixture
    {
        private const string TestRoomPath = "Assets/PastFuture/Scenes/Test/M1_TestRoom.unity";
        private static readonly EntityId Player = new EntityId(900001);
        private static readonly EntityId Box = new EntityId(900202);

        private UnityEngine.InputSystem.Keyboard _keyboard;
        private CompositionRoot _root;
        private FirstPersonPlayerRig _rig;
        private PlayerLoopControls _controls;

        [UnityTearDown]
        public IEnumerator CleanUp()
        {
            foreach (var bootstrapper in UnityEngine.Object.FindObjectsByType<GameBootstrapper>(UnityEngine.FindObjectsSortMode.None))
            {
                UnityEngine.Object.Destroy(bootstrapper.gameObject);
            }

            yield return null;
            var empty = UnityEngine.SceneManagement.SceneManager.CreateScene("LoopControlsTestsEmpty");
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
        public IEnumerator DebugDeathKey_EndsTheLoop_AndTheReloadedRoomBelongsToLoop002()
        {
            yield return OpenRoomThroughBootstrap();
            var oldLoop = _root.Loop;
            var oldRig = _rig;

            PressAndRelease(_keyboard.f9Key);
            yield return WaitFrames(() => _root.Loop != oldLoop, 10);
            yield return WaitForReloadedRig(oldRig);
            FindControls();

            Assert.That(_root.Loop, Is.Not.SameAs(oldLoop), "The debug death did not end the loop.");
            Assert.That(_root.Loop.Id, Is.EqualTo(new LoopId(2)));
            var record = _root.Session.Archive[0];
            Assert.That((record.Reason, record.Death.Actor, record.Death.CauseKey), Is.EqualTo((LoopTerminationReason.PlayerDeath, Player, "Debug.Death")));
            Assert.That((oldLoop.IsActive, oldLoop.Lifecycle), Is.EqualTo((false, LoopLifecycleState.Archived)));
            Assert.That(_rig, Is.Not.SameAs(oldRig), "The scene was not reloaded.");
            Assert.That(_controls.IsInitialized, Is.True);
            Assert.That(_root.Loop.World.Health.IsDead(Player), Is.False);
            Assert.That(_root.Telekinesis.IsAvailableTo(Player), Is.True, "The test room preselects AB_009 again.");
            Assert.That(_root.EntityPresentations.TryGetPresentation(Box, out var boxView), Is.True, "The reloaded box is not bound.");
            var boxEntityView = boxView as EntityView;
            Assert.That(boxEntityView != null && boxEntityView.gameObject.scene == _rig.gameObject.scene, Is.True,
                "The box binding is not the view of the reloaded scene.");

            // The reloaded scene works for the new loop: F9 ends Loop 002 too.
            var second = _root.Loop;
            PressAndRelease(_keyboard.f9Key);
            yield return WaitFrames(() => _root.Loop != second, 10);
            Assert.That(_root.Loop.Id, Is.EqualTo(new LoopId(3)));
        }

        [UnityTest]
        public IEnumerator LOOP_T017_RestartKeyThenCancel_KeepsTheLoop()
        {
            yield return OpenRoomThroughBootstrap();
            var loop = _root.Loop;

            PressAndRelease(_keyboard.f10Key);
            yield return WaitFrames(() => _controls.IsAskingToRestart, 5);
            Assert.That(_controls.IsAskingToRestart, Is.True, "F10 did not ask.");
            Assert.That(loop.IsTerminationRequested, Is.False, "Asking is not a request.");

            PressAndRelease(_keyboard.nKey);
            yield return WaitFrames(() => !_controls.IsAskingToRestart, 5);
            yield return null;
            yield return null;

            Assert.That(_controls.IsAskingToRestart, Is.False);
            Assert.That((_root.Loop, loop.IsTerminationRequested, loop.Lifecycle), Is.EqualTo((loop, false, LoopLifecycleState.Running)));
            Assert.That(_controls.LastReceipt, Is.Null, "Cancelling submits nothing.");
            Assert.That(_root.Session.Archive, Is.Empty);

            // Y alone, without a question, does nothing either.
            PressAndRelease(_keyboard.yKey);
            yield return null;
            yield return null;
            Assert.That(loop.IsTerminationRequested, Is.False);
        }

        [UnityTest]
        public IEnumerator RestartKeyThenConfirm_StartsLoop002_WithTheHeldBoxBackInTheRoom()
        {
            yield return OpenRoomThroughBootstrap();
            var loop = _root.Loop;
            var pickUp = _root.Simulation.Commit(_root.Simulation.BeginChange().Add(ItemOperations.PickUp(Box, Player)).Build());
            Assert.That(pickUp.Violation, Is.EqualTo(WorldRuleViolation.None));
            var oldRig = _rig;

            PressAndRelease(_keyboard.f10Key);
            yield return WaitFrames(() => _controls.IsAskingToRestart, 5);
            PressAndRelease(_keyboard.yKey);
            yield return WaitFrames(() => _root.Loop != loop, 10);
            yield return WaitForReloadedRig(oldRig);

            Assert.That(_root.Loop.Id, Is.EqualTo(new LoopId(2)));
            var record = _root.Session.Archive[0];
            Assert.That(record.Reason, Is.EqualTo(LoopTerminationReason.VoluntaryRestart));
            Assert.That(record.Death, Is.Null);
            Assert.That(loop.World.Items.GetHeldItems(Player), Is.EqualTo(new[] { Box }), "The old world keeps how it ended.");
            Assert.That(_root.Items.TryGetPlacement(Box, out var placement) && placement.Equals(ItemPlacement.InWorld), Is.True);
            Assert.That(_root.Items.GetHeldItems(Player), Is.Empty);
        }

        private IEnumerator OpenRoomThroughBootstrap()
        {
            _keyboard = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();

            yield return UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(
                "Bootstrap", UnityEngine.SceneManagement.LoadSceneMode.Single);
            var bootstrappers = UnityEngine.Object.FindObjectsByType<GameBootstrapper>(UnityEngine.FindObjectsSortMode.None);
            Assert.That(bootstrappers, Has.Length.EqualTo(1));
            _root = bootstrappers[0].Root;

#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                TestRoomPath,
                new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
#else
            Assert.Ignore("The M1 test room is not in the build scene list; Editor only.");
            yield break;
#endif
            yield return null;
            FindControls();
            Assert.That(_controls.IsInitialized, Is.True, "PlayerLoopControls was not initialized.");
            Assert.That(_root.Loop.Id, Is.EqualTo(LoopId.First));
        }

        private void FindControls()
        {
            _rig = FindRig();
            Assert.That(_rig, Is.Not.Null);
            _controls = _rig.GetComponent<PlayerLoopControls>();
            Assert.That(_controls, Is.Not.Null);
        }

        private static FirstPersonPlayerRig FindRig()
        {
            var rigs = UnityEngine.Object.FindObjectsByType<FirstPersonPlayerRig>(UnityEngine.FindObjectsSortMode.None);
            return rigs.Length == 1 ? rigs[0] : null;
        }

        /// <summary>
        /// Waits for the reloaded scene's rig in real time, not frames: scene loading is asynchronous and batchmode frames
        /// can be far shorter than it (ADR-640). Fails when it never appears, so no test goes on with the old scene.
        /// </summary>
        private static IEnumerator WaitForReloadedRig(FirstPersonPlayerRig oldRig)
        {
            var limit = UnityEngine.Time.realtimeSinceStartupAsDouble + 20;
            while (FindRig() == null || FindRig() == oldRig)
            {
                Assert.That(UnityEngine.Time.realtimeSinceStartupAsDouble, Is.LessThan(limit), "The scene was not reloaded within 20 s.");
                yield return null;
            }
        }

        /// <summary>Waits until <paramref name="done"/> or at most <paramref name="maxFrames"/> frames; the caller asserts.</summary>
        private static IEnumerator WaitFrames(System.Func<bool> done, int maxFrames)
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
    }
}
