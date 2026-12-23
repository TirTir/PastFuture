namespace PastFuture.UnityAdapters.Player
{
    /// <summary>
    /// CharacterController-based first-person body (Handover 16-8, 16-17 Player Rig; ADR-499 title).
    /// Adapter only: it moves the Unity body from a move intent and reports what happened.
    /// It owns no game rules and writes no WorldState. Moves in Update with real delta time;
    /// the 20x game clock never scales it (16-3: Time.timeScale is not used for game time).
    /// </summary>
    [UnityEngine.DisallowMultipleComponent]
    [UnityEngine.RequireComponent(typeof(UnityEngine.CharacterController))]
    public sealed class PlayerMotor : UnityEngine.MonoBehaviour
    {
        /// <summary>A jump that stops sinking for this long is held up by something, such as two close edges (seconds).</summary>
        private const float HeldSeconds = 0.2f;

        private PastFuture.Application.Knowledge.IGameplayPauseState _pause;
        public void InitializeGameplayPause(PastFuture.Application.Knowledge.IGameplayPauseState pause) => _pause = pause;
        [UnityEngine.SerializeField] private MovementSettings settings = new MovementSettings();

        private UnityEngine.CharacterController _controller;
        private UnityEngine.Vector3 _intent;
        private bool _sprint;
        private UnityEngine.Vector3 _planarVelocity;
        private float _verticalVelocity;
        private float _stepOffset;
        private bool _jumpRequested;
        private bool _jumping;
        private bool _standing;
        private bool _flatContact;
        private UnityEngine.Vector3 _edge;
        private float _lowest;
        private float _heldTime;

        /// <summary>Planar velocity actually achieved in the last move (after collisions), m/s.</summary>
        public UnityEngine.Vector3 PlanarVelocity => _planarVelocity;

        /// <summary>Vertical speed after the last move, m/s.</summary>
        public float VerticalVelocity => _verticalVelocity;

        /// <summary>Whether the body stood on something at the end of the last move. Brushing an edge in a jump is not standing (ADR-622).</summary>
        public bool IsGrounded => _standing;

        public MovementSettings Settings => settings;

        /// <summary>
        /// Sets the world-space move direction (y ignored, length clamped to 1) and sprint state.
        /// The intent stays until it is set again.
        /// </summary>
        public void SetMoveIntent(UnityEngine.Vector3 worldDirection, bool sprint)
        {
            _intent = worldDirection;
            _sprint = sprint;
        }

        /// <summary>
        /// Asks for one jump in the next move (ADR-622). It is dropped when the body does not stand on something then:
        /// no jump in the air and none saved up for the landing.
        /// </summary>
        public void RequestJump() => _jumpRequested = true;

        private void Awake()
        {
            _controller = GetComponent<UnityEngine.CharacterController>();
            _stepOffset = _controller.stepOffset;

            // CharacterController skips any move shorter than minMoveDistance (default 0.001 m).
            // At high frame rates a whole frame of walking is shorter than that, so the body would not move.
            _controller.minMoveDistance = 0f;
        }

        /// <summary>
        /// The body is carried by something else (ADR-634: it sits in the bus): it neither walks, jumps nor falls and does not
        /// touch anything until it is let go.
        /// </summary>
        public bool IsCarried { get; private set; }

        public void SetCarried(bool carried)
        {
            if (IsCarried == carried) return;
            IsCarried = carried;
            if (_controller == null) _controller = GetComponent<UnityEngine.CharacterController>();
            _controller.enabled = !carried;
            RestoreState(transform.position, UnityEngine.Vector3.zero);
        }

        /// <summary>
        /// The place the body stands in has no loaded ground (ADR-634: the bus put its passenger where loading had failed): it
        /// stays where it is instead of falling.
        /// </summary>
        public bool IsGroundMissing { get; set; }

        /// <summary>Puts a carried body where its carrier is.</summary>
        public void CarryTo(UnityEngine.Vector3 position)
        {
            if (IsCarried) transform.position = position;
        }

        private void OnDisable()
        {
            _intent = UnityEngine.Vector3.zero;
            _sprint = false;
            _planarVelocity = UnityEngine.Vector3.zero;
            _verticalVelocity = 0f;
            _jumpRequested = false;
        }

        /// <summary>Restore one committed checkpoint; input is local and never restored.</summary>
        public void RestoreState(UnityEngine.Vector3 position,UnityEngine.Vector3 velocity)
        {
            if(_controller==null)_controller=GetComponent<UnityEngine.CharacterController>();
            var wasEnabled=_controller.enabled;_controller.enabled=false;transform.position=position;_controller.enabled=wasEnabled;
            _intent=UnityEngine.Vector3.zero;_sprint=false;
            _planarVelocity=new UnityEngine.Vector3(velocity.x,0,velocity.z);_verticalVelocity=velocity.y;
            // A body saved in the air is still in its jump; one that stood on the ground clears this in its first move.
            _jumpRequested=false;_jumping=true;_standing=false;_edge=UnityEngine.Vector3.zero;_lowest=position.y;_heldTime=0f;
        }

        private void Update()
        {
            if (IsCarried || IsGroundMissing || _pause?.IsPaused == true)
            {
                _jumpRequested = false;
                return;
            }

            var deltaTime = UnityEngine.Time.deltaTime;
            if (deltaTime <= 0f)
            {
                return;
            }

            _planarVelocity = PlayerMotorMath.StepPlanarVelocity(_planarVelocity, _intent, _sprint, settings, deltaTime);

            if (_jumpRequested && _standing && _verticalVelocity <= 0f)
            {
                _verticalVelocity = PlayerMotorMath.JumpSpeed(settings);
                _jumping = _verticalVelocity > 0f;
            }

            _jumpRequested = false;
            var before = _verticalVelocity;
            _verticalVelocity = PlayerMotorMath.StepVerticalVelocity(before, _standing, settings, deltaTime);
            var fall = PlayerMotorMath.VerticalDisplacement(before, _verticalVelocity, deltaTime);
            _planarVelocity = PlayerMotorMath.WithoutPushInto(_planarVelocity, _edge);

            // In a jump the step offset would add to the jump height and lift the body onto a higher edge.
            _controller.stepOffset = _jumping ? 0f : _stepOffset;
            var slide = PlayerMotorMath.SlideOffEdge(_edge, fall);
            _flatContact = false;
            _edge = UnityEngine.Vector3.zero;
            var requested = _planarVelocity + slide / deltaTime;
            var flags = _controller.Move(_planarVelocity * deltaTime + UnityEngine.Vector3.up * fall + slide);
            UpdateSupport(deltaTime);

            // Keep only the velocity the controller achieved, so pushing into a wall does not build up speed. What it moved
            // on top of the request pushed the body out of an overlap and is not speed (ADR-635).
            _planarVelocity = PlayerMotorMath.KeptVelocity(requested, _controller.velocity, transform.position, deltaTime);
            if ((flags & UnityEngine.CollisionFlags.Above) != 0 && _verticalVelocity > 0f)
            {
                _verticalVelocity = 0f;
            }
        }

        private void OnControllerColliderHit(UnityEngine.ControllerColliderHit hit)
        {
            if (hit.normal.y >= UnityEngine.Mathf.Cos(_controller.slopeLimit * UnityEngine.Mathf.Deg2Rad))
            {
                _flatContact = true;
            }
            else if (_jumping && hit.normal.y > 0.01f)
            {
                _edge = hit.normal;
            }
        }

        /// <summary>
        /// Walking keeps <see cref="UnityEngine.CharacterController.isGrounded"/>: climbing a low step brushes its edge too.
        /// In a jump that flag is also true when the round bottom of the capsule touches the edge of a table, and the
        /// controller does not slide off by itself, so the body would hang there. A jump ends on a surface flat enough to
        /// stand on, or when the body no longer sinks.
        /// </summary>
        private void UpdateSupport(float deltaTime)
        {
            if (_jumping)
            {
                var height = transform.position.y;
                if (_verticalVelocity > 0f || height < _lowest - 0.01f)
                {
                    _lowest = height;
                    _heldTime = 0f;
                }
                else
                {
                    _heldTime += deltaTime;
                }

                _jumping = _verticalVelocity > 0f || (!_flatContact && _heldTime < HeldSeconds);
            }

            _standing = !_jumping && _controller.isGrounded;
            if (!_jumping)
            {
                _edge = UnityEngine.Vector3.zero;
            }
        }
    }
}
