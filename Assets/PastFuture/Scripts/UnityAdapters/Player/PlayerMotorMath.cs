namespace PastFuture.UnityAdapters.Player
{
    /// <summary>
    /// Pure velocity steps used by <see cref="PlayerMotor"/>. No scene access, so EditMode tests
    /// can check them directly. <c>deltaTime</c> is real (physics/presentation) time, never game time.
    /// </summary>
    public static class PlayerMotorMath
    {
        private const float InputDeadZoneSqr = 0.0001f;

        /// <summary>
        /// Moves the planar velocity toward <paramref name="intent"/> × speed. The intent is flattened
        /// and clamped to length 1, so diagonal input is not faster than straight input.
        /// </summary>
        public static UnityEngine.Vector3 StepPlanarVelocity(
            UnityEngine.Vector3 current, UnityEngine.Vector3 intent, bool sprint, MovementSettings settings, float deltaTime)
        {
            current.y = 0f;
            intent.y = 0f;
            if (intent.sqrMagnitude > 1f)
            {
                intent.Normalize();
            }

            var hasInput = intent.sqrMagnitude > InputDeadZoneSqr;
            var speed = sprint ? settings.sprintSpeed : settings.walkSpeed;
            var target = hasInput ? intent * speed : UnityEngine.Vector3.zero;
            var rate = hasInput ? settings.acceleration : settings.deceleration;
            return UnityEngine.Vector3.MoveTowards(current, target, rate * deltaTime);
        }

        /// <summary>
        /// Applies gravity. While grounded and not moving up, the vertical speed is held at
        /// -<see cref="MovementSettings.groundedStickSpeed"/> instead of growing.
        /// </summary>
        public static float StepVerticalVelocity(float current, bool grounded, MovementSettings settings, float deltaTime)
        {
            if (grounded && current <= 0f)
            {
                return -settings.groundedStickSpeed;
            }

            var next = current - settings.gravity * deltaTime;
            return next < -settings.maxFallSpeed ? -settings.maxFallSpeed : next;
        }

        /// <summary>Upward speed that reaches <see cref="MovementSettings.jumpHeight"/> under gravity; 0 when there is no jump.</summary>
        public static float JumpSpeed(MovementSettings settings) =>
            UnityEngine.Mathf.Sqrt(2f * UnityEngine.Mathf.Max(0f, settings.gravity) * UnityEngine.Mathf.Max(0f, settings.jumpHeight));

        /// <summary>
        /// Planar velocity without the part that pushes into an edge too steep to stand on; pushing would lift the body along it.
        /// <paramref name="edge"/> is its contact normal, zero for none.
        /// </summary>
        public static UnityEngine.Vector3 WithoutPushInto(UnityEngine.Vector3 velocity, UnityEngine.Vector3 edge)
        {
            var away = new UnityEngine.Vector3(edge.x, 0f, edge.z).normalized;
            return velocity - away * UnityEngine.Mathf.Min(0f, UnityEngine.Vector3.Dot(velocity, away));
        }

        /// <summary>
        /// Planar velocity to carry into the next move. A collision only takes away the part of the request that pushes into
        /// the surface, which leaves |achieved|² ≤ achieved · requested. Anything beyond that came from being pushed out of an
        /// overlap: in a very short frame a few centimetres would read as hundreds of m/s (ADR-635).
        /// A difference within the rounding of <paramref name="position"/> is no collision: 280 m from the origin the first
        /// moves of a walk round to nothing, and the body would never get going.
        /// </summary>
        public static UnityEngine.Vector3 KeptVelocity(
            UnityEngine.Vector3 requested, UnityEngine.Vector3 achieved, UnityEngine.Vector3 position, float deltaTime)
        {
            requested.y = 0f;
            achieved = new UnityEngine.Vector3(
                WithoutRounding(requested.x, achieved.x, position.x, deltaTime),
                0f,
                WithoutRounding(requested.z, achieved.z, position.z, deltaTime));
            var along = UnityEngine.Vector3.Dot(achieved, requested);
            var speedSqr = achieved.sqrMagnitude;
            if (along <= 0f)
            {
                return UnityEngine.Vector3.zero;
            }

            return speedSqr <= along ? achieved : achieved * (along / speedSqr);
        }

        private static float WithoutRounding(float requested, float achieved, float coordinate, float deltaTime)
        {
            const float relativeRounding = 1f / (1 << 22); // Two to four steps between neighbouring floats.
            var rounding = UnityEngine.Mathf.Max(1f, UnityEngine.Mathf.Abs(coordinate)) * relativeRounding;
            return UnityEngine.Mathf.Abs(achieved - requested) * deltaTime <= rounding ? requested : achieved;
        }

        /// <summary>Horizontal move that lets a body falling by <paramref name="fall"/> (negative) slide down along an edge.</summary>
        public static UnityEngine.Vector3 SlideOffEdge(UnityEngine.Vector3 edge, float fall)
        {
            var horizontal = new UnityEngine.Vector3(edge.x, 0f, edge.z);
            return fall >= 0f || horizontal.sqrMagnitude < 0.0001f
                ? UnityEngine.Vector3.zero
                : horizontal * (-fall * edge.y / horizontal.sqrMagnitude);
        }

        /// <summary>Height change of one step. The mean of both speeds keeps the jump height the same at every frame rate.</summary>
        public static float VerticalDisplacement(float before, float after, float deltaTime) => (before + after) * 0.5f * deltaTime;
    }
}
