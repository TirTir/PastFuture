using PastFuture.Application.Abilities;
using PastFuture.Application.Commands;
using PastFuture.Application.Investigation;
using PastFuture.Application.Knowledge;
using PastFuture.Domain.Commands;
using PastFuture.UnityAdapters.Entities;

namespace PastFuture.Presentation.Player
{
    /// <summary>
    /// The player's invisibility (AB_006, ADR-617): F starts or ends it with a Command, and this tells the player when it
    /// changes and when a private moment was seen. It does not touch the body: the motor and its collider stay as they are.
    /// </summary>
    [UnityEngine.DisallowMultipleComponent]
    public sealed class PlayerInvisibility : UnityEngine.MonoBehaviour
    {
        private InvisibilityService _invisibility;
        private InvestigationService _investigation;
        private IGameplayPauseState _pause;
        private FirstPersonPlayerRig _rig;
        private PlayerLoopControls _loops;
        private EntityView _actor;
        private CommandId _pending;
        private long _shown;
        private int _seen;

        public CommandReceipt LastReceipt { get; private set; }

        public string LastNotice { get; private set; }

        /// <summary>Grows with every new notice, also when its text repeats.</summary>
        public int NoticeSequence { get; private set; }

        public void Initialize(InvisibilityService invisibility, InvestigationService investigation, IGameplayPauseState pause)
        {
            _invisibility = invisibility;
            _investigation = investigation;
            _pause = pause;
            _rig = GetComponent<FirstPersonPlayerRig>();
            _loops = GetComponent<PlayerLoopControls>();
            _actor = GetComponent<EntityView>();
            _pending = CommandId.None;
            LastReceipt = null;
            _shown = 0;
            // What was seen before this view existed (a loaded save) is in the notebook and not announced again.
            investigation.LatestPrivateMoment(out _seen);
        }

        private void Update()
        {
            if (_invisibility == null)
            {
                return;
            }

            FinishPending();
            ShowChange();
            if (_pending.IsValid || !CanAct() || !_rig.AbilityPressedThisFrame || !_invisibility.IsAvailable)
            {
                return;
            }

            var state = _invisibility.Active;
            if (state == null)
            {
                Submit(_invisibility.Begin(_actor.EntityId));
            }
            else if (!state.IsInitial)
            {
                Submit(_invisibility.Stop(_actor.EntityId, state.Id));
            }
        }

        private bool CanAct() => _pause?.IsPaused != true && _rig != null && !_rig.IsStreamingInputBlocked && !_rig.IsNotebookInputBlocked
            && !_rig.IsInputResumePending && (_loops == null || !_loops.IsAskingToRestart);

        private void Submit(CommandSubmission submission) => _pending = submission.IsAccepted ? submission.Id : CommandId.None;

        private void FinishPending()
        {
            if (!_pending.IsValid || _invisibility.IsPending(_pending))
            {
                return;
            }

            if (_invisibility.TryGetReceipt(_pending, out var receipt))
            {
                LastReceipt = receipt;
                if (!receipt.IsCompleted)
                {
                    Notice("지금은 투명화를 사용할 수 없습니다.");
                }
            }

            _pending = CommandId.None;
        }

        private void ShowChange()
        {
            if (!_invisibility.IsActive)
            {
                return;
            }

            var state = _invisibility.Active;
            var id = state?.Id ?? 0;
            if (id != _shown)
            {
                _shown = id;
                Notice(state == null ? "투명화가 끝났습니다. 이제 모습이 보입니다."
                    : state.IsInitial ? "첫 투명화 · 잠시 아무도 나를 볼 수 없습니다." : "투명화를 시작했습니다. 발소리는 들립니다.");
            }

            var text = _investigation.LatestPrivateMoment(out var count);
            if (count != _seen)
            {
                _seen = count;
                Notice(text + "\n(J 노트에 남았습니다)");
            }
        }

        private void Notice(string text)
        {
            LastNotice = text;
            NoticeSequence++;
        }
    }
}
