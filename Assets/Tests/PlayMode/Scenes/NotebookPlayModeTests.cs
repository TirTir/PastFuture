using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Content;
using PastFuture.Application.Items;
using PastFuture.Application.Knowledge;
using PastFuture.Bootstrap;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Presentation.Player;
using PastFuture.UnityAdapters.Entities;
using PastFuture.UnityAdapters.Items;
using PastFuture.UnityAdapters.Physics;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace PastFuture.Tests.PlayMode.Scenes
{
    // ADR-604: actual scene/input/physics/UI/save integration. UNITY_T011 is the defined notebook pause scope.
    public sealed class NotebookPlayModeTests : UnityEngine.InputSystem.InputTestFixture
    {
        private DevelopmentStartup _previous;
        private UnityEngine.InputSystem.Keyboard _keyboard;
        private UnityEngine.InputSystem.Mouse _mouse;
        private CompositionRoot _root;
        private GameBootstrapper _bootstrap;
        private UnityEngine.SimulationMode _physicsMode;
        private float _timeScale, _fixedDelta;
        private FirstPersonPlayerRig Rig => UnityEngine.Object.FindFirstObjectByType<FirstPersonPlayerRig>();
        private PlayerNotebookPanel Panel => Rig != null ? Rig.GetComponent<PlayerNotebookPanel>() : null;
        private VisualElement Ui => Rig.GetComponentInChildren<UIDocument>().rootVisualElement;
        [SetUp] public void Configure()
        {
            _previous = GameBootstrapper.BootstrapSceneStartupOverride;
            _keyboard = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
            _mouse = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
            _physicsMode = UnityEngine.Physics.simulationMode; _timeScale = UnityEngine.Time.timeScale; _fixedDelta = UnityEngine.Time.fixedDeltaTime;
        }
        [UnityTearDown] public IEnumerator Cleanup()
        {
            GameBootstrapper.BootstrapSceneStartupOverride = _previous;
            foreach (var b in UnityEngine.Object.FindObjectsByType<GameBootstrapper>(UnityEngine.FindObjectsSortMode.None)) UnityEngine.Object.Destroy(b.gameObject);
            yield return null;
            yield return Wait(() => UnityEngine.Object.FindObjectsByType<StreamingCleanup>(UnityEngine.FindObjectsSortMode.None).Length == 0);
            UnityEngine.Physics.simulationMode = _physicsMode; UnityEngine.Time.timeScale = _timeScale;
            UnityEngine.Time.fixedDeltaTime = _fixedDelta; UnityEngine.Time.captureDeltaTime = 0;
            var empty = SceneManager.GetSceneByName("NotebookTestsEmpty"); if (!empty.isLoaded) empty = SceneManager.CreateScene("NotebookTestsEmpty");
            SceneManager.SetActiveScene(empty);
            for (var i = SceneManager.sceneCount - 1; i >= 0; i--) { var s = SceneManager.GetSceneAt(i); if (s != empty && s.isLoaded) yield return SceneManager.UnloadSceneAsync(s); }
        }
        private IEnumerator Wait(Func<bool> ready, float seconds = 10)
        {
            var until = UnityEngine.Time.realtimeSinceStartupAsDouble + seconds;
            while (!ready() && UnityEngine.Time.realtimeSinceStartupAsDouble < until) yield return null;
            Assert.That(ready(), Is.True, "Timed out: notebook=" + _root?.Notebook.IsOpen + " error=" + _root?.Notebook.Error);
        }
        private IEnumerator Open(bool main = false, bool causal = false)
        {
            GameBootstrapper.BootstrapSceneStartupOverride = main ? null : DevelopmentContent.StartupFor(null);
            if (causal)
            {
#if UNITY_EDITOR
                yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/PastFuture/Scenes/Test/M3_CausalChain.unity", new LoadSceneParameters(LoadSceneMode.Single));
                EditorPlayBootstrap.EnsureBootstrapper(testRunActive: false);
#else
                Assert.Ignore("Editor fixture."); yield break;
#endif
            }
            else
            {
                yield return SceneManager.LoadSceneAsync("Bootstrap", LoadSceneMode.Single);
                if (!main)
                {
#if UNITY_EDITOR
                    yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/PastFuture/Scenes/Test/M1_TestRoom.unity", new LoadSceneParameters(LoadSceneMode.Single));
#endif
                }
            }
            _bootstrap = UnityEngine.Object.FindFirstObjectByType<GameBootstrapper>(); _root = _bootstrap.Root;
            yield return Wait(() => Rig != null && Panel != null && (!main || _bootstrap.Streaming.Ready));
            yield return null; yield return null;
            Assert.That(Ui.Q("player-hud"), Is.Not.Null); Assert.That(Panel.HudText, Does.Contain("Day 1 07:00"));
        }
        private IEnumerator OpenNotebook()
        { PressAndRelease(_keyboard.jKey); yield return Wait(() => Panel != null && Panel.IsOpen); yield return null; }
        private IEnumerator CloseNotebook()
        { PressAndRelease(_keyboard.escapeKey); yield return Wait(() => Panel != null && !Panel.IsOpen); yield return null; }
        private void Click(string name)
        {
            var button = Ui.Q<Button>(name); Assert.That(button, Is.Not.Null, name);
            button.Focus();
            using (var submit = NavigationSubmitEvent.GetPooled()) { submit.target = button; button.SendEvent(submit); }
        }
        private IEnumerator Draft(string body)
        { Click("tab-notes"); yield return Wait(() => Ui.Q<Button>("note-new") != null); Click("note-new"); Ui.Q<TextField>("note-title").value = "관찰 메모"; Ui.Q<TextField>("note-body").value = body; }
        private static string AllText(VisualElement root) => string.Join("\n", root.Query<Label>().ToList().Select(l => l.text));
        private ItemView View(EntityId id)
        { Assert.That(_root.EntityPresentations.TryGetPresentation(id, out var p), Is.True); return ((EntityView)p).GetComponent<ItemView>(); }
        private void Face(ItemView item, float offset = 1.2f)
        {
            var p = item.transform.position;
            var feet = new WorldPosition(p.x, 0.05f, p.z - offset);
            var eyeHeight = Rig.GetComponentInChildren<UnityEngine.Camera>().transform.position.y - Rig.transform.position.y;
            var pitch = UnityEngine.Mathf.Atan2(feet.Y + eyeHeight - p.y, offset) * UnityEngine.Mathf.Rad2Deg;
            Rig.RestoreWorldPose(PlayerPose.At(feet, 0, pitch));
        }

        [UnityTest] public IEnumerator UNITY_T011_ChoiceHoldAndNotebookPause_BlockGameplayButReleaseIndependently()
        {
            yield return Open(main: true); var rig = Rig;
            Assert.That(UnityEngine.Object.FindObjectsByType<PlayerNotebookPanel>(UnityEngine.FindObjectsSortMode.None).Length, Is.EqualTo(1));
            yield return OpenNotebook(); var pose = rig.CaptureWorldPose(); var revision = _root.World.Revision;
            var mode = _physicsMode;
            Press(_keyboard.wKey); Set(_mouse.delta, new UnityEngine.Vector2(200, -100));
            PressAndRelease(_keyboard.eKey); PressAndRelease(_keyboard.fKey); PressAndRelease(_keyboard.f9Key); PressAndRelease(_keyboard.f10Key);
            PressAndRelease(_keyboard.f5Key); PressAndRelease(_keyboard.f8Key);
            yield return new UnityEngine.WaitForSecondsRealtime(0.3f); Release(_keyboard.wKey);
            Assert.That(rig.CaptureWorldPose(), Is.EqualTo(pose)); Assert.That(_root.World.Revision, Is.EqualTo(revision));
            Assert.That(_root.Session.ActiveLoop.Id.Sequence, Is.EqualTo(1)); Assert.That(_root.World.Abilities.Selected.IsValid, Is.False);
            Assert.That(_root.Simulation.Clock.IsHeld, Is.True); Assert.That(_root.Simulation.Clock.IsPaused, Is.True);
            Assert.That(_root.Simulation.PendingCommandCount, Is.EqualTo(0));
            Assert.That(UnityEngine.Physics.simulationMode, Is.EqualTo(UnityEngine.SimulationMode.Script));
            Assert.That(_root.LastSave, Is.Null); Assert.That(_root.LastLoad, Is.Null);
            yield return CloseNotebook();
            Assert.That(_root.Simulation.Clock.IsPaused, Is.False); Assert.That(_root.Simulation.Clock.IsHeld, Is.True);
            Assert.That(_root.Simulation.Now, Is.EqualTo(GameTime.Start)); Assert.That(UnityEngine.Physics.simulationMode, Is.EqualTo(mode));
            Assert.That(Rig.IsInputCaptured, Is.True);
        }
        [UnityTest] public IEnumerator ActualTextFields_ApplyCancelAndUnappliedCloseChoices_ThenF5F8RestoresSavedNotes()
        {
            yield return Open(); yield return OpenNotebook(); yield return Draft("한글 메모\n둘째 줄");
            Assert.That(Panel.HasUnappliedDraft, Is.True); PressAndRelease(_keyboard.jKey);
            PressAndRelease(_keyboard.eKey); PressAndRelease(_keyboard.fKey); PressAndRelease(_keyboard.yKey); PressAndRelease(_keyboard.nKey);
            yield return null; Assert.That(Panel.IsOpen, Is.True, "Typing J must not close the focused editor.");
            Panel.RequestClose(); Assert.That(Ui.Q("note-close-choices").style.display.value, Is.EqualTo(DisplayStyle.Flex));
            Click("note-continue"); Assert.That(Panel.IsOpen, Is.True); Click("note-apply-close");
            yield return Wait(() => !Panel.IsOpen); yield return null;
            Assert.That(_root.Session.Journal.Entries.Single().Body, Is.EqualTo("한글 메모\n둘째 줄"));
            PressAndRelease(_keyboard.f5Key); yield return Wait(() => _root.LastSave?.IsSaved == true);
            yield return OpenNotebook(); Click("tab-notes"); yield return null; Click("note-edit");
            Ui.Q<TextField>("note-body").value = "취소할 초안"; Click("note-cancel");
            Assert.That(_root.Session.Journal.Entries.Single().Body, Is.EqualTo("한글 메모\n둘째 줄"));
            Click("note-edit"); Ui.Q<TextField>("note-body").value = "저장 이후 수정"; Click("note-apply");
            yield return CloseNotebook(); var session = _root.Session; PressAndRelease(_keyboard.f8Key);
            yield return Wait(() => _root.Session != session && Panel != null && !Panel.IsOpen);
            Assert.That(_root.LastLoad.Succeeded, Is.True); Assert.That(_root.Session.Journal.Entries.Single().Body, Is.EqualTo("한글 메모\n둘째 줄"));
        }
        [UnityTest] public IEnumerator F9_KeptSourceAppearsAsPastMemory_AndNotebookIsReboundToNewLoop()
        {
            yield return Open(main: true);
            var agent = _root.Loop.Knowledge.ForActor(_root.Loop.Protagonist);
            agent.Assert(new KnowledgeKey("Test.Notebook.Observation"), "첫 회차에 얻은 정보", KnowledgeTemporalScope.CurrentLoop, _root.Simulation.Now.Milliseconds);
            yield return null; yield return OpenNotebook();
            Assert.That(AllText(Ui), Does.Contain("첫 회차에 얻은 정보")); Click("information-note");
            Ui.Q<TextField>("note-body").value = "다음 회차에서 재확인"; Click("note-apply"); Assert.That(Panel.HasUnappliedDraft, Is.False, Panel.StatusText); yield return CloseNotebook();
            var oldLoop = _root.Loop; var oldRig = Rig; PressAndRelease(_keyboard.f9Key);
            yield return Wait(() => _root.Loop != oldLoop && Rig != null && Rig != oldRig && _bootstrap.Streaming.Ready);
            yield return null; yield return OpenNotebook();
            Assert.That(AllText(Ui), Does.Contain("이 회차에서 얻은 정보가 없습니다.")); Click("tab-past"); yield return null;
            Assert.That(AllText(Ui), Does.Contain("첫 회차에 얻은 정보"));
            Assert.That(AllText(Ui), Does.Contain("이전 회차의 기억 · 현재 회차 확인 아님"));
            Click("tab-notes"); yield return null; Assert.That(AllText(Ui), Does.Contain("다음 회차에서 재확인"));
            Assert.That(_root.Session.Journal.Entries.Single().Source.Loop.Sequence, Is.EqualTo(1));
        }
        [UnityTest] public IEnumerator FallingPot_StopsPoseVelocityClockAndObservations_ThenResumesActualFall()
        {
            yield return Open(causal: true);
            var seconds = (CausalChainPlayContent.ReleaseAt.Milliseconds - _root.Simulation.Now.Milliseconds) / 1000.0;
            _root.Simulation.Tick(Math.Max(0, seconds));
            var pot = View(CausalChainPlayContent.Pot); var body = pot.GetComponent<UnityEngine.Rigidbody>();
            yield return Wait(() => body.linearVelocity.y < -0.2f, 2); yield return OpenNotebook();
            var position = body.position; var velocity = body.linearVelocity; var rotation = body.rotation; var angular = body.angularVelocity;
            var now = _root.Simulation.Now; var revision = _root.World.Revision; var commands = _root.Simulation.LastIssuedCommandId;
            var sequence = _root.Simulation.ExecutionSequence;
            pot.GetComponent<FallingHazardAdapter>().Step();
            yield return new UnityEngine.WaitForSecondsRealtime(0.4f);
            Assert.That(body.position, Is.EqualTo(position)); Assert.That(body.rotation, Is.EqualTo(rotation));
            Assert.That(body.linearVelocity, Is.EqualTo(velocity)); Assert.That(body.angularVelocity, Is.EqualTo(angular));
            Assert.That(_root.Simulation.Now, Is.EqualTo(now)); Assert.That(_root.World.Revision, Is.EqualTo(revision));
            Assert.That(_root.Simulation.LastIssuedCommandId, Is.EqualTo(commands)); Assert.That(_root.Simulation.ExecutionSequence, Is.EqualTo(sequence));
            Assert.That(UnityEngine.Time.timeScale, Is.EqualTo(_timeScale)); Assert.That(UnityEngine.Time.fixedDeltaTime, Is.EqualTo(_fixedDelta));
            yield return CloseNotebook(); yield return Wait(() => body.position.y < position.y - 0.05f, 2);
            Assert.That(_root.Simulation.Now.Milliseconds - now.Milliseconds, Is.LessThan(2000), "Notebook elapsed real time must not become a catch-up budget.");
        }
        [UnityTest] public IEnumerator HeldCupAndActiveTelekinesis_PreserveMotionAndPossessionThroughPause()
        {
            yield return Open(); var cup = View(new EntityId(900201)); Face(cup); yield return null;
            PressAndRelease(_keyboard.eKey); yield return Wait(() => cup.IsShownHeld);
            var box = View(new EntityId(900202));
            var distance = UnityEngine.Vector3.Distance(Rig.GetComponentInChildren<UnityEngine.Camera>().transform.position, box.transform.position);
            var feet = Rig.transform.position;
            _root.Telekinesis.Begin(_root.Loop.Protagonist, box.Entity.Binding, distance, new WorldPosition(feet.x, feet.y, feet.z));
            yield return Wait(() => Rig.GetComponent<PlayerTelekinesis>().Controlled == box);
            yield return new UnityEngine.WaitForSecondsRealtime(0.1f); yield return OpenNotebook();
            var body = box.GetComponent<UnityEngine.Rigidbody>();
            // Probe: a known spin. Telekinesis drive damps angular velocity every FixedUpdate, so any drive during pause changes it.
            body.angularVelocity = new UnityEngine.Vector3(0f, 2f, 0f);
            var position = body.position; var velocity = body.linearVelocity; var spin = body.angularVelocity;
            var pose = Rig.CaptureWorldPose(); var cupPosition = cup.transform.position; var revision = _root.World.Revision;
            yield return Draft("멈춘 동안 적용"); Click("note-apply"); Press(_keyboard.wKey); yield return new UnityEngine.WaitForSecondsRealtime(0.3f); Release(_keyboard.wKey);
            Assert.That(body.position, Is.EqualTo(position)); Assert.That(body.linearVelocity, Is.EqualTo(velocity));
            Assert.That(body.angularVelocity, Is.EqualTo(spin), "No telekinesis drive may run while the notebook pauses physics.");
            Assert.That(cup.transform.position, Is.EqualTo(cupPosition)); Assert.That(Rig.CaptureWorldPose(), Is.EqualTo(pose));
            Assert.That(cup.IsShownHeld, Is.True); Assert.That(_root.World.Revision, Is.EqualTo(revision));
            Assert.That(_root.Telekinesis.TryGetActive(_root.Loop.Protagonist, out _), Is.True);
            Assert.That(_root.Session.Journal.Entries.Single().Body, Is.EqualTo("멈춘 동안 적용"));
            yield return CloseNotebook(); Assert.That(Rig.GetComponent<PlayerTelekinesis>().Controlled, Is.SameAs(box));
            Assert.That(cup.IsShownHeld, Is.True);
        }
        [UnityTest] public IEnumerator ExternalLoadWhileNotebookOpen_ReleasesPhysicsAndRejectsOldPanelRequests()
        {
            yield return Open(); PressAndRelease(_keyboard.f5Key); yield return Wait(() => _root.LastSave?.IsSaved == true);
            yield return OpenNotebook(); var workspace = _root.Notebook.Journal; var stale = workspace.Create("", "late");
            var session = _root.Session; _root.RequestLoad();
            yield return Wait(() => _root.Session != session && Panel != null && !Panel.IsOpen);
            Assert.That(_root.GameplayPause.IsPaused, Is.False); Assert.That(UnityEngine.Physics.simulationMode, Is.EqualTo(_physicsMode));
            Assert.That(workspace.Apply(stale).Outcome, Is.EqualTo(JournalEditOutcome.Stale));
            Assert.That(_root.Session.Journal.Entries.Count, Is.EqualTo(0));
        }
        [UnityTest] public IEnumerator NotebookClose_DoesNotReleaseStreamingBlockOrRecaptureAfterFocusLoss()
        {
            yield return Open(); yield return OpenNotebook(); Rig.SetStreamingInputBlocked(true);
            yield return CloseNotebook(); Assert.That(Rig.IsInputCaptured, Is.False);
            Assert.That(Rig.IsStreamingInputBlocked, Is.True); Rig.SetStreamingInputBlocked(false); yield return null;
            yield return OpenNotebook(); Rig.SendMessage("OnApplicationFocus", false); yield return CloseNotebook();
            Assert.That(Rig.IsInputCaptured, Is.False); Assert.That(_root.Simulation.Clock.PauseCount, Is.EqualTo(0));
        }
        [UnityTest] public IEnumerator ActualNotebook_DoesNotShowNpcsPrivateKnowledgeOrUnreadMessageBody()
        {
            yield return Open(causal: true); var player = _root.Loop.Knowledge.ForActor(_root.Loop.Protagonist);
            var sender = _root.Loop.Knowledge.ForActor(CausalChainPlayContent.Sender);
            var key = new KnowledgeKey("Test.Notebook.Secret"); sender.Assert(key, "SECRET-NOT-ACQUIRED", KnowledgeTemporalScope.CurrentLoop, _root.Simulation.Now.Milliseconds);
            player.Assert(key, "알려진 주장", KnowledgeTemporalScope.CurrentLoop, _root.Simulation.Now.Milliseconds);
            yield return null;
            sender.Send(_root.Loop.Protagonist, sender.Reader.GetClaims(key).Single(), GameDuration.FromSeconds(1));
            yield return null; _root.Simulation.Tick(2); yield return OpenNotebook();
            Assert.That(AllText(Ui), Does.Contain("알려진 주장")); Assert.That(AllText(Ui), Does.Not.Contain("SECRET-NOT-ACQUIRED"));
            Assert.That(AllText(Ui), Does.Contain("미검증")); Assert.That(AllText(Ui), Does.Not.Contain("RootId"));
            Assert.That(_root.Notebook.Journal.Current.Count, Is.EqualTo(1));
        }
    }
}
