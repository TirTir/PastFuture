using PastFuture.Application.Commands;
using PastFuture.Application.Knowledge;
using PastFuture.Application.Transit;
using PastFuture.Domain.Commands;
using PastFuture.Domain.World;
using PastFuture.UnityAdapters.Transit;

namespace PastFuture.Presentation.Player
{
    /// <summary>
    /// The player and the bus (ADR-634): E at the open door boards it, a Command decided by the loop. While the loop says the
    /// protagonist rides, the body sits in the bus view and only looks around. Getting off is the world's: the reporter puts the
    /// body where the world put the passenger. Owns the bus's view, one per loop.
    /// </summary>
    [UnityEngine.DisallowMultipleComponent]
    [UnityEngine.DefaultExecutionOrder(50)] // After the rig's look, before PlayerPoseReporter (100) reports the body.
    public sealed class PlayerTransit : UnityEngine.MonoBehaviour
    {
        private const float ProbeDistance = 4f;

        private TransitService _transit;
        private IGameplayPauseState _pause;
        private FirstPersonPlayerRig _rig;
        private PlayerLoopControls _loops;
        private PlayerTelekinesis _telekinesis;
        private UnityEngine.Transform _camera;
        private CommandId _pending;
        private bool _wasRiding;

        public BusView Bus { get; private set; }
        public CommandReceipt LastReceipt { get; private set; }
        public string LastNotice { get; private set; }

        /// <summary>Grows with every new notice, also when its text repeats.</summary>
        public int NoticeSequence { get; private set; }

        public void Initialize(TransitService transit, IGameplayPauseState pause)
        {
            _transit = transit?.Definition == null ? null : transit;
            _pause = pause;
            _rig = GetComponent<FirstPersonPlayerRig>();
            _loops = GetComponent<PlayerLoopControls>();
            _telekinesis = GetComponent<PlayerTelekinesis>();
            _camera = GetComponentInChildren<UnityEngine.Camera>(true).transform;
            _pending = CommandId.None;
            LastReceipt = null;
            RemoveBus();
            _wasRiding = _transit?.Ride != null;
            _rig.SetSeated(_wasRiding);
            if (_transit == null) return;
            var bus = new UnityEngine.GameObject("Bus_" + _transit.Definition.Bus.Value);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(bus, gameObject.scene);
            Bus = bus.AddComponent<BusView>();
            Bus.Initialize(_transit);
        }

        /// <summary>E belongs to the bus: at its open door, and for the whole ride (hands wait until the arrival).</summary>
        public bool ClaimsInteract => _transit != null && (_transit.Ride != null || (IsAimingAtBus && _transit.CanReachDoor));

        /// <summary>
        /// The player looks at the bus with nothing in front of it. The object it holds up by telekinesis does not count: it hangs
        /// in the line of sight, and E should reach the bus to say that it must be let go first (ADR-639).
        /// </summary>
        public bool IsAimingAtBus
        {
            get
            {
                if (_transit == null || Bus == null || _camera == null) return false;
                var ray = new UnityEngine.Ray(_camera.position, _camera.forward);
                return Bus.IsAimedAt(ray, out var distance) && distance <= ProbeDistance && !IsBlocked(ray, distance);
            }
        }

        private bool IsBlocked(UnityEngine.Ray ray, float distance)
        {
            var lifted = _telekinesis != null ? _telekinesis.Controlled : null;
            if (lifted == null)
                return UnityEngine.Physics.Raycast(ray, distance, UnityEngine.Physics.DefaultRaycastLayers, UnityEngine.QueryTriggerInteraction.Ignore);
            foreach (var hit in UnityEngine.Physics.RaycastAll(ray, distance, UnityEngine.Physics.DefaultRaycastLayers, UnityEngine.QueryTriggerInteraction.Ignore))
                if (!hit.collider.transform.IsChildOf(lifted.transform)) return true;
            return false;
        }

        private void Update()
        {
            if (_transit == null) return;
            FinishPending();
            if (_pending.IsValid || !CanAct() || !_rig.InteractPressedThisFrame || _transit.Ride != null || !IsAimingAtBus || !_transit.CanReachDoor) return;
            var submission = _transit.Board();
            _pending = submission.IsAccepted ? submission.Id : CommandId.None;
        }

        private void LateUpdate()
        {
            if (_transit == null) return;
            var riding = _transit.Ride != null;
            if (riding != _wasRiding)
            {
                _wasRiding = riding;
                _rig.SetSeated(riding);
                if (!riding) Notice("버스에서 내렸습니다.");
            }

            if (!riding || Bus == null) return;
            Bus.Step();
            var seat = _transit.Definition.Seat;
            _rig.CarryTo(Bus.transform.position + new UnityEngine.Vector3(seat.X, seat.Y, seat.Z));
        }

        private bool CanAct() => _pause?.IsPaused != true && _rig != null && !_rig.IsStreamingInputBlocked && !_rig.IsNotebookInputBlocked
            && !_rig.IsInputResumePending && (_loops == null || !_loops.IsAskingToRestart);

        private void FinishPending()
        {
            if (!_pending.IsValid || _transit.IsPending(_pending)) return;
            if (_transit.TryGetReceipt(_pending, out var receipt))
            {
                LastReceipt = receipt;
                Notice(receipt.IsCompleted ? "요금을 내고 버스에 탔습니다."
                    : receipt.Violation == WorldRuleViolation.InsufficientFunds ? "버스 요금이 모자랍니다."
                    : receipt.Violation == WorldRuleViolation.BusNotAtStop ? "버스가 이미 떠났습니다."
                    : receipt.Violation == WorldRuleViolation.BusOutOfReach ? "버스 문이 너무 멉니다."
                    : receipt.Violation == WorldRuleViolation.ActorControlling ? "염력을 놓아야 버스에 탈 수 있습니다." : "지금은 버스에 탈 수 없습니다.");
            }

            _pending = CommandId.None;
        }

        private void Notice(string text)
        {
            LastNotice = text;
            NoticeSequence++;
        }

        private void RemoveBus()
        {
            if (Bus != null) Destroy(Bus.gameObject);
            Bus = null;
        }

        private void OnDestroy() => RemoveBus();
    }
}
