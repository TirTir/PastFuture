using PastFuture.UnityAdapters.Player;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;

namespace PastFuture.Presentation.Player
{
    /// <summary>
    /// First-person rig view (Handover 16-8, 16-17 Player Rig: Input, CameraPivot).
    /// Reads the Gameplay input map in Update, turns it into a world-space move intent for
    /// <see cref="PlayerMotor"/>, and applies yaw to the body and pitch to the camera pivot in LateUpdate.
    /// Continuous movement is merged input, not a Command (16-8). Holds only its own scene
    /// references; it uses no services and writes no WorldState.
    /// </summary>
    [UnityEngine.DisallowMultipleComponent]
    [UnityEngine.DefaultExecutionOrder(-100)] // Read input before PlayerMotor.Update moves the body.
    public sealed class FirstPersonPlayerRig : UnityEngine.MonoBehaviour
    {
        public const string GameplayMap = "Gameplay";
        public const string InteractionMap = "Interaction";
        public const string UiMap = "UI";
        public const string LoopMap = "Loop";

        /// <summary>Enabled only in the Editor and Development builds (<see cref="UnityEngine.Debug.isDebugBuild"/>).</summary>
        public const string DebugMap = "Debug";

        [UnityEngine.SerializeField] private UnityEngine.InputSystem.InputActionAsset controls;
        [UnityEngine.SerializeField] private PlayerMotor motor;
        [UnityEngine.SerializeField] private UnityEngine.Transform cameraPivot;
        [UnityEngine.SerializeField] private LookSettings look = new LookSettings();

        private UnityEngine.InputSystem.InputActionAsset _controlsInstance;
        private UnityEngine.InputSystem.InputActionMap _gameplay;
        private UnityEngine.InputSystem.InputActionMap _interaction;
        private UnityEngine.InputSystem.InputActionMap _ui;
        private UnityEngine.InputSystem.InputActionMap _loop;
        private UnityEngine.InputSystem.InputActionMap _debug;
        private UnityEngine.InputSystem.InputAction _move;
        private UnityEngine.InputSystem.InputAction _look;
        private UnityEngine.InputSystem.InputAction _sprint;
        private UnityEngine.InputSystem.InputAction _jump;
        private UnityEngine.InputSystem.InputAction _interact;
        private UnityEngine.InputSystem.InputAction _telekinesis;
        private UnityEngine.InputSystem.InputAction _read;
        private readonly UnityEngine.InputSystem.InputAction[] _choices = new UnityEngine.InputSystem.InputAction[Domain.Investigation.InvestigationDefinition.MaxTopicsPerNpc];
        private UnityEngine.InputSystem.InputAction _releaseCursor;
        private UnityEngine.InputSystem.InputAction _captureCursor;
        private UnityEngine.InputSystem.InputAction _restart;
        private UnityEngine.InputSystem.InputAction _confirmRestart;
        private UnityEngine.InputSystem.InputAction _cancelRestart;
        private UnityEngine.InputSystem.InputAction _debugDeath;
        private UnityEngine.InputSystem.InputAction _debugSave;
        private UnityEngine.InputSystem.InputAction _debugLoad;
        private UnityEngine.InputSystem.InputAction _debugOverlay;
        private UnityEngine.InputSystem.InputAction _debugFastForward;
        private FirstPersonLookState _lookState;
        private bool _ready;
        private PlayerPose _pendingRestorePose;
        private bool _inputCaptured;
        private bool _streamingBlocked;
        private PastFuture.Application.Knowledge.IGameplayPauseState _pause;
        private UnityEngine.InputSystem.InputAction _notebook;
        private bool _notebookBlocked, _resumeCaptured, _allowNotebookRecapture;
        private int _resumeInputFrame;
        public void InitializeGameplayPause(PastFuture.Application.Knowledge.IGameplayPauseState pause) => _pause = pause;
        public bool NotebookPressedThisFrame => _ready && _ui.enabled && _notebook.WasPressedThisFrame();
        public bool CloseNotebookPressedThisFrame => _ready && _ui.enabled && _releaseCursor.WasPressedThisFrame();
        public bool IsStreamingInputBlocked => _streamingBlocked;
        public bool IsNotebookInputBlocked => _notebookBlocked;
        public bool IsInputResumePending => UnityEngine.Time.frameCount < _resumeInputFrame;
        public void SetNotebookInputBlocked(bool blocked)
        {
            if (_notebookBlocked == blocked) return;
            _notebookBlocked = blocked;
            if (blocked)
            {
                _resumeCaptured = _inputCaptured; _allowNotebookRecapture = true; SetCursorCaptured(false);
            }
            else { _resumeInputFrame = UnityEngine.Time.frameCount + 1; SetCursorCaptured(_resumeCaptured && _allowNotebookRecapture && !_streamingBlocked); }
        }
        public void SetStreamingInputBlocked(bool blocked)
        {if(_streamingBlocked==blocked)return;_streamingBlocked=blocked;if(blocked)SetCursorCaptured(false);else if(!_notebookBlocked)SetCursorCaptured(true);}

        public FirstPersonLookState LookState => _lookState;

        /// <summary>
        /// Whether gameplay input (move, look, sprint, jump) is applied. Owned by the rig rather than read back
        /// from <see cref="UnityEngine.Cursor.lockState"/>: the OS lock may not take effect (no window,
        /// Game view not focused yet) and must not silently swallow input.
        /// </summary>
        public bool IsInputCaptured => _inputCaptured && !_streamingBlocked && !_notebookBlocked && _pause?.IsPaused != true && UnityEngine.Time.frameCount >= _resumeInputFrame;

        /// <summary>
        /// True in the frame the Interact key went down while input is captured. A discrete action
        /// (16-8): the consumer turns it into one pick-up or drop request.
        /// </summary>
        public bool InteractPressedThisFrame => _ready && IsInputCaptured && _interact.WasPressedThisFrame();

        /// <summary>
        /// True in the frame the Telekinesis key (F) went down while input is captured. A discrete action (16-8): the
        /// consumer turns it into one begin or end request (ADR-583).
        /// </summary>
        public bool AbilityPressedThisFrame => _ready && IsInputCaptured && _telekinesis.WasPressedThisFrame();
        public bool TelekinesisPressedThisFrame => AbilityPressedThisFrame;

        /// <summary>The Read key (R, provisional) went down this frame: read the held or aimed-at document (ADR-605).</summary>
        public bool ReadPressedThisFrame => _ready && IsInputCaptured && _read.WasPressedThisFrame();

        /// <summary>Which of the number keys 1~4 went down this frame, 0 for none: what to say in a conversation (ADR-651).</summary>
        public int ChoicePressedThisFrame
        {
            get
            {
                if (!_ready || !IsInputCaptured) return 0;
                for (var i = 0; i < _choices.Length; i++) if (_choices[i].WasPressedThisFrame()) return i + 1;
                return 0;
            }
        }

        /// <summary>The Restart key (F10) went down this frame: asks for a voluntary restart, still to be confirmed (ADR-585).</summary>
        public bool RestartPressedThisFrame => _ready && IsInputCaptured && _restart.WasPressedThisFrame();

        /// <summary>The confirm key (Y) of a pending restart question went down this frame.</summary>
        public bool ConfirmRestartPressedThisFrame => _ready && IsInputCaptured && _confirmRestart.WasPressedThisFrame();

        /// <summary>The cancel key (N) of a pending restart question went down this frame.</summary>
        public bool CancelRestartPressedThisFrame => _ready && IsInputCaptured && _cancelRestart.WasPressedThisFrame();

        /// <summary>The debug death key (F9) went down this frame. Never true outside the Editor and Development builds.</summary>
        public bool DebugDeathPressedThisFrame => _ready && IsInputCaptured && _debug.enabled && _debugDeath.WasPressedThisFrame();

        /// <summary>The debug save key (F5) went down this frame (ADR-590). Never true outside the Editor and Development builds.</summary>
        public bool DebugSavePressedThisFrame => _ready && IsInputCaptured && _debug.enabled && _debugSave.WasPressedThisFrame();

        /// <summary>The debug load key (F8) went down this frame (ADR-590). Never true outside the Editor and Development builds.</summary>
        public bool DebugLoadPressedThisFrame => _ready && IsInputCaptured && _debug.enabled && _debugLoad.WasPressedThisFrame();

        /// <summary>The debug overlay key (F3) went down this frame (ADR-598). Never true outside the Editor and Development builds.</summary>
        public bool DebugOverlayPressedThisFrame => _ready && IsInputCaptured && _debug.enabled && _debugOverlay.WasPressedThisFrame();

        /// <summary>The debug fast-forward key (F4) went down this frame (ADR-607). Never true outside the Editor and Development builds.</summary>
        public bool DebugFastForwardPressedThisFrame => _ready && IsInputCaptured && _debug.enabled && _debugFastForward.WasPressedThisFrame();

        private void Awake()
        {
            if (controls == null || motor == null || cameraPivot == null)
            {
                UnityEngine.Debug.LogError("[PastFuture.Presentation] FirstPersonPlayerRig is missing controls, motor or camera pivot.", this);
                enabled = false;
                return;
            }

            // Each rig uses its own copy of the asset: enabling the shared asset would leave action state on it
            // that outlives this rig (scene changes, repeated Play without domain reload, input test fixtures).
            _controlsInstance = UnityEngine.Object.Instantiate(controls);
            _gameplay = _controlsInstance.FindActionMap(GameplayMap, throwIfNotFound: true);
            _interaction = _controlsInstance.FindActionMap(InteractionMap, throwIfNotFound: true);
            _ui = _controlsInstance.FindActionMap(UiMap, throwIfNotFound: true);
            _move = _gameplay.FindAction("Move", throwIfNotFound: true);
            _look = _gameplay.FindAction("Look", throwIfNotFound: true);
            _sprint = _gameplay.FindAction("Sprint", throwIfNotFound: true);
            _jump = _gameplay.FindAction("Jump", throwIfNotFound: true);
            _interact = _interaction.FindAction("Interact", throwIfNotFound: true);
            _telekinesis = _interaction.FindAction("Telekinesis", throwIfNotFound: true);
            _read = _interaction.FindAction("Read", throwIfNotFound: true);
            for (var i = 0; i < _choices.Length; i++) _choices[i] = _interaction.FindAction("Choice" + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), throwIfNotFound: true);
            _releaseCursor = _ui.FindAction("ReleaseCursor", throwIfNotFound: true);
            _captureCursor = _ui.FindAction("CaptureCursor", throwIfNotFound: true);
            _notebook = _ui.FindAction("Notebook", throwIfNotFound: true);
            _loop = _controlsInstance.FindActionMap(LoopMap, throwIfNotFound: true);
            _debug = _controlsInstance.FindActionMap(DebugMap, throwIfNotFound: true);
            _restart = _loop.FindAction("Restart", throwIfNotFound: true);
            _confirmRestart = _loop.FindAction("ConfirmRestart", throwIfNotFound: true);
            _cancelRestart = _loop.FindAction("CancelRestart", throwIfNotFound: true);
            _debugDeath = _debug.FindAction("DebugDeath", throwIfNotFound: true);
            _debugSave = _debug.FindAction("DebugSave", throwIfNotFound: true);
            _debugLoad = _debug.FindAction("DebugLoad", throwIfNotFound: true);
            _debugOverlay = _debug.FindAction("DebugOverlay", throwIfNotFound: true);
            _debugFastForward = _debug.FindAction("DebugFastForward", throwIfNotFound: true);
            _lookState = new FirstPersonLookState(motor.transform.eulerAngles.y, cameraPivot.localEulerAngles.x, look);
            _ready = true;
            if(_pendingRestorePose!=null){var pose=_pendingRestorePose;_pendingRestorePose=null;RestoreWorldPose(pose);}
        }

        private void OnEnable()
        {
            if (!_ready)
            {
                return;
            }

            _gameplay.Enable();
            _interaction.Enable();
            _ui.Enable();
            _loop.Enable();
            if (UnityEngine.Debug.isDebugBuild)
            {
                _debug.Enable();
            }

            SetCursorCaptured(true);
        }

        private void OnDisable()
        {
            if (!_ready)
            {
                return;
            }

            _gameplay.Disable();
            _interaction.Disable();
            _ui.Disable();
            _loop.Disable();
            _debug.Disable();
            motor.SetMoveIntent(UnityEngine.Vector3.zero, false);
            SetCursorCaptured(false);
        }

        private void OnDestroy()
        {
            if (_controlsInstance != null)
            {
                UnityEngine.Object.Destroy(_controlsInstance);
                _controlsInstance = null;
            }
        }

        private void Update()
        {
            if (_notebookBlocked || _pause?.IsPaused == true) return;
            if(_streamingBlocked){motor.SetMoveIntent(UnityEngine.Vector3.zero,false);return;}
            if (_releaseCursor.WasPressedThisFrame())
            {
                SetCursorCaptured(false);
            }
            else if (_captureCursor.WasPressedThisFrame())
            {
                SetCursorCaptured(true);
            }

            var captured = IsInputCaptured;
            if (captured)
            {
                _lookState.Apply(_look.ReadValue<UnityEngine.Vector2>(), look);
            }

            var input = captured ? _move.ReadValue<UnityEngine.Vector2>() : UnityEngine.Vector2.zero;
            var yaw = UnityEngine.Quaternion.Euler(0f, _lookState.Yaw, 0f);
            motor.SetMoveIntent(yaw * new UnityEngine.Vector3(input.x, 0f, input.y), captured && _sprint.IsPressed());
            if (captured && _jump.WasPressedThisFrame() && !IsAnswering())
            {
                motor.RequestJump();
            }
        }

        /// <summary>The start-room choice or the restart question is open: walking stays possible, jumping does not (ADR-622).</summary>
        private bool IsAnswering() =>
            (TryGetComponent<PlayerAbilitySelection>(out var selection) && selection.IsChoosing)
            || (TryGetComponent<PlayerLoopControls>(out var loops) && loops.IsAskingToRestart);

        public PlayerPose CaptureWorldPose()
        {
            if(!_ready)throw new System.InvalidOperationException("Player rig has not awakened.");
            var p=motor.transform.position;var v=motor.PlanarVelocity;
            return new PlayerPose(new WorldPosition(p.x,p.y,p.z),_lookState.Yaw,_lookState.Pitch,new WorldPosition(v.x,motor.VerticalVelocity,v.z));
        }
        public void RestoreWorldPose(PlayerPose pose)
        {
            if(pose==null)throw new System.ArgumentNullException(nameof(pose));
            if(!_ready){_pendingRestorePose=pose;return;}
            motor.RestoreState(new UnityEngine.Vector3(pose.Position.X,pose.Position.Y,pose.Position.Z),
                new UnityEngine.Vector3(pose.Velocity.X,pose.Velocity.Y,pose.Velocity.Z));
            _lookState=new FirstPersonLookState(pose.Yaw,pose.Pitch,look);
            ApplyLook();
        }
        /// <summary>Sits in the bus (ADR-634): looking around goes on, walking and jumping do not.</summary>
        public void SetSeated(bool seated) => motor.SetCarried(seated);

        public void SetGroundMissing(bool missing) => motor.IsGroundMissing = missing;

        public void CarryTo(UnityEngine.Vector3 position) => motor.CarryTo(position);

        private void ApplyLook()
        {
            motor.transform.rotation=UnityEngine.Quaternion.Euler(0,_lookState.Yaw,0);
            cameraPivot.localRotation=UnityEngine.Quaternion.Euler(_lookState.Pitch,0,0);
        }
        private void LateUpdate()
        {
            ApplyLook();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            // Losing focus releases input; regaining it waits for a click, like Esc.
            if (_ready && isActiveAndEnabled && !hasFocus)
            {
                _allowNotebookRecapture = false;
                SetCursorCaptured(false);
            }
        }

        private void SetCursorCaptured(bool captured)
        {
            _inputCaptured = captured;
            UnityEngine.Cursor.lockState = captured ? UnityEngine.CursorLockMode.Locked : UnityEngine.CursorLockMode.None;
            UnityEngine.Cursor.visible = !captured;
        }
    }
}
