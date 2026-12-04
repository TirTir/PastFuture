using System.Collections;
using NUnit.Framework;
using PastFuture.Presentation.Player;
using PastFuture.UnityAdapters.Player;
using UnityEngine.TestTools;

namespace PastFuture.Tests.PlayMode.Player
{
    /// <summary>
    /// M1 step 6: initial time-scale measurement (Handover 4절 M1, 16-3, 15-11). Handover ID 없음.
    /// Walks and sprints one fixed route in the M1 test room through the real input path
    /// (virtual keyboard → PastFutureControls → rig → PlayerMotor) and writes how long it took in play
    /// seconds and what that would be in game time at the 5/10/20/30× candidates.
    /// There is no GameClock before M2, so nothing here advances game time; the conversion is
    /// play seconds × scale. Whether the result feels right needs a person.
    /// The assertions only check that the measurement is valid (the route was not blocked).
    /// </summary>
    [Category("Player")]
    [Category("Measurement")]
    public sealed class TimeScaleMeasurementTests : UnityEngine.InputSystem.InputTestFixture
    {
        private const string ScenePath = "Assets/PastFuture/Scenes/Test/M1_TestRoom.unity";

        /// <summary>Play frame rate used for the measurement (batchmode otherwise runs uncapped).</summary>
        private const int FrameRate = 60;

        /// <summary>Route: from spawn (z = -1.5) through the doorway to this z near the corridor end wall.</summary>
        private const float FinishZ = 12.5f;

        private const float TimeoutSeconds = 15f;
        private static readonly int[] CandidateScales = { 5, 10, 20, 30 };

        private UnityEngine.InputSystem.Keyboard _keyboard;
        private FirstPersonPlayerRig _rig;
        private PlayerMotor _motor;

        [UnityTearDown]
        public IEnumerator CleanUp()
        {
            UnityEngine.Time.captureDeltaTime = 0f;
            yield return null;
            var empty = UnityEngine.SceneManagement.SceneManager.CreateScene("TimeScaleMeasurementEmpty");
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
        public IEnumerator Walk_SpawnToCorridorEnd_IsMeasured()
        {
            yield return MeasureRoute(sprint: false);
        }

        [UnityTest]
        public IEnumerator Sprint_SpawnToCorridorEnd_IsMeasured()
        {
            yield return MeasureRoute(sprint: true);
        }

        private IEnumerator MeasureRoute(bool sprint)
        {
            yield return LoadTestRoom();
            UnityEngine.Time.captureDeltaTime = 1f / FrameRate;
            yield return null;

            var start = _motor.transform.position;
            var distance = FinishZ - start.z;
            var speed = sprint ? _motor.Settings.sprintSpeed : _motor.Settings.walkSpeed;

            if (sprint)
            {
                Press(_keyboard.leftShiftKey);
            }

            Press(_keyboard.wKey);
            var frames = 0;
            var maxFrames = (int)(TimeoutSeconds * FrameRate);
            var maxSideways = 0f;
            while (_motor.transform.position.z < FinishZ && frames < maxFrames)
            {
                yield return null;
                frames++;
                maxSideways = UnityEngine.Mathf.Max(maxSideways, UnityEngine.Mathf.Abs(_motor.transform.position.x - start.x));
            }

            Release(_keyboard.wKey);
            if (sprint)
            {
                Release(_keyboard.leftShiftKey);
            }

            var seconds = frames / (float)FrameRate;

            // Constant acceleration from rest: distance / speed + speed / (2 × acceleration).
            var expected = distance / speed + speed / (2f * _motor.Settings.acceleration);

            var mode = sprint ? "Sprint" : "Walk";
            TestContext.Out.WriteLine(
                $"[TimeScale] {mode} {distance:F2} m at {speed:F1} m/s: {seconds:F2} s play time " +
                $"({frames} frames at {FrameRate} FPS; ideal {expected:F2} s)");
            foreach (var scale in CandidateScales)
            {
                var gameSeconds = seconds * scale;
                TestContext.Out.WriteLine($"[TimeScale]   {scale,2}x → {gameSeconds:F0} game s ({gameSeconds / 60f:F1} game min)");
            }

            Assert.That(frames, Is.LessThan(maxFrames), $"{mode}: the player did not reach z = {FinishZ} (blocked on the route?).");
            Assert.That(seconds, Is.EqualTo(expected).Within(0.25f),
                $"{mode}: {seconds:F2} s differs from the unobstructed {expected:F2} s; the route was not straight.");
            Assert.That(maxSideways, Is.LessThan(0.05f), $"{mode}: the player drifted sideways {maxSideways:F3} m.");
        }

        private IEnumerator LoadTestRoom()
        {
            // Devices must exist in the test input system before the rig enables its actions.
            _keyboard = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
            UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();

#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                ScenePath,
                new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
#else
            Assert.Ignore("The M1 test room is not in the build scene list; Editor only.");
            yield break;
#endif
            var rigs = UnityEngine.Object.FindObjectsByType<FirstPersonPlayerRig>(UnityEngine.FindObjectsSortMode.None);
            Assert.That(rigs, Has.Length.EqualTo(1));
            _rig = rigs[0];
            Assert.That(_rig.enabled, Is.True, "Rig disabled itself: a serialized reference is missing.");
            Assert.That(_rig.IsInputCaptured, Is.True);
            _motor = _rig.GetComponent<PlayerMotor>();

            // Let the player land before measuring.
            yield return new UnityEngine.WaitForSeconds(0.3f);
            Assert.That(_motor.IsGrounded, Is.True);
        }
    }
}
