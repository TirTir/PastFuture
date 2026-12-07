using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace PastFuture.Tests.PlayMode.Physics
{
    /// <summary>
    /// AB_001 technical experiment (Handover 16-9 AB_001, 16-17 "AB_001 단일 physics scene의 개별 시간 한계 초기 실험",
    /// 3절 P0; ADR-592): how far one body's own time can be stopped or slowed inside the single physics scene. The control
    /// lives here, in the test assembly: it is not a product feature, has no Domain state and is never saved.
    /// Physics is stepped by hand (<c>SimulationMode.Script</c>, 0.02 s) so the numbers are the same on every run.
    /// The measured values are written to the test output. Handover ID 없음 (UNITY_T027 needs the Domain time policy).
    /// </summary>
    [Category("Experiment")]
    public sealed class LocalTimeExperimentTests
    {
        private const float Step = 0.02f;
        private const float Cube = 0.5f;
        private const float GroundTop = 0f;

        private static int _runs;

        private readonly List<UnityEngine.GameObject> _created = new List<UnityEngine.GameObject>();
        private UnityEngine.SimulationMode _previousMode;
        private float _originX;

        [SetUp]
        public void StepPhysicsByHand()
        {
            _previousMode = UnityEngine.Physics.simulationMode;
            UnityEngine.Physics.simulationMode = UnityEngine.SimulationMode.Script;
            _originX = 2000f + (100f * _runs++);
            CreateGround();
        }

        [TearDown]
        public void RemoveBodies()
        {
            foreach (var created in _created)
            {
                if (created != null)
                {
                    UnityEngine.Object.DestroyImmediate(created);
                }
            }

            _created.Clear();
            UnityEngine.Physics.simulationMode = _previousMode;
        }

        [Test]
        public void Stop_FreezesAFallingBody_AndResumeGivesBackItsVelocity()
        {
            var body = CreateCube(new UnityEngine.Vector3(_originX, 5f, 0f));
            var control = new LocalTimeControl(body);
            Simulate(15, control);
            var before = body.linearVelocity;
            var stoppedAt = body.position;

            control.SetScale(0f);
            Simulate(50, control);

            Assert.That((body.position - stoppedAt).magnitude, Is.LessThan(1e-5f), "A stopped body moved.");
            control.SetScale(1f);
            Assert.That((body.linearVelocity - before).magnitude, Is.LessThan(1e-4f), "Resume did not give back the velocity.");
            Simulate(1, control);
            var expected = before + (UnityEngine.Physics.gravity * Step);
            Assert.That((body.linearVelocity - expected).magnitude, Is.LessThan(1e-3f));
            Simulate(200, control);
            Assert.That(body.position.y, Is.EqualTo(GroundTop + (Cube / 2f)).Within(0.02f));
            Log($"stop: velocity before {before.y:F4} m/s, after resume {expected.y:F4} m/s expected one step later, rest y {body.position.y:F4}");
        }

        [Test]
        public void AStoppedBody_IsAnImmovableObstacle_AndTakesNoImpulseWhileStopped()
        {
            var stopped = CreateCube(new UnityEngine.Vector3(_originX, 4f, 0f));
            var stoppedControl = new LocalTimeControl(stopped);
            var falling = CreateCube(new UnityEngine.Vector3(_originX, 7f, 0f));
            var fallingControl = new LocalTimeControl(falling);
            Simulate(15, stoppedControl, fallingControl);
            var velocityAtStop = stopped.linearVelocity;
            stoppedControl.SetScale(0f);
            var stoppedAt = stopped.position;

            Simulate(150, stoppedControl, fallingControl);

            Assert.That((stopped.position - stoppedAt).magnitude, Is.LessThan(1e-5f), "The falling body pushed the stopped one.");
            Assert.That(falling.position.y, Is.EqualTo(stoppedAt.y + Cube).Within(0.03f), "The falling body did not come to rest on the stopped one.");
            Assert.That(falling.linearVelocity.magnitude, Is.LessThan(0.05f));
            stoppedControl.SetScale(1f);

            // What hit it while it was stopped is not kept: it resumes with its own velocity (no force accumulation).
            Assert.That((stopped.linearVelocity - velocityAtStop).magnitude, Is.LessThan(1e-4f));
            Log($"obstacle: stopped y {stoppedAt.y:F4}, resting body y {falling.position.y:F4} (expected {stoppedAt.y + Cube:F4}), resumed velocity {stopped.linearVelocity.y:F4} = at stop {velocityAtStop.y:F4}");
        }

        [Test]
        public void StoppingAndResumingARestingBody_LeavesItInPlace()
        {
            var body = CreateCube(new UnityEngine.Vector3(_originX, GroundTop + (Cube / 2f) + 0.05f, 0f));
            var control = new LocalTimeControl(body);
            Simulate(150, control);
            var rest = body.position;
            var sleptBefore = body.IsSleeping();

            control.SetScale(0f);
            Simulate(50, control);
            control.SetScale(1f);
            var awakeAfterResume = !body.IsSleeping();
            Simulate(50, control);

            Assert.That((body.position - rest).magnitude, Is.LessThan(1e-3f));
            Log($"resting: drift {(body.position - rest).magnitude:E2} m, asleep before stop {sleptBefore}, awake right after resume {awakeAfterResume}, asleep 1 s later {body.IsSleeping()}");
        }

        [Test]
        public void Slow_AtAQuarter_FollowsTheNormalPathInAQuarterOfTheTime_AndGivesBackTheRealVelocity()
        {
            const float scale = 0.25f;
            var normal = CreateCube(new UnityEngine.Vector3(_originX, 8f, 0f));
            var slowed = CreateCube(new UnityEngine.Vector3(_originX + 3f, 8f, 0f));
            var normalControl = new LocalTimeControl(normal);
            var slowedControl = new LocalTimeControl(slowed);
            slowedControl.SetScale(scale);

            Simulate(40, normalControl, slowedControl);

            var normalFall = 8f - normal.position.y;
            var slowedFall = 8f - slowed.position.y;
            var analytic = 0.5f * -UnityEngine.Physics.gravity.y * (scale * 40 * Step) * (scale * 40 * Step);

            // Gravity g·s² on a velocity scaled by s: the same discrete path as the normal body, scaled by s².
            Assert.That(slowedFall, Is.EqualTo(scale * scale * normalFall).Within(1e-4f));
            Assert.That(slowedFall, Is.EqualTo(analytic).Within(0.01f), "Far from the analytic slowed fall.");
            slowedControl.SetScale(1f);

            // Back in normal time it moves as a body that lived s·t: v = g·s·t = s · (normal body's v).
            var released = slowed.linearVelocity.y;
            Assert.That(released, Is.EqualTo(scale * normal.linearVelocity.y).Within(1e-3f));
            Simulate(250, normalControl, slowedControl);
            Assert.That(slowed.position.y, Is.EqualTo(GroundTop + (Cube / 2f)).Within(0.02f));
            Log($"slow 0.25: fall in 0.8 s {slowedFall:F5} m (normal {normalFall:F5} m, analytic slowed {analytic:F5} m), velocity on release {released:F4} m/s");
        }

        [Test]
        public void ASlowedBody_HitByANormalOne_TakesTheImpulseUnscaled()
        {
            const float scale = 0.25f;
            var slowed = CreateCube(new UnityEngine.Vector3(_originX, 3f, 0f), gravity: false);
            var moving = CreateCube(new UnityEngine.Vector3(_originX - 2f, 3f, 0f), gravity: false);
            var slowedControl = new LocalTimeControl(slowed);
            var movingControl = new LocalTimeControl(moving);
            slowedControl.SetScale(scale);
            moving.linearVelocity = new UnityEngine.Vector3(2f, 0f, 0f);

            Simulate(100, slowedControl, movingControl);

            // Contacts are solved in the scene's one time: the slowed body gets the full impulse, as if it were normal.
            var hit = slowed.linearVelocity.x;
            Assert.That(hit, Is.GreaterThan(0.5f), "The slowed body took a scaled impulse.");
            slowedControl.SetScale(1f);
            Assert.That(slowed.linearVelocity.x, Is.EqualTo(hit / scale).Within(1e-3f));
            Log($"impulse: slowed body after the hit {hit:F4} m/s (the normal one {moving.linearVelocity.x:F4} m/s), on release {slowed.linearVelocity.x:F4} m/s");
        }

        private static void Simulate(int steps, params LocalTimeControl[] controls)
        {
            for (var i = 0; i < steps; i++)
            {
                foreach (var control in controls)
                {
                    control.BeforeSimulate();
                }

                UnityEngine.Physics.Simulate(Step);
            }
        }

        private static void Log(string line) => TestContext.Out.WriteLine("[ADR-592] " + line);

        private void CreateGround()
        {
            var ground = new UnityEngine.GameObject("Experiment Ground");
            ground.transform.position = new UnityEngine.Vector3(_originX, GroundTop - 0.5f, 0f);
            ground.AddComponent<UnityEngine.BoxCollider>().size = new UnityEngine.Vector3(40f, 1f, 40f);
            _created.Add(ground);
        }

        private UnityEngine.Rigidbody CreateCube(UnityEngine.Vector3 position, bool gravity = true)
        {
            var cube = new UnityEngine.GameObject("Experiment Cube");
            cube.transform.position = position;
            cube.AddComponent<UnityEngine.BoxCollider>().size = UnityEngine.Vector3.one * Cube;
            var body = cube.AddComponent<UnityEngine.Rigidbody>();
            body.mass = 1f;
            body.useGravity = gravity;
            _created.Add(cube);
            UnityEngine.Physics.SyncTransforms();
            return body;
        }

        /// <summary>
        /// One body's own time scale in the shared physics scene (experiment only). Stop: velocities kept aside, body made
        /// kinematic. Slow (0 &lt; s &lt; 1): velocities times s, gravity g·s² applied by hand before each step. Leaving a
        /// state gives the body back its normal-time velocities.
        /// </summary>
        private sealed class LocalTimeControl
        {
            private readonly UnityEngine.Rigidbody _body;
            private UnityEngine.Vector3 _stoppedVelocity;
            private UnityEngine.Vector3 _stoppedAngularVelocity;
            private bool _ownGravity;

            public LocalTimeControl(UnityEngine.Rigidbody body)
            {
                _body = body;
                _ownGravity = body.useGravity;
            }

            public float Scale { get; private set; } = 1f;

            public void SetScale(float scale)
            {
                if (scale < 0f || scale > 1f)
                {
                    throw new ArgumentOutOfRangeException(nameof(scale), scale, "0 (stop) to 1 (normal).");
                }

                if (scale == Scale)
                {
                    return;
                }

                if (Scale == 0f)
                {
                    _body.isKinematic = false;
                    _body.linearVelocity = _stoppedVelocity;
                    _body.angularVelocity = _stoppedAngularVelocity;
                }
                else if (Scale < 1f)
                {
                    _body.linearVelocity /= Scale;
                    _body.angularVelocity /= Scale;
                    _body.useGravity = _ownGravity;
                }

                if (scale == 0f)
                {
                    _stoppedVelocity = _body.linearVelocity;
                    _stoppedAngularVelocity = _body.angularVelocity;
                    _body.isKinematic = true;
                }
                else if (scale < 1f)
                {
                    _ownGravity = _body.useGravity;
                    _body.useGravity = false;
                    _body.linearVelocity *= scale;
                    _body.angularVelocity *= scale;
                }

                Scale = scale;
            }

            public void BeforeSimulate()
            {
                if (Scale > 0f && Scale < 1f && _ownGravity)
                {
                    _body.AddForce(UnityEngine.Physics.gravity * (Scale * Scale), UnityEngine.ForceMode.Acceleration);
                }
            }
        }
    }
}
