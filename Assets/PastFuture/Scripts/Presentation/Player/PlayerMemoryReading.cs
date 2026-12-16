using PastFuture.Application.Abilities;
using PastFuture.Application.Commands;
using PastFuture.Application.Knowledge;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.World;
using PastFuture.UnityAdapters.Entities;
using PastFuture.UnityAdapters.Items;

namespace PastFuture.Presentation.Player
{
    /// <summary>
    /// The player's memory reading (AB_004, ADR-615): F submits the NPC the player aims at and the recalled fragment is
    /// shown as a notice; it stays in the notebook. Reach and which memory comes are decided by the Domain.
    /// </summary>
    [UnityEngine.DisallowMultipleComponent]
    public sealed class PlayerMemoryReading : UnityEngine.MonoBehaviour
    {
        private MemoryReadingService _memory;
        private IGameplayPauseState _pause;
        private FirstPersonPlayerRig _rig;
        private PlayerLoopControls _loops;
        private EntityView _actor;
        private UnityEngine.Transform _eye;
        private CommandId _pending;
        private int _shown;

        public CommandReceipt LastReceipt { get; private set; }

        public string LastNotice { get; private set; }

        /// <summary>Grows with every new notice, also when its text repeats.</summary>
        public int NoticeSequence { get; private set; }

        public void Initialize(MemoryReadingService memory, IGameplayPauseState pause)
        {
            _memory = memory;
            _pause = pause;
            _rig = GetComponent<FirstPersonPlayerRig>();
            _loops = GetComponent<PlayerLoopControls>();
            _actor = GetComponent<EntityView>();
            _eye = GetComponentInChildren<UnityEngine.Camera>(true).transform;
            _pending = CommandId.None;
            LastReceipt = null;
            // What was recalled before this view existed (a loaded save) is in the notebook and not announced again.
            _shown = memory.RecalledCount;
        }

        /// <summary>The NPC in plain view at the aim point, when the ability can be used on it from here.</summary>
        public bool CanReadTarget => _memory != null && _memory.IsAvailable && TryGetTarget(out _, out var distance)
            && distance <= MemoryReadingAbility.Reach;

        private void Update()
        {
            if (_memory == null)
            {
                return;
            }

            FinishPending();
            ShowRecalled();
            if (_pending.IsValid || !CanAct() || !_rig.AbilityPressedThisFrame || !_memory.IsAvailable)
            {
                return;
            }

            if (TryGetTarget(out var npc, out _))
            {
                var submission = _memory.Read(_actor.EntityId, npc);
                _pending = submission.IsAccepted ? submission.Id : CommandId.None;
            }
            else
            {
                Notice("조준한 곳에 기억을 읽을 사람이 없습니다.");
            }
        }

        private bool TryGetTarget(out EntityId npc, out float distance)
        {
            npc = EntityId.None;
            distance = 0f;
            if (!UnityEngine.Physics.Raycast(_eye.position, _eye.forward, out var hit, InteractionProbe.ProbeDistance,
                    UnityEngine.Physics.DefaultRaycastLayers, UnityEngine.QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            var view = hit.collider.GetComponentInParent<EntityView>();
            if (view == null || !view.IsBound || !_memory.IsNpc(view.EntityId))
            {
                return false;
            }

            npc = view.EntityId;
            distance = hit.distance;
            return true;
        }

        private bool CanAct() => _pause?.IsPaused != true && _rig != null && !_rig.IsStreamingInputBlocked && !_rig.IsNotebookInputBlocked
            && !_rig.IsInputResumePending && (_loops == null || !_loops.IsAskingToRestart);

        private void FinishPending()
        {
            if (!_pending.IsValid || _memory.IsPending(_pending))
            {
                return;
            }

            if (_memory.TryGetReceipt(_pending, out var receipt))
            {
                LastReceipt = receipt;
                if (!receipt.IsCompleted)
                {
                    Notice(receipt.Violation == WorldRuleViolation.MemoryOutOfReach ? "기억을 읽으려면 더 가까이 가야 합니다."
                        : receipt.Violation == WorldRuleViolation.NoMemoryToRead ? "새로 떠오르는 기억이 없습니다."
                        : "지금은 기억을 읽을 수 없습니다.");
                }
            }

            _pending = CommandId.None;
        }

        private void ShowRecalled()
        {
            if (!_memory.IsActive || _memory.RecalledCount == _shown)
            {
                return;
            }

            _shown = _memory.RecalledCount;
            Notice(_memory.LatestText + "\n(J 노트에 남았습니다)");
        }

        private void Notice(string text)
        {
            LastNotice = text;
            NoticeSequence++;
        }
    }
}
