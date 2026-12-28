using System.Collections;
using System.Linq;
using PastFuture.Domain.Knowledge;
using UnityEngine.UIElements;
using NUnit.Framework;
using PastFuture.Application.Abilities;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Application.Prediction;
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
        private static readonly EntityId Clock = new EntityId(101);
        private static readonly EntityId Book = new EntityId(104);
        private static readonly EntityId PencilHolder = new EntityId(109);
        private static readonly UnityEngine.Vector3 PaperStand = new UnityEngine.Vector3(-0.15f, 0.05f, 0.7f);
        private static readonly UnityEngine.Vector3 PaperTop = new UnityEngine.Vector3(-0.15f, 0.77f, 1.45f);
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

            // Since ADR-618 all nine can be chosen; the monitor was the last one shown as not implemented.
            yield return StandAndLookAt(new UnityEngine.Vector3(0.15f, 0.05f, 0.7f), new UnityEngine.Vector3(0.15f, 1f, 1.74f));
            Assert.That(_selection.Target?.Id, Is.EqualTo(new AbilityId("AB_005")));
            Assert.That(_selection.IsTargetPlayable, Is.True);
            Assert.That(_panel.ShownText, Does.Contain("[E] 모니터 — 전자기기 제어"));
            Assert.That(_selection.LastReceipt, Is.Null, "Looking submits nothing.");
            Assert.That(_root.Loop.Lifecycle, Is.EqualTo(LoopLifecycleState.AwaitingAbilitySelection));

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

        // ADR-642: E_001~004 on the phone and in the travel notebook.
        [UnityTest]
        public IEnumerator PhoneAndNotebook_AreReadBeforeTheChoice_OneRecordPerPress_AndArePickedUpOnlyAfterwards()
        {
            yield return OpenThroughBootstrap();
            var phone = StartRoomRecordsContent.Phone;
            var panel = _rig.GetComponent<PlayerNotebookPanel>();
            var phoneStand = new UnityEngine.Vector3(-1.2f, 0.05f, 0.4f);
            yield return StandAndTurnTo(phoneStand, ItemViewOf(phone).transform.position);
            yield return WaitFrames(() => panel.HudText.Contains("[R] 휴대폰 보기 · 3년 전 사진 (1/3)"), 20);
            Assert.That(panel.HudText, Does.Contain("[R] 휴대폰 보기 · 3년 전 사진 (1/3)"));
            PressAndRelease(_keyboard.eKey);
            yield return new UnityEngine.WaitForSeconds(0.3f);
            Assert.That(Placement(phone), Is.EqualTo(ItemPlacement.InWorld), "E only chooses while the choice is open.");

            foreach (var text in new[] { StartRoomRecordsContent.PhotoText, StartRoomRecordsContent.ConversationText, StartRoomRecordsContent.MessageText, StartRoomRecordsContent.PhotoText })
            {
                PressAndRelease(_keyboard.rKey);
                yield return WaitSeconds(() => panel.HudText.Contains(text), 3);
                Assert.That(panel.HudText, Does.Contain(text));
                yield return null;
                yield return null;
                var page = NotebookUi.Q<Label>("hud-document").worldBound;
                var hint = NotebookUi.Q<Label>("hud-interaction").worldBound;
                Assert.That(page.height, Is.GreaterThan(0).And.LessThan(NotebookUi.worldBound.height));
                Assert.That(page.yMax, Is.LessThan(hint.yMin), "The page covers no hint.");
                Assert.That(page.yMin, Is.GreaterThan(0));
            }

            Assert.That(_root.Loop.Knowledge.ForActor(Protagonist).Reader.GetAll().Count, Is.EqualTo(3));
            Assert.That(_root.Simulation.Now, Is.EqualTo(LoopDefinition.StartTime));
            var travel = StartRoomRecordsContent.TravelNotebook;
            yield return StandAndTurnTo(new UnityEngine.Vector3(1.4f, 0.05f, 0.1f), ItemViewOf(travel).transform.position);
            yield return WaitFrames(() => panel.HudText.Contains("[R] 읽기"), 20);
            PressAndRelease(_keyboard.rKey);
            yield return WaitSeconds(() => panel.HudText.Contains(StartRoomRecordsContent.TravelText), 3);
            Assert.That(panel.HudText, Does.Contain("낡은 수첩\n" + StartRoomRecordsContent.TravelText));

            PressAndRelease(_keyboard.jKey);
            yield return WaitSeconds(() => panel.IsOpen, 5);
            yield return null;
            yield return null;
            Assert.That(panel.HudText, Does.Not.Contain(StartRoomRecordsContent.TravelText), "The notebook hides the page.");
            Assert.That(NotebookLabels("evidence-item").Length, Is.EqualTo(4));
            Assert.That(NotebookLabels("information-source").All(s => s.Contains("내가 남긴 기록") && !s.Contains("전달받음")), Is.True);
            PressAndRelease(_keyboard.escapeKey);
            yield return WaitSeconds(() => !panel.IsOpen && _rig.IsInputCaptured, 5);
            yield return null;

            yield return StandAndTurnTo(PencilHolderStand, PencilHolderTop);
            PressAndRelease(_keyboard.eKey);
            yield return WaitFrames(() => _root.Loop.Lifecycle == LoopLifecycleState.Running, 20);
            Assert.That(_root.World.Abilities.Selected, Is.EqualTo(TelekinesisAbility.Id));
            yield return StandAndTurnTo(phoneStand, ItemViewOf(phone).transform.position);
            PressAndRelease(_keyboard.eKey);
            yield return WaitSeconds(() => Placement(phone).Kind == ItemPlacementKind.HeldBy, 3);
            Assert.That(Placement(phone), Is.EqualTo(ItemPlacement.HeldBy(Protagonist)));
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

        [UnityTest]
        public IEnumerator PaperChoice_ShowsOneInitialForecast_ThenFUsesIt_WhileNotebookBlocksInput()
        {
            yield return ChoosePaper();
            var panel = _rig.GetComponent<PlayerPrecognition>();
            Assert.That(panel.IsShown, Is.True);
            Assert.That(panel.ShownText, Does.Contain("첫 예지"));
            Assert.That(panel.ShownText, Does.Contain("예측 속 관찰 · 실제 세계 미확인"));
            Assert.That(panel.ShownText, Does.Contain("보이는 단편이 없습니다. 안전하다는 뜻은 아닙니다."));
            Assert.That(_root.PrecognitionPreview.IsInitial, Is.True);
            Assert.That(PrecognitionUses(), Is.Zero);
            Assert.That(_rig.GetComponent<PlayerNotebookPanel>().HudText, Does.Contain("[F] 미래 예지"));
            Assert.That(_root.World.Abilities.InitialEffectOutcome, Is.EqualTo(InitialAbilityEffectOutcome.Applied));
            Assert.That(_root.PhysicalEffectApplier.AppliedCount, Is.Zero, "The paper does not request telekinesis.");

            PressAndRelease(_keyboard.fKey);
            yield return WaitSeconds(() => PrecognitionUses() == 1 && _root.PrecognitionPreview.Version == 2 && panel.LastReceipt != null, 5);
            Assert.That(panel.LastReceipt.IsCompleted, Is.True);
            Assert.That(_root.PrecognitionPreview.IsInitial, Is.False);
            PressAndRelease(_keyboard.jKey);
            yield return WaitSeconds(() => _root.Notebook.IsOpen, 5);
            yield return null;
            Assert.That(_root.Notebook.IsOpen, Is.True);
            Assert.That(panel.IsShown, Is.False);
            var time = _root.Simulation.Now;
            PressAndRelease(_keyboard.fKey);
            yield return new UnityEngine.WaitForSeconds(0.2f);
            Assert.That(PrecognitionUses(), Is.EqualTo(1));
            Assert.That(_root.Simulation.Now, Is.EqualTo(time));
            PressAndRelease(_keyboard.escapeKey);
            yield return WaitSeconds(() => !_root.Notebook.IsOpen && _rig.IsInputCaptured, 5);
            _root.Simulation.SetTimeScale(20);
            yield return new UnityEngine.WaitForSeconds(0.2f);
            Assert.That(panel.ShownText, Does.Contain("시간이나 상황이 달라졌습니다"));
            PressAndRelease(_keyboard.escapeKey);
            yield return null;
            yield return null;
            Assert.That(panel.IsShown, Is.False);
        }

        [UnityTest]
        public IEnumerator PaperUse_SaveLoadKeepsTheCountAndDiscardsThePreview_ThenDeathAllowsANewChoice()
        {
            yield return ChoosePaper();
            PressAndRelease(_keyboard.fKey);
            yield return WaitSeconds(() => PrecognitionUses() == 1 && _root.PrecognitionPreview.Version == 2, 5);
            PressAndRelease(_keyboard.f5Key);
            yield return WaitSeconds(() => _root.LastSave?.IsSaved == true, 5);
            Assert.That(_root.LastSave?.IsSaved, Is.True);
            PressAndRelease(_keyboard.fKey);
            yield return WaitSeconds(() => PrecognitionUses() == 2, 5);
            var oldPreview = _root.PrecognitionPreview;
            var oldRig = _rig;
            var generation = _root.Loop.ExecutionGeneration;
            PressAndRelease(_keyboard.f8Key);
            yield return WaitSeconds(() => _root.Loop.ExecutionGeneration > generation && FindRig() != null && FindRig() != oldRig, 10);
            yield return null;
            FindViews();
            yield return WaitSeconds(() => _rig.IsInputCaptured, 5);
            Assert.That(PrecognitionUses(), Is.EqualTo(1));
            Assert.That(_root.PrecognitionPreview.Version, Is.Zero);
            Assert.That(_root.Loop.Precognition.HasPending, Is.False);
            Assert.That(oldPreview.Result, Is.Null);
            Assert.That(_rig.GetComponent<PlayerPrecognition>().IsShown, Is.False);
            PressAndRelease(_keyboard.fKey);
            yield return WaitSeconds(() => PrecognitionUses() == 2 && _root.PrecognitionPreview.Version == 1, 5);
            Assert.That(_root.PrecognitionPreview.IsInitial, Is.False);
            oldRig = _rig;
            PressAndRelease(_keyboard.f9Key);
            yield return WaitSeconds(() => _root.Loop.Id.Sequence == 2 && FindRig() != null && FindRig() != oldRig, 10);
            yield return null;
            FindViews();
            yield return WaitSeconds(() => _rig.IsInputCaptured, 5);
            Assert.That(_root.Loop.Id.Sequence, Is.EqualTo(2));
            Assert.That(PrecognitionUses(), Is.Zero);
            yield return StandAndLookAt(PaperStand, PaperTop);
            PressAndRelease(_keyboard.eKey);
            yield return WaitSeconds(() => _root.PrecognitionPreview.Version == 1, 5);
            Assert.That(_root.PrecognitionPreview.IsInitial, Is.True);
            Assert.That(PrecognitionUses(), Is.Zero);
        }

        [UnityTest]
        public IEnumerator PaperForecast_ShowsOnlyTheNewFirstPersonSighting_WithoutLearningItInReality()
        {
            yield return ChoosePaper();
            var controller = _rig.GetComponent<UnityEngine.CharacterController>();
            controller.enabled = false; _rig.transform.position = new UnityEngine.Vector3(0, 0.05f, -10); controller.enabled = true;
            yield return null;
            yield return null;
            AdvanceLogicalTimeTo(PastFuture.Domain.Time.GameTime.At(1, 7, 2));
            PressAndRelease(_keyboard.fKey);
            yield return WaitSeconds(() => _root.PrecognitionPreview.Version == 2, 5);
            var panel = _rig.GetComponent<PlayerPrecognition>();
            Assert.That(_root.PrecognitionPreview.Result.Fragments.Count, Is.EqualTo(1));
            Assert.That(panel.ShownText, Does.Contain(TestMysteryContent.SightingText));
            Assert.That(panel.ShownText, Does.Contain("예측 속 관찰 · 실제 세계 미확인"));
            Assert.That(panel.ShownText, Does.Not.Contain(TestMysteryContent.NoteText));
            Assert.That(panel.ShownText, Does.Not.Contain(TestMysteryContent.TestimonyText));
            Assert.That(_root.Loop.Knowledge.ForActor(Protagonist).Reader.GetAll(), Is.Empty);
        }

        [UnityTest]
        public IEnumerator PaperForecast_AtTheDangerSpotShowsOwnDeath_WithoutForcingTheActualDeath()
        {
            yield return ChoosePaper();
            var controller = _rig.GetComponent<UnityEngine.CharacterController>();
            // The crosswalk (ADR-649). Its region is not loaded by this scene, so the test lays a floor.
            var floor = UnityEngine.GameObject.CreatePrimitive(UnityEngine.PrimitiveType.Cube);
            floor.transform.position = new UnityEngine.Vector3(-304, -0.5f, -63); floor.transform.localScale = new UnityEngine.Vector3(5, 1, 5);
            controller.enabled = false; _rig.transform.position = new UnityEngine.Vector3(-304, 0.05f, -63); controller.enabled = true;
            yield return null;
            yield return null;
            AdvanceLogicalTimeTo(PastFuture.Domain.Time.GameTime.At(2, 18, 55));
            PressAndRelease(_keyboard.fKey);
            yield return WaitSeconds(() => _root.PrecognitionPreview.Version == 2, 5);
            var panel = _rig.GetComponent<PlayerPrecognition>();
            Assert.That(panel.ShownText, Does.Contain("자신이 사망하는 단편"));
            Assert.That(panel.ShownText, Does.Not.Contain("EVT_010").And.Not.Contain("박진수").And.Not.Contain("자동차"));
            Assert.That(_root.World.Health.IsDead(Protagonist), Is.False);
            Assert.That(_root.Loop.Id.Sequence, Is.EqualTo(1));
            Assert.That(_root.Simulation.Now, Is.LessThan(PastFuture.Domain.Time.GameTime.At(2, 19, 0)));
        }

        [UnityTest]
        public IEnumerator PredictionNotebook_MemoAndHypothesisLinks_SurviveFileLoadAndTheNextLoop()
        {
            yield return SightingForecast();
            Assert.That(_rig.GetComponent<PlayerPrecognition>().ShownText, Does.Contain("노트의 예지 기록에 추가"));
            // A second actual use provides a distinct predictive source, even with the same public text.
            PressAndRelease(_keyboard.fKey);
            yield return WaitSeconds(() => _root.PrecognitionPreview.Version == 3, 5);
            yield return OpenPredictionNotebook();
            Assert.That(NotebookLabels("prediction-value"), Is.EqualTo(new[] { TestMysteryContent.SightingText, TestMysteryContent.SightingText }));
            Assert.That(NotebookLabels("prediction-scope").All(x => x.Contains("예측 · 미검증")), Is.True);
            ClickNotebook("prediction-memo");
            Assert.That(NotebookUi.Q<Label>("note-source").text, Does.Contain("예측 · 미검증 · 실제 세계 미확인"));
            NotebookUi.Q<TextField>("note-body").value = "예지에서 본 모습\n아직 확인 전";
            ClickNotebook("note-apply"); yield return null;
            ClickNotebook("prediction-delete");
            Assert.That(_rig.GetComponent<PlayerNotebookPanel>().StatusText, Does.Contain("연결된 메모나 가설"));
            ClickNotebook("tab-notes"); yield return null;
            ClickNotebook("hypothesis-new");
            var toggles = NotebookUi.Query<Toggle>("hypothesis-link-option").ToList();
            Assert.That(toggles.Count, Is.EqualTo(2)); foreach (var t in toggles) t.value = true;
            ClickNotebook("hypothesis-status-" + (int)HypothesisStatus.Supported);
            toggles = NotebookUi.Query<Toggle>("hypothesis-link-option").ToList();
            Assert.That(toggles.All(t => t.value), Is.True, "Changing judgement must preserve predictive source selection.");
            toggles[0].value = false; toggles[0].value = true;
            NotebookUi.Q<TextField>("note-body").value = "같은 단편을 두 번 보았다. 내 판단이다.";
            ClickNotebook("note-apply"); yield return null;
            Assert.That(_root.Session.Journal.Entries.Count, Is.EqualTo(2));
            Assert.That(_root.Session.Journal.Entries[1].Links.Count, Is.EqualTo(2));
            PressAndRelease(_keyboard.escapeKey);
            yield return WaitSeconds(() => !_rig.GetComponent<PlayerNotebookPanel>().IsOpen && _rig.IsInputCaptured, 5);
            PressAndRelease(_keyboard.f5Key); yield return WaitSeconds(() => _root.LastSave?.IsSaved == true, 5);
            var oldRig = _rig; var gen = _root.Loop.ExecutionGeneration;
            PressAndRelease(_keyboard.f8Key);
            yield return WaitSeconds(() => _root.Loop.ExecutionGeneration > gen && FindRig() != null && FindRig() != oldRig, 10);
            yield return null; FindViews(); yield return WaitSeconds(() => _rig.IsInputCaptured, 5);
            Assert.That(_root.PrecognitionPreview.Result, Is.Null);
            yield return OpenPredictionNotebook();
            Assert.That(NotebookLabels("prediction-scope").All(x => x.Contains("저장 이전 실행의 예지")), Is.True);
            Assert.That(_root.Session.Journal.Entries[0].Source.PredictionNoteId, Is.EqualTo(1));
            PressAndRelease(_keyboard.escapeKey);
            yield return WaitSeconds(() => !_rig.GetComponent<PlayerNotebookPanel>().IsOpen && _rig.IsInputCaptured, 5);
            oldRig = _rig; PressAndRelease(_keyboard.f9Key);
            yield return WaitSeconds(() => _root.Loop.Id.Sequence == 2 && FindRig() != null && FindRig() != oldRig, 10);
            yield return null; FindViews(); yield return WaitSeconds(() => _rig.IsInputCaptured, 5);
            yield return OpenPredictionNotebook();
            Assert.That(NotebookLabels("prediction-scope").All(x => x.Contains("이전 회차의 예지 · 현재 회차 확인 아님")), Is.True);
            ClickNotebook("tab-notes"); yield return null;
            Assert.That(NotebookLabels("hypothesis-link").All(x => x.Contains("이전 회차의 예지") && x.Contains("예측 · 미검증")), Is.True);
            Assert.That(NotebookLabels("hypothesis-link").Length, Is.EqualTo(2));
            ClickNotebook("tab-current"); yield return null;
            Assert.That(NotebookLabels("information-value"), Is.Empty);
            Assert.That(_root.Session.PredictionNotes.Notes.Count, Is.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator PredictionNotebook_DeleteUnreferencedRecord_ShowsEmptyAndKeepsActualKnowledgeEmpty()
        {
            yield return SightingForecast(); yield return OpenPredictionNotebook();
            Assert.That(NotebookLabels("prediction-fragment-source").Single(), Does.Contain("예측 대상"));
            ClickNotebook("prediction-delete"); yield return null;
            Assert.That(NotebookLabels("predictions-empty").Single(), Does.Contain("아직"));
            Assert.That(_root.Session.PredictionNotes.NextId, Is.EqualTo(2));
            Assert.That(_root.Session.PredictionNotes.Notes, Is.Empty);
            ClickNotebook("tab-current"); yield return null;
            Assert.That(NotebookLabels("information-value"), Is.Empty);
        }

        private VisualElement NotebookUi => _rig.GetComponentInChildren<UIDocument>().rootVisualElement;
        private string[] NotebookLabels(string name) => NotebookUi.Query<Label>(name).ToList().Select(l => l.text).ToArray();
        private void ClickNotebook(string name)
        {
            var button = NotebookUi.Q<Button>(name); Assert.That(button, Is.Not.Null, name); button.Focus();
            using var submit = NavigationSubmitEvent.GetPooled(); submit.target = button; button.SendEvent(submit);
        }
        private IEnumerator OpenPredictionNotebook()
        {
            PressAndRelease(_keyboard.jKey);
            yield return WaitSeconds(() => _rig.GetComponent<PlayerNotebookPanel>().IsOpen, 5); yield return null;
            ClickNotebook("tab-predictions"); yield return null;
        }
        private IEnumerator SightingForecast()
        {
            yield return ChoosePaper();
            var controller = _rig.GetComponent<UnityEngine.CharacterController>();
            controller.enabled = false; _rig.transform.position = new UnityEngine.Vector3(0, 0.05f, -10); controller.enabled = true;
            yield return null; yield return null;
            AdvanceLogicalTimeTo(PastFuture.Domain.Time.GameTime.At(1, 7, 2));
            PressAndRelease(_keyboard.fKey);
            yield return WaitSeconds(() => _root.PrecognitionPreview.Version == 2, 5);
        }

        [UnityTest]
        public IEnumerator FanChoice_ProducesOneInitialBreezeOnPaperAndCurtain_WithoutCountingAUse()
        {
            yield return ChooseFan();
            var wind = _root.Loop.Aerokinesis.Latest;
            Assert.That(wind.IsInitial, Is.True);
            Assert.That(wind.Status, Is.EqualTo(WindBurstStatus.Applied));
            Assert.That(wind.Targets.Select(t => t.Item.Value), Is.SupersetOf(new[] {107L,106L}));
            Assert.That(_root.World.Activations.GetUseCount(Protagonist, AerokinesisAbility.Id), Is.Zero);
            Assert.That(_rig.GetComponent<PlayerAerokinesis>().NoticeText, Does.Contain("첫 바람"));
            var count = _root.WindApplier.AppliedBurstCount;
            yield return new UnityEngine.WaitForSeconds(0.15f);
            Assert.That(_root.WindApplier.AppliedBurstCount, Is.EqualTo(count));
            PressAndRelease(_keyboard.jKey);
            yield return WaitSeconds(() => _rig.GetComponent<PlayerNotebookPanel>().IsOpen, 5);
            PressAndRelease(_keyboard.fKey);
            yield return null; yield return null;
            Assert.That(_root.World.Activations.GetUseCount(Protagonist, AerokinesisAbility.Id), Is.Zero);
            PressAndRelease(_keyboard.escapeKey);
            yield return WaitSeconds(() => _rig.IsInputCaptured && !_rig.GetComponent<PlayerNotebookPanel>().IsOpen, 5);
            var oldRig = _rig;
            PressAndRelease(_keyboard.f9Key);
            yield return WaitSeconds(() => _root.Loop.Id.Sequence == 2 && FindRig() != null && FindRig() != oldRig, 10);
            Assert.That(_root.World.Wind.Bursts, Is.Empty);
            Assert.That(_root.World.Activations.GetUseCount(Protagonist, AerokinesisAbility.Id), Is.Zero);
        }

        [UnityTest]
        public IEnumerator FanFKey_PushesARealBody_AndF8RestoresVelocityWithoutReplayingTheGust()
        {
            yield return ChooseFan();
            _rig.RestoreWorldPose(PastFuture.Domain.Player.PlayerPose.At(new PastFuture.Domain.Spatial.WorldPosition(0,0.05f,-0.6f)));
            yield return null;
            var paper = ItemViewOf(new EntityId(107));
            var body = paper.GetComponent<UnityEngine.Rigidbody>();
            var eye = _rig.GetComponentInChildren<UnityEngine.Camera>().transform;
            // A clear, above-table target. Test arrangement only; the body remains an ordinary Domain item.
            body.position = eye.position + eye.forward * 1.1f;
            body.linearVelocity = UnityEngine.Vector3.zero; body.angularVelocity = UnityEngine.Vector3.zero; body.useGravity = false;
            UnityEngine.Physics.SyncTransforms();
            PressAndRelease(_keyboard.fKey);
            yield return WaitSeconds(() => _root.World.Activations.GetUseCount(Protagonist, AerokinesisAbility.Id) == 1
                && _root.Loop.Aerokinesis.Latest.Status != WindBurstStatus.Requested, 5);
            Assert.That(_root.Loop.Aerokinesis.Latest.Targets.Select(t => t.Item.Value), Does.Contain(107L));
            Assert.That(UnityEngine.Vector3.Dot(body.linearVelocity, eye.forward), Is.GreaterThan(1));
            Assert.That(_rig.GetComponent<PlayerNotebookPanel>().HudText, Does.Contain("바람 조작"));
            PressAndRelease(_keyboard.f5Key); yield return WaitSeconds(() => _root.LastSave?.IsSaved == true, 5);
            Assert.That(_root.World.Items.TryGetSpatial(new EntityId(107), out var saved), Is.True);
            var velocity = saved.Pose.Velocity; var oldRig = _rig;
            PressAndRelease(_keyboard.f8Key);
            yield return WaitSeconds(() => FindRig() != null && FindRig() != oldRig, 10);
            yield return null; FindViews(); yield return WaitSeconds(() => _rig.IsInputCaptured, 5);
            Assert.That(_root.World.Activations.GetUseCount(Protagonist, AerokinesisAbility.Id), Is.EqualTo(1));
            Assert.That(_root.WindApplier.AppliedBurstCount, Is.Zero);
            Assert.That(_root.Loop.Aerokinesis.Pending, Is.Null);
            body = ItemViewOf(new EntityId(107)).GetComponent<UnityEngine.Rigidbody>();
            Assert.That(body.linearVelocity.x, Is.EqualTo(velocity.X).Within(0.15));
            Assert.That(body.linearVelocity.z, Is.EqualTo(velocity.Z).Within(0.15));
        }

        [UnityTest]
        public IEnumerator ClockChoice_StopsTheClockForAMoment_AndFDoesNothingUntilItEnds()
        {
            yield return ChooseClock();
            var view = _rig.GetComponent<PlayerTimeControl>();
            Assert.That(_root.Loop.TimeControl.Active.IsInitial, Is.True);
            yield return WaitSeconds(() => ItemViewOf(Clock).IsTimeStopped && view.LastNotice != null, 5);
            Assert.That(ItemViewOf(Clock).IsTimeStopped, Is.True);
            Assert.That(view.LastNotice, Does.Contain("첫 시간 이상"));
            Assert.That(_rig.GetComponent<PlayerNotebookPanel>().HudText, Does.Contain("시계 정지 중"));
            PressAndRelease(_keyboard.fKey);
            yield return new UnityEngine.WaitForSeconds(0.2f);
            Assert.That(_root.Loop.TimeControl.Active?.IsInitial, Is.True);
            Assert.That(TimeUses(), Is.Zero);

            _root.Simulation.Tick(20);
            yield return WaitSeconds(() => !ItemViewOf(Clock).IsTimeStopped, 5);
            Assert.That(ItemViewOf(Clock).IsTimeStopped, Is.False);
            yield return WaitSeconds(() => view.LastNotice.Contains("다시 흐릅니다"), 5);
            Assert.That(view.LastNotice, Does.Contain("다시 흐릅니다"));
            Assert.That(TimeUses(), Is.Zero);
        }

        [UnityTest]
        public IEnumerator ClockFKey_StopsTheBook_NotebookHoldsItsTime_FReleases_AndEPicksUpAStoppedOne()
        {
            yield return ChooseClock();
            _root.Simulation.Tick(20);
            yield return FaceForward();
            yield return StandAndLookAt(BookStand, BookTop);
            // The headline of the choice and the notices cover the hint for a few seconds.
            yield return WaitSeconds(() => _rig.GetComponent<PlayerNotebookPanel>().HudText.Contains("[F] 시간 정지"), 10);
            Assert.That(_rig.GetComponent<PlayerNotebookPanel>().HudText, Does.Contain("[F] 시간 정지"));
            PressAndRelease(_keyboard.fKey);
            yield return WaitSeconds(() => ItemViewOf(Book).IsTimeStopped && _root.Loop.TimeControl.Active.IsFrozen, 5);
            Assert.That(_root.Loop.TimeControl.Active?.Item, Is.EqualTo(Book));
            Assert.That(ItemViewOf(Book).IsTimeStopped, Is.True);
            Assert.That(TimeUses(), Is.EqualTo(1));
            Assert.That(_rig.GetComponent<PlayerNotebookPanel>().HudText, Does.Contain("정지 중 · [F] 해제"));

            PressAndRelease(_keyboard.jKey);
            yield return WaitSeconds(() => _rig.GetComponent<PlayerNotebookPanel>().IsOpen, 5);
            yield return null;
            var remaining = _root.Loop.TimeControl.Remaining;
            PressAndRelease(_keyboard.fKey);
            yield return new UnityEngine.WaitForSeconds(0.3f);
            Assert.That(_root.Loop.TimeControl.Remaining, Is.EqualTo(remaining));
            Assert.That(_root.Loop.TimeControl.Active, Is.Not.Null);
            PressAndRelease(_keyboard.escapeKey);
            yield return WaitSeconds(() => _rig.IsInputCaptured && !_rig.GetComponent<PlayerNotebookPanel>().IsOpen, 5);
            yield return null;

            PressAndRelease(_keyboard.fKey);
            yield return WaitSeconds(() => !ItemViewOf(Book).IsTimeStopped, 5);
            Assert.That(_root.Loop.TimeControl.Active, Is.Null);
            Assert.That(ItemViewOf(Book).GetComponent<UnityEngine.Rigidbody>().isKinematic, Is.False);

            PressAndRelease(_keyboard.fKey);
            yield return WaitSeconds(() => ItemViewOf(Book).IsTimeStopped, 5);
            Assert.That(TimeUses(), Is.EqualTo(2));
            PressAndRelease(_keyboard.eKey);
            yield return WaitSeconds(() => Placement(Book).Kind == ItemPlacementKind.HeldBy && ItemViewOf(Book).IsShownHeld, 5);
            Assert.That(Placement(Book), Is.EqualTo(ItemPlacement.HeldBy(Protagonist)));
            Assert.That(_root.Loop.TimeControl.Active, Is.Null);
            Assert.That(ItemViewOf(Book).IsTimeStopped, Is.False);
        }

        [UnityTest]
        public IEnumerator ClockStop_SurvivesF5F8InMidAir_AndF9StartsWithoutIt()
        {
            yield return ChooseClock();
            _root.Simulation.Tick(20);
            yield return FaceForward();
            var eye = _rig.GetComponentInChildren<UnityEngine.Camera>().transform;
            // Test arrangement only: the book starts to fall in front of the player.
            var body = ItemViewOf(Book).GetComponent<UnityEngine.Rigidbody>();
            body.position = eye.position + eye.forward * 1.1f;
            body.linearVelocity = new UnityEngine.Vector3(0f, 0.3f, 0f);
            UnityEngine.Physics.SyncTransforms();
            PressAndRelease(_keyboard.fKey);
            yield return WaitSeconds(() => _root.Loop.TimeControl.Active?.IsFrozen == true, 5);
            Assert.That(_root.Loop.TimeControl.Active?.Item, Is.EqualTo(Book));
            var frozen = _root.Loop.TimeControl.Active.Frozen;
            Assert.That(frozen.Position.Y, Is.GreaterThan(1f));

            PressAndRelease(_keyboard.f5Key);
            yield return WaitSeconds(() => _root.LastSave?.IsSaved == true, 5);
            Assert.That(_root.LastSave?.IsSaved, Is.True);
            var oldRig = _rig;
            PressAndRelease(_keyboard.f8Key);
            yield return WaitSeconds(() => FindRig() != null && FindRig() != oldRig, 10);
            yield return null;
            FindViews();
            yield return WaitSeconds(() => _rig.IsInputCaptured && ItemViewOf(Book).IsTimeStopped, 5);
            yield return new UnityEngine.WaitForSeconds(0.3f);
            Assert.That(_root.Loop.TimeControl.Active?.Frozen, Is.EqualTo(frozen));
            Assert.That(ItemViewOf(Book).IsTimeStopped, Is.True);
            Assert.That(ItemViewOf(Book).GetComponent<UnityEngine.Rigidbody>().position.y, Is.EqualTo(frozen.Position.Y).Within(0.001));
            Assert.That(TimeUses(), Is.EqualTo(1));

            PressAndRelease(_keyboard.fKey);
            yield return WaitSeconds(() => ItemViewOf(Book).GetComponent<UnityEngine.Rigidbody>().position.y < frozen.Position.Y - 0.2f, 5);
            Assert.That(ItemViewOf(Book).GetComponent<UnityEngine.Rigidbody>().position.y, Is.LessThan(frozen.Position.Y - 0.2f), "It falls on.");

            PressAndRelease(_keyboard.fKey);
            oldRig = _rig;
            PressAndRelease(_keyboard.f9Key);
            yield return WaitSeconds(() => _root.Loop.Id.Sequence == 2 && FindRig() != null && FindRig() != oldRig, 10);
            Assert.That(_root.Loop.Id.Sequence, Is.EqualTo(2));
            Assert.That(_root.World.TimeStops.Active, Is.Null);
            Assert.That(TimeUses(), Is.Zero);
            Assert.That(ItemViewOf(Book).IsTimeStopped, Is.False);
        }

        [UnityTest]
        public IEnumerator GlassesChoice_ShowsHiddenThingsForAMoment_WithoutCountingAUse()
        {
            yield return ChooseGlasses();
            var view = _rig.GetComponent<PlayerXRay>();
            Assert.That(_root.Loop.XRay.Active.IsInitial, Is.True);
            yield return WaitSeconds(() => view.LastNotice != null, 5);
            Assert.That(view.LastNotice, Does.Contain("첫 투시"));
            PressAndRelease(_keyboard.fKey);
            yield return new UnityEngine.WaitForSeconds(0.2f);
            Assert.That(_root.Loop.XRay.Active?.IsInitial, Is.True);

            AdvanceLogicalTimeTo(_root.Simulation.Now + XRayAbility.InitialDuration);
            yield return WaitSeconds(() => view.LastNotice.Contains("끝났습니다"), 5);
            Assert.That(view.LastNotice, Does.Contain("끝났습니다"));
            Assert.That(view.Outlined, Is.Empty);
            Assert.That(XRayUses(), Is.Zero);
        }

        /// <summary>Handover UNITY_T028 "AB_002 → 허용 정보만 표시": the silhouette behind the wall, and nothing in plain view.</summary>
        [UnityTest]
        public IEnumerator UNITY_T028_GlassesFKey_DrawsOnlyWhatTheThinWallHides_AndThePasserbyIsWitnessed()
        {
            yield return ChooseGlasses();
            AdvanceLogicalTimeTo(PastFuture.Domain.Time.GameTime.At(1, 7, 9));
            yield return FaceWall();
            var view = _rig.GetComponent<PlayerXRay>();
            var passerby = TestShopContent.Passerby;
            yield return WaitSeconds(() => _root.EntityPresentations.TryGetPresentation(passerby, out _), 10);
            Assert.That(_root.EntityPresentations.TryGetPresentation(passerby, out _), Is.True);
            Assert.That(view.Outlined, Is.Empty);
            Assert.That(_root.World.Investigation.Sightings.Count, Is.Zero);

            var camera = _rig.GetComponentInChildren<UnityEngine.Camera>();
            var target = new UnityEngine.RenderTexture(160, 90, 24);
            camera.targetTexture = target;
            try
            {
                for (var i = 0; i < 3; i++) yield return null;
                var point = camera.WorldToViewportPoint(new UnityEngine.Vector3(1.2f, 1f, -5f));
                var before = PixelAt(target, point);

                PressAndRelease(_keyboard.fKey);
                yield return WaitSeconds(() => view.Outlined.Contains(passerby), 5);
                Assert.That(view.Outlined, Has.Member(passerby));
                Assert.That(view.Outlined, Has.No.Member(Book), "In plain view from here.");
                for (var i = 0; i < 3; i++) yield return null;
                var during = PixelAt(target, point);
                Assert.That(during.r - before.r, Is.GreaterThan(0.05f), $"Nothing was drawn over the wall: {before} → {during}.");
                var shapes = _rig.GetComponentsInChildren<UnityEngine.MeshFilter>().Where(f => f.name == "XRaySilhouette").Select(f => f.sharedMesh).ToArray();
                Assert.That(shapes, Is.Not.Empty);
                Assert.That(shapes.All(s => s.colors32.Length == s.vertexCount), Is.True, "Without vertex colours the shader may draw nothing.");

                yield return WaitSeconds(() => _root.World.Investigation.Sightings.Count == 1, 5);
                Assert.That(_root.World.Investigation.Sightings.Single().Npc, Is.EqualTo(passerby));
                var known = _root.Loop.Knowledge.ForActor(Protagonist).Reader.GetAll();
                Assert.That(known.Select(k => k.Key), Is.EqualTo(new[] { TestMysteryContent.PasserbyKey }));

                PressAndRelease(_keyboard.fKey);
                yield return WaitSeconds(() => _root.Loop.XRay.Active == null && view.Outlined.Count == 0, 5);
                Assert.That(view.Outlined, Is.Empty);
                for (var i = 0; i < 3; i++) yield return null;
                Assert.That(PixelAt(target, point).r, Is.EqualTo(before.r).Within(0.02f));
                Assert.That(XRayUses(), Is.EqualTo(1));
            }
            finally
            {
                camera.targetTexture = null;
                target.Release();
                UnityEngine.Object.Destroy(target);
            }
        }

        [UnityTest]
        public IEnumerator GlassesSight_WaitsInTheNotebook_SurvivesF5F8_AndF9StartsWithoutIt()
        {
            yield return ChooseGlasses();
            AdvanceLogicalTimeTo(PastFuture.Domain.Time.GameTime.At(1, 7, 9));
            yield return FaceWall();
            PressAndRelease(_keyboard.fKey);
            yield return WaitSeconds(() => _root.Loop.XRay.Active != null, 5);
            Assert.That(_root.Loop.XRay.Active?.IsInitial, Is.False);
            yield return WaitSeconds(() => _rig.GetComponent<PlayerXRay>().Outlined.Contains(TestShopContent.Passerby), 10);
            Assert.That(_rig.GetComponent<PlayerXRay>().Outlined, Has.Member(TestShopContent.Passerby));

            PressAndRelease(_keyboard.jKey);
            yield return WaitSeconds(() => _rig.GetComponent<PlayerNotebookPanel>().IsOpen, 5);
            yield return null;
            var remaining = _root.Loop.XRay.Remaining;
            PressAndRelease(_keyboard.fKey);
            yield return new UnityEngine.WaitForSeconds(0.3f);
            Assert.That(_root.Loop.XRay.Remaining, Is.EqualTo(remaining));
            Assert.That(_rig.GetComponent<PlayerXRay>().Outlined, Is.Empty);
            PressAndRelease(_keyboard.escapeKey);
            yield return WaitSeconds(() => _rig.IsInputCaptured && !_rig.GetComponent<PlayerNotebookPanel>().IsOpen, 5);
            yield return null;

            PressAndRelease(_keyboard.f5Key);
            yield return WaitSeconds(() => _root.LastSave?.IsSaved == true, 5);
            Assert.That(_root.LastSave?.IsSaved, Is.True);
            var oldRig = _rig;
            PressAndRelease(_keyboard.f8Key);
            yield return WaitSeconds(() => FindRig() != null && FindRig() != oldRig, 10);
            yield return null;
            FindViews();
            yield return WaitSeconds(() => _rig.IsInputCaptured, 5);
            Assert.That(_root.Loop.XRay.Active?.IsInitial, Is.False);
            Assert.That(_root.Loop.XRay.Remaining.Milliseconds, Is.GreaterThan(0).And.LessThanOrEqualTo(remaining.Milliseconds));
            Assert.That(XRayUses(), Is.EqualTo(1));

            oldRig = _rig;
            PressAndRelease(_keyboard.f9Key);
            yield return WaitSeconds(() => _root.Loop.Id.Sequence == 2 && FindRig() != null && FindRig() != oldRig, 10);
            Assert.That(_root.Loop.Id.Sequence, Is.EqualTo(2));
            Assert.That(_root.World.XRay.Active, Is.Null);
            Assert.That(XRayUses(), Is.Zero);
        }

        private long XRayUses() => _root.World.Activations.GetUseCount(Protagonist, XRayAbility.Id);

        private static UnityEngine.Color PixelAt(UnityEngine.RenderTexture source, UnityEngine.Vector3 viewport)
        {
            var previous = UnityEngine.RenderTexture.active;
            UnityEngine.RenderTexture.active = source;
            var copy = new UnityEngine.Texture2D(source.width, source.height, UnityEngine.TextureFormat.RGBA32, false);
            copy.ReadPixels(new UnityEngine.Rect(0, 0, source.width, source.height), 0, 0);
            copy.Apply();
            UnityEngine.RenderTexture.active = previous;
            var color = copy.GetPixel((int)(viewport.x * source.width), (int)(viewport.y * source.height));
            UnityEngine.Object.Destroy(copy);
            return color;
        }

        private IEnumerator ChooseGlasses()
        {
            yield return OpenThroughBootstrap();
            _root.Simulation.SetTimeScale(1);
            // Beside the bed, facing west and down to the glasses on the nightstand, in front of the clock.
            var glasses = ItemViewOf(new EntityId(102)).transform.position;
            var eye = new UnityEngine.Vector3(-1.2f, 1.65f, glasses.z);
            var pitch = UnityEngine.Mathf.Atan2(eye.y - glasses.y, eye.x - glasses.x) * UnityEngine.Mathf.Rad2Deg;
            _rig.RestoreWorldPose(PastFuture.Domain.Player.PlayerPose.At(new PastFuture.Domain.Spatial.WorldPosition(-1.2f, 0.05f, glasses.z), 270f, pitch));
            yield return WaitSeconds(() => _selection.Target?.Id == XRayAbility.Id, 5);
            Assert.That(_selection.Target?.Id, Is.EqualTo(XRayAbility.Id));
            Assert.That(_selection.IsTargetPlayable, Is.True);
            PressAndRelease(_keyboard.eKey);
            yield return WaitSeconds(() => _root.Loop.Lifecycle == LoopLifecycleState.Running && _root.Loop.XRay.Active != null, 5);
            Assert.That(_root.World.Abilities.Selected, Is.EqualTo(XRayAbility.Id));
        }

        /// <summary>In the room at its south wall; the passerby waits 3.4 m away outside.</summary>
        private IEnumerator FaceWall()
        {
            _rig.RestoreWorldPose(PastFuture.Domain.Player.PlayerPose.At(new PastFuture.Domain.Spatial.WorldPosition(1.2f, 0.05f, -1.6f), 180f, 0f));
            yield return null;
            yield return null;
        }

        private long TimeUses() => _root.World.Activations.GetUseCount(Protagonist, TimeControlAbility.Id);

        private IEnumerator ChooseClock()
        {
            yield return OpenThroughBootstrap();
            _root.Simulation.SetTimeScale(1);
            // Beside the bed, facing west and down to the clock on the nightstand.
            _rig.RestoreWorldPose(PastFuture.Domain.Player.PlayerPose.At(
                new PastFuture.Domain.Spatial.WorldPosition(-1.2f, 0.05f, 0.5f), 270f, 45f));
            yield return WaitSeconds(() => _selection.Target?.Id == TimeControlAbility.Id, 5);
            Assert.That(_selection.Target?.Id, Is.EqualTo(TimeControlAbility.Id));
            Assert.That(_selection.IsTargetPlayable, Is.True);
            PressAndRelease(_keyboard.eKey);
            yield return WaitSeconds(() => _root.Loop.Lifecycle == LoopLifecycleState.Running && _root.Loop.TimeControl.Active != null, 5);
            Assert.That(_root.World.Abilities.Selected, Is.EqualTo(TimeControlAbility.Id));
        }

        private IEnumerator FaceForward()
        {
            _rig.RestoreWorldPose(PastFuture.Domain.Player.PlayerPose.At(new PastFuture.Domain.Spatial.WorldPosition(0f, 0.05f, -0.6f)));
            yield return null;
            yield return null;
        }

        private IEnumerator ChooseFan()
        {
            yield return OpenThroughBootstrap(); _root.Simulation.SetTimeScale(1);
            yield return StandAndLookAt(new UnityEngine.Vector3(1.3f,0.05f,0.65f), new UnityEngine.Vector3(1.3f,0.205f,1.5f));
            Assert.That(_selection.Target?.Id, Is.EqualTo(AerokinesisAbility.Id));
            Assert.That(_selection.IsTargetPlayable, Is.True); PressAndRelease(_keyboard.eKey);
            yield return WaitSeconds(() => _root.Loop.Aerokinesis.Latest != null && _root.Loop.Aerokinesis.Pending == null, 5);
            Assert.That(_root.World.Abilities.Selected, Is.EqualTo(AerokinesisAbility.Id));
        }

        private IEnumerator ChoosePaper()
        {
            yield return OpenThroughBootstrap();
            _root.Simulation.SetTimeScale(1);
            yield return StandAndLookAt(PaperStand, PaperTop);
            Assert.That(_selection.Target?.Id, Is.EqualTo(PrecognitionService.Id));
            Assert.That(_selection.IsTargetPlayable, Is.True);
            PressAndRelease(_keyboard.eKey);
            yield return WaitSeconds(() => _root.PrecognitionPreview.Version == 1 && _rig.GetComponent<PlayerPrecognition>().IsShown, 5);
            Assert.That(_root.World.Abilities.Selected, Is.EqualTo(PrecognitionService.Id));
            Assert.That(_root.PrecognitionPreview.Version, Is.EqualTo(1));
        }

        private long PrecognitionUses() => _root.World.Activations.GetUseCount(Protagonist, PrecognitionService.Id);

        private void AdvanceLogicalTimeTo(PastFuture.Domain.Time.GameTime target)
        {
            // Preserve every normal coordinator boundary; neither set clock time nor bypass scheduled events.
            for (var i = 0; _root.Simulation.Now < target && i < 3000; i++)
                _root.Simulation.Tick(System.Math.Min(60, (target - _root.Simulation.Now).Milliseconds / 1000.0));
            Assert.That(_root.Simulation.Now, Is.GreaterThanOrEqualTo(target));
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

        /// <summary>Stands at <paramref name="feet"/> and looks straight at a target in any direction.</summary>
        private IEnumerator StandAndTurnTo(UnityEngine.Vector3 feet, UnityEngine.Vector3 target)
        {
            var at = new PastFuture.Domain.Spatial.WorldPosition(feet.x, feet.y, feet.z);
            _rig.RestoreWorldPose(PastFuture.Domain.Player.PlayerPose.At(at, 0));
            var d = target - _rig.GetComponentInChildren<UnityEngine.Camera>().transform.position;
            var yaw = FirstPersonLookState.WrapYaw(UnityEngine.Mathf.Atan2(d.x, d.z) * UnityEngine.Mathf.Rad2Deg);
            var pitch = -UnityEngine.Mathf.Atan2(d.y, new UnityEngine.Vector2(d.x, d.z).magnitude) * UnityEngine.Mathf.Rad2Deg;
            _rig.RestoreWorldPose(PastFuture.Domain.Player.PlayerPose.At(at, yaw, pitch));
            yield return null;
            yield return null;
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
