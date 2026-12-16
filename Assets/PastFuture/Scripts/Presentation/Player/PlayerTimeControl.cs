using PastFuture.Application.Abilities;
using PastFuture.Application.Commands;
using PastFuture.Application.Entities;
using PastFuture.Application.Knowledge;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Spatial;
using PastFuture.UnityAdapters.Entities;
using PastFuture.UnityAdapters.Items;

namespace PastFuture.Presentation.Player
{
    /// <summary>
    /// The player's time control (AB_001, ADR-613): F stops the item in view, or ends the current stop. Both are Commands;
    /// the notices follow what the world did, including a stop that ended by itself.
    /// </summary>
    [UnityEngine.DisallowMultipleComponent]
    public sealed class PlayerTimeControl : UnityEngine.MonoBehaviour
    {
        private TimeControlService _time;
        private IEntityPresentationRegistry _registry;
        private IGameplayPauseState _pause;
        private FirstPersonPlayerRig _rig;
        private PlayerLoopControls _loops;
        private EntityView _actor;
        private UnityEngine.Transform _eye;
        private CommandId _pending;
        private long _shownStop;

        /// <summary>The receipt of the last processed request, for debugging and tests.</summary>
        public CommandReceipt LastReceipt { get; private set; }

        public string LastNotice { get; private set; }

        /// <summary>Grows with every new notice, also when its text repeats.</summary>
        public int NoticeSequence { get; private set; }

        public void Initialize(TimeControlService time, IEntityPresentationRegistry registry, IGameplayPauseState pause)
        {
            _time = time;
            _registry = registry;
            _pause = pause;
            _rig = GetComponent<FirstPersonPlayerRig>();
            _loops = GetComponent<PlayerLoopControls>();
            _actor = GetComponent<EntityView>();
            _eye = GetComponentInChildren<UnityEngine.Camera>(true).transform;
            _pending = CommandId.None;
            LastReceipt = null;
            _shownStop = 0;
        }

        private void Update()
        {
            if (_time == null)
            {
                return;
            }

            FinishPending();
            ShowChange();
            if (_pending.IsValid || !CanAct() || !_rig.AbilityPressedThisFrame || !_time.IsAvailable)
            {
                return;
            }

            var stop = _time.Active;
            if (stop != null)
            {
                if (!stop.IsInitial)
                {
                    Submit(_time.Release(_actor.EntityId, stop.Id));
                }
            }
            else if (InteractionProbe.TryFindItem(_eye.position, _eye.forward, TimeControlAbility.Range, out var item, out var distance)
                     && item.Entity.IsBound)
            {
                var feet = _rig.transform.position;
                Submit(_time.Stop(_actor.Binding, new WorldPosition(feet.x, feet.y, feet.z), item.Entity.Binding, distance, _registry));
            }
            else
            {
                Notice("조준한 곳에 멈출 수 있는 물체가 없습니다.");
            }
        }

        private bool CanAct() => _pause?.IsPaused != true && _rig != null && !_rig.IsStreamingInputBlocked && !_rig.IsNotebookInputBlocked
            && !_rig.IsInputResumePending && (_loops == null || !_loops.IsAskingToRestart);

        private void Submit(CommandSubmission submission) => _pending = submission.IsAccepted ? submission.Id : CommandId.None;

        private void FinishPending()
        {
            if (!_pending.IsValid || _time.IsPending(_pending))
            {
                return;
            }

            if (_time.TryGetReceipt(_pending, out var receipt))
            {
                LastReceipt = receipt;
                if (!receipt.IsCompleted)
                {
                    Notice("지금은 이 물체의 시간을 바꿀 수 없습니다.");
                }
            }

            _pending = CommandId.None;
        }

        private void ShowChange()
        {
            if (!_time.IsActive)
            {
                return;
            }

            var stop = _time.Active;
            var id = stop?.Id ?? 0;
            if (id == _shownStop)
            {
                return;
            }

            _shownStop = id;
            Notice(stop == null ? "멈췄던 물체의 시간이 다시 흐릅니다."
                : stop.IsInitial ? "첫 시간 이상 · 시계가 잠시 멈췄습니다."
                : "물체의 시간이 멈췄습니다.");
        }

        private void Notice(string text)
        {
            LastNotice = text;
            NoticeSequence++;
        }
    }
}
