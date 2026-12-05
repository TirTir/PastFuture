using System.Collections;
using NUnit.Framework;
using PastFuture.Application.Commands;
using PastFuture.Bootstrap;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Physics;
using PastFuture.Domain.World;
using PastFuture.Presentation.Player;
using PastFuture.UnityAdapters.Entities;
using PastFuture.UnityAdapters.Items;
using UnityEngine.TestTools;

namespace PastFuture.Tests.PlayMode.Items
{
    /// <summary>
    /// AB_009 telekinesis in the M1 test room through the real path (ADR-583, ADR-584): virtual F key and mouse → rig →
    /// PlayerTelekinesis → InteractionProbe → TelekinesisService → Command at the next Tick → Domain approval → the item
    /// view is driven by physics (collisions on, no possession) → release → it falls and its resting place comes back as an
    /// observation. The test room starts with AB_009 preselected (DevelopmentContent, TestFixture). UNITY_T035 is the
    /// Handover ID of the first test; the others have none. In the Items namespace: a PlayMode fixture that sorts before
    /// Bootstrap would leave the active scene changed for AutoBootstrapTests, which expects the runner's scene (reported).
    /// </summary>
    [Category("Abilities")]
    public sealed class TelekinesisPlayModeTests : UnityEngine.InputSystem.InputTestFixture
    {
        private const string TestRoomPath = "Assets/PastFuture/Scenes/Test/M1_TestRoom.unity";
        private static readonly EntityId Player = new EntityId(900001);
        private static readonly EntityId Cup = new EntityId(900201);
        private static readonly EntityId Box = new EntityId(900202);
        private static readonly EntityId Crate = new EntityId(900203);
        private static readonly UnityEngine.Vector3 BoxTop = new UnityEngine.Vector3(-1.5f, 0.29f, 0.8f);
        private static readonly UnityEngine.Vector3 CrateTop = new UnityEngine.Vector3(-2.2f, 0.39f, 2.2f);

        private UnityEngine.InputSystem.Keyboard _keyboard;
        private UnityEngine.InputSystem.Mouse _mouse;
        private CompositionRoot _root;
        private FirstPersonPlayerRig _rig;
        private PlayerTelekinesis _telekinesis;

        [UnityTearDown]
        public IEnumerator CleanUp()
        {
            foreach (var bootstrapper in UnityEngine.Object.FindObjectsByType<GameBootstrapper>(UnityEngine.FindObjectsSortMode.None))
            {
                UnityEngine.Object.Destroy(bootstrapper.gameObject);
            }

            yield return null;
            var empty = UnityEngine.SceneManagement.SceneManager.CreateScene("TelekinesisTestsEmpty");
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
        public IEnumerator UNITY_T035_PressF_MovesTheBoxWithoutPossession_ThenReleaseLetsItFallAndRest()
        {
            yield return OpenRoomThroughBootstrap();
            // About 3.4 m away: beyond the 2 m reach of a hand, within the 8 m range of telekinesis.
            var pitch = 0f;
            yield return StandAndLookAt(new UnityEngine.Vector3(-1.5f, 0.05f, -2.4f), BoxTop, p => pitch = p);

            PressAndRelease(_keyboard.fKey);
            yield return WaitFrames(() => _telekinesis.Controlled != null);

            Assert.That(_telekinesis.LastReceipt, Is.Not.Null, "The probe did not see the box.");
            Assert.That(_telekinesis.LastReceipt.IsCompleted, Is.True, _telekinesis.LastReceipt.ToString());
            Assert.That(_root.Telekinesis.TryGetActive(Player, out var active) && active.Target == Box, Is.True);
            var box = ItemViewOf(Box);
            Assert.That(_telekinesis.Controlled, Is.SameAs(box));
            Assert.That(Placement(Box), Is.EqualTo(ItemPlacement.InWorld), "Control is not possession.");
            Assert.That(_root.Items.GetHeldItems(Player), Is.Empty);
            var body = box.GetComponent<UnityEngine.Rigidbody>();
            Assert.That((box.IsShownHeld, body.isKinematic, body.useGravity, box.GetComponent<UnityEngine.Collider>().enabled),
                Is.EqualTo((false, false, false, true)), "Driven by physics with collisions on, not attached to the rig.");

            // Look level: the hold point rises to eye height and the box follows it.
            Set(_mouse.delta, new UnityEngine.Vector2(0f, pitch / 0.1f));
            yield return null;
            yield return null;
            yield return new UnityEngine.WaitForSeconds(1f);
            Assert.That(box.transform.position.y, Is.GreaterThan(1.2f), "The box did not rise with the view.");
            Assert.That(box.transform.IsChildOf(_rig.transform), Is.False, "Not attached to the rig.");

            PressAndRelease(_keyboard.fKey);
            yield return WaitFrames(() => _telekinesis.Controlled == null);

            Assert.That(_root.World.Activations.TryGetEnded(active.Id, out var ended), Is.True);
            Assert.That(ended.EndReason, Is.EqualTo(AbilityActivationEndReason.Released));
            Assert.That(body.useGravity, Is.True);

            yield return new UnityEngine.WaitForSeconds(2f);
            Assert.That(box.transform.position.y, Is.InRange(0.05f, 0.4f), "The released box did not land on the floor.");
            Assert.That(_root.Items.TryGetRestingPosition(Box, out var rest), Is.True, "Its resting place was not observed.");
            Assert.That(rest.Y, Is.InRange(0.05f, 0.4f));
            Assert.That(Placement(Box), Is.EqualTo(ItemPlacement.InWorld));
        }

        [UnityTest]
        public IEnumerator PressF_OnTheHeavyCrate_IsRefused_AndTheCrateStays()
        {
            yield return OpenRoomThroughBootstrap();
            yield return StandAndLookAt(new UnityEngine.Vector3(-2.2f, 0.05f, -0.2f), CrateTop, _ => { });
            var crate = ItemViewOf(Crate);
            var before = crate.transform.position;

            PressAndRelease(_keyboard.fKey);
            yield return WaitFrames(() => _telekinesis.LastReceipt != null);

            Assert.That(_telekinesis.LastReceipt, Is.Not.Null, "The probe did not see the crate.");
            Assert.That((_telekinesis.LastReceipt.Rejection, _telekinesis.LastReceipt.Violation),
                Is.EqualTo((CommandRejection.RuleViolation, WorldRuleViolation.TooHeavy)));
            Assert.That(_root.World.Activations.Active, Is.Empty);
            Assert.That(_telekinesis.Controlled, Is.Null);
            yield return new UnityEngine.WaitForSeconds(0.5f);
            Assert.That(UnityEngine.Vector3.Distance(crate.transform.position, before), Is.LessThan(0.02f));
            Assert.That(crate.GetComponent<UnityEngine.Rigidbody>().useGravity, Is.True);
        }

        [UnityTest]
        public IEnumerator ControlledBox_LeftBeyondTheRange_IsLetGo_WithOutOfRange()
        {
            yield return OpenRoomThroughBootstrap();
            yield return StandAndLookAt(new UnityEngine.Vector3(-1.5f, 0.05f, -2.4f), BoxTop, _ => { });
            PressAndRelease(_keyboard.fKey);
            yield return WaitFrames(() => _telekinesis.Controlled != null);
            Assume.That(_root.Telekinesis.TryGetActive(Player, out var active), Is.True);

            // The end of the corridor: the box is pulled against the room's north wall, more than 8.5 m away.
            var controller = _rig.GetComponent<UnityEngine.CharacterController>();
            controller.enabled = false;
            _rig.transform.position = new UnityEngine.Vector3(0f, 0.05f, 12.5f);
            controller.enabled = true;
            // 0.5 s beyond the range before the request, then one Tick: wait up to 3 s of game-loop time.
            var deadline = UnityEngine.Time.time + 3f;
            while (_telekinesis.Controlled != null && UnityEngine.Time.time < deadline)
            {
                yield return null;
            }

            Assert.That(_telekinesis.Controlled, Is.Null, "The control was not let go.");
            Assert.That(_root.World.Activations.TryGetEnded(active.Id, out var ended), Is.True);
            Assert.That(ended.EndReason, Is.EqualTo(AbilityActivationEndReason.OutOfRange));
            Assert.That(ItemViewOf(Box).GetComponent<UnityEngine.Rigidbody>().useGravity, Is.True);
        }

        [UnityTest]
        public IEnumerator ControlledBox_SurvivesSceneReload_AndIsDrivenAgain()
        {
            yield return OpenRoomThroughBootstrap();
            yield return StandAndLookAt(new UnityEngine.Vector3(-1.5f, 0.05f, -2.4f), BoxTop, _ => { });
            PressAndRelease(_keyboard.fKey);
            yield return WaitFrames(() => _telekinesis.Controlled != null);
            Assume.That(_root.Telekinesis.TryGetActive(Player, out var active), Is.True);

            yield return LoadTestRoom();
            yield return WaitFrames(() => _telekinesis.Controlled != null);

            // A scene reload is not a world reset: the control is still in the world and the new views follow it.
            Assert.That(_root.Telekinesis.TryGetActive(Player, out var after) && after.Id == active.Id, Is.True);
            var box = ItemViewOf(Box);
            Assert.That(_telekinesis.Controlled, Is.SameAs(box));
            Assert.That(box.IsUnderTelekinesis, Is.True);
            Assert.That(box.GetComponent<UnityEngine.Rigidbody>().useGravity, Is.False);
        }

        [UnityTest]
        public IEnumerator PhysicalEffect_LiftsItsItemOnce_AndNotAgainAfterASceneReload()
        {
            yield return OpenRoomThroughBootstrap();
            yield return new UnityEngine.WaitForSeconds(0.5f);
            var cup = ItemViewOf(Cup);
            var restY = cup.transform.position.y;
            var request = _root.Simulation.BeginChange()
                .Add(PhysicalEffectOperations.Request(PhysicalEffectKind.TelekineticLift, Cup, "Test.PlayMode.Lift"))
                .Build();
            Assert.That(_root.Simulation.Commit(request).IsCommitted, Is.True);

            // Two physics steps before the report has been processed (as after a frame hitch): still one lift.
            _root.PhysicalEffectApplier.Step();
            _root.PhysicalEffectApplier.Step();
            Assert.That(_root.PhysicalEffectApplier.AppliedCount, Is.EqualTo(1), "Applied again before its report was processed.");

            var highest = restY;
            for (var i = 0; i < 40; i++)
            {
                yield return new UnityEngine.WaitForFixedUpdate();
                highest = UnityEngine.Mathf.Max(highest, cup.transform.position.y);
            }

            Assert.That(highest - restY, Is.GreaterThan(0.1f), "The cup did not rise.");
            Assert.That(_root.PhysicalEffectApplier.AppliedCount, Is.EqualTo(1));
            Assert.That(_root.World.PhysicalEffects.TryGetByOccurrence("Test.PlayMode.Lift", out var done), Is.True);
            Assert.That(done.Status, Is.EqualTo(PhysicalEffectStatus.Applied));

            yield return LoadTestRoom();
            yield return new UnityEngine.WaitForSeconds(0.5f);
            Assert.That(_root.PhysicalEffectApplier.AppliedCount, Is.EqualTo(1), "A completed effect never repeats.");
        }

        private IEnumerator OpenRoomThroughBootstrap()
        {
            _keyboard = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
            _mouse = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();

            yield return UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(
                "Bootstrap", UnityEngine.SceneManagement.LoadSceneMode.Single);
            var bootstrappers = UnityEngine.Object.FindObjectsByType<GameBootstrapper>(UnityEngine.FindObjectsSortMode.None);
            Assert.That(bootstrappers, Has.Length.EqualTo(1));
            _root = bootstrappers[0].Root;

            yield return LoadTestRoom();
            Assert.That(_root.Telekinesis.IsAvailableTo(Player), Is.True, "The test room preselects AB_009.");
            Assert.That(_telekinesis.IsInitialized, Is.True, "PlayerTelekinesis was not initialized.");
            Assert.That(_root.World.Items.TryGetMass(Box, out var mass) && mass.Grams == 1500, Is.True, "The scene did not declare the box's mass.");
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
            var rigs = UnityEngine.Object.FindObjectsByType<FirstPersonPlayerRig>(UnityEngine.FindObjectsSortMode.None);
            Assert.That(rigs, Has.Length.EqualTo(1));
            _rig = rigs[0];
            _telekinesis = _rig.GetComponent<PlayerTelekinesis>();
            Assert.That(_telekinesis, Is.Not.Null);
        }

        /// <summary>Puts the player at <paramref name="feet"/> facing +Z and pitches the view onto <paramref name="target"/>.</summary>
        private IEnumerator StandAndLookAt(UnityEngine.Vector3 feet, UnityEngine.Vector3 target, System.Action<float> pitchApplied)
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
            Set(_mouse.delta, UnityEngine.Vector2.zero);
            yield return null;
            Assert.That(_rig.LookState.Pitch, Is.EqualTo(pitch).Within(0.5f));
            pitchApplied(pitch);
        }

        /// <summary>Waits until <paramref name="done"/> or at most <paramref name="maxFrames"/> frames; the caller asserts.</summary>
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

        private ItemPlacement Placement(EntityId item)
        {
            Assert.That(_root.Items.TryGetPlacement(item, out var placement), Is.True);
            return placement;
        }

        private static ItemView ItemViewOf(EntityId item)
        {
            foreach (var view in UnityEngine.Object.FindObjectsByType<ItemView>(UnityEngine.FindObjectsSortMode.None))
            {
                if (view.GetComponent<EntityView>().EntityId == item)
                {
                    return view;
                }
            }

            Assert.Fail($"View of {item} not found.");
            return null;
        }
    }
}
