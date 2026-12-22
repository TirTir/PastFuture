using PastFuture.Application.Commands;
using PastFuture.Application.Facilities;
using PastFuture.Application.Knowledge;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.World;
using PastFuture.UnityAdapters.Entities;
using PastFuture.UnityAdapters.Facilities;

namespace PastFuture.Presentation.Player
{
    /// <summary>
    /// The player's facility doors (ADR-629): E on the aimed-at door within reach works it by hand, a Command decided by the
    /// loop. A locked door is found locked only by trying it. It also says once when the protagonist is inside a facility
    /// without being allowed to be (nothing else happens about it yet).
    /// </summary>
    [UnityEngine.DisallowMultipleComponent]
    public sealed class PlayerFacilities : UnityEngine.MonoBehaviour
    {
        private const float ProbeDistance = 4f;

        private FacilityService _facilities;
        private IGameplayPauseState _pause;
        private FirstPersonPlayerRig _rig;
        private PlayerLoopControls _loops;
        private EntityView _actor;
        private UnityEngine.Transform _camera;
        private CommandId _pending;
        private EntityId _used;
        private bool _wasLocked;
        private EntityId _unauthorized;

        public CommandReceipt LastReceipt { get; private set; }

        public string LastNotice { get; private set; }

        /// <summary>Grows with every new notice, also when its text repeats.</summary>
        public int NoticeSequence { get; private set; }

        public void Initialize(FacilityService facilities, IGameplayPauseState pause)
        {
            _facilities = facilities;
            _pause = pause;
            _rig = GetComponent<FirstPersonPlayerRig>();
            _loops = GetComponent<PlayerLoopControls>();
            _actor = GetComponent<EntityView>();
            _camera = GetComponentInChildren<UnityEngine.Camera>(true).transform;
            _pending = CommandId.None;
            LastReceipt = null;
            // Where the protagonist already stood before this view existed (a loaded save) is not announced again.
            _unauthorized = facilities?.UnauthorizedPresence ?? EntityId.None;
        }

        /// <summary>E belongs to the aimed-at door within reach in this frame: the item interaction leaves it alone.</summary>
        public bool ClaimsInteract => TryGetTarget(out var facility) && _facilities.IsWithinHandReach(facility);

        /// <summary>
        /// The facility whose door the player is aiming at: its door body, or its doorway while the door stands open (the
        /// swung slab is off the line of sight then). Walls and things in front hide it.
        /// </summary>
        public bool TryGetTarget(out EntityId facility)
        {
            facility = EntityId.None;
            if (_facilities == null || _camera == null)
            {
                return false;
            }

            var ray = new UnityEngine.Ray(_camera.position, _camera.forward);
            var hitSomething = UnityEngine.Physics.Raycast(ray, out var hit, ProbeDistance, UnityEngine.Physics.DefaultRaycastLayers, UnityEngine.QueryTriggerInteraction.Ignore);
            if (hitSomething && hit.collider.GetComponentInParent<FacilityDoorView>() != null)
            {
                var view = hit.collider.GetComponentInParent<EntityView>();
                facility = view != null && view.IsBound ? view.EntityId : EntityId.None;
                return facility.IsValid;
            }

            foreach (var definition in _facilities.Definitions)
            {
                if (!_facilities.IsDoorOpen(definition.Id))
                {
                    continue;
                }

                var c = definition.Entrance.Centre;
                var size = definition.Entrance.Size;
                var doorway = new UnityEngine.Bounds(new UnityEngine.Vector3(c.X, c.Y, c.Z), new UnityEngine.Vector3(System.Math.Max(size.X, 0.3f), size.Y, System.Math.Max(size.Z, 0.3f)));
                if (doorway.IntersectRay(ray, out var distance) && distance <= ProbeDistance && (!hitSomething || hit.distance >= distance))
                {
                    facility = definition.Id;
                    return true;
                }
            }

            return false;
        }

        private void Update()
        {
            if (_facilities == null)
            {
                return;
            }

            FinishPending();
            ShowPresence();
            if (_pending.IsValid || !CanAct() || !_rig.InteractPressedThisFrame || !TryGetTarget(out var facility) || !_facilities.IsWithinHandReach(facility))
            {
                return;
            }

            _used = facility;
            _wasLocked = _facilities.IsLocked(facility);
            var submission = _facilities.WorkDoor(_actor.EntityId, facility);
            _pending = submission.IsAccepted ? submission.Id : CommandId.None;
        }

        private bool CanAct() => _pause?.IsPaused != true && _rig != null && !_rig.IsStreamingInputBlocked && !_rig.IsNotebookInputBlocked
            && !_rig.IsInputResumePending && (_loops == null || !_loops.IsAskingToRestart);

        private void FinishPending()
        {
            if (!_pending.IsValid || _facilities.IsPending(_pending))
            {
                return;
            }

            if (_facilities.TryGetReceipt(_pending, out var receipt))
            {
                LastReceipt = receipt;
                if (!receipt.IsCompleted)
                {
                    Notice(receipt.Violation == WorldRuleViolation.FacilityLocked ? "문이 잠겨 있습니다."
                        : receipt.Violation == WorldRuleViolation.FacilityOutOfReach ? "문이 너무 멉니다." : "지금은 문을 열 수 없습니다.");
                }
                else if (_wasLocked)
                {
                    Notice("안쪽에서 잠금을 풀고 문을 열었습니다.");
                }
                else
                {
                    Notice(_facilities.IsDoorOpen(_used) ? "문을 열었습니다." : "문을 닫았습니다.");
                }
            }

            _pending = CommandId.None;
        }

        private void ShowPresence()
        {
            if (!_facilities.IsActive)
            {
                return;
            }

            var now = _facilities.UnauthorizedPresence;
            if (now == _unauthorized)
            {
                return;
            }

            _unauthorized = now;
            if (now.IsValid)
            {
                Notice(_facilities.Find(now).Name + " 안입니다. 영업시간이 아니라 출입 허가가 없습니다.");
            }
        }

        private void Notice(string text)
        {
            LastNotice = text;
            NoticeSequence++;
        }
    }
}
