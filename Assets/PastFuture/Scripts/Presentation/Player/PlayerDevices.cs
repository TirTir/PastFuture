using PastFuture.Application.Commands;
using PastFuture.Application.Devices;
using PastFuture.Application.Knowledge;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.World;
using PastFuture.UnityAdapters.Devices;
using PastFuture.UnityAdapters.Entities;

namespace PastFuture.Presentation.Player
{
    /// <summary>
    /// The player's devices (ADR-618): E moves the aimed-at breaker, or copies a recording at the recorder (ADR-623), with any ability; F uses AB_005 on the aimed-at light or
    /// camera. Both are Commands decided by the loop. It also says what a device did and what a camera had recorded.
    /// </summary>
    [UnityEngine.DisallowMultipleComponent]
    public sealed class PlayerDevices : UnityEngine.MonoBehaviour
    {
        /// <summary>Longer than AB_005's horizontal range, so that a lamp on the ceiling or a wall is still aimed at.</summary>
        private const float ProbeDistance = 10f;

        private DeviceService _devices;
        private IGameplayPauseState _pause;
        private FirstPersonPlayerRig _rig;
        private PlayerLoopControls _loops;
        private EntityView _actor;
        private UnityEngine.Transform _camera;
        private CommandId _pending;
        private EntityId _used;
        private int _read;
        private bool _flickering;

        public CommandReceipt LastReceipt { get; private set; }

        public string LastNotice { get; private set; }

        /// <summary>Grows with every new notice, also when its text repeats.</summary>
        public int NoticeSequence { get; private set; }

        public void Initialize(DeviceService devices, IGameplayPauseState pause)
        {
            _devices = devices;
            _pause = pause;
            _rig = GetComponent<FirstPersonPlayerRig>();
            _loops = GetComponent<PlayerLoopControls>();
            _actor = GetComponent<EntityView>();
            _camera = GetComponentInChildren<UnityEngine.Camera>(true).transform;
            _pending = CommandId.None;
            LastReceipt = null;
            // What was read before this view existed (a loaded save) is in the notebook and not announced again.
            _read = devices.ReadCount;
            _flickering = devices.IsFlickering;
        }

        /// <summary>E belongs to the aimed-at breaker or recorder in this frame: the item interaction leaves it alone.</summary>
        public bool ClaimsInteract => TryGetTarget(out var device) && (_devices.IsBreaker(device) || _devices.IsRecorder(device)) && _devices.IsWithinHandReach(device);

        /// <summary>The device the player is aiming at; walls and things in front hide it.</summary>
        public bool TryGetTarget(out EntityId device)
        {
            device = EntityId.None;
            if (_devices?.Definition == null || _camera == null
                || !UnityEngine.Physics.Raycast(_camera.position, _camera.forward, out var hit, ProbeDistance,
                    UnityEngine.Physics.DefaultRaycastLayers, UnityEngine.QueryTriggerInteraction.Ignore)
                || hit.collider.GetComponentInParent<DeviceView>() == null)
            {
                return false;
            }

            var view = hit.collider.GetComponentInParent<EntityView>();
            device = view != null && view.IsBound ? view.EntityId : EntityId.None;
            return device.IsValid;
        }

        private void Update()
        {
            if (_devices?.Definition == null)
            {
                return;
            }

            FinishPending();
            ShowChange();
            if (_pending.IsValid || !CanAct() || !(_rig.InteractPressedThisFrame || _rig.AbilityPressedThisFrame) || !TryGetTarget(out var device))
            {
                return;
            }

            if (_devices.IsBreaker(device))
            {
                if (_rig.InteractPressedThisFrame && _devices.IsWithinHandReach(device))
                {
                    Submit(device, _devices.SwitchBreaker(_actor.EntityId, device));
                }
            }
            else if (_devices.IsRecorder(device))
            {
                if (_rig.InteractPressedThisFrame && _devices.IsWithinHandReach(device))
                {
                    Submit(device, _devices.CopyRecord(_actor.EntityId, device));
                }
            }
            else if (_rig.AbilityPressedThisFrame && _devices.IsAvailable)
            {
                Submit(device, _devices.Use(_actor.EntityId, device));
            }
        }

        private bool CanAct() => _pause?.IsPaused != true && _rig != null && !_rig.IsStreamingInputBlocked && !_rig.IsNotebookInputBlocked
            && !_rig.IsInputResumePending && (_loops == null || !_loops.IsAskingToRestart);

        private void Submit(EntityId device, CommandSubmission submission)
        {
            _used = device;
            _pending = submission.IsAccepted ? submission.Id : CommandId.None;
        }

        private void FinishPending()
        {
            if (!_pending.IsValid || _devices.IsPending(_pending))
            {
                return;
            }

            if (_devices.TryGetReceipt(_pending, out var receipt))
            {
                LastReceipt = receipt;
                if (!receipt.IsCompleted)
                {
                    Notice(Refusal(receipt.Violation));
                }
                else if (_devices.IsBreaker(_used))
                {
                    Notice(_devices.IsOn(_used) ? "차단기를 올렸습니다. 연결된 장치에 전원이 들어옵니다." : "차단기를 내렸습니다. 연결된 장치가 꺼집니다.");
                }
                else if (_devices.IsRecorder(_used))
                {
                    Notice("CCTV 최신 기록을 카드에 복사했습니다. [R]로 읽을 수 있습니다.");
                }
                else if (_devices.ReadCount == _read)
                {
                    Notice(_devices.IsOn(_used) ? "조명을 켰습니다." : "조명을 껐습니다.");
                }
            }

            _pending = CommandId.None;
        }

        private void ShowChange()
        {
            if (!_devices.IsActive)
            {
                return;
            }

            if (_devices.IsFlickering != _flickering)
            {
                _flickering = !_flickering;
                if (_flickering)
                {
                    Notice("손대지 않은 방의 조명이 깜박입니다.");
                }
            }

            if (_devices.ReadCount != _read)
            {
                _read = _devices.ReadCount;
                Notice(_devices.LatestText + "\n(J 노트에 남았습니다)");
            }
        }

        private static string Refusal(WorldRuleViolation violation)
        {
            switch (violation)
            {
                case WorldRuleViolation.DeviceWithoutPower: return "전원이 끊겨 반응이 없습니다.";
                case WorldRuleViolation.NoRecordingToRead: return "새로 남은 기록이 없습니다.";
                case WorldRuleViolation.NotHolding: return "기록 카드를 들고 있어야 복사할 수 있습니다.";
                case WorldRuleViolation.DeviceOutOfReach: return "장치가 너무 멉니다.";
                default: return "지금은 장치를 조작할 수 없습니다.";
            }
        }

        private void Notice(string text)
        {
            LastNotice = text;
            NoticeSequence++;
        }
    }
}
