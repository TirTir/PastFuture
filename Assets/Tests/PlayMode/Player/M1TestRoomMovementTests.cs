using System.Collections;
using NUnit.Framework;
using PastFuture.Presentation.Player;
using PastFuture.UnityAdapters.Player;
using UnityEngine.TestTools;

namespace PastFuture.Tests.PlayMode.Player
{
    /// <summary>
    /// Movement and collision in the generated M1 test room (ADR-572). Handover ID 없음.
    /// The input rig is disabled and <see cref="PlayerMotor"/> is driven directly, because
    /// batchmode has no keyboard or mouse. Input wiring is checked by playing in the Editor.
    /// Geometry values match PastFuture.Editor.Dev.M1TestSceneBuilder.
    /// </summary>
    [Category("Player")]
    public sealed class M1TestRoomMovementTests
    {
        private const string ScenePath = "Assets/PastFuture/Scenes/Test/M1_TestRoom.unity";
        private const float Radius = 0.3f;

        private PlayerMotor _motor;
        private UnityEngine.CharacterController _controller;

        [UnitySetUp]
        public IEnumerator LoadTestRoom()
        {
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                ScenePath,
                new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
#else
            Assert.Ignore("The M1 test room is not in the build scene list; Editor only.");
            yield break;
#endif
            var rigs = UnityEngine.Object.FindObjectsByType<FirstPersonPlayerRig>(UnityEngine.FindObjectsSortMode.None);
            Assert.That(rigs, Has.Length.EqualTo(1), "Expected one FirstPersonPlayerRig in the test room.");
            Assert.That(rigs[0].enabled, Is.True, "Rig disabled itself: a serialized reference is missing.");
            rigs[0].enabled = false;

            _motor = rigs[0].GetComponent<PlayerMotor>();
            _controller = rigs[0].GetComponent<UnityEngine.CharacterController>();
            Assert.That(_motor, Is.Not.Null);
            Assert.That(_controller, Is.Not.Null);
        }

        [TearDown]
        public void ResetFrameTime()
        {
            UnityEngine.Time.captureDeltaTime = 0f;
        }

        [UnityTest]
        public IEnumerator M1TestRoom_HasOneCameraAndOneAudioListener()
        {
            yield return null;
            Assert.That(UnityEngine.Object.FindObjectsByType<UnityEngine.Camera>(UnityEngine.FindObjectsSortMode.None), Has.Length.EqualTo(1));
            Assert.That(UnityEngine.Object.FindObjectsByType<UnityEngine.AudioListener>(UnityEngine.FindObjectsSortMode.None), Has.Length.EqualTo(1));
        }

        [Test]
        public void PlayerMotor_Controller_HasZeroMinMoveDistance()
        {
            Assert.That(_controller.minMoveDistance, Is.EqualTo(0f), "Small per-frame moves would be dropped at high frame rates.");
        }

        [UnityTest]
        public IEnumerator PlayerMotor_AtSpawn_SettlesGroundedOnFloor()
        {
            yield return new UnityEngine.WaitForSeconds(0.5f);

            Assert.That(_motor.IsGrounded, Is.True);
            Assert.That(_motor.transform.position.y, Is.EqualTo(0f).Within(0.1f));
        }

        [UnityTest]
        public IEnumerator PlayerMotor_WalkIntent_ReachesWalkSpeed()
        {
            _motor.SetMoveIntent(new UnityEngine.Vector3(0f, 0f, 1f), false);
            yield return new UnityEngine.WaitForSeconds(0.5f);

            Assert.That(_motor.PlanarVelocity.magnitude, Is.EqualTo(_motor.Settings.walkSpeed).Within(0.2f));
        }

        [UnityTest]
        public IEnumerator PlayerMotor_SprintIntent_ReachesSprintSpeed()
        {
            _motor.SetMoveIntent(new UnityEngine.Vector3(0f, 0f, 1f), true);
            yield return new UnityEngine.WaitForSeconds(0.5f);

            Assert.That(_motor.PlanarVelocity.magnitude, Is.EqualTo(_motor.Settings.sprintSpeed).Within(0.3f));
        }

        [UnityTest]
        public IEnumerator PlayerMotor_WalkIntoWall_StopsAtWall()
        {
            // South wall inner face is z = -3; spawn is z = -1.5.
            _motor.SetMoveIntent(new UnityEngine.Vector3(0f, 0f, -1f), false);
            yield return new UnityEngine.WaitForSeconds(2f);

            Assert.That(_motor.transform.position.z, Is.LessThan(-3f + Radius + 0.05f), "The player did not reach the wall.");
            Assert.That(_motor.transform.position.z, Is.GreaterThanOrEqualTo(-3f + Radius - 0.05f), "The player went into the wall.");
            Assert.That(_motor.PlanarVelocity.magnitude, Is.LessThan(0.1f), "Speed must not build up against a wall.");
        }

        [UnityTest]
        public IEnumerator PlayerMotor_LowStep_IsClimbed()
        {
            // 0.2 m step spans x 1..2, z -2..-1; stepOffset is 0.3 m.
            yield return Teleport(new UnityEngine.Vector3(1.5f, 0.05f, -2.6f));
            _motor.SetMoveIntent(new UnityEngine.Vector3(0f, 0f, 1f), false);

            var maxY = float.MinValue;
            var elapsed = 0f;
            while (elapsed < 0.6f)
            {
                yield return null;
                elapsed += UnityEngine.Time.deltaTime;
                maxY = UnityEngine.Mathf.Max(maxY, _motor.transform.position.y);
            }

            Assert.That(maxY, Is.GreaterThan(0.15f), "The player did not step up onto the 0.2 m step.");
            Assert.That(_motor.transform.position.z, Is.GreaterThan(-1.6f), "The player stopped at the low step.");
        }

        [UnityTest]
        public IEnumerator PlayerMotor_TallBlock_BlocksMovement()
        {
            // 0.5 m block spans x 1..2, z 0.5..1.5; higher than stepOffset.
            yield return Teleport(new UnityEngine.Vector3(1.5f, 0.05f, -0.4f));
            _motor.SetMoveIntent(new UnityEngine.Vector3(0f, 0f, 1f), false);
            yield return new UnityEngine.WaitForSeconds(1.5f);

            Assert.That(_motor.transform.position.z, Is.GreaterThan(0.5f - Radius - 0.05f), "The player did not reach the block.");
            Assert.That(_motor.transform.position.z, Is.LessThanOrEqualTo(0.5f - Radius + 0.05f), "The player went into the block.");
            Assert.That(_motor.transform.position.y, Is.LessThan(0.1f), "The player climbed the 0.5 m block.");
        }

        // ADR-635: a body touching the block is sometimes pushed 3 cm out of it within one frame. That push must not become speed.
        // It takes uneven sub-millisecond frames, so the frame times come from a fixed random sequence.
        [UnityTest]
        public IEnumerator PlayerMotor_RepeatedWalksIntoTallBlock_NeverThrownBack([Values(0.001f, 0.002f)] float longestFrame)
        {
            const int walks = 26;
            var random = new System.Random(1);
            var thrown = 0;
            var farthest = 0f;
            var fastest = 0f;
            for (var walk = 0; walk < walks; walk++)
            {
                UnityEngine.Time.captureDeltaTime = 1f / 60f;
                _motor.SetMoveIntent(UnityEngine.Vector3.zero, false);
                yield return Teleport(new UnityEngine.Vector3(1.5f, 0.05f, -0.4f));
                _motor.SetMoveIntent(new UnityEngine.Vector3(0f, 0f, 1f), false);
                var reached = float.MinValue;
                var back = 0f;
                for (var elapsed = 0f; elapsed < 1.2f; elapsed += UnityEngine.Time.deltaTime)
                {
                    UnityEngine.Time.captureDeltaTime = UnityEngine.Mathf.Lerp(longestFrame * 0.1f, longestFrame, (float)random.NextDouble());
                    yield return null;
                    var z = _motor.transform.position.z;
                    reached = UnityEngine.Mathf.Max(reached, z);
                    back = UnityEngine.Mathf.Max(back, reached - z);
                    fastest = UnityEngine.Mathf.Max(fastest, _motor.PlanarVelocity.magnitude);
                }

                Assert.That(reached, Is.EqualTo(0.5f - Radius).Within(0.05f), $"Walk {walk} did not end at the block.");
                farthest = UnityEngine.Mathf.Max(farthest, back);
                if (back > 0.1f)
                {
                    thrown++;
                }
            }

            TestContext.Out.WriteLine($"{walks} walks: thrown {thrown}, farthest back {farthest:F3} m, fastest {fastest:F2} m/s");
            Assert.That(thrown, Is.Zero, $"Thrown back in {thrown} of {walks} walks, up to {farthest:F2} m at {fastest:F1} m/s.");
            Assert.That(fastest, Is.LessThan(_motor.Settings.walkSpeed + 0.1f), "Being pushed out of the block became speed.");
        }

        // ADR-635: at these frame times and 280 m from the origin, one frame of walking is only a few float steps long.
        [UnityTest]
        public IEnumerator PlayerMotor_ShortFramesFarFromTheOrigin_WalksAtWalkSpeed([Values(0.0001f, 0.0003f)] float frame)
        {
            var floor = UnityEngine.GameObject.CreatePrimitive(UnityEngine.PrimitiveType.Cube);
            floor.transform.position = new UnityEngine.Vector3(-280f, -0.5f, 0f);
            floor.transform.localScale = new UnityEngine.Vector3(20f, 1f, 4f);
            UnityEngine.Time.captureDeltaTime = 1f / 60f;
            yield return Teleport(new UnityEngine.Vector3(-278f, 0.05f, 0f));
            var start = _motor.transform.position.x;
            _motor.SetMoveIntent(new UnityEngine.Vector3(-1f, 0f, 0f), false);
            UnityEngine.Time.captureDeltaTime = frame;
            for (var elapsed = 0f; elapsed < 1f; elapsed += frame)
            {
                yield return null;
            }

            var walked = start - _motor.transform.position.x;
            TestContext.Out.WriteLine($"1 s walk at {frame * 1000f:F1} ms frames, 280 m out: {walked:F3} m, {_motor.PlanarVelocity.magnitude:F2} m/s");
            Assert.That(walked, Is.EqualTo(2.85f).Within(0.3f));
        }

        [UnityTest]
        public IEnumerator PlayerMotor_ThroughDoorway_EntersCorridor()
        {
            yield return Teleport(new UnityEngine.Vector3(0f, 0.05f, 2f));
            _motor.SetMoveIntent(new UnityEngine.Vector3(0f, 0f, 1f), false);
            yield return new UnityEngine.WaitForSeconds(1.5f);

            var position = _motor.transform.position;
            Assert.That(position.z, Is.GreaterThan(4f), "The player did not pass the 1 m doorway.");
            Assert.That(UnityEngine.Mathf.Abs(position.x), Is.LessThanOrEqualTo(1f - Radius + 0.05f));
        }

        [UnityTest]
        public IEnumerator PlayerMotor_SameWalkAt30And60Fps_CoversSameDistance()
        {
            // Fixed frame times stand in for 30 and 60 FPS (batchmode otherwise runs at thousands of FPS).
            var distances = new float[2];
            var frameRates = new[] { 30, 60 };
            for (var i = 0; i < frameRates.Length; i++)
            {
                UnityEngine.Time.captureDeltaTime = 1f / frameRates[i];
                yield return Teleport(new UnityEngine.Vector3(-0.5f, 0.05f, -2.5f));
                var startZ = _motor.transform.position.z;
                _motor.SetMoveIntent(new UnityEngine.Vector3(0f, 0f, 1f), false);
                for (var frame = 0; frame < frameRates[i]; frame++) // one second of game frames
                {
                    yield return null;
                }

                _motor.SetMoveIntent(UnityEngine.Vector3.zero, false);
                distances[i] = _motor.transform.position.z - startZ;
            }

            UnityEngine.Time.captureDeltaTime = 0f;
            TestContext.Out.WriteLine($"1 s walk: 30 FPS {distances[0]:F3} m, 60 FPS {distances[1]:F3} m");
            Assert.That(distances[0], Is.GreaterThan(2f), "The player barely moved at 30 FPS.");
            Assert.That(distances[0], Is.EqualTo(distances[1]).Within(0.1f),
                $"30 FPS moved {distances[0]:F3} m, 60 FPS moved {distances[1]:F3} m.");
        }

        private IEnumerator Teleport(UnityEngine.Vector3 position)
        {
            // A CharacterController overrides transform writes while enabled.
            _controller.enabled = false;
            _motor.transform.position = position;
            _controller.enabled = true;
            yield return new UnityEngine.WaitForSeconds(0.2f); // Settle onto the floor.
        }

        // ADR-622: 0.55 m jump, and no step offset on top of it.
        [UnityTest]
        public IEnumerator PlayerMotor_JumpAt30And60Fps_ReachesTheSameHeight_AndLands()
        {
            foreach (var frameRate in new[] { 30, 60 })
            {
                UnityEngine.Time.captureDeltaTime = 1f / frameRate;
                yield return Teleport(new UnityEngine.Vector3(0f, 0.05f, -2f));
                var floor = _motor.transform.position.y;
                var top = floor;
                _motor.RequestJump();
                for (var frame = 0; frame < frameRate; frame++)
                {
                    yield return null;
                    top = UnityEngine.Mathf.Max(top, _motor.transform.position.y);
                }

                Assert.That(top - floor, Is.EqualTo(0.55f).Within(0.02f), $"Jump height at {frameRate} FPS.");
                Assert.That(_motor.transform.position.y, Is.EqualTo(floor).Within(0.01f), "The player did not land.");
                Assert.That(_motor.IsGrounded, Is.True);
            }
        }

        [UnityTest]
        public IEnumerator PlayerMotor_JumpAtTheTallBlock_GetsOnIt([Values(30, 60, 240, 1000)] int frameRate)
        {
            UnityEngine.Time.captureDeltaTime = 1f / frameRate;
            yield return Teleport(new UnityEngine.Vector3(1.5f, 0.05f, -0.3f));
            _motor.SetMoveIntent(new UnityEngine.Vector3(0f, 0f, 1f), false);
            _motor.RequestJump();
            yield return new UnityEngine.WaitForSeconds(0.45f);
            _motor.SetMoveIntent(UnityEngine.Vector3.zero, false);
            yield return new UnityEngine.WaitForSeconds(0.5f);

            Assert.That(_motor.transform.position.y, Is.EqualTo(0.5f).Within(0.06f), "The player did not get onto the 0.5 m block.");
            Assert.That(_motor.IsGrounded, Is.True);
        }

        [UnityTest]
        public IEnumerator PlayerMotor_JumpAtTheTable_DoesNotGetOnIt_AndStepsWorkAgainAfterwards([Values(30, 60, 240, 1000)] int frameRate)
        {
            // 0.75 m table spans z -1.8..-1.2. The step offset (0.3 m), or a second jump off its edge, would carry the body
            // over it. The request is repeated every frame: brushing the edge must not count as standing.
            UnityEngine.Time.captureDeltaTime = 1f / frameRate;
            yield return Teleport(new UnityEngine.Vector3(-1.5f, 0.05f, -2.5f));
            _motor.SetMoveIntent(new UnityEngine.Vector3(0f, 0f, 1f), false);
            var top = 0f;
            for (var frame = 0; frame < frameRate * 3; frame++)
            {
                _motor.RequestJump();
                yield return null;
                top = UnityEngine.Mathf.Max(top, _motor.transform.position.y);
            }

            _motor.SetMoveIntent(UnityEngine.Vector3.zero, false);
            yield return new UnityEngine.WaitForSeconds(1f);
            Assert.That(top, Is.GreaterThan(0.5f), "The player did not jump.");
            Assert.That(top, Is.LessThan(0.65f), "The player rose above the jump height at the table.");
            Assert.That(_motor.transform.position.z, Is.LessThan(-1.8f), "The player got onto the table.");
            Assert.That(_motor.transform.position.y, Is.LessThan(0.1f), "The player hung at the table edge.");
            Assert.That(_motor.IsGrounded, Is.True);
            Assert.That(_controller.stepOffset, Is.EqualTo(0.3f).Within(0.0001f), "The step offset did not come back after landing.");
        }

        [UnityTest]
        public IEnumerator PlayerMotor_RestoredInTheAirAtTheTable_IsStillInItsJump([Values(30, 60, 240, 1000)] int frameRate)
        {
            UnityEngine.Time.captureDeltaTime = 1f / frameRate;
            yield return Teleport(new UnityEngine.Vector3(-1.5f, 0.05f, -2.5f));
            _motor.RestoreState(new UnityEngine.Vector3(-1.5f, 0.5f, -2.2f), new UnityEngine.Vector3(0f, 0.5f, 3f));
            _motor.SetMoveIntent(new UnityEngine.Vector3(0f, 0f, 1f), false);
            yield return new UnityEngine.WaitForSeconds(0.6f);

            Assert.That(_motor.transform.position.z, Is.LessThan(-1.8f), "The restored body stepped onto the table.");
            Assert.That(_motor.transform.position.y, Is.LessThan(0.1f));
        }

        [UnityTest]
        public IEnumerator PlayerMotor_JumpRequestedInAPause_IsNotSavedUp()
        {
            yield return Teleport(new UnityEngine.Vector3(0f, 0.05f, -2f));
            var floor = _motor.transform.position.y;
            var pause = new Pause { IsPaused = true };
            _motor.InitializeGameplayPause(pause);
            _motor.RequestJump();
            yield return null;
            yield return null;
            pause.IsPaused = false;
            yield return new UnityEngine.WaitForSeconds(0.2f);

            Assert.That(_motor.transform.position.y, Is.EqualTo(floor).Within(0.01f));
        }

        // 0.5 m wide gap between two 0.4 m high boxes: their edges are too steep to stand on, but together they hold the body.
        [UnityTest]
        public IEnumerator PlayerMotor_WedgedBetweenTwoEdges_CanStillJumpOut([Values(30, 240)] int frameRate)
        {
            UnityEngine.Time.captureDeltaTime = 1f / frameRate;
            foreach (var x in new[] { -0.75f, 0.75f })
            {
                var box = UnityEngine.GameObject.CreatePrimitive(UnityEngine.PrimitiveType.Cube);
                box.transform.position = new UnityEngine.Vector3(x, 0.2f, 0f);
                box.transform.localScale = new UnityEngine.Vector3(1f, 0.4f, 1f);
            }

            // Restored in the air: the body is in a jump when it falls into the gap.
            _motor.RestoreState(new UnityEngine.Vector3(0f, 0.6f, 0f), UnityEngine.Vector3.zero);
            yield return new UnityEngine.WaitForSeconds(1f);
            var rest = _motor.transform.position.y;
            Assert.That(rest, Is.InRange(0.1f, 0.42f), "The body must be wedged for this check.");
            Assert.That(_motor.IsGrounded, Is.True);

            _motor.RequestJump();
            yield return new UnityEngine.WaitForSeconds(0.2f);
            Assert.That(_motor.transform.position.y - rest, Is.GreaterThan(0.3f), "The wedged player could not jump.");
        }

        private sealed class Pause : PastFuture.Application.Knowledge.IGameplayPauseState
        {
            public bool IsPaused { get; set; }
        }
    }
}
