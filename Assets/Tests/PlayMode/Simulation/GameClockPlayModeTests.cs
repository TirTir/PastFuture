using System.Collections;
using System.Linq;
using NUnit.Framework;
using PastFuture.Bootstrap;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Time;
using PastFuture.UnityAdapters.Entities;
using PastFuture.UnityAdapters.Items;
using UnityEngine.TestTools;

namespace PastFuture.Tests.PlayMode.Simulation
{
    /// <summary>
    /// The game clock runs inside the real game loop without touching Unity time or physics (Handover 16-3, ADR-578).
    /// Opened through the Bootstrap scene so the GameBootstrapper ticks the SimulationCoordinator.
    /// </summary>
    [Category("Simulation")]
    public sealed class GameClockPlayModeTests
    {
        private const string TestRoomPath = "Assets/PastFuture/Scenes/Test/M1_TestRoom.unity";
        private static readonly EntityId Box = new EntityId(900202);
        private static readonly UnityEngine.Vector3 DropFrom = new UnityEngine.Vector3(0.5f, 2.0f, -0.5f);
        private const float PassHeight = 0.6f;
        private const int MaxFixedSteps = 500;

        private CompositionRoot _root;
        private float _fixedDeltaTimeBefore;

        [UnityTearDown]
        public IEnumerator CleanUp()
        {
            UnityEngine.Time.timeScale = 1f;
            foreach (var bootstrapper in UnityEngine.Object.FindObjectsByType<GameBootstrapper>(UnityEngine.FindObjectsSortMode.None))
            {
                UnityEngine.Object.Destroy(bootstrapper.gameObject);
            }

            yield return null;
            var empty = UnityEngine.SceneManagement.SceneManager.CreateScene("GameClockTestsEmpty");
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

        // UNITY_T010: "20배 GameClock → 물리 20배 변화 없음". A box falls the same way at 1× and 20×: same number of
        // fixed physics steps and about the same real time, while game time advances 1× and 20× the real time.
        [UnityTest]
        public IEnumerator UNITY_T010_GameClockAt20x_LeavesPhysicsSpeedUnchanged()
        {
            yield return OpenRoomThroughBootstrap();
            _fixedDeltaTimeBefore = UnityEngine.Time.fixedDeltaTime;
            yield return new UnityEngine.WaitForSeconds(1f);
            var box = ItemViewOf(Box);

            _root.Simulation.SetTimeScale(1.0);
            var atOne = new FallMeasurement();
            yield return MeasureFall(box, atOne);

            _root.Simulation.SetTimeScale(20.0);
            var atTwenty = new FallMeasurement();
            yield return MeasureFall(box, atTwenty);

            UnityEngine.Debug.Log($"[UNITY_T010] 1x: {atOne}; 20x: {atTwenty}");

            Assert.That(UnityEngine.Time.timeScale, Is.EqualTo(1f), "The game clock must not use Time.timeScale.");
            Assert.That(UnityEngine.Time.fixedDeltaTime, Is.EqualTo(_fixedDeltaTimeBefore), "The physics step must not change.");
            Assert.That(atTwenty.FixedSteps, Is.EqualTo(atOne.FixedSteps).Within(1), "The fall must take the same physics steps.");
            Assert.That(atTwenty.RealSeconds / atOne.RealSeconds, Is.InRange(0.75, 1.33), "The fall must take about the same real time.");

            // Game time follows real time × scale: compare with Unity's own unscaled time over the same frames.
            Assert.That(atOne.GameMilliseconds, Is.EqualTo(atOne.RealSeconds * 1_000.0).Within(atOne.RealSeconds * 10.0 + 2.0));
            Assert.That(atTwenty.GameMilliseconds, Is.EqualTo(atTwenty.RealSeconds * 20_000.0).Within(atTwenty.RealSeconds * 200.0 + 2.0));
            Assert.That(atTwenty.GameMilliseconds, Is.GreaterThan(atOne.GameMilliseconds * 10.0));
        }

        [UnityTest]
        public IEnumerator Bootstrapper_TicksTheClock_AndPauseStopsIt()
        {
            yield return OpenRoomThroughBootstrap();
            yield return new UnityEngine.WaitForSeconds(0.5f);
            var before = _root.Simulation.Now;
            Assert.That(before, Is.GreaterThan(GameTime.Start), "The clock should have advanced while the scene was running.");

            var pause = _root.Simulation.Pause("test");
            var frozen = _root.Simulation.Now;
            yield return new UnityEngine.WaitForSeconds(0.5f);
            Assert.That(_root.Simulation.Now, Is.EqualTo(frozen), "A paused clock must not move.");

            pause.Dispose();
            yield return new UnityEngine.WaitForSeconds(0.5f);
            Assert.That(_root.Simulation.Now, Is.GreaterThan(frozen), "The clock resumes after the pause is released.");
        }

        // ADR-581: until a start-room scene exists the running game starts Loop 001 from the test-room definition: no
        // ability choice, so time is not held, and the room's player entity is the protagonist actor. Since ADR-583 the
        // definition preselects AB_009 so the room can use telekinesis.
        [UnityTest]
        public IEnumerator Bootstrapper_StartsLoop001_FromTheTestRoomDefinition()
        {
            yield return OpenRoomThroughBootstrap();
            yield return null;

            Assert.That(_root.Session.Id.IsValid, Is.True);
            Assert.That(_root.Session.ActiveLoop, Is.SameAs(_root.Loop));
            Assert.That(_root.Loop.Id, Is.EqualTo(LoopId.First));
            Assert.That(_root.World, Is.SameAs(_root.Loop.World));
            Assert.That(_root.World.Content.ScenarioId, Is.EqualTo("PastFuture.Test.M1TestRoom"));
            Assert.That(_root.Loop.Lifecycle, Is.EqualTo(LoopLifecycleState.Running));
            Assert.That(_root.Simulation.Clock.IsHeld, Is.False);
            Assert.That(_root.World.Entities.TryGetKind(new EntityId(900001), out var kind), Is.True);
            Assert.That(kind, Is.EqualTo(EntityKind.Actor));
            Assert.That(_root.World.Abilities.Selected.Value, Is.EqualTo("AB_009"));
            Assert.That(_root.World.Abilities.Selector, Is.EqualTo(new EntityId(900001)));
        }

        private IEnumerator MeasureFall(ItemView box, FallMeasurement result)
        {
            // Start right after the bootstrapper's Update of a frame, so clock and unscaledTime cover the same frames.
            yield return null;
            var startReal = UnityEngine.Time.unscaledTime;
            var startGame = GameTotal();
            box.ShowInWorld(DropFrom, UnityEngine.Quaternion.identity);

            var steps = 0;
            while (box.transform.position.y > PassHeight && steps < MaxFixedSteps)
            {
                yield return new UnityEngine.WaitForFixedUpdate();
                steps++;
            }

            Assert.That(steps, Is.LessThan(MaxFixedSteps), "The box did not fall.");
            yield return null;
            result.FixedSteps = steps;
            result.RealSeconds = UnityEngine.Time.unscaledTime - startReal;
            result.GameMilliseconds = GameTotal() - startGame;
            yield return new UnityEngine.WaitForSeconds(1f); // let it settle before the next drop
        }

        /// <summary>Converted game time including what is not yet processed, so heartbeat rounding does not matter.</summary>
        private double GameTotal()
        {
            var clock = _root.Simulation.Clock;
            return clock.CommittedTime.Milliseconds + clock.PendingTimeBudget + clock.FractionalRemainder;
        }

        private IEnumerator OpenRoomThroughBootstrap()
        {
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
#endif
        }

        private static ItemView ItemViewOf(EntityId id) =>
            UnityEngine.Object.FindObjectsByType<ItemView>(UnityEngine.FindObjectsSortMode.None).Single(v => v.GetComponent<EntityView>().EntityId == id);

        private sealed class FallMeasurement
        {
            public int FixedSteps;
            public double RealSeconds;
            public double GameMilliseconds;

            public override string ToString() => $"{FixedSteps} fixed steps, {RealSeconds:0.000} real s, {GameMilliseconds:0} game ms";
        }
    }
}
