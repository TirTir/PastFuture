using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using PastFuture.Application.Persistence;
using PastFuture.Bootstrap;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.World;
using PastFuture.Presentation.Player;
using PastFuture.UnityAdapters.Entities;
using PastFuture.UnityAdapters.Items;
using UnityEngine.TestTools;

namespace PastFuture.Tests.PlayMode.Persistence
{
    /// <summary>
    /// Debug save and load in the M1 test room through the real path (ADR-590): virtual F5 / F8 → rig → DebugSaveControls
    /// → CompositionRoot request → GameBootstrapper saves after the Tick / loads before it and reloads the scene → the
    /// views bind to the loaded loop and show its item placements. Saves go to a temporary folder. Handover ID 없음. In
    /// the Persistence namespace so that it sorts after Bootstrap (see TelekinesisPlayModeTests).
    /// </summary>
    [Category("Persistence")]
    public sealed class SaveLoadPlayModeTests : UnityEngine.InputSystem.InputTestFixture
    {
        private const string TestRoomPath = "Assets/PastFuture/Scenes/Test/M1_TestRoom.unity";
        private static readonly EntityId Player = new EntityId(900001);
        private static readonly EntityId Box = new EntityId(900202);

        private UnityEngine.InputSystem.Keyboard _keyboard;
        private CompositionRoot _root;
        private FirstPersonPlayerRig _rig;
        private string _savesRoot;
        private string _previousSavesRoot;

        [SetUp]
        public void UseTemporarySaves()
        {
            _previousSavesRoot = GameBootstrapper.SavesRootOverride;
            _savesRoot = Path.Combine(Path.GetTempPath(), "PastFuturePlayModeSaves", Guid.NewGuid().ToString("N"));
            GameBootstrapper.SavesRootOverride = _savesRoot;
        }

        [UnityTearDown]
        public IEnumerator CleanUp()
        {
            foreach (var bootstrapper in UnityEngine.Object.FindObjectsByType<GameBootstrapper>(UnityEngine.FindObjectsSortMode.None))
            {
                UnityEngine.Object.Destroy(bootstrapper.gameObject);
            }

            yield return null;
            var empty = UnityEngine.SceneManagement.SceneManager.CreateScene("SaveLoadTestsEmpty");
            UnityEngine.SceneManagement.SceneManager.SetActiveScene(empty);
            for (var i = UnityEngine.SceneManagement.SceneManager.sceneCount - 1; i >= 0; i--)
            {
                var scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
                if (scene != empty && scene.isLoaded)
                {
                    yield return UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(scene);
                }
            }

            GameBootstrapper.SavesRootOverride = _previousSavesRoot;
            if (Directory.Exists(_savesRoot))
            {
                Directory.Delete(_savesRoot, true);
            }
        }

        [UnityTest]
        public IEnumerator F5ThenF8_LoadsTheSavedLoop_AndTheRoomShowsItsHeldBox()
        {
            yield return OpenRoomThroughBootstrap();
            var session = _root.Session;
            var loop = _root.Loop;
            Assert.That(Commit(ItemOperations.PickUp(Box, Player)), Is.EqualTo(WorldRuleViolation.None));

            PressAndRelease(_keyboard.f5Key);
            yield return WaitFrames(() => _root.LastSave != null, 10);

            Assert.That(_root.LastSave?.Outcome, Is.EqualTo(SaveOutcome.Saved), _root.LastSave?.ToString());
            Assert.That(File.Exists(Path.Combine(_savesRoot, "Sessions", session.Id.Value.ToString("D"), "HEAD")), Is.True);
            var savedRevision = loop.World.Revision;

            // Changed after the save: the load must bring the box back into the hand.
            Assert.That(Commit(ItemOperations.Drop(Box, Player)), Is.EqualTo(WorldRuleViolation.None));
            var oldRig = _rig;
            PressAndRelease(_keyboard.f8Key);
            yield return WaitFrames(() => _root.Session != session, 10);
            yield return WaitForReloadedRig(oldRig);
            _rig = FindRig();
            yield return null;

            Assert.That(_root.Session, Is.Not.SameAs(session), _root.LastLoad?.ToString());
            Assert.That((_root.Session.Id, _root.Loop.Id, _root.Loop.ExecutionGeneration), Is.EqualTo((session.Id, LoopId.First, loop.ExecutionGeneration + 1)));
            Assert.That(_root.Loop.World.Revision, Is.GreaterThanOrEqualTo(savedRevision));
            Assert.That((loop.IsActive, _root.Loop.IsActive), Is.EqualTo((false, true)), "The runtime the save came from is closed.");
            Assert.That(_root.Items.GetHeldItems(Player), Is.EqualTo(new[] { Box }));
            Assert.That(_root.EntityPresentations.TryGetPresentation(Box, out var presentation), Is.True, "The reloaded box is not bound.");
            var view = ((EntityView)presentation).GetComponent<ItemView>();
            Assert.That((view.IsShownHeld, view.gameObject.scene == _rig.gameObject.scene), Is.EqualTo((true, true)));
            Assert.That(_rig.GetComponent<DebugSaveControls>().IsInitialized, Is.True);
        }

        [UnityTest]
        public IEnumerator F8_PutsAnItemAtItsSavedRestingPlace_NotWhereTheSceneHasIt()
        {
            yield return OpenRoomThroughBootstrap();
            var session = _root.Session;
            Assert.That(_root.EntityPresentations.TryGetPresentation(Box, out var presentation), Is.True);
            var authored = ((EntityView)presentation).transform.position;
            var rest = new WorldPosition(authored.x + 0.75f, authored.y + 0.5f, authored.z - 0.5f);
            Assert.That(Commit(ItemOperations.RecordResting(Box, rest)), Is.EqualTo(WorldRuleViolation.None));
            PressAndRelease(_keyboard.f5Key);
            yield return WaitFrames(() => _root.LastSave != null, 10);
            Assert.That(_root.LastSave?.IsSaved, Is.True, _root.LastSave?.ToString());

            var oldRig = _rig;
            PressAndRelease(_keyboard.f8Key);
            yield return WaitFrames(() => _root.Session != session, 10);
            yield return WaitForReloadedRig(oldRig);

            Assert.That(_root.EntityPresentations.TryGetPresentation(Box, out presentation), Is.True);
            var position = ((EntityView)presentation).transform.position;
            Assert.That(UnityEngine.Vector3.Distance(position, new UnityEngine.Vector3(rest.X, rest.Y, rest.Z)), Is.LessThan(0.1f),
                $"The box is at {position}, saved at rest at {rest} (authored {authored}).");
        }

        [UnityTest]
        public IEnumerator F8_WithoutASave_KeepsTheRunningLoop()
        {
            yield return OpenRoomThroughBootstrap();
            var session = _root.Session;
            var loop = _root.Loop;

            PressAndRelease(_keyboard.f8Key);
            yield return WaitFrames(() => _root.LastLoad != null, 10);
            yield return null;

            Assert.That(_root.LastLoad?.Read.Status, Is.EqualTo(SaveLoadStatus.NoSave), _root.LastLoad?.ToString());
            Assert.That((_root.Session, _root.Loop, loop.IsActive), Is.EqualTo((session, loop, true)));
        }

        private WorldRuleViolation Commit(WorldOperation operation) =>
            _root.Simulation.Commit(_root.Simulation.BeginChange().Add(operation).Build()).Violation;

        private IEnumerator OpenRoomThroughBootstrap()
        {
            _keyboard = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();

            yield return UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(
                "Bootstrap", UnityEngine.SceneManagement.LoadSceneMode.Single);
            var bootstrappers = UnityEngine.Object.FindObjectsByType<GameBootstrapper>(UnityEngine.FindObjectsSortMode.None);
            Assert.That(bootstrappers, Has.Length.EqualTo(1));
            _root = bootstrappers[0].Root;
            Assert.That(_root.SavesRoot, Is.EqualTo(_savesRoot), "The test must not write into the real profile folder.");

#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                TestRoomPath,
                new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
#else
            Assert.Ignore("The M1 test room is not in the build scene list; Editor only.");
            yield break;
#endif
            yield return null;
            _rig = FindRig();
            Assert.That(_rig, Is.Not.Null);
            Assert.That(_rig.GetComponent<DebugSaveControls>().IsInitialized, Is.True, "DebugSaveControls was not initialized.");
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
        private static IEnumerator WaitFrames(Func<bool> done, int maxFrames)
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
