using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Abilities;
using PastFuture.Application.Content;
using PastFuture.Application.Simulation;
using PastFuture.Application.Streaming;
using PastFuture.Bootstrap;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Commerce;
using PastFuture.Domain.Endings;
using PastFuture.Domain.Items;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Presentation.Player;
using PastFuture.UnityAdapters.Devices;
using PastFuture.UnityAdapters.Entities;
using PastFuture.UnityAdapters.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using EntityId = PastFuture.Domain.Entities.EntityId;
using Object = UnityEngine.Object;

namespace PastFuture.Tests.PlayMode.Scenes
{
    // ADR-608. Virtual keyboard and UI Toolkit events. Position the rig for aiming, walk through the actual
    // doorway, and speed up only the game clock. No edits to the world, knowledge, journal or save files.
    public sealed class VerticalSlicePlayModeTests : InputTestFixture
    {
        private static readonly EntityId Player = MainScenarioContent.Protagonist;
        private static readonly string[] Discoveries =
            { TestMysteryContent.NoteText, TestMysteryContent.SightingText, TestMysteryContent.TestimonyText };
        private DevelopmentStartup _previous;
        private Keyboard _keys;
        private GameBootstrapper _bootstrap;
        private CompositionRoot Root => _bootstrap.Root;
        private FirstPersonPlayerRig Rig => Object.FindFirstObjectByType<FirstPersonPlayerRig>();
        private PlayerNotebookPanel Panel => Rig.GetComponent<PlayerNotebookPanel>();
        private VisualElement Ui => Rig.GetComponentInChildren<UIDocument>().rootVisualElement;
        private bool Ready => _bootstrap.Streaming.Ready && Rig != null && Panel != null && Rig.IsInputCaptured;

        [SetUp]
        public void Configure()
        {
            _previous = GameBootstrapper.BootstrapSceneStartupOverride;
            GameBootstrapper.BootstrapSceneStartupOverride = null;
            _keys = InputSystem.AddDevice<Keyboard>();
        }

        [UnityTearDown]
        public IEnumerator CleanUp()
        {
            GameBootstrapper.BootstrapSceneStartupOverride = _previous;
            foreach (var boot in Object.FindObjectsByType<GameBootstrapper>(FindObjectsSortMode.None))
                Object.Destroy(boot.gameObject);
            yield return null;
            yield return Wait(() => Object.FindFirstObjectByType<StreamingCleanup>() == null, "streaming cleanup");
            var empty = SceneManager.GetSceneByName("SliceTestsEmpty");
            if (!empty.isLoaded) empty = SceneManager.CreateScene("SliceTestsEmpty");
            SceneManager.SetActiveScene(empty);
            for (var i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene != empty && scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
            }
        }

        private IEnumerator Wait(Func<bool> ready, string step, float seconds = 12)
        {
            var deadline = Time.realtimeSinceStartupAsDouble + seconds;
            while (!ready() && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            if (!ready()) Assert.Fail($"Timed out at {step}. " + (_bootstrap == null ? "" :
                $"{Root.Loop.Id} {Root.Simulation.Now} {_bootstrap.Streaming.Error} {Root.LastSave} {Root.LastLoad}"));
        }

        private IEnumerator StartMain()
        {
            yield return SceneManager.LoadSceneAsync("Bootstrap", LoadSceneMode.Single);
            _bootstrap = Object.FindFirstObjectByType<GameBootstrapper>();
            yield return Wait(() => Ready, "start room");
            Assert.That(Root.Session.Definition.Content, Is.EqualTo(MainScenarioContent.Version));
        }

        private IEnumerator Aim(float x, float z, EntityId id, float height = 0)
        {
            yield return Wait(() => Root.EntityPresentations.TryGetPresentation(id, out _), "bind " + id);
            Root.EntityPresentations.TryGetPresentation(id, out var view);
            // A fast game tick can finish a walk before NpcBodyAdapter's next physics step.
            var target = ((EntityView)view).transform;
            if (Root.World.Npcs.TryGet(id, out var npc))
            {
                var at = npc.PositionAt(Root.Simulation.Now);
                yield return Wait(() => Vector3.Distance(target.position, new Vector3(at.X, at.Y, at.Z)) < 0.01f,
                    "NPC arrival " + id);
            }
            var feet = new WorldPosition(x, 0.05f, z);
            Rig.RestoreWorldPose(PlayerPose.At(feet));
            var eye = Rig.GetComponentInChildren<Camera>().transform.position;
            var direction = target.position + height * Vector3.up - eye;
            var yaw = FirstPersonLookState.WrapYaw(Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg);
            var pitch = -Mathf.Atan2(direction.y, new Vector2(direction.x, direction.z).magnitude) * Mathf.Rad2Deg;
            Rig.RestoreWorldPose(PlayerPose.At(feet, yaw, pitch));
            yield return null;
            yield return null;
        }

        private IEnumerator Choose()
        {
            Assert.That(Root.Loop.Lifecycle, Is.EqualTo(LoopLifecycleState.AwaitingAbilitySelection));
            Assert.That(Root.Simulation.Now, Is.EqualTo(LoopDefinition.StartTime));
            yield return Aim(-0.55f, 0.7f, new EntityId(109));
            yield return Wait(() => Rig.GetComponent<PlayerAbilitySelection>().IsTargetPlayable, "aim at pencil holder");
            PressAndRelease(_keys.eKey);
            yield return Wait(() => Root.Loop.Lifecycle == LoopLifecycleState.Running
                && !Root.Simulation.Clock.IsHeld && Root.PhysicalEffectApplier.AppliedCount == 1, "choose and lift");
            Assert.That(Root.World.Abilities.Selected, Is.EqualTo(TelekinesisAbility.Id));
            Root.Simulation.SetTimeScale(1);
        }

        private IEnumerator WalkOut()
        {
            var rig = Rig;
            rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(0.5f, 0.05f, -0.8f), 180));
            Press(_keys.wKey);
            yield return Wait(() => rig.transform.position.z < -6, "walk out");
            Release(_keys.wKey);
            yield return Wait(() => _bootstrap.Streaming.Policy.Get(SliceRegions.Lane).Status == RegionStatus.Active,
                "activate lane");
            Assert.That(Rig, Is.SameAs(rig));
        }

        private IEnumerator Advance(GameTime target)
        {
            Root.Simulation.SetTimeScale(20000);
            yield return Wait(() => Root.Simulation.Now >= target, "reach " + target, 60);
            Root.Simulation.SetTimeScale(1);
        }

        private IEnumerator Work()
        {
            yield return Aim(-1.4f, -12.6f, TestShopContent.Keeper, 1);
            yield return Wait(() => Rig.GetComponent<PlayerCommerce>().ClaimsInteract, "aim at shopkeeper");
            PressAndRelease(_keys.eKey);
            yield return Wait(() => Root.Loop.Commerce.Work == WorkStatus.Working, "start work");
            Root.Simulation.SetTimeScale(600);
            yield return Wait(() => Root.Loop.Commerce.Work == WorkStatus.Paid, "get paid");
            Root.Simulation.SetTimeScale(1);
            yield return Wait(() => Panel.HudText.Contains("잔액 11,000원"), "wage HUD");
        }

        private IEnumerator Read()
        {
            yield return Aim(2.5f, -24.6f, TestMysteryContent.Note);
            var investigation = Rig.GetComponent<PlayerInvestigation>();
            Assert.That(investigation.TryGetReadTarget(out var item, out _, out _) && item == TestMysteryContent.Note, Is.True);
            PressAndRelease(_keys.rKey);
            yield return Wait(() => investigation.LastNotice?.Contains(TestMysteryContent.NoteText) == true, "read note");
        }

        private IEnumerator OpenNotebook()
        {
            PressAndRelease(_keys.jKey);
            yield return Wait(() => Panel.IsOpen, "open notebook");
            yield return null;
            Assert.That(Root.Simulation.Clock.IsPaused, Is.True);
        }

        private IEnumerator CloseNotebook()
        {
            PressAndRelease(_keys.escapeKey);
            yield return Wait(() => Ready && !Panel.IsOpen, "close notebook");
        }

        private void Click(string name)
        {
            var button = Ui.Q<Button>(name);
            Assert.That(button, Is.Not.Null, name);
            button.Focus();
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        private string[] Labels(string name) => Ui.Query<Label>(name).ToList().Select(l => l.text).ToArray();

        private IEnumerator Checkpoint()
        {
            var previous = Root.LastSave;
            var oldRig = Rig;
            var session = Root.Session;
            PressAndRelease(_keys.f5Key);
            yield return Wait(() => Root.LastSave != previous && Root.LastSave != null, "F5");
            Assert.That(Root.LastSave.IsSaved, Is.True, Root.LastSave.ToString());
            var generation = Root.LastSave.Commit.Generation;
            PressAndRelease(_keys.f8Key);
            yield return Wait(() => Root.Session != session && Ready && Rig != oldRig, "F8 rebuild");
            Assert.That(Root.LastLoad.Read.Generation, Is.EqualTo(generation));
            Assert.That(Root.Session.Id, Is.EqualTo(session.Id));
            Assert.That(Object.FindObjectsByType<FirstPersonPlayerRig>(FindObjectsSortMode.None).Length, Is.EqualTo(1));
        }

        private IEnumerator FastForward()
        {
            Root.FastForward.MaxScale = 1000000;
            PressAndRelease(_keys.f4Key);
            yield return Wait(() => Root.IsFastForwarding, "start F4");
            yield return Wait(() => !Root.IsFastForwarding, "stop F4", 120);
            Assert.That(Root.FastForward.LastStopReason, Does.StartWith("reached"));
            // At this test scale F4 can stop with time still queued behind the heartbeat limit.
            yield return Wait(() => Root.Simulation.Now >= DebugFastForward.StopAt, "commit Day 2 18:55", 120);
            Assert.That(Root.Simulation.Now < GameTime.At(2, 19, 0), Is.True);
            Assert.That(Root.World.Endings.Records, Is.Empty);
            Root.Simulation.SetTimeScale(300);
        }

        [UnityTest]
        public IEnumerator T_007_Reduced_ReadingAfterTheResidentLeft_NoUnseenSightingOrCurrentEvidenceAfterReset()
        {
            yield return StartMain();
            yield return OpenNotebook();
            Assert.That(Labels("information-value"), Is.Empty);
            Assert.That(Labels("evidence-item"), Is.Empty);
            Click("tab-endings");
            yield return null;
            Assert.That(Labels("ending-item"), Is.Empty);
            Assert.That(Labels("notebook-empty").Single(), Does.Contain("기록이 없습니다"));
            yield return CloseNotebook();

            yield return Choose();
            yield return Advance(GameTime.At(1, 7, 32));
            yield return WalkOut();
            yield return Read();
            yield return OpenNotebook();
            Assert.That(Labels("information-value"), Is.EqualTo(new[] { TestMysteryContent.NoteText }));
            Assert.That(Labels("evidence-item").Single(), Does.Contain("현재 소지하지 않음"));
            yield return CloseNotebook();

            var rig = Rig;
            PressAndRelease(_keys.f9Key);
            yield return Wait(() => Root.Loop.Id.Sequence == 2 && Ready && Rig != rig, "F9");
            yield return OpenNotebook();
            Assert.That(Labels("information-value"), Is.Empty);
            Assert.That(Labels("evidence-item").Single(), Does.Contain("현재 회차에서 확보하지 않음"));
            Click("tab-past");
            yield return null;
            Assert.That(Labels("information-value"), Is.EqualTo(new[] { TestMysteryContent.NoteText }));
            Assert.That(Labels("information-source").Single(), Does.Contain("현재 회차 확인 아님"));
            Click("tab-endings");
            yield return null;
            Assert.That(Labels("ending-item"), Is.Empty, "Debug death is not the test accident.");
            yield return CloseNotebook();
        }

        private IEnumerator ChooseBook()
        {
            yield return Aim(0.65f, 0.7f, new EntityId(104));
            yield return Wait(() => Rig.GetComponent<PlayerAbilitySelection>().IsTargetPlayable, "aim at book");
            PressAndRelease(_keys.eKey);
            yield return Wait(() => Root.Loop.Lifecycle == LoopLifecycleState.Running && !Root.Simulation.Clock.IsHeld, "choose the book");
            Assert.That(Root.World.Abilities.Selected, Is.EqualTo(MemoryReadingAbility.Id));
            Root.Simulation.SetTimeScale(1);
        }

        /// <summary>Handover UNITY_T030 "AB_004 → 허용 기억만 전달" (ADR-615).</summary>
        [UnityTest]
        public IEnumerator UNITY_T030_BookFKey_GivesOnlyTheResidentsOwnMemories_OneByOne_AndTheSaveKeepsThem()
        {
            yield return StartMain();
            yield return ChooseBook();
            var memory = Rig.GetComponent<PlayerMemoryReading>();
            yield return Wait(() => memory.LastNotice?.Contains(TestMysteryContent.BookMemoryText) == true, "old memory");
            Assert.That(Uses, Is.Zero);

            yield return WalkOut();
            PressAndRelease(_keys.fKey);
            yield return Wait(() => memory.LastNotice.Contains("사람이 없습니다"), "nobody aimed at");
            yield return Advance(GameTime.At(1, 7, 32));
            yield return Aim(0.3f, -29.8f, TestMysteryContent.Resident, 1);
            PressAndRelease(_keys.fKey);
            yield return Wait(() => memory.LastNotice.Contains("더 가까이"), "too far");
            Assert.That(Uses, Is.Zero);

            yield return Aim(0.3f, -31.8f, TestMysteryContent.Resident, 1);
            Assert.That(memory.CanReadTarget, Is.True);
            PressAndRelease(_keys.fKey);
            yield return Wait(() => memory.LastNotice.Contains(TestMysteryContent.HomeMemoryText), "newest memory");
            Assert.That(Uses, Is.EqualTo(1));
            yield return null;
            PressAndRelease(_keys.fKey);
            yield return Wait(() => memory.LastNotice.Contains(TestMysteryContent.BenchMemoryText), "older memory");
            yield return null;
            PressAndRelease(_keys.fKey);
            yield return Wait(() => memory.LastNotice.Contains("새로 떠오르는 기억이 없습니다"), "nothing left");
            Assert.That(Uses, Is.EqualTo(2));
            PressAndRelease(_keys.eKey);
            yield return Wait(() => Rig.GetComponent<PlayerInvestigation>().LastNotice == TestMysteryContent.TestimonyText, "talk");

            yield return Checkpoint();
            memory = Rig.GetComponent<PlayerMemoryReading>();
            yield return null;
            Assert.That(memory.LastNotice, Is.Null, "A loaded memory is not announced again.");
            Assert.That(Uses, Is.EqualTo(2));
            yield return OpenNotebook();
            // Walking down the lane also witnesses people; each item must keep its own kind of source.
            var sources = Labels("information-source");
            var memories = Labels("information-value").Where((_, i) => sources[i].Contains("타인의 기억 · 불완전할 수 있음"));
            Assert.That(memories, Is.EquivalentTo(new[] { TestMysteryContent.BookMemoryText, TestMysteryContent.HomeMemoryText, TestMysteryContent.BenchMemoryText }));
            var told = Labels("information-value").Where((_, i) => sources[i].Contains("전달받음"));
            Assert.That(told, Is.EqualTo(new[] { TestMysteryContent.TestimonyText }));
            PressAndRelease(_keys.fKey);
            yield return null;
            yield return CloseNotebook();
            Assert.That(memory.LastNotice, Is.Null, "F does nothing in the notebook.");

            var oldRig = Rig;
            PressAndRelease(_keys.f9Key);
            yield return Wait(() => Root.Loop.Id.Sequence == 2 && Ready && Rig != oldRig, "next loop", 20);
            Assert.That(Root.World.MemoryReads.Reads, Is.Empty);
            yield return OpenNotebook();
            Assert.That(Labels("information-value"), Is.Empty);
            Click("tab-past");
            yield return null;
            Assert.That(Labels("information-value"), Has.Member(TestMysteryContent.BenchMemoryText));
            yield return CloseNotebook();
        }

        private long Uses => Root.World.Activations.GetUseCount(Player, MemoryReadingAbility.Id);

        private IEnumerator ChooseMirror()
        {
            yield return Aim(1.2f, 0.6f, new EntityId(103));
            yield return Wait(() => Rig.GetComponent<PlayerAbilitySelection>().IsTargetPlayable, "aim at mirror");
            PressAndRelease(_keys.eKey);
            yield return Wait(() => Root.Loop.Lifecycle == LoopLifecycleState.Running && !Root.Simulation.Clock.IsHeld, "choose the mirror");
            Assert.That(Root.World.Abilities.Selected, Is.EqualTo(RetrocognitionAbility.Id));
            Root.Simulation.SetTimeScale(1);
        }

        private void Look(Vector3 from, Vector3 at)
        {
            var feet = new WorldPosition(from.x, from.y, from.z);
            Rig.RestoreWorldPose(PlayerPose.At(feet));
            var direction = at - Rig.GetComponentInChildren<Camera>().transform.position;
            var yaw = FirstPersonLookState.WrapYaw(Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg);
            var pitch = -Mathf.Atan2(direction.y, new Vector2(direction.x, direction.z).magnitude) * Mathf.Rad2Deg;
            Rig.RestoreWorldPose(PlayerPose.At(feet, yaw, pitch));
        }

        private static Color CentrePixel(RenderTexture source)
        {
            var previous = RenderTexture.active;
            RenderTexture.active = source;
            var copy = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
            copy.Apply();
            RenderTexture.active = previous;
            var color = copy.GetPixel(source.width / 2, source.height / 2);
            Object.Destroy(copy);
            return color;
        }

        private static float Difference(Color a, Color b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b);

        /// <summary>
        /// Waits until physics has caught up with the game clock: several frames can pass without one physics step, and until
        /// then the NPC body is where it was before a time jump and the repositioned rig is still landing.
        /// </summary>
        private IEnumerator Settle(EntityId npc)
        {
            yield return Wait(() => Root.EntityPresentations.TryGetPresentation(npc, out _), "bind " + npc);
            Root.EntityPresentations.TryGetPresentation(npc, out var view);
            var body = ((EntityView)view).transform;
            var camera = Rig.GetComponentInChildren<Camera>().transform;
            var deadline = Time.realtimeSinceStartupAsDouble + 12;
            for (var still = 0; still < 3;)
            {
                Assert.That(Time.realtimeSinceStartupAsDouble, Is.LessThan(deadline), "Physics did not settle.");
                var last = camera.position;
                yield return new WaitForFixedUpdate();
                yield return null;
                Root.World.Npcs.TryGet(npc, out var state);
                var at = state.PositionAt(Root.Simulation.Now);
                var arrived = Vector3.Distance(body.position, new Vector3(at.X, at.Y, at.Z)) < 0.01f;
                still = arrived && Vector3.Distance(camera.position, last) < 0.0001f ? still + 1 : 0;
            }
        }

        private static IEnumerator Frames(int count)
        {
            for (var i = 0; i < count; i++) yield return null;
        }

        private long PastUses => Root.World.Activations.GetUseCount(Player, RetrocognitionAbility.Id);

        /// <summary>Handover UNITY_T029 "AB_003 → 과거 변경 없음" (ADR-616).</summary>
        [UnityTest]
        public IEnumerator UNITY_T029_MirrorFKey_DrawsWhoStoodHere_WithoutChangingThePast_AndTheNotebookKeepsIt()
        {
            yield return StartMain();
            yield return ChooseMirror();
            var past = Rig.GetComponent<PlayerRetrocognition>();
            yield return Wait(() => past.LastNotice?.Contains("거울의 잔상") == true && past.Drawn.Count == 1, "own afterimage");
            Assert.That(past.Drawn.Single(), Is.EqualTo(Root.Loop.Definition.PlayerStart.Position));
            Assert.That(PastUses, Is.Zero);

            yield return WalkOut();
            yield return Advance(GameTime.At(1, 7, 15));
            Assert.That(past.Drawn, Is.Empty);
            var bench = TestMysteryContent.BenchSpot;
            var from = new Vector3(-0.5f, 0.05f, bench.Z);
            var body = new Vector3(bench.X, 1f, bench.Z);
            Look(from, body);
            yield return Frames(3);
            PressAndRelease(_keys.fKey);
            yield return Wait(() => past.LastNotice.Contains("새로 떠오르는 과거가 없습니다"), "the resident is still there");
            Assert.That(PastUses, Is.Zero);

            yield return Advance(GameTime.At(1, 7, 32));
            Look(from, body);
            yield return Settle(TestMysteryContent.Resident);
            Root.World.Npcs.TryGet(TestMysteryContent.Resident, out var resident);
            var camera = Rig.GetComponentInChildren<Camera>();
            var target = new RenderTexture(160, 90, 24);
            camera.targetTexture = target;
            try
            {
                yield return Frames(4);
                var before = CentrePixel(target);
                PressAndRelease(_keys.fKey);
                yield return Wait(() => past.LastNotice.Contains(TestMysteryContent.BenchAfterimageText) && past.Drawn.Count == 1, "afterimage");
                Assert.That(past.Drawn.Single(), Is.EqualTo(bench));
                yield return Frames(4);
                var during = CentrePixel(target);
                Assert.That(Difference(before, during), Is.GreaterThan(0.08f), $"Nothing was drawn: {before} → {during}.");
                var shape = GameObject.Find("Afterimage").GetComponent<MeshFilter>().sharedMesh;
                Assert.That(shape.colors32.Length, Is.EqualTo(shape.vertexCount), "Without vertex colours the shader may draw nothing.");
                Assert.That(PastUses, Is.EqualTo(1));
                Assert.That(Root.World.Npcs.TryGet(TestMysteryContent.Resident, out var after) && ReferenceEquals(after, resident), Is.True, "The resident is unchanged.");

                // A wall or anything in front hides the figure like a real person.
                var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.transform.position = new Vector3(bench.X - 0.8f, 1f, bench.Z);
                wall.transform.localScale = new Vector3(0.05f, 3f, 3f);
                yield return Frames(4);
                var covered = CentrePixel(target);
                Root.Simulation.SetTimeScale(1000);
                yield return Wait(() => past.Drawn.Count == 0, "afterimage fades");
                Root.Simulation.SetTimeScale(1);
                yield return Frames(4);
                Assert.That(Difference(covered, CentrePixel(target)), Is.LessThan(0.03f), "The figure showed through the wall.");
                Object.Destroy(wall);
                yield return Frames(4);
                Assert.That(Difference(before, CentrePixel(target)), Is.LessThan(0.03f), "The figure is gone.");
            }
            finally
            {
                camera.targetTexture = null;
                target.Release();
                Object.Destroy(target);
            }

            PressAndRelease(_keys.fKey);
            yield return Wait(() => past.LastNotice.Contains("새로 떠오르는 과거가 없습니다"), "nothing left");
            yield return OpenNotebook();
            var sources = Labels("information-source");
            var seen = Labels("information-value").Where((_, i) => sources[i].Contains("과거의 잔상 · 현재 목격 아님"));
            Assert.That(seen, Is.EqualTo(new[] { TestMysteryContent.BenchAfterimageText }));
            yield return CloseNotebook();
        }

        [UnityTest]
        public IEnumerator Afterimage_WaitsInTheNotebook_SurvivesF5F8_AndF9StartsWithoutIt()
        {
            yield return StartMain();
            yield return ChooseMirror();
            yield return WalkOut();
            yield return Advance(GameTime.At(1, 7, 32));
            var bench = TestMysteryContent.BenchSpot;
            Look(new Vector3(-0.5f, 0.05f, bench.Z), new Vector3(bench.X, 1f, bench.Z));
            yield return Frames(3);
            PressAndRelease(_keys.fKey);
            var past = Rig.GetComponent<PlayerRetrocognition>();
            yield return Wait(() => past.Drawn.Count == 1, "afterimage");
            var notices = past.NoticeSequence;
            yield return OpenNotebook();
            Assert.That(past.Drawn, Is.Empty, "Not drawn while paused.");
            PressAndRelease(_keys.fKey);
            yield return Frames(3);
            yield return CloseNotebook();
            yield return Wait(() => past.Drawn.Count == 1, "the afterimage continues");
            Assert.That(past.NoticeSequence, Is.EqualTo(notices), "F does nothing in the notebook.");

            yield return Checkpoint();
            past = Rig.GetComponent<PlayerRetrocognition>();
            yield return Wait(() => past.Drawn.Count == 1, "still visible after loading");
            Assert.That(past.LastNotice, Is.Null, "A loaded afterimage is not announced again.");
            Assert.That(PastUses, Is.EqualTo(1));

            var oldRig = Rig;
            PressAndRelease(_keys.f9Key);
            yield return Wait(() => Root.Loop.Id.Sequence == 2 && Ready && Rig != oldRig, "next loop", 20);
            yield return null;
            Assert.That(Rig.GetComponent<PlayerRetrocognition>().Drawn, Is.Empty);
            Assert.That(Root.World.Afterimages.Seen, Is.Empty);
            yield return OpenNotebook();
            Assert.That(Labels("information-value"), Is.Empty);
            Click("tab-past");
            yield return null;
            Assert.That(Labels("information-value"), Has.Member(TestMysteryContent.BenchAfterimageText));
            yield return CloseNotebook();
        }

        /// <summary>The curtain is chosen and its first moment is over.</summary>
        private IEnumerator ChooseCurtain()
        {
            yield return Aim(1.3f, -0.6f, new EntityId(106));
            yield return Wait(() => Rig.GetComponent<PlayerAbilitySelection>().IsTargetPlayable, "aim at curtain");
            PressAndRelease(_keys.eKey);
            yield return Wait(() => Root.Loop.Lifecycle == LoopLifecycleState.Running && !Root.Simulation.Clock.IsHeld, "choose the curtain");
            Root.Simulation.SetTimeScale(1);
            Assert.That(Root.World.Abilities.Selected, Is.EqualTo(InvisibilityAbility.Id));
            var invisibility = Rig.GetComponent<PlayerInvisibility>();
            yield return Wait(() => invisibility.LastNotice?.Contains("첫 투명화") == true && IsVeiled, "first invisibility");
            PressAndRelease(_keys.fKey);
            yield return Frames(3);
            Assert.That(Root.Loop.Invisibility.Active?.IsInitial, Is.True, "The first moment cannot be ended.");
            yield return Advance(GameTime.At(1, 7, 2));
            yield return Wait(() => invisibility.LastNotice.Contains("끝났습니다") && !IsVeiled, "visible again");
            Assert.That(HiddenUses, Is.Zero);
        }

        private bool IsVeiled => Ui.Q("invisibility-veil").style.display == DisplayStyle.Flex;

        private long HiddenUses => Root.World.Activations.GetUseCount(Player, InvisibilityAbility.Id);

        private bool Knows(KnowledgeKey key) => Root.Loop.Knowledge.ForActor(Player).Reader.GetClaims(key).Count > 0;

        /// <summary>Handover UNITY_T032 "AB_006 → 충돌/청각 유지" (ADR-617).</summary>
        [UnityTest]
        public IEnumerator UNITY_T032_CurtainFKey_HidesFromSight_ButStepsAreHeard_AndTheBodyStillCollides()
        {
            yield return StartMain();
            yield return ChooseCurtain();
            yield return WalkOut();
            yield return Advance(GameTime.At(1, 7, 13));
            var bench = TestMysteryContent.BenchSpot;
            var body = new Vector3(bench.X, 1f, bench.Z);

            Look(new Vector3(-0.5f, 0.05f, bench.Z), body);
            yield return Frames(5);
            Assert.That(Knows(TestMysteryContent.SightingKey), Is.True);
            Assert.That(Knows(TestMysteryContent.BenchPrivateKey), Is.False, "The resident sees the protagonist.");

            // Walking in from 4.5 m: the resident hears it within 3 m.
            Look(new Vector3(-0.5f, 0.05f, bench.Z - 4), new Vector3(-0.5f, 1f, bench.Z + 10));
            yield return Frames(3);
            PressAndRelease(_keys.fKey);
            yield return Wait(() => Root.Loop.Invisibility.Active?.IsInitial == false && IsVeiled, "invisible");
            Assert.That(Panel.HudText, Does.Contain("투명화 중"));
            Press(_keys.wKey);
            yield return Wait(() => Rig.transform.position.z > bench.Z - 1, "walk to the bench");
            Assert.That(Panel.HudText, Does.Contain("발소리가 나는 중"));
            Assert.That(Knows(TestMysteryContent.BenchPrivateKey), Is.False, "The resident hears the steps.");
            Release(_keys.wKey);
            var invisibility = Rig.GetComponent<PlayerInvisibility>();
            yield return Wait(() => invisibility.LastNotice.Contains(TestMysteryContent.BenchPrivateText), "private moment");
            Assert.That(Knows(TestMysteryContent.BenchPrivateKey), Is.True);
            yield return Frames(3);
            Assert.That(Panel.HudText, Does.Not.Contain("발소리가 나는 중"));

            // The body is still there: walking straight at the resident does not pass through.
            Look(new Vector3(bench.X - 1.8f, 0.05f, bench.Z), body);
            yield return Frames(3);
            var from = Rig.transform.position.x;
            Press(_keys.wKey);
            yield return new WaitForSeconds(1.2f);
            var reached = Rig.transform.position;
            Release(_keys.wKey);
            Assert.That(Root.Loop.Invisibility.Active, Is.Not.Null);
            Assert.That(reached.x, Is.GreaterThan(from + 0.4f), "It walked.");
            Assert.That(reached.x, Is.LessThan(bench.X - 0.5f), "It walked through the resident.");

            PressAndRelease(_keys.fKey);
            yield return Wait(() => Root.Loop.Invisibility.Active == null && !IsVeiled, "visible again");
            Assert.That(HiddenUses, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator Invisibility_WaitsInTheNotebook_SurvivesF5F8_AndF9StartsWithoutIt()
        {
            yield return StartMain();
            yield return ChooseCurtain();
            yield return WalkOut();
            yield return Advance(GameTime.At(1, 7, 13));
            var bench = TestMysteryContent.BenchSpot;
            Look(new Vector3(-0.5f, 0.05f, bench.Z), new Vector3(bench.X, 1f, bench.Z));
            yield return Frames(3);
            PressAndRelease(_keys.fKey);
            yield return Wait(() => Knows(TestMysteryContent.BenchPrivateKey), "private moment");
            yield return OpenNotebook();
            var sources = Labels("information-source");
            var seen = Labels("information-value").Select((value, i) => (value, source: sources[i])).Single(v => v.value == TestMysteryContent.BenchPrivateText);
            Assert.That(seen.source, Does.Contain("직접 관찰"));
            Assert.That(IsVeiled, Is.False);
            var remaining = Root.Loop.Invisibility.Remaining;
            PressAndRelease(_keys.fKey);
            yield return Frames(5);
            Assert.That(Root.Loop.Invisibility.Remaining, Is.EqualTo(remaining), "Paused, and F does nothing in the notebook.");
            yield return CloseNotebook();
            yield return Frames(3);
            Assert.That(Root.Loop.Invisibility.Active, Is.Not.Null);

            yield return Checkpoint();
            yield return Wait(() => IsVeiled, "still invisible after loading");
            Assert.That(Root.Loop.Invisibility.Remaining.Milliseconds, Is.GreaterThan(0).And.LessThanOrEqualTo(remaining.Milliseconds));
            yield return Frames(3);
            Assert.That(Rig.GetComponent<PlayerInvisibility>().LastNotice, Does.Not.Contain(TestMysteryContent.BenchPrivateText), "Not announced again.");
            Assert.That(HiddenUses, Is.EqualTo(1));

            var oldRig = Rig;
            PressAndRelease(_keys.f9Key);
            yield return Wait(() => Root.Loop.Id.Sequence == 2 && Ready && Rig != oldRig, "next loop", 20);
            yield return Frames(3);
            Assert.That(Root.World.Invisibility.Active, Is.Null);
            Assert.That(IsVeiled, Is.False);
            yield return OpenNotebook();
            Assert.That(Labels("information-value"), Is.Empty);
            Click("tab-past");
            yield return null;
            Assert.That(Labels("information-value"), Has.Member(TestMysteryContent.BenchPrivateText));
            yield return CloseNotebook();
        }

        private static DeviceView ViewOf(EntityId device) =>
            Object.FindObjectsByType<DeviceView>(FindObjectsSortMode.None).SingleOrDefault(v => v.GetComponent<EntityView>().EntityId == device);

        private static bool ShowsOn(EntityId device) => ViewOf(device)?.ShowsOn == true;

        private bool Holds(EntityId item) => Root.World.Items.TryGetPlacement(item, out var placement) && placement.Kind == ItemPlacementKind.HeldBy;

        private long DeviceUses => Root.World.Activations.GetUseCount(Player, TechnokinesisAbility.Id);

        private static Vector3 PlaceOf(EntityId device)
        {
            var p = TestDeviceContent.Create().Find(device).Position;
            return new Vector3(p.X, p.Y, p.Z);
        }

        /// <summary>The monitor is chosen and the room light has stopped flickering.</summary>
        private IEnumerator ChooseMonitor()
        {
            yield return Wait(() => ShowsOn(TestDeviceContent.RoomLight), "room light");
            yield return Aim(0.15f, 0.7f, new EntityId(105));
            yield return Wait(() => Rig.GetComponent<PlayerAbilitySelection>().IsTargetPlayable, "aim at monitor");
            PressAndRelease(_keys.eKey);
            yield return Wait(() => Root.Loop.Lifecycle == LoopLifecycleState.Running && !Root.Simulation.Clock.IsHeld, "choose the monitor");
            Root.Simulation.SetTimeScale(1);
            Assert.That(Root.World.Abilities.Selected, Is.EqualTo(TechnokinesisAbility.Id));
            yield return Wait(() => Rig.GetComponent<PlayerDevices>().LastNotice?.Contains("깜박입니다") == true && !ShowsOn(TestDeviceContent.RoomLight), "flicker");
            Assert.That(ViewOf(TestDeviceContent.RoomLight).GetComponentInChildren<Light>(true).enabled, Is.False);
            yield return Advance(GameTime.At(1, 7, 1));
            yield return Wait(() => ShowsOn(TestDeviceContent.RoomLight), "steady light");
            Assert.That(DeviceUses, Is.Zero);
        }

        /// <summary>Handover UNITY_T031 "AB_005 → 실제 Device 상태" (ADR-618).</summary>
        [UnityTest]
        public IEnumerator UNITY_T031_MonitorFKey_ChangesRealDevices_AndTheBreakerTakesTheirPower()
        {
            yield return StartMain();
            yield return ChooseMonitor();
            var devices = Rig.GetComponent<PlayerDevices>();
            Look(new Vector3(0, 0.05f, -0.8f), PlaceOf(TestDeviceContent.RoomLight));
            yield return Wait(() => Panel.HudText.Contains("[F] 조명 끄기"), "light hint");
            PressAndRelease(_keys.fKey);
            yield return Wait(() => !Root.Loop.Devices.IsOn(TestDeviceContent.RoomLight) && !ShowsOn(TestDeviceContent.RoomLight), "room light off");
            Assert.That(ViewOf(TestDeviceContent.RoomLight).GetComponentInChildren<Light>(true).enabled, Is.False);
            Assert.That(DeviceUses, Is.EqualTo(1));

            yield return WalkOut();
            yield return Advance(GameTime.At(1, 7, 13));
            yield return Wait(() => ShowsOn(TestDeviceContent.Camera) && ShowsOn(TestDeviceContent.LaneLight), "lane devices");
            Look(new Vector3(0, 0.05f, -16f), PlaceOf(TestDeviceContent.Camera));
            yield return Frames(3);
            PressAndRelease(_keys.fKey);
            yield return Wait(() => devices.LastNotice.Contains(TestDeviceContent.BenchRecordText), "camera recording");
            Assert.That(devices.LastNotice, Does.Contain("07:11"));
            Assert.That(Knows(TestDeviceContent.BenchRecordKey), Is.True);
            Assert.That(DeviceUses, Is.EqualTo(2));

            // With the note in hand, E on the breaker must not drop it.
            yield return Aim(2.5f, -24.6f, TestMysteryContent.Note);
            PressAndRelease(_keys.eKey);
            yield return Wait(() => Holds(TestMysteryContent.Note), "pick up the note");
            var breakerSpot = new Vector3(-1.2f, 0.05f, -20f);
            Look(breakerSpot, PlaceOf(TestDeviceContent.Breaker));
            yield return Frames(3);
            Assert.That(devices.ClaimsInteract, Is.True);
            PressAndRelease(_keys.eKey);
            yield return Wait(() => !ShowsOn(TestDeviceContent.Breaker) && !ShowsOn(TestDeviceContent.LaneLight) && !ShowsOn(TestDeviceContent.Camera), "power off");
            Assert.That(Holds(TestMysteryContent.Note), Is.True, "E moved the breaker only.");
            Look(breakerSpot, PlaceOf(TestDeviceContent.LaneLight));
            yield return Frames(3);
            PressAndRelease(_keys.fKey);
            yield return Wait(() => devices.LastNotice.Contains("전원이 끊겨"), "no power");
            Assert.That(DeviceUses, Is.EqualTo(2));

            Look(breakerSpot, PlaceOf(TestDeviceContent.Breaker));
            yield return Frames(3);
            PressAndRelease(_keys.eKey);
            yield return Wait(() => ShowsOn(TestDeviceContent.Breaker) && ShowsOn(TestDeviceContent.LaneLight) && ShowsOn(TestDeviceContent.Camera), "power on");
            Assert.That(ShowsOn(TestDeviceContent.RoomLight), Is.False, "The room light is on another supply.");
        }

        [UnityTest]
        public IEnumerator DeviceRecord_WaitsInTheNotebook_SurvivesF5F8_AndF9StartsWithEveryDeviceOn()
        {
            yield return StartMain();
            yield return ChooseMonitor();
            yield return WalkOut();
            yield return Advance(GameTime.At(1, 7, 13));
            Look(new Vector3(0, 0.05f, -16f), PlaceOf(TestDeviceContent.Camera));
            yield return Frames(3);
            PressAndRelease(_keys.fKey);
            yield return Wait(() => Knows(TestDeviceContent.BenchRecordKey), "camera recording");
            yield return OpenNotebook();
            var sources = Labels("information-source");
            var record = Labels("information-value").Select((value, i) => (value, source: sources[i])).Single(v => v.value == TestDeviceContent.BenchRecordText);
            Assert.That(record.source, Does.Contain("CCTV 기록 · 직접 목격 아님"));
            PressAndRelease(_keys.fKey);
            yield return Frames(5);
            Assert.That(DeviceUses, Is.EqualTo(1), "F does nothing in the notebook.");
            yield return CloseNotebook();
            Look(new Vector3(-1.2f, 0.05f, -20f), PlaceOf(TestDeviceContent.Breaker));
            yield return Frames(3);
            PressAndRelease(_keys.eKey);
            yield return Wait(() => !ShowsOn(TestDeviceContent.LaneLight), "power off");

            yield return Checkpoint();
            yield return Wait(() => ViewOf(TestDeviceContent.LaneLight) != null, "lane devices after loading");
            yield return Frames(3);
            Assert.That((ShowsOn(TestDeviceContent.Breaker), ShowsOn(TestDeviceContent.LaneLight), ShowsOn(TestDeviceContent.Camera)), Is.EqualTo((false, false, false)));
            Assert.That(Rig.GetComponent<PlayerDevices>().LastNotice, Is.Null, "Not announced again.");
            Assert.That(DeviceUses, Is.EqualTo(1));

            var oldRig = Rig;
            PressAndRelease(_keys.f9Key);
            yield return Wait(() => Root.Loop.Id.Sequence == 2 && Ready && Rig != oldRig, "next loop", 20);
            yield return Wait(() => ShowsOn(TestDeviceContent.RoomLight), "room light of the next loop");
            Assert.That(Root.World.Devices.Devices.All(d => d.IsOn && d.Switches == 0), Is.True);
            yield return OpenNotebook();
            Assert.That(Labels("information-value"), Is.Empty);
            Click("tab-past");
            yield return null;
            Assert.That(Labels("information-value"), Has.Member(TestDeviceContent.BenchRecordText));
            yield return CloseNotebook();
        }

        private bool IsShown(EntityId item) => Object.FindObjectsByType<PastFuture.UnityAdapters.Items.ItemView>(FindObjectsSortMode.None).Any(v => v.Entity.EntityId == item);

        private bool WasSubmitted(EntityId item) => Root.World.Items.TryGetPlacement(item, out var placement)
            && placement.Equals(ItemPlacement.SubmittedTo(TestMysteryContent.Investigator));

        private IEnumerator Take(float x, float z, EntityId item)
        {
            yield return Aim(x, z, item);
            PressAndRelease(_keys.eKey);
            yield return Wait(() => Holds(item), "pick up " + item);
        }

        /// <summary>E at the investigator; the HUD first says what it will do.</summary>
        private IEnumerator AskInvestigator(string hint, string answer)
        {
            var investigation = Rig.GetComponent<PlayerInvestigation>();
            var before = investigation.NoticeSequence;
            yield return Aim(-1f, -4.5f, TestMysteryContent.Investigator, 1);
            yield return Wait(() => Panel.HudText.Contains(hint), "hint " + hint);
            PressAndRelease(_keys.eKey);
            yield return Wait(() => investigation.NoticeSequence > before, "answer");
            Assert.That(investigation.LastNotice, Does.Contain(answer));
            yield return Wait(() => Panel.HudText.Contains(answer), "answer on the HUD");
            yield return Wait(() => !Panel.HudText.Contains(answer), "answer is gone");
        }

        private IEnumerator HearTheResident()
        {
            yield return Advance(GameTime.At(1, 7, 32));
            yield return Aim(0.3f, -31.8f, TestMysteryContent.Resident, 1);
            PressAndRelease(_keys.eKey);
            yield return Wait(() => Knows(TestMysteryContent.TestimonyKey), "testimony");
        }

        /// <summary>Handover T_009, reduced to the test case (ADR-619): real keys, real items, the ability is never used.</summary>
        [UnityTest]
        public IEnumerator T_009_Reduced_EKey_HandsTheRealDocumentsOver_AndTheInvestigatorJudgesThem()
        {
            yield return StartMain();
            yield return Choose();
            yield return WalkOut();
            yield return AskInvestigator("[E] 판단 묻기", "먼저 듣고 와서");
            yield return HearTheResident();
            yield return AskInvestigator("[E] 들은 증언 알리기", "근거 부족");

            yield return Take(2.5f, -24.6f, TestMysteryContent.Note);
            yield return AskInvestigator("[E] 자료 제출 · " + TestMysteryContent.NoteName, "근거 부족");
            Assert.That(WasSubmitted(TestMysteryContent.Note), Is.True, "Handed over, not dropped.");
            yield return Wait(() => !IsShown(TestMysteryContent.Note), "the note leaves the hand");
            yield return AskInvestigator("[E] 판단 묻기", "근거 부족");

            yield return Take(-1.1f, -12.35f, TestMysteryContent.Log);
            PressAndRelease(_keys.rKey);
            yield return Wait(() => Knows(TestMysteryContent.LogKey), "read the log");
            yield return AskInvestigator("[E] 자료 제출 · " + TestMysteryContent.LogName, TestMysteryContent.VerdictText);
            Assert.That(WasSubmitted(TestMysteryContent.Log), Is.True);
            yield return Wait(() => !IsShown(TestMysteryContent.Log), "the log leaves the hand");
            Assert.That(Root.World.Activations.GetUseCount(Player, TelekinesisAbility.Id), Is.Zero);

            // Empty-handed again: the book-keeping of the hand follows the world.
            yield return OpenNotebook();
            Assert.That(Labels("evidence-item").Count(t => t.Contains("제출함")), Is.EqualTo(2));
            Assert.That(Labels("case-item").Single(), Does.Contain("받은 자료 2개").And.Contain("입증됨").And.Contain("사실 확인 아님"));
            var sources = Labels("information-source");
            var verdict = Labels("information-value").Select((value, i) => (value, source: sources[i])).Single(v => v.value == TestMysteryContent.VerdictText);
            Assert.That(verdict.source, Does.Contain("전달받음"));
            yield return CloseNotebook();
        }

        /// <summary>Stands at <paramref name="feet"/> and looks at a point in the start room (the selection objects have no NPC to wait for).</summary>
        private IEnumerator StandAndLook(Vector3 feet, Vector3 look)
        {
            Rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(feet.x, feet.y, feet.z)));
            var direction = look - Rig.GetComponentInChildren<Camera>().transform.position;
            var yaw = FirstPersonLookState.WrapYaw(Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg);
            var pitch = -Mathf.Atan2(direction.y, new Vector2(direction.x, direction.z).magnitude) * Mathf.Rad2Deg;
            Rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(feet.x, feet.y, feet.z), yaw, pitch));
            yield return null;
            yield return null;
        }

        private long AllUses => Root.World.Abilities.Options.Sum(o => Root.World.Activations.GetUseCount(Player, o.Ability));

        /// <summary>ADR-625: E chooses the object, its real initial effect runs, and the ability is never used afterwards.</summary>
        private IEnumerator ChooseAndLeaveUnused(AbilityId ability, Vector3 feet, Vector3 look)
        {
            yield return StandAndLook(feet, look);
            yield return Wait(() => Rig.GetComponent<PlayerAbilitySelection>().IsTargetPlayable, "aim at " + ability);
            PressAndRelease(_keys.eKey);
            yield return Wait(() => Root.Loop.Lifecycle == LoopLifecycleState.Running && !Root.Simulation.Clock.IsHeld, "choose " + ability);
            Root.Simulation.SetTimeScale(1);
            Assert.That(Root.World.Abilities.Selected, Is.EqualTo(ability));
            Assert.That(Root.World.Abilities.InitialEffectOutcome, Is.EqualTo(InitialAbilityEffectOutcome.Applied));
        }

        /// <summary>The testimony, the note and the log, handed over with E; the chosen ability is never used.</summary>
        private IEnumerator ProveWithoutTheAbility()
        {
            yield return WalkOut();
            yield return HearTheResident();
            yield return AskInvestigator("[E] 들은 증언 알리기", "근거 부족");
            yield return Take(2.5f, -24.6f, TestMysteryContent.Note);
            yield return AskInvestigator("[E] 자료 제출 · " + TestMysteryContent.NoteName, "근거 부족");
            yield return Take(-1.1f, -12.35f, TestMysteryContent.Log);
            yield return AskInvestigator("[E] 자료 제출 · " + TestMysteryContent.LogName, TestMysteryContent.VerdictText);
            Assert.That(Root.Loop.Investigation.Assessment.Outcome, Is.EqualTo(PastFuture.Domain.Investigation.CaseOutcome.Proven));
            Assert.That(AllUses, Is.Zero, "The chosen ability was never used.");
            Assert.That(Root.World.Activations.Active.Concat(Root.World.Activations.RecentlyEnded).Where(a => a.Actor == Player), Is.Empty);
        }

        /// <summary>ADR-625, T_009 reduced: the fan's first gust is real physics in the room; the case is still proven by hand.</summary>
        [UnityTest]
        public IEnumerator T_009_Reduced_FanChosen_ItsFirstGustBlows_ThenTheCaseIsProvenWithoutIt()
        {
            yield return StartMain();
            yield return ChooseAndLeaveUnused(AerokinesisAbility.Id, new Vector3(1.3f, 0.05f, 0.65f), new Vector3(1.3f, 0.205f, 1.5f));
            yield return Wait(() => Root.Loop.Aerokinesis.Latest != null && Root.Loop.Aerokinesis.Pending == null, "first gust reported");
            yield return ProveWithoutTheAbility();
        }

        /// <summary>ADR-625, T_009 reduced: the paper's first vision is shown and closed; the case is still proven by hand.</summary>
        [UnityTest]
        public IEnumerator T_009_Reduced_PaperChosen_ItsFirstVisionIsClosed_ThenTheCaseIsProvenWithoutIt()
        {
            yield return StartMain();
            yield return ChooseAndLeaveUnused(PrecognitionService.Id, new Vector3(-0.15f, 0.05f, 0.7f), new Vector3(-0.15f, 0.77f, 1.45f));
            var vision = Rig.GetComponent<PlayerPrecognition>();
            yield return Wait(() => vision.IsShown && Root.PrecognitionPreview.Version == 1, "first vision");
            // Esc closes the vision and, as everywhere, also frees the cursor; a click takes it back (FirstPersonRigInputTests).
            PressAndRelease(_keys.escapeKey);
            yield return Wait(() => !vision.IsShown && !Rig.IsInputCaptured, "vision closed");
            PressAndRelease(InputSystem.AddDevice<Mouse>().leftButton);
            yield return Wait(() => Rig.IsInputCaptured && !vision.IsShown, "cursor captured again");
            yield return ProveWithoutTheAbility();
            Assert.That(Root.PrecognitionPreview.IsInitial, Is.True, "Only the first vision was ever calculated.");
        }

        /// <summary>ADR-620: the note is never touched; the memo on the northern bench takes its place.</summary>
        [UnityTest]
        public IEnumerator Substitute_EKey_TheMemoAndTheLog_ProveTheCase_WithoutTheNote()
        {
            yield return StartMain();
            yield return Choose();
            yield return WalkOut();
            yield return HearTheResident();
            yield return AskInvestigator("[E] 들은 증언 알리기", "근거 부족");

            yield return Aim(1.2f, -8f, TestMysteryContent.Memo);
            yield return Wait(() => Panel.HudText.Contains("[R] 읽기"), "memo can be read");
            PressAndRelease(_keys.eKey);
            yield return Wait(() => Holds(TestMysteryContent.Memo), "pick up the memo");
            PressAndRelease(_keys.rKey);
            yield return Wait(() => Knows(TestMysteryContent.MemoKey), "read the memo");
            yield return AskInvestigator("[E] 자료 제출 · " + TestMysteryContent.MemoName, "근거 부족");
            yield return Wait(() => !IsShown(TestMysteryContent.Memo), "the memo leaves the hand");

            yield return Checkpoint();
            yield return Wait(() => Root.EntityPresentations.TryGetPresentation(TestMysteryContent.Investigator, out _) && IsShown(TestMysteryContent.Log), "lane after loading");
            yield return Frames(5);
            Assert.That(WasSubmitted(TestMysteryContent.Memo), Is.True);
            Assert.That(IsShown(TestMysteryContent.Memo), Is.False);

            yield return Take(-1.1f, -12.35f, TestMysteryContent.Log);
            yield return AskInvestigator("[E] 자료 제출 · " + TestMysteryContent.LogName, TestMysteryContent.VerdictText);
            Assert.That(IsShown(TestMysteryContent.Note), Is.True, "The note still lies where it was.");
            Assert.That(Root.World.Activations.GetUseCount(Player, TelekinesisAbility.Id), Is.Zero);
        }

        [UnityTest]
        public IEnumerator Submission_SurvivesF5F8_WithoutAnItemInTheWorld_AndF9BringsTheDocumentsBack()
        {
            yield return StartMain();
            yield return Choose();
            yield return WalkOut();
            yield return Take(2.5f, -24.6f, TestMysteryContent.Note);
            yield return AskInvestigator("[E] 자료 제출", "먼저 듣고 와서");
            yield return HearTheResident();

            yield return Checkpoint();
            yield return Wait(() => Root.EntityPresentations.TryGetPresentation(TestMysteryContent.Investigator, out _) && IsShown(TestMysteryContent.Log), "lane after loading");
            yield return Frames(5);
            Assert.That(WasSubmitted(TestMysteryContent.Note), Is.True);
            Assert.That(IsShown(TestMysteryContent.Note), Is.False);
            yield return AskInvestigator("[E] 들은 증언 알리기", "근거 부족");
            Assert.That(Root.Loop.Investigation.Assessment.Sources, Is.EqualTo(1));

            var oldRig = Rig;
            PressAndRelease(_keys.f9Key);
            yield return Wait(() => Root.Loop.Id.Sequence == 2 && Ready && Rig != oldRig, "next loop", 20);
            Assert.That(Root.World.Investigation.Submissions, Is.Empty);
            yield return Wait(() => IsShown(TestMysteryContent.Note) && IsShown(TestMysteryContent.Log), "documents are back");
            yield return OpenNotebook();
            Assert.That(Labels("case-item"), Is.Empty);
            yield return CloseNotebook();
        }

        /// <summary>ADR-624: after noon the resident is silent, and its neighbour's words take the place of the testimony.</summary>
        [UnityTest]
        public IEnumerator Hearsay_EKey_AfterNoon_TheNeighbourRepeatsTheTestimony_AndTheCaseIsProven()
        {
            const string Label = "테스트 행인에게 전해 들음 · 직접 들은 말 아님";
            yield return StartMain();
            yield return Choose();
            yield return WalkOut();
            yield return Advance(TestMysteryContent.AnswersUntil);
            var investigation = Rig.GetComponent<PlayerInvestigation>();
            yield return Aim(0.3f, -31.8f, TestMysteryContent.Resident, 1);
            PressAndRelease(_keys.eKey);
            yield return Wait(() => investigation.LastNotice == "대답이 없습니다.", "silent resident");
            Assert.That(Knows(TestMysteryContent.TestimonyKey), Is.False);

            yield return Aim(1.2f, -28.4f, TestShopContent.Passerby, 1);
            yield return Wait(() => Panel.HudText.Contains("[E] 말 걸기"), "the neighbour can be asked");
            PressAndRelease(_keys.eKey);
            yield return Wait(() => Knows(TestMysteryContent.HearsayKey), "hearsay");
            yield return Wait(() => investigation.LastNotice == TestMysteryContent.HearsayText + "\n" + Label, "hearsay notice");
            Assert.That(Knows(TestMysteryContent.TestimonyKey), Is.False);

            yield return Checkpoint();
            yield return Wait(() => Root.EntityPresentations.TryGetPresentation(TestMysteryContent.Investigator, out _) && IsShown(TestMysteryContent.Log), "lane after loading");
            yield return Frames(5);
            yield return AskInvestigator("[E] 전해 들은 말 알리기", "근거 부족");
            yield return Take(2.5f, -24.6f, TestMysteryContent.Note);
            yield return AskInvestigator("[E] 자료 제출 · " + TestMysteryContent.NoteName, "근거 부족");
            yield return Take(-1.1f, -12.35f, TestMysteryContent.Log);
            yield return AskInvestigator("[E] 자료 제출 · " + TestMysteryContent.LogName, TestMysteryContent.VerdictText);
            Assert.That(Root.World.Activations.GetUseCount(Player, TelekinesisAbility.Id), Is.Zero);

            yield return OpenNotebook();
            var sources = Labels("information-source");
            Assert.That(Labels("information-value").Select((value, i) => (value, source: sources[i])).Single(v => v.value == TestMysteryContent.HearsayText).source, Does.Contain(Label));
            Click("tab-board");
            yield return null;
            yield return AddToBoard(TestMysteryContent.HearsayText);
            Assert.That(Labels("board-card-speaker").Single(), Does.Contain(TestMysteryContent.PasserbyName));
            Assert.That(Labels("board-card-verification").Single(), Does.Contain(Label));
            yield return CloseNotebook();

            var oldRig = Rig;
            PressAndRelease(_keys.f9Key);
            yield return Wait(() => Root.Loop.Id.Sequence == 2 && Ready && Rig != oldRig, "next loop", 20);
            Assert.That(Root.World.Investigation.Relays, Is.Empty);
            yield return OpenNotebook();
            Click("tab-past");
            yield return null;
            sources = Labels("information-source");
            Assert.That(Labels("information-value").Select((value, i) => (value, source: sources[i])).Single(v => v.value == TestMysteryContent.HearsayText).source, Does.Contain(Label));
            yield return CloseNotebook();
        }

        /// <summary>E at the lane recorder with the HUD line it shows first (ADR-623).</summary>
        private IEnumerator UseRecorder(string hint, string answer)
        {
            var devices = Rig.GetComponent<PlayerDevices>();
            yield return Wait(() => ViewOf(TestDeviceContent.Recorder) != null, "recorder");
            Look(new Vector3(-1.2f, 0.05f, -16.5f), PlaceOf(TestDeviceContent.Recorder));
            yield return Wait(() => Panel.HudText.Contains(hint), "hint " + hint);
            Assert.That(devices.ClaimsInteract, Is.True);
            var before = devices.NoticeSequence;
            PressAndRelease(_keys.eKey);
            yield return Wait(() => devices.NoticeSequence > before, "recorder answer");
            Assert.That(devices.LastNotice, Does.Contain(answer));
            yield return Wait(() => Panel.HudText.Contains(answer), "answer on the HUD");
            yield return Wait(() => !Panel.HudText.Contains(answer), "answer is gone");
        }

        /// <summary>ADR-623: real keys from the blank card to the verdict, without the ability and with one paper.</summary>
        [UnityTest]
        public IEnumerator RecordCard_EAndRKeys_CopyReadAndHandInTheCamerasRecording()
        {
            yield return StartMain();
            yield return Choose();
            yield return WalkOut();
            yield return HearTheResident();
            yield return AskInvestigator("[E] 들은 증언 알리기", "근거 부족");

            // Another item in hand: E at the recorder neither copies nor drops it.
            yield return Take(2.5f, -24.6f, TestMysteryContent.Note);
            yield return UseRecorder("복사할 수 있음", "복사할 수 있습니다");
            Assert.That(Holds(TestMysteryContent.Note), Is.True);
            yield return AskInvestigator("[E] 자료 제출 · " + TestMysteryContent.NoteName, "근거 부족");

            yield return Take(1.2f, -18f, TestDeviceContent.Card);
            var investigation = Rig.GetComponent<PlayerInvestigation>();
            PressAndRelease(_keys.rKey);
            yield return Wait(() => investigation.LastNotice.Contains("빈 카드"), "the card is blank");
            yield return AskInvestigator("[E] 판단 묻기", "근거 부족");
            Assert.That(Holds(TestDeviceContent.Card), Is.True, "A blank card is not handed over.");

            yield return UseRecorder("[E] CCTV 최신 기록을 카드에 복사", "카드에 복사했습니다");
            Assert.That(Holds(TestDeviceContent.Card), Is.True);
            Assert.That(Knows(TestDeviceContent.BenchRecordKey), Is.False);
            PressAndRelease(_keys.rKey);
            yield return Wait(() => Knows(TestDeviceContent.BenchRecordKey), "read the card");
            yield return Wait(() => investigation.LastNotice.Contains(TestDeviceContent.BenchRecordText), "content");
            Assert.That(investigation.LastNotice, Does.Contain(TestDeviceContent.CardName).And.Contain("07:11"));
            yield return UseRecorder("[E] CCTV 최신 기록을 카드에 복사", "새로 남은 기록이 없습니다");

            yield return AskInvestigator("[E] 자료 제출 · " + TestDeviceContent.CardName, TestMysteryContent.VerdictText);
            Assert.That(WasSubmitted(TestDeviceContent.Card), Is.True);
            yield return Wait(() => !IsShown(TestDeviceContent.Card), "the card leaves the hand");
            Assert.That(Root.World.Activations.GetUseCount(Player, TelekinesisAbility.Id), Is.Zero);
            yield return OpenNotebook();
            Assert.That(Labels("evidence-item").Single(t => t.Contains(TestDeviceContent.CardName)), Does.Contain("제출함"));
            var sources = Labels("information-source");
            var record = Labels("information-value").Select((value, i) => (value, source: sources[i])).Single(v => v.value == TestDeviceContent.BenchRecordText);
            Assert.That(record.source, Does.Contain("CCTV 기록 · 직접 목격 아님"));
            yield return CloseNotebook();
        }

        [UnityTest]
        public IEnumerator RecordCard_SurvivesF5F8_NeedsPower_AndF9BringsABlankCardBack()
        {
            yield return StartMain();
            yield return ChooseMonitor();
            yield return WalkOut();
            yield return Advance(GameTime.At(1, 7, 33));
            yield return Take(1.2f, -18f, TestDeviceContent.Card);
            var breakerSpot = new Vector3(-1.2f, 0.05f, -20f);
            Look(breakerSpot, PlaceOf(TestDeviceContent.Breaker));
            yield return Frames(3);
            PressAndRelease(_keys.eKey);
            yield return Wait(() => !ShowsOn(TestDeviceContent.Recorder), "power off");
            yield return UseRecorder("전원 없음", "전원이 끊겨");
            Look(breakerSpot, PlaceOf(TestDeviceContent.Breaker));
            yield return Frames(3);
            PressAndRelease(_keys.eKey);
            yield return Wait(() => ShowsOn(TestDeviceContent.Recorder), "power on");
            yield return UseRecorder("[E] CCTV 최신 기록을 카드에 복사", "카드에 복사했습니다");
            Assert.That(Holds(TestDeviceContent.Card), Is.True);

            yield return Checkpoint();
            yield return Wait(() => ViewOf(TestDeviceContent.Recorder) != null && IsShown(TestDeviceContent.Card), "lane after loading");
            yield return Frames(5);
            Assert.That(Holds(TestDeviceContent.Card), Is.True);
            PressAndRelease(_keys.rKey);
            yield return Wait(() => Knows(TestDeviceContent.BenchRecordKey), "read the loaded card");
            Assert.That(DeviceUses, Is.Zero);

            // The same recording through the ability: two cards on the board, one source.
            Look(new Vector3(0, 0.05f, -16f), PlaceOf(TestDeviceContent.Camera));
            yield return Frames(3);
            PressAndRelease(_keys.fKey);
            yield return Wait(() => DeviceUses == 1, "read the camera");
            yield return OpenNotebook();
            Click("tab-board");
            yield return null;
            yield return AddToBoard(TestDeviceContent.BenchRecordText);
            yield return AddToBoard(TestDeviceContent.BenchRecordText);
            Assert.That(Labels("board-notice").Single(), Does.Contain("따로 확인한 것이 아닙니다"));
            Assert.That(Labels("board-card-speaker"), Is.All.Contain("CCTV"));
            yield return CloseNotebook();

            var oldRig = Rig;
            PressAndRelease(_keys.f9Key);
            yield return Wait(() => Root.Loop.Id.Sequence == 2 && Ready && Rig != oldRig, "next loop", 20);
            yield return Wait(() => IsShown(TestDeviceContent.Card), "card is back");
            Assert.That((Holds(TestDeviceContent.Card), Root.World.Devices.CardClaim, Root.World.Devices.Copies.Count), Is.EqualTo((false, 0L, 0)));
            yield return OpenNotebook();
            Assert.That(Labels("evidence-item").Single(), Does.Contain(TestDeviceContent.CardName).And.Contain("이전 회차에 읽음"));
            yield return CloseNotebook();
        }

        private IEnumerator InvestigateAndLink()
        {
            yield return Read();
            yield return Advance(GameTime.At(1, 7, 32));
            yield return Aim(0.3f, -31.8f, TestMysteryContent.Resident, 1);
            var investigation = Rig.GetComponent<PlayerInvestigation>();
            Assert.That(investigation.ClaimsInteract, Is.True);
            PressAndRelease(_keys.eKey);
            yield return Wait(() => investigation.LastNotice == TestMysteryContent.TestimonyText, "talk");
            yield return OpenNotebook();
            Assert.That(Labels("information-value"), Is.EquivalentTo(Discoveries));
            Assert.That(Labels("information-source").Count(text => text.Contains("직접 관찰")), Is.EqualTo(1));
            Click("tab-notes");
            yield return Wait(() => Ui.Q<Button>("hypothesis-new") != null, "hypothesis tab");
            Click("hypothesis-new");
            var options = Ui.Query<Toggle>("hypothesis-link-option").ToList();
            Assert.That(options.Count, Is.EqualTo(3));
            foreach (var toggle in options) toggle.value = true;
            Click("hypothesis-status-" + (int)HypothesisStatus.Supported);
            Ui.Q<TextField>("note-title").value = "아침의 행적";
            Ui.Q<TextField>("note-body").value = "같은 시간에 어디에 있었을까?";
            Click("note-apply");
            Assert.That(Panel.HasUnappliedDraft, Is.False, Panel.StatusText);
            yield return null;
            Assert.That(Labels("hypothesis-link").Length, Is.EqualTo(3));
            yield return CloseNotebook();
        }

        private IEnumerator CheckHistory()
        {
            yield return OpenNotebook();
            Assert.That(Labels("information-value"), Is.Empty);
            Assert.That(Labels("evidence-item").Single(), Does.Contain("이전 회차에 읽음"));
            Click("tab-past");
            yield return null;
            Assert.That(Labels("information-value"), Is.EquivalentTo(Discoveries));
            Click("tab-notes");
            yield return null;
            Assert.That(Labels("note-list-body").Single(), Is.EqualTo("같은 시간에 어디에 있었을까?"));
            Assert.That(Labels("hypothesis-status-label").Single(), Does.Contain("사실 확인 아님 · 내 판단: 지지"));
            var links = Labels("hypothesis-link");
            Assert.That(links.Length, Is.EqualTo(3));
            foreach (var value in Discoveries)
                Assert.That(links.Single(text => text.Contains(value)), Does.Contain("현재 회차 확인 아님 · 회차 001"));
            Click("tab-endings");
            yield return null;
            Assert.That(Labels("ending-item"), Is.EqualTo(new[] { "예정된 죽음 · 회차 001 · Day 2 19:00" }));
            yield return CloseNotebook();
        }

        private void ClickNth(string name, int index)
        {
            var button = Ui.Query<Button>(name).ToList()[index];
            button.Focus();
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        private IEnumerator AddToBoard(string value)
        {
            var index = Array.IndexOf(Labels("board-option-value"), value);
            Assert.That(index, Is.Not.Negative, value);
            ClickNth("board-add", index);
            yield return null;
        }

        /// <summary>ADR-621: the board in the real notebook. Only UI state changes until the player applies a hypothesis.</summary>
        [UnityTest]
        public IEnumerator Board_ComparesKnownCards_MakesAHypothesis_AndOpensItAgainAfterF5F8AndF9()
        {
            yield return StartMain();
            yield return OpenNotebook();
            Click("tab-board");
            yield return null;
            Assert.That(Labels("board-known-empty").Length, Is.EqualTo(1));
            Assert.That(Labels("board-option-value"), Is.Empty, "Nothing undiscovered is announced.");
            yield return CloseNotebook();

            yield return Choose();
            yield return WalkOut();
            yield return Read();
            yield return HearTheResident();
            yield return OpenNotebook();
            Click("tab-board");
            yield return null;
            var revision = Root.World.Revision;
            Assert.That(Labels("board-option-value"), Is.EquivalentTo(new[] { TestMysteryContent.NoteText, TestMysteryContent.SightingText, TestMysteryContent.TestimonyText }));
            Assert.That(Ui.Q<Button>("board-hypothesis"), Is.Null);
            yield return AddToBoard(TestMysteryContent.TestimonyText);
            Assert.That(Ui.Q<Button>("board-hypothesis"), Is.Null, "One card is not a hypothesis.");
            yield return AddToBoard(TestMysteryContent.NoteText);
            Assert.That(Labels("board-card-value"), Is.EqualTo(new[] { "1. " + TestMysteryContent.TestimonyText, "2. " + TestMysteryContent.NoteText }));
            Assert.That(Labels("board-card-speaker"), Is.All.Contain(TestMysteryContent.ResidentName));
            Assert.That(Labels("board-card-verification"), Is.All.Contain("전달받음"));
            Assert.That(Labels("board-card-time")[0], Does.Contain("Day 1 07:10 · 말한 내용 기준"));
            Assert.That(Labels("board-card-time")[1], Does.Contain("정확한 때는 알 수 없음"));
            Assert.That(Labels("board-notice").Single(), Does.Contain("카드 1·2 · 같은 사람에게서 나온 정보"));
            Assert.That(Labels("board-option-value"), Is.EqualTo(new[] { TestMysteryContent.SightingText }), "Cards on the board leave the list.");
            yield return null;
            var shown = Ui.Query<VisualElement>("board-card").ToList();
            Assert.That(shown.Count, Is.EqualTo(2));
            Assert.That(shown[0].worldBound.width, Is.GreaterThan(100));
            Assert.That(shown[1].worldBound.xMin, Is.GreaterThanOrEqualTo(shown[0].worldBound.xMax), "Side by side.");

            ClickNth("board-remove", 0);
            yield return null;
            Assert.That(Labels("board-card-value"), Is.EqualTo(new[] { "1. " + TestMysteryContent.NoteText }));
            Assert.That(Labels("board-notice"), Is.Empty);
            yield return AddToBoard(TestMysteryContent.TestimonyText);

            Click("board-hypothesis");
            yield return null;
            Assert.That(Panel.HasUnappliedDraft, Is.True);
            Assert.That(Ui.Q("hypothesis-links").style.display.value, Is.EqualTo(DisplayStyle.None), "The cards are already chosen.");
            Click("hypothesis-status-2");
            Assert.That(Ui.Q("hypothesis-links").style.display.value, Is.EqualTo(DisplayStyle.None));
            Ui.Q<TextField>("note-title").value = "벤치 가설";
            Ui.Q<TextField>("note-body").value = "쪽지와 증언이 다르다";
            Click("note-apply");
            yield return null;
            var entry = Root.Session.Journal.Entries.Single();
            Assert.That((entry.Kind, entry.Status), Is.EqualTo((JournalEntryKind.Hypothesis, HypothesisStatus.Supported)));
            Assert.That(entry.Links.Select(l => l.Value), Is.EqualTo(new[] { TestMysteryContent.NoteText, TestMysteryContent.TestimonyText }));
            Assert.That(Root.World.Revision, Is.EqualTo(revision), "The board and the hypothesis never change the world.");
            Click("board-clear");
            yield return null;
            Assert.That(Labels("board-card-value"), Is.Empty);
            yield return CloseNotebook();

            yield return Checkpoint();
            yield return OpenNotebook();
            Click("tab-board");
            yield return null;
            Assert.That(Labels("board-card-value"), Is.Empty, "The layout itself is not saved.");
            Assert.That(Labels("board-hypothesis-item").Single(), Does.Contain("벤치 가설").And.Contain("지지").And.Contain("사실 확인 아님"));
            Click("board-open");
            yield return null;
            Assert.That(Labels("board-card-value").Length, Is.EqualTo(2));
            yield return CloseNotebook();
            yield return OpenNotebook();
            Click("tab-board");
            yield return null;
            Assert.That(Labels("board-card-value"), Is.Empty, "Closing the notebook clears the board.");
            Assert.That(Labels("board-empty").Single(), Does.Contain("4개까지 올리세요"), "Cleared, not refused as stale.");
            yield return CloseNotebook();

            var rig = Rig;
            PressAndRelease(_keys.f9Key);
            yield return Wait(() => Root.Loop.Id.Sequence == 2 && Ready && Rig != rig, "F9");
            yield return OpenNotebook();
            Click("tab-board");
            yield return null;
            Click("board-open");
            yield return null;
            Assert.That(Labels("board-card-acquired").Length, Is.EqualTo(2));
            Assert.That(Labels("board-card-acquired"), Is.All.Contain("이전 회차 · 현재 회차 확인 아님"));
            yield return CloseNotebook();
        }

        private IEnumerator ExpectNoJump(string when)
        {
            var floor = Rig.transform.position.y;
            PressAndRelease(_keys.spaceKey);
            var end = Time.realtimeSinceStartup + 0.25f;
            while (Time.realtimeSinceStartup < end)
            {
                yield return null;
                Assert.That(Rig.transform.position.y, Is.EqualTo(floor).Within(0.01f), "Jumped " + when);
            }
        }

        // ADR-622. Handover ID 없음.
        [UnityTest]
        public IEnumerator Space_JumpsOnlyWhileFreelyMoving_PausesInTheAir_AndF8ContinuesTheSavedJump()
        {
            yield return StartMain();
            yield return Wait(() => Rig.GetComponent<PlayerMotor>().IsGrounded, "stand");
            yield return ExpectNoJump("during the ability choice");
            yield return Choose();
            Rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(0.5f, 0.05f, -0.8f), 180));
            yield return new WaitForSeconds(0.3f);
            var floor = Rig.transform.position.y;

            PressAndRelease(_keys.f10Key);
            yield return Wait(() => Rig.GetComponent<PlayerLoopControls>().IsAskingToRestart, "restart question");
            yield return ExpectNoJump("during the restart question");
            PressAndRelease(_keys.nKey);
            yield return Wait(() => !Rig.GetComponent<PlayerLoopControls>().IsAskingToRestart, "cancel restart");
            yield return OpenNotebook();
            yield return ExpectNoJump("with the notebook open");
            yield return CloseNotebook();
            yield return ExpectGroundedAt(floor);

            PressAndRelease(_keys.spaceKey);
            yield return Wait(() => Rig.transform.position.y > floor + 0.2f, "jump");
            yield return OpenNotebook();
            var held = Rig.transform.position.y;
            Assert.That(held, Is.GreaterThan(floor + 0.1f), "The notebook must open in the air for this check.");
            yield return new WaitForSeconds(0.3f);
            Assert.That(Rig.transform.position.y, Is.EqualTo(held), "The body moved while the game was paused.");
            yield return CloseNotebook();
            yield return Wait(() => Rig.GetComponent<PlayerMotor>().IsGrounded, "land");
            yield return ExpectGroundedAt(floor);

            PressAndRelease(_keys.spaceKey);
            yield return Wait(() => Rig.transform.position.y > floor + 0.1f, "jump before the save");
            var seen = Root.LastSave;
            PressAndRelease(_keys.f5Key);
            yield return Wait(() => Root.LastSave != null && !ReferenceEquals(Root.LastSave, seen) && Root.LastSave.IsSaved, "save in the air");
            var saved = Root.World.PlayerPose.Current.Pose;
            yield return Wait(() => Rig.GetComponent<PlayerMotor>().IsGrounded, "land after the save");
            var old = Rig;
            var top = float.MinValue;
            PressAndRelease(_keys.f8Key);
            yield return Wait(() => Rig != null && Rig != old && Ready, "load");
            var end = Time.realtimeSinceStartup + 1f;
            while (Time.realtimeSinceStartup < end)
            {
                top = Mathf.Max(top, Rig.transform.position.y);
                yield return null;
            }

            Assert.That(Root.LastLoad.Succeeded, Is.True, Root.LastLoad.ToString());
            Assert.That(saved.Velocity.Y, Is.GreaterThan(1f), "The save must be taken on the way up for this check.");
            Assert.That(top, Is.GreaterThan(saved.Position.Y + 0.05f), "The loaded body did not go on rising.");
            Assert.That(top, Is.LessThan(floor + 0.6f), "The loaded jump went higher than one jump.");
            yield return ExpectGroundedAt(floor);
        }

        private IEnumerator ExpectGroundedAt(float floor)
        {
            yield return null;
            Assert.That(Rig.GetComponent<PlayerMotor>().IsGrounded, Is.True);
            Assert.That(Rig.transform.position.y, Is.EqualTo(floor).Within(0.01f));
        }

        [UnityTest]
        public IEnumerator T_016_SameSession_InvestigationAndShopThroughDeathThenSurvivalAndDayThree()
        {
            yield return StartMain();
            yield return Choose();
            var book = new EntityId(104);
            yield return Aim(0.65f, 0.7f, book);
            var power = Rig.GetComponent<PlayerTelekinesis>();
            PressAndRelease(_keys.fKey);
            yield return Wait(() => power.Controlled != null, "lift book");
            Assert.That(power.Controlled.Entity.EntityId, Is.EqualTo(book));
            PressAndRelease(_keys.fKey);
            yield return Wait(() => power.Controlled == null && !Root.Telekinesis.TryGetActive(Player, out _), "release book");
            yield return WalkOut();
            yield return Advance(GameTime.At(1, 7, 6));
            yield return Work();
            yield return Aim(-1.4f, -12.6f, TestShopContent.Product);
            PressAndRelease(_keys.eKey);
            yield return Wait(() => !Root.Loop.Commerce.IsForSale(TestShopContent.Product), "buy");
            yield return null;
            PressAndRelease(_keys.eKey);
            yield return Wait(() => Root.World.Items.GetHeldItems(Player).Contains(TestShopContent.Product), "pick up");
            yield return InvestigateAndLink();
            yield return Checkpoint();
            Assert.That(Root.World.Items.GetHeldItems(Player).Single(), Is.EqualTo(TestShopContent.Product));
            Assert.That(Root.Loop.Commerce.Balance, Is.EqualTo(6000));
            Assert.That(Root.Session.Journal.Entries.Single().Links.Count, Is.EqualTo(3));
            Assert.That(Rig.transform.position.z, Is.LessThan(-30));
            // Day 2 comes while standing on the crosswalk of 01 (EVT_010, ADR-649).
            Rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(-304, 0.05f, -63), 0));
            yield return Wait(() => _bootstrap.Streaming.Policy.Get(SliceRegions.Avenue).Status == RegionStatus.Active, "load the avenue", 20);
            Rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(-304, 0.05f, -63), 0));
            var firstRig = Rig;
            var firstSession = Root.Session;
            yield return FastForward();
            yield return Wait(() => Root.Loop.Id.Sequence == 2 && Ready && Rig != firstRig, "death and rebind", 20);
            Assert.That(Root.Session, Is.SameAs(firstSession));
            Assert.That(Root.LastEndedSave?.IsSaved, Is.True, Root.LastEndedSave?.ToString());
            Assert.That(Root.LastStartedSave?.IsSaved, Is.True, Root.LastStartedSave?.ToString());
            Assert.That(Rig.transform.position.z, Is.GreaterThan(-2));
            Assert.That(Root.World.Items.GetHeldItems(Player), Is.Empty);
            Assert.That(Root.Loop.Commerce.IsForSale(TestShopContent.Product), Is.True);
            Assert.That(Root.Loop.Commerce.Balance, Is.EqualTo(1000));
            yield return CheckHistory();

            yield return Choose();
            yield return FastForward();
            yield return Wait(() => Root.Simulation.Now >= GameTime.At(2, 19, 10), "live past the accident");
            yield return null;
            Assert.That(Panel.HudText, Does.Not.Contain("기록: "), "nothing is recorded or told (ADR-649)");
            yield return Advance(GameTime.At(3, 7, 6));
            yield return WalkOut();
            yield return Work();
            yield return Checkpoint();
            Assert.That(Root.Loop.Id.Sequence, Is.EqualTo(2));
            Assert.That(Root.Simulation.Now.Day, Is.EqualTo(3));
            Assert.That(Root.Loop.Commerce.Balance, Is.EqualTo(11000));
            Assert.That(Root.Loop.Commerce.CanStartWork, Is.False);
            yield return CheckHistory();
        }
    }
}
