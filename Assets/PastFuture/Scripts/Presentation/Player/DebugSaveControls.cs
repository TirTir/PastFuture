using PastFuture.Application.Persistence;

namespace PastFuture.Presentation.Player
{
    /// <summary>
    /// Temporary save keys until menus exist (ADR-590), Editor and Development builds only: the save key (F5) asks for
    /// a manual save, the load key (F8) asks to load the session's current save generation. The requests are carried
    /// out by the composition root at a stable boundary; results are logged to the Console, there is no UI. Nothing is
    /// loaded at startup by itself. The fast-forward key (F4, ADR-607) toggles the development fast-forward when the
    /// requests also offer it. Services arrive through <see cref="Initialize"/> (Manual DI, ADR-569).
    /// </summary>
    [UnityEngine.DisallowMultipleComponent]
    public sealed class DebugSaveControls : UnityEngine.MonoBehaviour
    {
        private const string LogPrefix = "[PastFuture.Presentation]";

        [UnityEngine.SerializeField] private FirstPersonPlayerRig rig;

        private ISaveLoadRequests _requests;

        public bool IsInitialized => _requests != null;

        public void Initialize(ISaveLoadRequests requests)
        {
            _requests = requests ?? throw new System.ArgumentNullException(nameof(requests));
        }

        private void Update()
        {
            if (_requests == null || rig == null)
            {
                return;
            }

            if (rig.DebugSavePressedThisFrame)
            {
                UnityEngine.Debug.Log(_requests.RequestSave() ? $"{LogPrefix} Save requested." : $"{LogPrefix} Saving is not available.", this);
            }
            else if (rig.DebugLoadPressedThisFrame)
            {
                UnityEngine.Debug.Log(_requests.RequestLoad() ? $"{LogPrefix} Load requested." : $"{LogPrefix} Saving is not available.", this);
            }
            else if (rig.DebugFastForwardPressedThisFrame && _requests is PastFuture.Application.Simulation.IDebugTimeRequests time)
            {
                // F4 (ADR-607): game clock ×1200 until Day 2 18:55; F4 again, J, F5 or the loop's end stops it.
                UnityEngine.Debug.Log(time.ToggleFastForward()
                    ? $"{LogPrefix} Fast-forward started (×{PastFuture.Application.Simulation.DebugFastForward.Scale} until {PastFuture.Application.Simulation.DebugFastForward.StopAt})."
                    : $"{LogPrefix} Fast-forward is off.", this);
            }
        }
    }
}
