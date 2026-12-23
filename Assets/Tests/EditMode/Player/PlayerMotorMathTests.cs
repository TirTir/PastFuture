using NUnit.Framework;
using PastFuture.UnityAdapters.Player;

namespace PastFuture.Tests.EditMode.Player
{
    // Handover ID 없음: M1 movement math (ADR-572).
    [Category("Player")]
    public sealed class PlayerMotorMathTests
    {
        private const float Tolerance = 1e-4f;
        private static readonly UnityEngine.Vector3 Forward = new UnityEngine.Vector3(0f, 0f, 1f);

        [Test]
        public void PlayerMotorMath_WalkInputHeld_ReachesWalkSpeedWithoutOvershoot()
        {
            var settings = new MovementSettings();
            var velocity = UnityEngine.Vector3.zero;
            for (var i = 0; i < 120; i++)
            {
                velocity = PlayerMotorMath.StepPlanarVelocity(velocity, Forward, false, settings, 1f / 60f);
                Assert.That(velocity.magnitude, Is.LessThanOrEqualTo(settings.walkSpeed + Tolerance));
            }

            Assert.That(velocity.z, Is.EqualTo(settings.walkSpeed).Within(Tolerance));
        }

        [Test]
        public void PlayerMotorMath_SprintHeld_UsesSprintSpeed()
        {
            var settings = new MovementSettings();
            var velocity = UnityEngine.Vector3.zero;
            for (var i = 0; i < 120; i++)
            {
                velocity = PlayerMotorMath.StepPlanarVelocity(velocity, Forward, true, settings, 1f / 60f);
            }

            Assert.That(velocity.magnitude, Is.EqualTo(settings.sprintSpeed).Within(Tolerance));
        }

        [Test]
        public void PlayerMotorMath_DiagonalInput_IsNotFasterThanStraight()
        {
            var settings = new MovementSettings();
            var diagonal = new UnityEngine.Vector3(1f, 0f, 1f);
            var velocity = UnityEngine.Vector3.zero;
            for (var i = 0; i < 120; i++)
            {
                velocity = PlayerMotorMath.StepPlanarVelocity(velocity, diagonal, false, settings, 1f / 60f);
            }

            Assert.That(velocity.magnitude, Is.EqualTo(settings.walkSpeed).Within(Tolerance));
        }

        [Test]
        public void PlayerMotorMath_InputReleased_DeceleratesToZero()
        {
            var settings = new MovementSettings();
            var velocity = Forward * settings.walkSpeed;
            for (var i = 0; i < 60; i++)
            {
                velocity = PlayerMotorMath.StepPlanarVelocity(velocity, UnityEngine.Vector3.zero, false, settings, 1f / 60f);
            }

            Assert.That(velocity, Is.EqualTo(UnityEngine.Vector3.zero));
        }

        [Test]
        public void PlayerMotorMath_VerticalIntent_IsIgnored()
        {
            var settings = new MovementSettings();
            var velocity = PlayerMotorMath.StepPlanarVelocity(
                new UnityEngine.Vector3(0f, 5f, 0f), UnityEngine.Vector3.up, false, settings, 1f);

            Assert.That(velocity, Is.EqualTo(UnityEngine.Vector3.zero));
        }

        [Test]
        public void PlayerMotorMath_SameDurationAt30And60Fps_ReachesSameSpeed()
        {
            var settings = new MovementSettings();
            var at30 = UnityEngine.Vector3.zero;
            var at60 = UnityEngine.Vector3.zero;
            for (var i = 0; i < 6; i++)
            {
                at30 = PlayerMotorMath.StepPlanarVelocity(at30, Forward, false, settings, 1f / 30f);
            }

            for (var i = 0; i < 12; i++)
            {
                at60 = PlayerMotorMath.StepPlanarVelocity(at60, Forward, false, settings, 1f / 60f);
            }

            Assert.That(at30.z, Is.EqualTo(at60.z).Within(Tolerance));
        }

        [Test]
        public void PlayerMotorMath_Grounded_HoldsStickSpeed()
        {
            var settings = new MovementSettings();
            Assert.That(PlayerMotorMath.StepVerticalVelocity(-10f, true, settings, 1f / 60f),
                Is.EqualTo(-settings.groundedStickSpeed));
        }

        [Test]
        public void PlayerMotorMath_Falling_AcceleratesUntilMaxFallSpeed()
        {
            var settings = new MovementSettings();
            Assert.That(PlayerMotorMath.StepVerticalVelocity(0f, false, settings, 0.5f),
                Is.EqualTo(-settings.gravity * 0.5f).Within(Tolerance));
            Assert.That(PlayerMotorMath.StepVerticalVelocity(-49f, false, settings, 1f),
                Is.EqualTo(-settings.maxFallSpeed));
        }

        // ADR-635. Request 3 m/s along +z.
        [TestCase(0f, 3f, 0f, 3f, TestName = "PlayerMotorMath_KeptVelocity_FreeMove_IsKept")]
        [TestCase(0f, 0f, 0f, 0f, TestName = "PlayerMotorMath_KeptVelocity_StoppedByAWall_IsZero")]
        [TestCase(1.5f, 1.5f, 1.5f, 1.5f, TestName = "PlayerMotorMath_KeptVelocity_SlidingAlongAWall_IsKept")]
        [TestCase(0f, -300f, 0f, 0f, TestName = "PlayerMotorMath_KeptVelocity_PushedBack_IsZero")]
        [TestCase(300f, 0f, 0f, 0f, TestName = "PlayerMotorMath_KeptVelocity_PushedSideways_IsZero")]
        [TestCase(0f, 300f, 0f, 3f, TestName = "PlayerMotorMath_KeptVelocity_PushedForward_IsTheRequest")]
        public void PlayerMotorMath_KeptVelocity(float x, float z, float keptX, float keptZ)
        {
            var kept = PlayerMotorMath.KeptVelocity(Forward * 3f, new UnityEngine.Vector3(x, -5f, z), UnityEngine.Vector3.zero, 1f / 60f);
            Assert.That(kept.x, Is.EqualTo(keptX).Within(Tolerance));
            Assert.That(kept.y, Is.Zero);
            Assert.That(kept.z, Is.EqualTo(keptZ).Within(Tolerance));
        }

        // ADR-635. 280 m from the origin neighbouring floats are 0.03 mm apart.
        [Test]
        public void PlayerMotorMath_KeptVelocity_MoveRoundedAway_KeepsTheRequest()
        {
            var requested = Forward * 0.003f;
            Assert.That(PlayerMotorMath.KeptVelocity(requested, UnityEngine.Vector3.zero, Forward * -280f, 0.0001f), Is.EqualTo(requested));
            Assert.That(PlayerMotorMath.KeptVelocity(Forward * 3f, UnityEngine.Vector3.zero, Forward * -280f, 0.0001f), Is.EqualTo(UnityEngine.Vector3.zero));
        }

        // ADR-622.
        [TestCase(20)]
        [TestCase(30)]
        [TestCase(60)]
        [TestCase(1000)]
        public void PlayerMotorMath_Jump_ReachesJumpHeightAtEveryFrameRate(int fps)
        {
            var settings = new MovementSettings();
            var speed = PlayerMotorMath.JumpSpeed(settings);
            var height = 0f;
            var top = 0f;
            var grounded = true;
            for (var i = 0; i < fps; i++)
            {
                var next = PlayerMotorMath.StepVerticalVelocity(speed, grounded, settings, 1f / fps);
                height += PlayerMotorMath.VerticalDisplacement(speed, next, 1f / fps);
                speed = next;
                grounded = false;
                top = UnityEngine.Mathf.Max(top, height);
            }

            Assert.That(top, Is.EqualTo(settings.jumpHeight).Within(0.005f));
            Assert.That(height, Is.LessThan(0f), "Gravity must bring the body back down within a second.");
        }

        [TestCase(0f)]
        [TestCase(-1f)]
        public void PlayerMotorMath_NoJumpHeight_GivesNoJumpSpeed(float height)
        {
            Assert.That(PlayerMotorMath.JumpSpeed(new MovementSettings { jumpHeight = height }), Is.EqualTo(0f));
        }
    }
}
