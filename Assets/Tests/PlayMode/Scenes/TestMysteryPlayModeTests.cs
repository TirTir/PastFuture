using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Content;
using PastFuture.Application.Streaming;
using PastFuture.Bootstrap;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Presentation.Player;
using PastFuture.UnityAdapters.Entities;
using PastFuture.UnityAdapters.Items;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace PastFuture.Tests.PlayMode.Scenes
{
    // ADR-605: the test mystery in the actual slice (streamed NPC view, R reads the note, E talks). Direct play stays NotRun.
    public sealed class TestMysteryPlayModeTests : UnityEngine.InputSystem.InputTestFixture
    {
        private DevelopmentStartup _previous;
        private UnityEngine.InputSystem.Keyboard _keyboard;
        private CompositionRoot _root;
        private GameBootstrapper _bootstrap;
        private FirstPersonPlayerRig Rig => UnityEngine.Object.FindFirstObjectByType<FirstPersonPlayerRig>();
        private SliceStreamingHost Host => _bootstrap.Streaming;
        private static readonly EntityId Resident = TestMysteryContent.Resident;
        private static readonly EntityId Note = TestMysteryContent.Note;

        [SetUp] public void Configure()
        {
            _previous = GameBootstrapper.BootstrapSceneStartupOverride; GameBootstrapper.BootstrapSceneStartupOverride = null;
            _keyboard = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
        }

        [UnityTearDown] public IEnumerator Cleanup()
        {
            GameBootstrapper.BootstrapSceneStartupOverride = _previous;
            foreach (var b in UnityEngine.Object.FindObjectsByType<GameBootstrapper>(UnityEngine.FindObjectsSortMode.None)) UnityEngine.Object.Destroy(b.gameObject);
            yield return null;
            yield return Wait(() => UnityEngine.Object.FindObjectsByType<StreamingCleanup>(UnityEngine.FindObjectsSortMode.None).Length == 0, 10, false);
            var empty = SceneManager.GetSceneByName("MysteryTestsEmpty"); if (!empty.isLoaded) empty = SceneManager.CreateScene("MysteryTestsEmpty");
            SceneManager.SetActiveScene(empty);
            for (var i = SceneManager.sceneCount - 1; i >= 0; i--) { var s = SceneManager.GetSceneAt(i); if (s != empty && s.isLoaded) yield return SceneManager.UnloadSceneAsync(s); }
        }

        private IEnumerator Wait(Func<bool> done, float seconds = 10, bool assert = true)
        {
            var until = UnityEngine.Time.realtimeSinceStartup + seconds;
            while (!done() && UnityEngine.Time.realtimeSinceStartup < until) yield return null;
            if (assert) Assert.That(done(), Is.True, "Timed out. " + Host?.Error + " now=" + _root?.Simulation.Now
                + " player=" + (Rig != null ? Rig.transform.position.ToString() : "none") + " notice=" + Investigation?.LastNotice);
        }

        private PlayerInvestigation Investigation => Rig != null ? Rig.GetComponent<PlayerInvestigation>() : null;

        private IEnumerator OpenAndChoose()
        {
            yield return SceneManager.LoadSceneAsync("Bootstrap", LoadSceneMode.Single);
            _bootstrap = UnityEngine.Object.FindFirstObjectByType<GameBootstrapper>(); _root = _bootstrap.Root;
            yield return Wait(() => Host.Ready && Rig != null);
            _root.Loop.Abilities.Select(_root.Loop.Protagonist, new EntityId(109));
            yield return Wait(() => _root.Loop.Lifecycle == LoopLifecycleState.Running);
            yield return new UnityEngine.WaitForSeconds(1);
        }

        private IEnumerator WalkOut()
        {
            Rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(0.5f, 0.05f, -0.8f), 180));
            Press(_keyboard.wKey);
            yield return Wait(() => Rig.transform.position.z < -6, 15);
            Release(_keyboard.wKey);
            yield return Wait(() => Host.Policy.Get(SliceRegions.Lane).Status == RegionStatus.Active);
        }

        /// <summary>Stands at <paramref name="at"/> and looks straight at <paramref name="target"/>.</summary>
        private void LookAt(UnityEngine.Vector3 at, UnityEngine.Vector3 target)
        {
            Rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(at.x, at.y, at.z), 0));
            var eye = Rig.GetComponentInChildren<UnityEngine.Camera>().transform.position;
            var d = target - eye;
            var yaw = UnityEngine.Mathf.Repeat(UnityEngine.Mathf.Atan2(d.x, d.z) * UnityEngine.Mathf.Rad2Deg, 360f);
            var pitch = UnityEngine.Mathf.Clamp(-UnityEngine.Mathf.Atan2(d.y, new UnityEngine.Vector2(d.x, d.z).magnitude) * UnityEngine.Mathf.Rad2Deg, -85f, 85f);
            Rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(at.x, at.y, at.z), yaw, pitch));
        }

        private bool Knows(KnowledgeKey key) =>
            _root.Loop.Knowledge.ForActor(_root.Loop.Protagonist).Reader.GetAll().Any(v => v.Key == key);

        private bool TryGetView(EntityId id, out EntityView view)
        {
            view = null;
            if (!_root.EntityPresentations.TryGetPresentation(id, out var presentation)) return false;
            view = presentation as EntityView;
            return view != null;
        }

        // The lane borders the start room (preload 8 m, unload 16 m), so in this slice it never unloads while the player is in
        // it; a rebuild after F8 is what removes and recreates the views.
        [UnityTest] public IEnumerator Lane_ShowsTheResidentAndTheNote_AndAReloadReplacesTheirViewsOnce()
        {
            yield return OpenAndChoose();
            yield return WalkOut();
            yield return Wait(() => TryGetView(Resident, out _) && TryGetView(Note, out _));
            TryGetView(Resident, out var npc); TryGetView(Note, out var note);
            Assert.That(npc.name, Is.EqualTo("NPC_" + Resident.Value));
            Assert.That(note.name, Is.EqualTo("Document_" + Note.Value));
            Assert.That(note.GetComponent<ItemView>(), Is.Not.Null);
            var oldBinding = npc.Binding;
            _root.Loop.World.Npcs.TryGet(Resident, out var state);
            var logical = state.PositionAt(_root.Simulation.Now);
            Assert.That(UnityEngine.Vector3.Distance(npc.transform.position, new UnityEngine.Vector3(logical.X, logical.Y, logical.Z)), Is.LessThan(0.5f),
                "The view follows the one logical position.");

            var session = _root.Session; var rig = Rig;
            PressAndRelease(_keyboard.f5Key); yield return Wait(() => _root.LastSave != null && _root.LastSave.IsSaved);
            PressAndRelease(_keyboard.f8Key); yield return Wait(() => _root.Session != session && Host.Ready && Rig != null && Rig != rig);
            yield return Wait(() => TryGetView(Resident, out _));
            Assert.That(_root.EntityPresentations.IsCurrent(oldBinding), Is.False);
            Assert.That(UnityEngine.Object.FindObjectsByType<EntityView>(UnityEngine.FindObjectsSortMode.None).Count(v => v.name == "NPC_" + Resident.Value && v.IsBound),
                Is.EqualTo(1), "One NPC view after reloading.");
            Assert.That(_root.Loop.World.Npcs.TryGet(Resident, out _), Is.True);
        }

        [UnityTest] public IEnumerator R_ReadsTheAimedNote_AndE_TalksToTheResident_WithoutPickingAnythingUp()
        {
            yield return OpenAndChoose();
            yield return WalkOut();
            yield return Wait(() => TryGetView(Note, out _));
            TryGetView(Note, out var note);
            LookAt(new UnityEngine.Vector3(2.5f, 0.05f, -24.6f), note.transform.position);
            yield return null; yield return null;
            Assert.That(Investigation.TryGetReadTarget(out var item, out _, out var held) && item == Note && !held, Is.True);
            PressAndRelease(_keyboard.rKey);
            yield return Wait(() => Knows(TestMysteryContent.NoteKey));
            yield return Wait(() => Investigation.LastNotice != null && Investigation.LastNotice.Contains(TestMysteryContent.NoteText));
            Assert.That(_root.Loop.World.Items.GetHeldItems(_root.Loop.Protagonist), Is.Empty, "Reading never picks the note up.");

            // Speed the game clock (not Time.timeScale) to when the resident answers at home.
            _root.Simulation.SetTimeScale(300);
            yield return Wait(() => _root.Simulation.Now >= GameTime.At(1, 7, 32), 20);
            _root.Simulation.SetTimeScale(1);
            yield return Wait(() => TryGetView(Resident, out _));
            TryGetView(Resident, out var npc);
            LookAt(new UnityEngine.Vector3(0.3f, 0.05f, -31.8f), npc.transform.position + UnityEngine.Vector3.up);
            yield return null; yield return null;
            Assert.That(Investigation.ClaimsInteract, Is.True);
            PressAndRelease(_keyboard.eKey);
            yield return Wait(() => Knows(TestMysteryContent.TestimonyKey));
            Assert.That(_root.Loop.World.Items.GetHeldItems(_root.Loop.Protagonist), Is.Empty, "E on an NPC is a talk, not a pick-up.");
            var view = _root.Loop.Knowledge.ForActor(_root.Loop.Protagonist).Reader.GetAll().Single(v => v.Key == TestMysteryContent.TestimonyKey);
            Assert.That(view.Verification, Is.EqualTo(KnowledgeVerification.Reported));
        }
    }
}
