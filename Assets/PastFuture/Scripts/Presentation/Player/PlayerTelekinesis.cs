using PastFuture.Application.Abilities;
using PastFuture.Application.Commands;
using PastFuture.Application.Entities;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Commands;
using PastFuture.UnityAdapters.Entities;
using PastFuture.UnityAdapters.Items;

namespace PastFuture.Presentation.Player
{
    /// <summary>
    /// The player's telekinesis (AB_009, ADR-583). The Telekinesis key (F) asks to begin controlling the item in view, or to
    /// let go of the controlled one; both are Commands through <see cref="TelekinesisService"/>. What is shown follows the
    /// world: while the world has an active control by this actor, the item's view is driven towards a point in front of
    /// the camera at the distance it was taken at (collisions stay on, so walls stop it); when the control ends, gravity
    /// takes over. If the item stays beyond the ability's range for a moment (blocked, or the player walked away), this
    /// view asks to end the control with OutOfRange. After a scene reload the control is found in the world and the new
    /// item view is driven again. Services arrive through <see cref="Initialize"/> (Manual DI, ADR-569).
    /// </summary>
    [UnityEngine.DisallowMultipleComponent]
    public sealed class PlayerTelekinesis : UnityEngine.MonoBehaviour
    {
        private PastFuture.Application.Knowledge.IGameplayPauseState _pause;
        public void InitializeGameplayPause(PastFuture.Application.Knowledge.IGameplayPauseState pause) => _pause = pause;
        /// <summary>Closest hold distance in metres, so the item does not push into the player. Provisional.</summary>
        public const float MinHoldDistance = 1.2f;

        /// <summary>Slack (m) beyond the range before the item counts as out of range. Provisional.</summary>
        public const float RangeSlack = 0.5f;

        /// <summary>Physics steps beyond the range before asking to end the control (0.5 s at 0.02 s). Provisional.</summary>
        public const int OutOfRangeSteps = 25;

        private const string LogPrefix = "[PastFuture.Presentation]";

        [UnityEngine.SerializeField] private FirstPersonPlayerRig rig;
        [UnityEngine.SerializeField] private EntityView actor;
        [UnityEngine.SerializeField] private UnityEngine.Transform viewOrigin;

        private TelekinesisService _telekinesis;
        private IEntityPresentationRegistry _presentations;
        private CommandId _pending;
        private float _requestedHoldDistance;
        private long _controlledActivation;
        private ItemView _controlled;
        private float _holdDistance;
        private int _outOfRangeSteps;

        public bool IsInitialized => _telekinesis != null;

        /// <summary>The item view this player currently drives, or null.</summary>
        public ItemView Controlled => _controlled;

        /// <summary>The receipt of the last processed request, for debugging and tests.</summary>
        public CommandReceipt LastReceipt { get; private set; }

        public void Initialize(TelekinesisService telekinesis, IEntityPresentationRegistry presentations)
        {
            _telekinesis = telekinesis ?? throw new System.ArgumentNullException(nameof(telekinesis));
            _presentations = presentations ?? throw new System.ArgumentNullException(nameof(presentations));
            SyncWithWorld();
        }

        private void Update()
        {
            if (_pause?.IsPaused == true || _telekinesis == null)
            {
                return;
            }

            FinishPending();
            SyncWithWorld();
            if (_pending.IsValid || rig == null || !rig.TelekinesisPressedThisFrame)
            {
                return;
            }

            if (_telekinesis.TryGetActive(actor.EntityId, out var active))
            {
                Submit(_telekinesis.End(actor.EntityId, active.Id, AbilityActivationEndReason.Released));
            }
            else if (_telekinesis.IsAvailableTo(actor.EntityId))
            {
                TryBeginInView();
            }
        }

        private void FixedUpdate()
        {
            if (_pause?.IsPaused == true || _controlled == null)
            {
                return;
            }

            var origin = viewOrigin.position;
            _controlled.DriveTowards(origin + viewOrigin.forward * _holdDistance);

            var distance = UnityEngine.Vector3.Distance(origin, _controlled.transform.position);
            _outOfRangeSteps = distance > _telekinesis.Range + RangeSlack ? _outOfRangeSteps + 1 : 0;
            if (_outOfRangeSteps >= OutOfRangeSteps && !_pending.IsValid)
            {
                Submit(_telekinesis.End(actor.EntityId, _controlledActivation, AbilityActivationEndReason.OutOfRange));
            }
        }

        private void OnDisable() => StopDriving();

        private void TryBeginInView()
        {
            if (!InteractionProbe.TryFindItem(viewOrigin.position, viewOrigin.forward, _telekinesis.Range + RangeSlack, out var item, out var distance))
            {
                return;
            }

            _requestedHoldDistance = distance;
            var feet = actor.transform.position;
            Submit(_telekinesis.Begin(actor.EntityId, item.Entity.Binding, distance, new PastFuture.Domain.Spatial.WorldPosition(feet.x, feet.y, feet.z)));
        }

        private void Submit(CommandSubmission submission)
        {
            UnityEngine.Debug.Log($"{LogPrefix} Telekinesis request: {submission}", this);
            _pending = submission.IsAccepted ? submission.Id : CommandId.None;
        }

        private void FinishPending()
        {
            if (!_pending.IsValid || _telekinesis.IsPending(_pending))
            {
                return;
            }

            if (_telekinesis.TryGetReceipt(_pending, out var receipt))
            {
                LastReceipt = receipt;
                UnityEngine.Debug.Log($"{LogPrefix} Telekinesis result: {receipt}", this);
            }

            _pending = CommandId.None;
        }

        /// <summary>Drives exactly the item the world says this actor controls.</summary>
        private void SyncWithWorld()
        {
            if (!_telekinesis.TryGetActive(actor.EntityId, out var active))
            {
                StopDriving();
                return;
            }

            if (_controlled != null && _controlledActivation == active.Id)
            {
                return;
            }

            StopDriving();
            if (!_presentations.TryGetPresentation(active.Target, out var presentation)
                || !(presentation is EntityView entityView)
                || !entityView.IsBound
                || !entityView.TryGetComponent<ItemView>(out var view))
            {
                return;
            }

            var current = UnityEngine.Vector3.Distance(viewOrigin.position, view.transform.position);
            var wanted = active.StartCommand == LastReceiptCommand() ? _requestedHoldDistance : current;
            _holdDistance = UnityEngine.Mathf.Clamp(wanted, MinHoldDistance, _telekinesis.Range);
            _controlledActivation = active.Id;
            _controlled = view;
            _outOfRangeSteps = 0;
            view.BeginTelekinesis();
        }

        private CommandId LastReceiptCommand() => LastReceipt != null ? LastReceipt.CommandId : CommandId.None;

        private void StopDriving()
        {
            if (_controlled != null)
            {
                _controlled.EndTelekinesis();
            }

            _controlled = null;
            _controlledActivation = 0;
            _outOfRangeSteps = 0;
        }
    }
}
