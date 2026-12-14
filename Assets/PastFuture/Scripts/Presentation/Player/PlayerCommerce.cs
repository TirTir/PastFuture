using PastFuture.Application.Commands;
using PastFuture.Application.Commerce;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Commerce;
using PastFuture.Domain.Entities;
using PastFuture.Domain.World;
using PastFuture.UnityAdapters.Entities;
using PastFuture.UnityAdapters.Items;

namespace PastFuture.Presentation.Player
{
    /// <summary>
    /// Turns E on the shopkeeper into a request to start the job and E on an unsold product into a purchase (ADR-606).
    /// Both are Player Commands decided by the loop; the view keeps the pending receipt and reports how the job ended.
    /// Without a shop in the loop it does nothing.
    /// </summary>
    [UnityEngine.DisallowMultipleComponent]
    public sealed class PlayerCommerce : UnityEngine.MonoBehaviour
    {
        private const string LogPrefix = "[PastFuture.Presentation]";
        private FirstPersonPlayerRig _rig;
        private UnityEngine.Transform _camera;
        private CommerceService _commerce;
        private CommandId _pending;
        private bool _pendingWork;
        private WorkStatus _lastWork;
        private int _handledFrame = -1;

        public bool IsInitialized => _commerce?.Definition != null;
        public CommandReceipt LastReceipt { get; private set; }
        public string LastNotice { get; private set; }
        public int NoticeSequence { get; private set; }

        public void Initialize(CommerceService commerce)
        {
            _commerce = commerce ?? throw new System.ArgumentNullException(nameof(commerce));
            _rig = GetComponent<FirstPersonPlayerRig>();
            _camera = GetComponentInChildren<UnityEngine.Camera>(true).transform;
            _pending = CommandId.None;
            _lastWork = IsInitialized ? commerce.Work : WorkStatus.Idle;
        }

        /// <summary>True when the player is aiming at the keeper while the job is open.</summary>
        public bool TryGetWorkTarget(out EntityId keeper, out float distance)
        {
            keeper = EntityId.None; distance = 0;
            if (!IsInitialized || _camera == null || _commerce.Work != WorkStatus.Idle) return false;
            if (!UnityEngine.Physics.Raycast(_camera.position, _camera.forward, out var hit, InteractionProbe.ProbeDistance,
                    UnityEngine.Physics.DefaultRaycastLayers, UnityEngine.QueryTriggerInteraction.Ignore)) return false;
            var view = hit.collider.GetComponentInParent<EntityView>();
            if (view == null || !view.IsBound || !_commerce.IsKeeper(view.EntityId)) return false;
            keeper = view.EntityId; distance = hit.distance;
            return true;
        }

        /// <summary>True when the player is aiming at an unsold product.</summary>
        public bool TryGetProductTarget(out EntityId item, out float distance)
        {
            item = EntityId.None; distance = 0;
            if (!IsInitialized || _camera == null
                || !InteractionProbe.TryFindItem(_camera.position, _camera.forward, out var view, out distance)
                || !view.Entity.IsBound || !_commerce.IsForSale(view.Entity.EntityId)) return false;
            item = view.Entity.EntityId;
            return true;
        }

        /// <summary>E belongs to the shop in this frame: the item interaction leaves it alone.</summary>
        public bool ClaimsInteract => _handledFrame == UnityEngine.Time.frameCount
            || (TryGetWorkTarget(out _, out var keeperDistance) && keeperDistance <= _commerce.Definition.Reach)
            || (TryGetProductTarget(out _, out var productDistance) && productDistance <= _commerce.Definition.Reach);

        private void Update()
        {
            if (!IsInitialized || _rig == null) return;
            ReportWorkEnd();
            if (_pending.IsValid) { Finish(); return; }
            if (!_rig.InteractPressedThisFrame) return;
            if (TryGetWorkTarget(out _, out var distance) && distance <= _commerce.Definition.Reach)
            {
                _handledFrame = UnityEngine.Time.frameCount; _pendingWork = true;
                Track(_commerce.StartWork());
            }
            else if (TryGetProductTarget(out var item, out distance) && distance <= _commerce.Definition.Reach)
            {
                _handledFrame = UnityEngine.Time.frameCount; _pendingWork = false;
                Track(_commerce.Buy(item));
            }
        }

        private void ReportWorkEnd()
        {
            var work = _commerce.Work;
            if (work == _lastWork) return;
            if (work == WorkStatus.Paid) Show("일을 마치고 " + _commerce.Definition.Wage.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + "원을 받았습니다.");
            else if (work == WorkStatus.Idle) Show("일을 끝내지 못했습니다. 급여가 없습니다.");
            _lastWork = work;
        }

        private void Track(CommandSubmission submission)
        {
            UnityEngine.Debug.Log($"{LogPrefix} Shop request: {submission}", this);
            if (submission.IsAccepted) _pending = submission.Id;
            else Show("지금은 할 수 없습니다.");
        }

        private void Finish()
        {
            if (!_commerce.TryGetReceipt(_pending, out var receipt)) return;
            _pending = CommandId.None; LastReceipt = receipt;
            UnityEngine.Debug.Log($"{LogPrefix} Shop result: {receipt}", this);
            if (receipt.IsCompleted) { Show(_pendingWork ? "일을 시작했습니다. 가게 앞에 머무르세요." : "샀습니다."); return; }
            switch (receipt.Violation)
            {
                case WorldRuleViolation.ShopUnattended: Show("점원이 가게에 없습니다."); break;
                case WorldRuleViolation.InsufficientFunds: Show("돈이 부족합니다."); break;
                case WorldRuleViolation.CommerceOutOfReach: Show(_pendingWork ? "가게 앞에서 시작해야 합니다." : "물건이 너무 멉니다."); break;
                default: Show("지금은 할 수 없습니다."); break;
            }
        }

        private void Show(string notice) { LastNotice = notice; NoticeSequence++; }

        private void OnDisable() { _pending = CommandId.None; }
    }
}
