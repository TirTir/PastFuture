using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Content;
using PastFuture.Bootstrap;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Appointments;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Medical;
using PastFuture.Domain.Physics;
using PastFuture.Presentation.Debugging;
using PastFuture.Presentation.Player;
using PastFuture.UnityAdapters.Entities;
using PastFuture.UnityAdapters.Items;
using PastFuture.UnityAdapters.Physics;
using UnityEngine.TestTools;

namespace PastFuture.Tests.PlayMode.Scenes
{
    /// <summary>
    /// The M3 causal chain play scene through the running game (ADR-598): the scene is opened as in Editor Play, the
    /// Editor auto-bootstrap picks CausalChainPlayContent at clock scale 1 from the scene name, the scene's views bind,
    /// and the real Unity physics step decides the pot's contact. Game time is sped up by the test only outside the
    /// physical fall. Telekinesis is started through the service and driven by the test (aiming with the real F key is
    /// covered in the M1 room by TelekinesisPlayModeTests, and by direct play). Handover ID 없음. In the Scenes
    /// namespace so that it sorts after Bootstrap (see TelekinesisPlayModeTests).
    /// </summary>
    [Category("Scenes")]
    public sealed class CausalChainScenePlayModeTests : UnityEngine.InputSystem.InputTestFixture
    {
        private const string ScenePath = "Assets/PastFuture/Scenes/Test/M3_CausalChain.unity";
        private static readonly EntityId Player = CausalChainPlayContent.Player;
        private static readonly EntityId Sender = CausalChainPlayContent.Sender;
        private static readonly EntityId Recipient = CausalChainPlayContent.Recipient;
        private static readonly EntityId Pot = CausalChainPlayContent.Pot;
        private static readonly EntityId Bystander = CausalChainPlayContent.Bystander;

        private UnityEngine.InputSystem.Keyboard _keyboard;
        private CompositionRoot _root;

        [UnityTearDown]
        public IEnumerator CleanUp()
        {
            foreach (var bootstrapper in UnityEngine.Object.FindObjectsByType<GameBootstrapper>(UnityEngine.FindObjectsSortMode.None))
            {
                UnityEngine.Object.Destroy(bootstrapper.gameObject);
            }

            yield return null;
            var empty = UnityEngine.SceneManagement.SceneManager.CreateScene("CausalChainSceneTestsEmpty");
            UnityEngine.SceneManagement.SceneManager.SetActiveScene(empty);
            for (var i = UnityEngine.SceneManagement.SceneManager.sceneCount - 1; i >= 0; i--)
            {
                var scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
                if (scene != empty && scene.isLoaded)
                {
                    yield return UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(scene);
                }
            }

            _root = null;
        }

        [UnityTest]
        public IEnumerator PlayingTheScene_StartsThePlayFixture_AndBindsPlayerNpcsAndPot()
        {
            yield return OpenScene();

            Assert.That(_root.Startup.Name, Is.EqualTo(DevelopmentContent.CausalChainSceneName));
            Assert.That(_root.Session.Definition.Content, Is.EqualTo(CausalChainPlayContent.Version));
            Assert.That(_root.Simulation.Clock.Scale, Is.EqualTo(1.0));
            foreach (var id in new[] { Player, Sender, Recipient, Bystander, Pot })
            {
                Assert.That(_root.EntityPresentations.TryGetPresentation(id, out _), Is.True, $"{id} is not bound.");
            }

            var pot = PotView();
            Assert.That(UnityEngine.Vector3.Distance(pot.transform.position, new UnityEngine.Vector3(0, 5, 0)), Is.LessThan(0.01f));
            Assert.That(pot.GetComponent<UnityEngine.Rigidbody>().isKinematic, Is.True, "An armed pot waits on its ledge.");
            Assert.That(Hazard().Status, Is.EqualTo(FallingHazardStatus.Armed));
            AssertNpcViewsFollowTheWorld();

            var player = FindSingle<FirstPersonPlayerRig>();
            Assert.That(player.GetComponent<PlayerTelekinesis>().IsInitialized, Is.True);
            Assert.That(player.GetComponent<DebugSaveControls>().IsInitialized, Is.True);
            var overlay = player.GetComponent<DebugWorldOverlay>();
            Assert.That(overlay.IsInitialized, Is.True);
            Assert.That(overlay.Text, Does.Contain("Hazard 900401: Armed"));
            Assert.That(overlay.LoggedLines, Is.GreaterThan(0));

            // The scene's wall is the rule's occluder (ADR-600).
            var wall = UnityEngine.GameObject.Find("Witness_Wall");
            Assert.That(wall, Is.Not.Null);
            var bounds = wall.GetComponent<UnityEngine.Collider>().bounds;
            var occluder = CausalChainPlayContent.Wall;
            Assert.That(UnityEngine.Vector3.Distance(bounds.min, new UnityEngine.Vector3(occluder.Min.X, occluder.Min.Y, occluder.Min.Z)), Is.LessThan(0.01f));
            Assert.That(UnityEngine.Vector3.Distance(bounds.max, new UnityEngine.Vector3(occluder.Max.X, occluder.Max.Y, occluder.Max.Z)), Is.LessThan(0.01f));
        }

        [UnityTest]
        public IEnumerator TelekinesisDuringTheFall_FromTheSpawn_IsSeenByTheBystanderOnly_AndCreditsTheRescue()
        {
            yield return OpenScene();
            var player = FindSingle<PlayerTelekinesis>();
            player.enabled = false;
            var rig = FindSingle<FirstPersonPlayerRig>().transform;
            yield return RunUntil(29000);
            _root.Simulation.SetTimeScale(1);
            yield return WaitReal(() => Hazard().Status != FallingHazardStatus.Armed, 5);
            Assert.That(Hazard().Status, Is.Not.EqualTo(FallingHazardStatus.Armed));

            var pot = PotView();
            var feet = rig.position;
            var begin = _root.Telekinesis.Begin(Player, pot.Entity.Binding, UnityEngine.Vector3.Distance(UnityEngine.Camera.main.transform.position, pot.transform.position),
                new PastFuture.Domain.Spatial.WorldPosition(feet.x, feet.y, feet.z));
            Assert.That(begin.IsAccepted, Is.True, begin.ToString());
            yield return WaitReal(() => _root.Telekinesis.TryGetReceipt(begin.Id, out _), 5);
            Assert.That(_root.Telekinesis.TryGetReceipt(begin.Id, out var receipt) && receipt.IsCompleted, Is.True, receipt?.ToString());

            var aside = new UnityEngine.Vector3(3, 4, 0);
            var until = UnityEngine.Time.realtimeSinceStartup + 3f;
            while (UnityEngine.Time.realtimeSinceStartup < until && UnityEngine.Vector3.Distance(pot.transform.position, aside) > 0.2f)
            {
                pot.DriveTowards(aside);
                yield return new UnityEngine.WaitForFixedUpdate();
            }

            Assert.That(_root.Telekinesis.TryGetActive(Player, out var activation), Is.True);
            var end = _root.Telekinesis.End(Player, activation.Id, AbilityActivationEndReason.Released);
            yield return WaitReal(() => _root.Telekinesis.TryGetReceipt(end.Id, out _), 5);
            yield return WaitReal(() => Hazard().Status == FallingHazardStatus.Settled, 20);
            yield return null;

            Assert.That(Hazard().Status, Is.EqualTo(FallingHazardStatus.Settled), $"The pot is at {pot.transform.position}.");
            Assert.That(_root.World.Health.InjuryCount, Is.Zero, "The rescue really kept the pot off the sender.");
            var anomaly = _root.World.Perception.Stimuli.Single(s => s.Kind == PastFuture.Domain.Perception.StimulusKind.AnomalousMotion);
            Assert.That(anomaly.DuringFall, Is.True);
            var sawActor = _root.World.Perception.Witnesses.Where(w => w.SawActor).Select(w => w.Witness).ToArray();
            Assert.That(sawActor, Is.EqualTo(new[] { Bystander }), "Only the bystander sees the player behind the wall.");
            Assert.That(_root.World.NpcSocial.ForObserver(Bystander).TrustIn(Player), Is.EqualTo(55));
            Assert.That(_root.World.NpcSocial.ForObserver(Sender).TrustIn(Player), Is.EqualTo(50));
            Assert.That(PastFuture.Domain.Persistence.WorldSnapshot.Validate(_root.World), Is.Empty);
            var overlay = FindSingle<DebugWorldOverlay>();
            yield return null;
            Assert.That(overlay.Text, Does.Contain("Rescue seen by 900303: trust in 900001 55"));
        }

        [UnityTest]
        public IEnumerator WithoutIntervention_TheActualFallInjuresTheSender_AndTheAppointmentIsMissedWithoutHandoff()
        {
            yield return OpenScene();
            yield return RunUntil(25000);

            _root.Simulation.SetTimeScale(1);
            yield return WaitReal(() => _root.World.Health.InjuryCount > 0, 15);
            Assert.That(_root.World.Health.IsIncapacitated(Sender), Is.True, "The real fall did not injure the sender.");
            Assert.That(_root.World.Health.IsIncapacitated(Recipient), Is.False);
            Assert.That(_root.World.Health.GetInjuries().Single().Hazard, Is.EqualTo(Pot));

            yield return RunUntil(300000);
            Assert.That(_root.World.Care.GetCases().Single().Status, Is.EqualTo(CareStatus.Completed));
            Assert.That(Appointment().Status, Is.EqualTo(AppointmentStatus.Missed));
            Assert.That(Appointment().MessageId, Is.Zero);
            Assert.That(_root.World.Communication.ForObserver(Recipient).Messages, Is.Empty);
            Assert.That(_root.World.Health.InjuryCount, Is.EqualTo(1), "Later contacts with the fallen pot add no injury.");
            AssertNpcViewsFollowTheWorld();

            var overlay = FindSingle<DebugWorldOverlay>();
            yield return null;
            Assert.That(overlay.Text, Does.Contain(": Missed"));
            Assert.That(overlay.Text, Does.Contain("Trace nodes: "));
        }

        [UnityTest]
        public IEnumerator TelekinesisMovesThePotAside_TheSenderKeepsTheRoutine_AndHandsOverAtTheAppointment()
        {
            yield return OpenScene();
            yield return RunUntil(20000);
            _root.Simulation.SetTimeScale(1);

            // The test drives the item; the player's own driving (camera aim) is switched off.
            var player = FindSingle<PlayerTelekinesis>();
            player.enabled = false;
            var pot = PotView();
            var camera = UnityEngine.Camera.main.transform.position;
            var begin = _root.Telekinesis.Begin(Player, pot.Entity.Binding, UnityEngine.Vector3.Distance(camera, pot.transform.position));
            Assert.That(begin.IsAccepted, Is.True, begin.ToString());
            yield return WaitReal(() => _root.Telekinesis.TryGetReceipt(begin.Id, out _), 5);
            Assert.That(_root.Telekinesis.TryGetReceipt(begin.Id, out var receipt) && receipt.IsCompleted, Is.True, receipt?.ToString());

            var aside = new UnityEngine.Vector3(3, 5, -2);
            var until = UnityEngine.Time.realtimeSinceStartup + 3f;
            while (UnityEngine.Time.realtimeSinceStartup < until && UnityEngine.Vector3.Distance(pot.transform.position, aside) > 0.2f)
            {
                pot.DriveTowards(aside);
                yield return new UnityEngine.WaitForFixedUpdate();
            }

            Assert.That(UnityEngine.Vector3.Distance(pot.transform.position, aside), Is.LessThan(0.5f), $"The pot is at {pot.transform.position}.");
            Assert.That(_root.Telekinesis.TryGetActive(Player, out var activation), Is.True);
            var end = _root.Telekinesis.End(Player, activation.Id, AbilityActivationEndReason.Released);
            yield return WaitReal(() => _root.Telekinesis.TryGetReceipt(end.Id, out _), 5);
            Assert.That(_root.Simulation.Now.Milliseconds, Is.LessThan(CausalChainPlayContent.ReleaseAt.Milliseconds), "Moved before the release.");

            yield return WaitReal(() => Hazard().Status != FallingHazardStatus.Armed && pot.transform.position.y < 0.3f, 20);
            Assert.That(pot.transform.position.y, Is.LessThan(0.3f), "The released pot did not reach the ground.");
            Assert.That(_root.World.Health.InjuryCount, Is.Zero, "The pot fell where nobody was.");

            yield return RunUntil(130000);
            Assert.That(_root.World.Care.GetCases(), Is.Empty);
            Assert.That(Appointment().Status, Is.EqualTo(AppointmentStatus.Held));
            Assert.That(Appointment().ReadClaimId, Is.GreaterThan(0));
            Assert.That(_root.World.Communication.ForObserver(Recipient).Messages.Count, Is.EqualTo(1));
            AssertNpcViewsFollowTheWorld();
        }

        [UnityTest]
        public IEnumerator SaveDuringTheFall_LoadRestoresTheFallingPot_AndTheSenderIsInjuredOnce()
        {
            yield return OpenScene();
            yield return RunUntil(25000);
            _root.Simulation.SetTimeScale(1);
            yield return WaitReal(() => PotView().GetComponent<UnityEngine.Rigidbody>().linearVelocity.y < -2f, 15);
            Assert.That(_root.World.Health.InjuryCount, Is.Zero, "Saved before the contact.");

            var session = _root.Session;
            var generation = _root.Loop.ExecutionGeneration;
            Assert.That(_root.RequestSave(), Is.True);
            yield return WaitReal(() => _root.LastSave != null, 5);
            Assert.That(_root.LastSave.IsSaved, Is.True, _root.LastSave.ToString());
            yield return WaitReal(() => _root.World.Health.InjuryCount > 0, 15);
            Assert.That(_root.World.Health.InjuryCount, Is.EqualTo(1));

            var oldRig = FindSingle<FirstPersonPlayerRig>();
            Assert.That(_root.RequestLoad(), Is.True);
            yield return WaitReal(() => _root.Session != session, 5);
            yield return WaitReal(() => FindRigOrNull() != null && FindRigOrNull() != oldRig, 10);
            Assert.That(_root.Loop.ExecutionGeneration, Is.EqualTo(generation + 1), _root.LastLoad?.ToString());
            Assert.That(_root.Simulation.Clock.Scale, Is.EqualTo(1.0), "The loaded loop keeps its saved scale.");
            Assert.That(Hazard().Status, Is.Not.EqualTo(FallingHazardStatus.Armed));

            yield return WaitReal(() => _root.World.Health.InjuryCount > 0, 15);
            Assert.That(_root.World.Health.IsIncapacitated(Sender), Is.True, "The restored fall did not reach the sender.");
            yield return WaitReal(() => false, 1);
            Assert.That(_root.World.Health.InjuryCount, Is.EqualTo(1));
            Assert.That(_root.World.Care.GetCases().Count, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator DebugDeath_StartsLoop002_AndTheReloadedSceneResetsThePotAndNpcs()
        {
            yield return OpenScene();
            yield return RunUntil(25000);
            _root.Simulation.SetTimeScale(1);
            yield return WaitReal(() => _root.World.Health.InjuryCount > 0, 15);

            var oldRig = FindSingle<FirstPersonPlayerRig>();
            var kill = _root.LoopTermination.DebugKill(Player);
            Assert.That(kill.IsAccepted, Is.True, kill.ToString());
            yield return WaitReal(() => _root.Loop.Id.Sequence == 2, 5);
            yield return WaitReal(() => FindRigOrNull() != null && FindRigOrNull() != oldRig, 10);
            yield return null;

            Assert.That(_root.Loop.Id.Sequence, Is.EqualTo(2), _root.LastTransition?.ToString());
            Assert.That(_root.Simulation.Clock.Scale, Is.EqualTo(1.0));
            Assert.That(_root.World.Health.InjuryCount, Is.Zero);
            Assert.That(Hazard().Status, Is.EqualTo(FallingHazardStatus.Armed));
            var pot = PotView();
            Assert.That(UnityEngine.Vector3.Distance(pot.transform.position, new UnityEngine.Vector3(0, 5, 0)), Is.LessThan(0.01f));
            Assert.That(pot.GetComponent<UnityEngine.Rigidbody>().isKinematic, Is.True);
            AssertNpcViewsFollowTheWorld();
            Assert.That(FindSingle<DebugWorldOverlay>().Text, Does.Contain("Loop#002"));
        }

        [UnityTest]
        public IEnumerator F3_TogglesTheDevelopmentOverlay()
        {
            yield return OpenScene();
            var overlay = FindSingle<DebugWorldOverlay>();
            Assert.That(overlay.IsVisible, Is.True);

            PressAndRelease(_keyboard.f3Key);
            yield return null;
            Assert.That(overlay.IsVisible, Is.False);

            PressAndRelease(_keyboard.f3Key);
            yield return null;
            Assert.That(overlay.IsVisible, Is.True);
        }

        private IEnumerator OpenScene()
        {
            _keyboard = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                ScenePath,
                new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
            Assert.That(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name, Is.EqualTo(DevelopmentContent.CausalChainSceneName));

            // What Editor Play does in a scene without a bootstrapper (ADR-574); skipped by itself during test runs.
            var bootstrapper = EditorPlayBootstrap.EnsureBootstrapper(testRunActive: false);
            Assert.That(bootstrapper, Is.Not.Null);
            _root = bootstrapper.Root;
            Assert.That(_root, Is.Not.Null);
            yield return null;
            yield return null;
#else
            Assert.Ignore("The M3 scene is not in the build scene list; Editor only.");
            yield break;
#endif
        }

        /// <summary>Runs game time fast to <paramref name="milliseconds"/>; the caller sets the scale back if it needs it.</summary>
        private IEnumerator RunUntil(long milliseconds)
        {
            _root.Simulation.SetTimeScale(60);
            yield return WaitReal(() => _root.Simulation.Now.Milliseconds >= milliseconds, 30);
            Assert.That(_root.Simulation.Now.Milliseconds, Is.GreaterThanOrEqualTo(milliseconds), "Game time did not advance.");
            _root.Simulation.SetTimeScale(1);
        }

        /// <summary>Waits real time until <paramref name="done"/> or <paramref name="seconds"/>; the caller asserts.</summary>
        private static IEnumerator WaitReal(Func<bool> done, float seconds)
        {
            var until = UnityEngine.Time.realtimeSinceStartup + seconds;
            while (UnityEngine.Time.realtimeSinceStartup < until)
            {
                if (done())
                {
                    yield break;
                }

                yield return null;
            }
        }

        private FallingHazardState Hazard()
        {
            Assert.That(_root.World.FallingHazards.TryGet(Pot, out var state), Is.True);
            return state;
        }

        private AppointmentState Appointment()
        {
            Assert.That(_root.World.Appointments.TryGet(CausalChainPlayContent.AppointmentId, out var state), Is.True);
            return state;
        }

        private ItemView PotView()
        {
            Assert.That(_root.EntityPresentations.TryGetPresentation(Pot, out var presentation), Is.True);
            return ((EntityView)presentation).GetComponent<ItemView>();
        }

        private void AssertNpcViewsFollowTheWorld()
        {
            foreach (var id in new[] { Sender, Recipient, Bystander })
            {
                Assert.That(_root.EntityPresentations.TryGetPresentation(id, out var presentation), Is.True);
                var adapter = ((EntityView)presentation).GetComponent<NpcBodyAdapter>();
                adapter.Step();
                var logical = _root.World.Npcs.GetAll().Single(n => n.Actor == id).PositionAt(_root.Simulation.Now);
                var shown = adapter.GetComponent<UnityEngine.Rigidbody>().position;
                Assert.That(UnityEngine.Vector3.Distance(shown, new UnityEngine.Vector3(logical.X, logical.Y, logical.Z)), Is.LessThan(0.001f),
                    $"{id} is shown at {shown}, logically at {logical}.");
            }
        }

        private static T FindSingle<T>() where T : UnityEngine.Object
        {
            var found = UnityEngine.Object.FindObjectsByType<T>(UnityEngine.FindObjectsSortMode.None);
            Assert.That(found.Length, Is.EqualTo(1), typeof(T).Name);
            return found[0];
        }

        private static FirstPersonPlayerRig FindRigOrNull()
        {
            var rigs = UnityEngine.Object.FindObjectsByType<FirstPersonPlayerRig>(UnityEngine.FindObjectsSortMode.None);
            return rigs.Length == 1 ? rigs[0] : null;
        }
    }
}
