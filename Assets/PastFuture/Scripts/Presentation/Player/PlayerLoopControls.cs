using PastFuture.Application.Commands;
using PastFuture.Application.Loops;
using PastFuture.Domain.Commands;
using PastFuture.UnityAdapters.Entities;

namespace PastFuture.Presentation.Player
{
    /// <summary>
    /// Temporary loop controls of the player until menus exist (ADR-585):
    /// <list type="bullet">
    /// <item>Restart key (F10) asks for a voluntary restart; the confirm key (Y) submits it, the cancel key (N) drops the
    /// question (16-15 "자발적 재시작은 확인/취소 가능"). Only the confirmed request becomes a Command; cancelling changes
    /// nothing. Game time keeps running while the question is open (no menu pause yet). Questions and results are logged
    /// to the Console; there is no UI.</item>
    /// <item>Debug death key (F9), Editor and Development builds only: submits a debug death of this player.</item>
    /// </list>
    /// The world decides; after a death or restart the session moves to the next loop and the scene is reloaded.
    /// Services arrive through <see cref="Initialize"/> (Manual DI, ADR-569).
    /// </summary>
    [UnityEngine.DisallowMultipleComponent]
    public sealed class PlayerLoopControls : UnityEngine.MonoBehaviour
    {
        private const string LogPrefix = "[PastFuture.Presentation]";

        [UnityEngine.SerializeField] private FirstPersonPlayerRig rig;
        [UnityEngine.SerializeField] private EntityView actor;

        private LoopTerminationService _termination;
        private CommandId _pending;

        public bool IsInitialized => _termination != null;

        /// <summary>True while a restart question waits for Y or N.</summary>
        public bool IsAskingToRestart { get; private set; }

        /// <summary>The receipt of the last processed request, for debugging and tests.</summary>
        public CommandReceipt LastReceipt { get; private set; }

        public void Initialize(LoopTerminationService termination)
        {
            _termination = termination ?? throw new System.ArgumentNullException(nameof(termination));
            _pending = CommandId.None;
            IsAskingToRestart = false;
        }

        private void Update()
        {
            if (_termination == null || rig == null || actor == null)
            {
                return;
            }

            FinishPending();
            if (_pending.IsValid || _termination.IsTerminationRequested)
            {
                IsAskingToRestart = false;
                return;
            }

            if (IsAskingToRestart)
            {
                if (rig.ConfirmRestartPressedThisFrame)
                {
                    IsAskingToRestart = false;
                    Submit(_termination.Restart(actor.EntityId));
                }
                else if (rig.CancelRestartPressedThisFrame)
                {
                    IsAskingToRestart = false;
                    UnityEngine.Debug.Log($"{LogPrefix} Restart cancelled.", this);
                }

                return;
            }

            if (rig.RestartPressedThisFrame)
            {
                IsAskingToRestart = true;
                UnityEngine.Debug.Log($"{LogPrefix} Restart this loop? Y to confirm, N to cancel.", this);
            }
            else if (rig.DebugDeathPressedThisFrame)
            {
                Submit(_termination.DebugKill(actor.EntityId));
            }
        }

        private void Submit(CommandSubmission submission)
        {
            UnityEngine.Debug.Log($"{LogPrefix} Loop request: {submission}", this);
            _pending = submission.IsAccepted ? submission.Id : CommandId.None;
        }

        private void FinishPending()
        {
            if (!_pending.IsValid || _termination.IsPending(_pending))
            {
                return;
            }

            if (_termination.TryGetReceipt(_pending, out var receipt))
            {
                LastReceipt = receipt;
                UnityEngine.Debug.Log($"{LogPrefix} Loop result: {receipt}", this);
            }

            _pending = CommandId.None;
        }
    }
}
