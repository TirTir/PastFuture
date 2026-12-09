using System.Collections;
using NUnit.Framework;
using PastFuture.Application.Abilities;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Bootstrap;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Physics;
using PastFuture.Presentation.Player;
using PastFuture.UnityAdapters.Entities;
using PastFuture.UnityAdapters.Items;
using UnityEngine.TestTools;

namespace PastFuture.Tests.PlayMode.Scenes
{
    /// <summary>
    /// The real Bootstrap path of M4 step 1 (ADR-601): Bootstrap starts the main scenario and loads the start room, the
    /// nine objects bind with the masses the initial world declared, time is held at 07:00, an unimplemented ability is
    /// refused by the view (and the object is not picked up), Interact on the pencil holder chooses AB_009, its lift is
    /// applied once, time flows, and the objects are ordinary items afterwards. F9 starts Loop 002 in a reloaded start room
    /// with a new choice. Clears the PlayModeStartup override for its duration. Scenes namespace: sorts after Bootstrap.
    /// Handover ID 없음.
    /// </summary>
    [Category("Scenes")]
    public sealed class StartRoomPlayModeTests : UnityEngine.InputSystem.InputTestFixture
    {
        private static readonly EntityId Protagonist = new EntityId(1);
        private static readonly EntityId Book = new EntityId(104);
        private static readonly EntityId PencilHolder = new EntityId(109);
        private static readonly UnityEngine.Vector3 BookStand = new UnityEngine.Vector3(0.65f, 0.05f, 0.7f);
        private static readonly UnityEngine.Vector3 BookTop = new UnityEngine.Vector3(0.65f, 0.78f, 1.45f);
        private static readonly UnityEngine.Vector3 PencilHolderStand = new UnityEngine.Vector3(-0.55f, 0.05f, 0.7f);
        private static readonly UnityEngine.Vector3 PencilHolderTop = new UnityEngine.Vector3(-0.55f, 0.85f, 1.5f);

        private DevelopmentStartup _previousOverride;
        private UnityEngine.InputSystem.Keyboard _keyboard;
        private UnityEngine.InputSystem.Mouse _mouse;
        private CompositionRoot _root;
        private FirstPersonPlayerRig _rig;
        private PlayerAbilitySelection _selection;
        private AbilitySelectionPanel _panel;

        [SetUp]
        public void UseTheRealBootstrapStartup()
        {
            _previousOverride = GameBootstrapper.BootstrapSceneStartupOverride;
            GameBootstrapper.BootstrapSceneStartupOverride = null;
        }

        [UnityTearDown]
        public IEnumerator CleanUp()
        {
            GameBootstrapper.BootstrapSceneStartupOverride = _previousOverride;
            foreach (var bootstrapper in UnityEngine.Object.FindObjectsByType<GameBootstrapper>(UnityEngine.FindObjectsSortMode.None))
            {
                UnityEngine.Object.Destroy(bootstrapper.gameObject);
            }

            yield return null;
            var empty = UnityEngine.SceneManagement.SceneManager.CreateScene("StartRoomTestsEmpty");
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
        public IEnumerator Bootstrap_OpensTheStartRoom_ThenChoosingThePencilHolder_GivesTelekinesisAndLetsTimeFlow()
        {
            yield return OpenThroughBootstrap();

            // The world and the scene agree: protagonist 1, nine bound objects with the declared masses, time held.
            Assert.That(_root.Session.Definition.Content, Is.EqualTo(MainScenarioContent.Version));
            Assert.That(_root.EntityPresentations.TryGetPresentation(Protagonist, out var player) && ((EntityView)player).gameObject == _rig.gameObject, Is.True);
            for (var id = 101; id <= 109; id++)
            {
                var view = ItemViewOf(new EntityId(id));
                Assert.That(view.Entity.IsBound, Is.True, $"{id} is not bound.");
                Assert.That(_root.World.Items.TryGetMass(new EntityId(id), out var mass), Is.True);
                Assert.That(ItemMass.FromKilograms(view.Mass), Is.EqualTo(mass), $"The rigidbody of {id} does not match the content mass.");
            }

            Assert.That(_root.Loop.Lifecycle, Is.EqualTo(LoopLifecycleState.AwaitingAbilitySelection));
            yield return new UnityEngine.WaitForSeconds(0.3f);
            Assert.That(_root.Simulation.Now, Is.EqualTo(LoopDefinition.StartTime), "Time is held while the choice is open.");
            Assert.That(_panel.IsShown && _panel.ShownText.Contains("방의 물건 하나를"), Is.True, _panel.ShownText);

            // An ability this build cannot play: shown as not implemented, not submitted, the object not picked up.
            yield return StandAndLookAt(BookStand, BookTop);
            Assert.That(_selection.Target?.Id, Is.EqualTo(new AbilityId("AB_004")));
            Assert.That(_selection.IsTargetPlayable, Is.False);
            Assert.That(_panel.ShownText, Does.Contain("책 — 기억 탐색 (미구현"));
            LogAssert.Expect(UnityEngine.LogType.Log, new System.Text.RegularExpressions.Regex("AB_004 기억 탐색 is not implemented"));
            PressAndRelease(_keyboard.eKey);
            for (var i = 0; i < 5; i++)
            {
                yield return null;
            }

            Assert.That(_selection.LastRefused?.Id, Is.EqualTo(new AbilityId("AB_004")));
            Assert.That(_selection.LastReceipt, Is.Null, "Nothing was submitted.");
            Assert.That(_root.Loop.Lifecycle, Is.EqualTo(LoopLifecycleState.AwaitingAbilitySelection));
            Assert.That(Placement(Book), Is.EqualTo(ItemPlacement.InWorld), "Interact on an offered object does not pick it up.");

            // AB_009: chosen, its lift applied once, then time flows.
            yield return StandAndLookAt(PencilHolderStand, PencilHolderTop);
            Assert.That(_selection.Target?.Id, Is.EqualTo(TelekinesisAbility.Id));
            Assert.That(_panel.ShownText, Does.Contain("[E] 연필꽂이 — 염력"));
            PressAndRelease(_keyboard.eKey);
            yield return WaitFrames(() => _root.Loop.Lifecycle == LoopLifecycleState.Running, 20);

            Assert.That(_root.Loop.Lifecycle, Is.EqualTo(LoopLifecycleState.Running));
            Assert.That(_selection.LastReceipt?.Status, Is.EqualTo(CommandResultStatus.Completed));
            Assert.That(_root.World.Abilities.Selected, Is.EqualTo(TelekinesisAbility.Id));
            Assert.That(_root.World.Abilities.InitialEffectOutcome, Is.EqualTo(InitialAbilityEffectOutcome.Applied));
            // The lift runs in the physics step (FixedUpdate); batchmode frames are far shorter, so wait in real time.
            yield return WaitSeconds(() => LiftStatus() == PhysicalEffectStatus.Applied, 2f);
            Assert.That(_root.PhysicalEffectApplier.AppliedCount, Is.EqualTo(1), $"Lift status {LiftStatus()}.");
            Assert.That(_root.World.PhysicalEffects.TryGetByOccurrence(TelekinesisAbility.InitialEffectOccurrence, out var lift), Is.True);
            Assert.That(lift.Status, Is.EqualTo(PhysicalEffectStatus.Applied));
            Assert.That(lift.Target, Is.EqualTo(PencilHolder));
            Assert.That(_root.Telekinesis.IsAvailableTo(Protagonist), Is.True);
            Assert.That(_panel.ShownText, Does.Contain("능력: 염력 (연필꽂이)"));

            var chosenAt = _root.Simulation.Now;
            yield return new UnityEngine.WaitForSeconds(0.5f);
            Assert.That(_root.Simulation.Now, Is.GreaterThan(chosenAt), "Time flows after the choice.");

            // The objects are ordinary items now: Interact on the book picks it up.
            yield return StandAndLookAt(BookStand, BookTop);
            PressAndRelease(_keyboard.eKey);
            yield return WaitFrames(() => Placement(Book).Kind == ItemPlacementKind.HeldBy, 10);
            Assert.That(Placement(Book), Is.EqualTo(ItemPlacement.HeldBy(Protagonist)));
            yield return new UnityEngine.WaitForSeconds(0.5f);
            Assert.That(_root.PhysicalEffectApplier.AppliedCount, Is.EqualTo(1), "The lift is not repeated.");
        }

        [UnityTest]
        public IEnumerator DebugDeath_ReloadsTheStartRoom_ForLoop002_WithANewChoice()
        {
            yield return OpenThroughBootstrap();
            yield return StandAndLookAt(PencilHolderStand, PencilHolderTop);
            PressAndRelease(_keyboard.eKey);
            yield return WaitFrames(() => _root.Loop.Lifecycle == LoopLifecycleState.Running, 20);
            Assert.That(_root.Loop.Lifecycle, Is.EqualTo(LoopLifecycleState.Running));

            var oldLoop = _root.Loop;
            var oldRig = _rig;
            PressAndRelease(_keyboard.f9Key);
            yield return WaitFrames(() => _root.Loop != oldLoop, 10);
            yield return WaitSeconds(() => FindRig() != null && FindRig() != oldRig, 10f);
            FindViews();

            Assert.That(_root.Loop.Id, Is.EqualTo(new LoopId(2)));
            Assert.That(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name, Is.EqualTo("StartRoom"));
            Assert.That(_root.Loop.Lifecycle, Is.EqualTo(LoopLifecycleState.AwaitingAbilitySelection), "A new loop asks again.");
            Assert.That(_root.Telekinesis.IsAvailableTo(Protagonist), Is.False, "The ability is not carried over.");
            Assert.That(_selection.IsInitialized && _selection.IsChoosing, Is.True);
            Assert.That(ItemViewOf(PencilHolder).Entity.IsBound, Is.True);
            Assert.That(_root.World.Items.TryGetMass(PencilHolder, out var mass) && mass.Grams == 300, Is.True);

            yield return StandAndLookAt(PencilHolderStand, PencilHolderTop);
            PressAndRelease(_keyboard.eKey);
            yield return WaitFrames(() => _root.Loop.Lifecycle == LoopLifecycleState.Running, 20);
            Assert.That(_root.Loop.Lifecycle, Is.EqualTo(LoopLifecycleState.Running));
            yield return WaitSeconds(() => LiftStatus() == PhysicalEffectStatus.Applied, 2f);
            Assert.That(_root.PhysicalEffectApplier.AppliedCount, Is.EqualTo(1), $"Loop 002's own lift; status {LiftStatus()}.");
            Assert.That(LiftStatus(), Is.EqualTo(PhysicalEffectStatus.Applied));
        }

        private IEnumerator OpenThroughBootstrap()
        {
            _keyboard = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
            _mouse = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();

            yield return UnityEngine.SceneManagement.SceneManager.LoadSceneAsync("Bootstrap", UnityEngine.SceneManagement.LoadSceneMode.Single);
            var bootstrappers = UnityEngine.Object.FindObjectsByType<GameBootstrapper>(UnityEngine.FindObjectsSortMode.None);
            Assert.That(bootstrappers, Has.Length.EqualTo(1));
            _root = bootstrappers[0].Root;
            Assert.That(_root.Startup.FirstScene, Is.EqualTo("StartRoom"));

            // An async scene load; its first time in a run can take many short batchmode frames, so wait in real time.
            yield return WaitSeconds(() => UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "StartRoom" && FindRig() != null, 10f);
            Assert.That(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name, Is.EqualTo("StartRoom"), "Bootstrap did not load the start room.");
            yield return null;
            FindViews();
            Assert.That(_selection.IsInitialized, Is.True, "PlayerAbilitySelection was not initialized.");
        }

        private void FindViews()
        {
            _rig = FindRig();
            Assert.That(_rig, Is.Not.Null);
            _selection = _rig.GetComponent<PlayerAbilitySelection>();
            Assert.That(_selection, Is.Not.Null);
            var panels = UnityEngine.Object.FindObjectsByType<AbilitySelectionPanel>(UnityEngine.FindObjectsSortMode.None);
            Assert.That(panels, Has.Length.EqualTo(1));
            _panel = panels[0];
        }

        /// <summary>Puts the player at <paramref name="feet"/> facing +Z and pitches the view onto <paramref name="target"/>.</summary>
        private IEnumerator StandAndLookAt(UnityEngine.Vector3 feet, UnityEngine.Vector3 target)
        {
            var controller = _rig.GetComponent<UnityEngine.CharacterController>();
            controller.enabled = false;
            _rig.transform.position = feet;
            controller.enabled = true;
            yield return new UnityEngine.WaitForSeconds(0.2f);

            var eye = _rig.GetComponentInChildren<UnityEngine.Camera>().transform.position;
            var pitch = UnityEngine.Mathf.Atan2(eye.y - target.y, UnityEngine.Mathf.Abs(target.z - eye.z)) * UnityEngine.Mathf.Rad2Deg;
            const float sensitivity = 0.1f; // LookSettings default
            Set(_mouse.delta, new UnityEngine.Vector2(0f, -(pitch - _rig.LookState.Pitch) / sensitivity));
            yield return null;
            yield return null;
            Set(_mouse.delta, UnityEngine.Vector2.zero);
            yield return null;
            yield return null;
            Assert.That(_rig.LookState.Pitch, Is.EqualTo(pitch).Within(0.5f));
        }

        private ItemPlacement Placement(EntityId item)
        {
            Assert.That(_root.Items.TryGetPlacement(item, out var placement), Is.True);
            return placement;
        }

        private PhysicalEffectStatus? LiftStatus() =>
            _root.World.PhysicalEffects.TryGetByOccurrence(TelekinesisAbility.InitialEffectOccurrence, out var lift) ? lift.Status : (PhysicalEffectStatus?)null;

        private static IEnumerator WaitSeconds(System.Func<bool> done, float seconds)
        {
            var until = UnityEngine.Time.realtimeSinceStartup + seconds;
            while (!done() && UnityEngine.Time.realtimeSinceStartup < until)
            {
                yield return null;
            }
        }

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

        private static FirstPersonPlayerRig FindRig()
        {
            var rigs = UnityEngine.Object.FindObjectsByType<FirstPersonPlayerRig>(UnityEngine.FindObjectsSortMode.None);
            return rigs.Length == 1 ? rigs[0] : null;
        }

        private static ItemView ItemViewOf(EntityId item)
        {
            foreach (var view in UnityEngine.Object.FindObjectsByType<ItemView>(UnityEngine.FindObjectsSortMode.None))
            {
                if (view.Entity.EntityId == item)
                {
                    return view;
                }
            }

            Assert.Fail($"View of {item} not found.");
            return null;
        }
    }
}
