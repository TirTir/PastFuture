using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Content;
using PastFuture.Application.Simulation;
using PastFuture.Application.Streaming;
using PastFuture.Bootstrap;
using PastFuture.Domain.Endings;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Presentation.Player;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace PastFuture.Tests.PlayMode.Scenes
{
    // ADR-607: F4 fast-forward and Day 3 in the actual slice, since ADR-649 with the real accident (EVT_010, END_001). Direct play stays NotRun.
    public sealed class TestEndingPlayModeTests : UnityEngine.InputSystem.InputTestFixture
    {
        private DevelopmentStartup _previous;
        private UnityEngine.InputSystem.Keyboard _keyboard;
        private CompositionRoot _root;
        private GameBootstrapper _bootstrap;
        private FirstPersonPlayerRig Rig => UnityEngine.Object.FindFirstObjectByType<FirstPersonPlayerRig>();
        private SliceStreamingHost Host => _bootstrap.Streaming;
        private static readonly GameTime Accident = GameTime.At(2, 19, 0);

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
            var empty = SceneManager.GetSceneByName("EndingTestsEmpty"); if (!empty.isLoaded) empty = SceneManager.CreateScene("EndingTestsEmpty");
            SceneManager.SetActiveScene(empty);
            for (var i = SceneManager.sceneCount - 1; i >= 0; i--) { var s = SceneManager.GetSceneAt(i); if (s != empty && s.isLoaded) yield return SceneManager.UnloadSceneAsync(s); }
        }

        private IEnumerator Wait(Func<bool> done, float seconds = 10, bool assert = true)
        {
            var until = UnityEngine.Time.realtimeSinceStartup + seconds;
            while (!done() && UnityEngine.Time.realtimeSinceStartup < until) yield return null;
            if (assert) Assert.That(done(), Is.True, "Timed out. " + Host?.Error + " now=" + _root?.Simulation.Now
                + " loop=" + _root?.Loop.Id + " player=" + (Rig != null ? Rig.transform.position.ToString() : "none")
                + " fastForward=" + _root?.FastForward.IsActive + "/" + _root?.FastForward.LastStopReason);
        }

        private IEnumerator OpenAndChoose()
        {
            yield return SceneManager.LoadSceneAsync("Bootstrap", LoadSceneMode.Single);
            _bootstrap = UnityEngine.Object.FindFirstObjectByType<GameBootstrapper>(); _root = _bootstrap.Root;
            yield return Wait(() => Host.Ready && Rig != null);
            _root.Loop.Abilities.Select(_root.Loop.Protagonist, new EntityId(109));
            yield return Wait(() => _root.Loop.Lifecycle == LoopLifecycleState.Running && !_root.Simulation.Clock.IsHeld);
            yield return new UnityEngine.WaitForSeconds(0.5f);
        }

        private IEnumerator WalkOut()
        {
            Rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(0.5f, 0.05f, -0.8f), 180));
            Press(_keyboard.wKey);
            yield return Wait(() => Rig.transform.position.z < -6, 15);
            Release(_keyboard.wKey);
            yield return Wait(() => Host.Policy.Get(SliceRegions.Lane).Status == RegionStatus.Active);
        }

        /// <summary>F4 until Day 2 18:55; the test raises only the scale limit so the run takes seconds.</summary>
        private IEnumerator FastForwardWithF4()
        {
            _root.FastForward.MaxScale = 1_000_000;
            PressAndRelease(_keyboard.f4Key);
            yield return Wait(() => _root.IsFastForwarding);
            yield return Wait(() => !_root.IsFastForwarding, 120);
            Assert.That(_root.FastForward.LastStopReason, Does.StartWith("reached"));
            Assert.That(_root.Simulation.Now <= DebugFastForward.StopAt, Is.True, _root.Simulation.Now.ToString());
            Assert.That(_root.Loop.Id, Is.EqualTo(LoopId.First));
            Assert.That(_root.Loop.World.Endings.Records.Count, Is.Zero);
        }

        private IEnumerator StandOnTheCrosswalk()
        {
            _root.Simulation.SetTimeScale(1);
            for (var i = 0; i < 2; i++)
            {
                Rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(-304, 0.05f, -63), 0));
                yield return Wait(() => Host.Policy.Get(SliceRegions.Avenue).Status == RegionStatus.Active, 20);
            }

            yield return new UnityEngine.WaitForSeconds(0.5f);
        }

        [UnityTest] public IEnumerator F4_ThenStandingOnTheCrosswalkAtTheAccidentTime_EndsTheLoop_AndTheNextStartsInTheRoomWithTheRecord()
        {
            yield return OpenAndChoose();
            yield return WalkOut();
            yield return FastForwardWithF4();
            yield return StandOnTheCrosswalk();
            _root.Simulation.SetTimeScale(300);
            yield return Wait(() => _root.Loop.Id.Sequence == 2, 20);
            yield return Wait(() => Host.Ready && Rig != null && Rig.transform.position.z > -2.2f, 20);
            var ending = _root.Session.ExperiencedEndings.Single();
            Assert.That((ending.Id, ending.Loop, ending.Time), Is.EqualTo((FormalEndings.PredestinedDeath, LoopId.First, Accident)));
            Assert.That(_root.Session.Archive.Single().Death.CauseKey, Is.EqualTo("EVT_010"));
            Assert.That(_root.Loop.World.Endings.Records.Count, Is.Zero);
            Assert.That(_root.Loop.Lifecycle, Is.EqualTo(LoopLifecycleState.AwaitingAbilitySelection));
        }

        [UnityTest] public IEnumerator F4_ThenStandingWhereTheTestAccidentWas_IsSafe_WithoutANotice_AndDay3Comes()
        {
            yield return OpenAndChoose();
            yield return WalkOut();
            yield return FastForwardWithF4();
            Rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(TestAccidentContent.Point.X, 0.05f, TestAccidentContent.Point.Z), 0));
            yield return new UnityEngine.WaitForSeconds(0.5f);
            var panel = Rig.GetComponent<PlayerNotebookPanel>();
            var told = false;
            _root.Simulation.SetTimeScale(300);
            yield return Wait(() => { told |= panel.HudText.Contains("기록: "); return _root.Simulation.Now >= GameTime.At(2, 19, 30); }, 20);
            Assert.That(told, Is.False, "nothing is told (ADR-649)");
            Assert.That(_root.Loop.World.Endings.Records, Is.Empty);
            Assert.That(_root.Loop.IsTerminationRequested, Is.False);
            _root.Simulation.SetTimeScale(1);
            Assert.That(_root.ToggleFastForward(), Is.False, "F4 only goes up to Day 2 18:55");
            _root.Loop.Simulation.SetTimeScale(20_000);
            yield return Wait(() => _root.Simulation.Now >= GameTime.At(3, 7, 0), 60);
            _root.Simulation.SetTimeScale(1);
            yield return Wait(() => panel.HudText.StartsWith("Day 3"));
            Assert.That(_root.Loop.Id, Is.EqualTo(LoopId.First), "living past the accident time does not end the loop");
            Assert.That(_root.Loop.World.Endings.Records, Is.Empty);
        }
    }
}
