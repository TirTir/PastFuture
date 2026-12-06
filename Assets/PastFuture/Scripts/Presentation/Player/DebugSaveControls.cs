using PastFuture.Application.Persistence;

namespace PastFuture.Presentation.Player
{
    /// <summary>
    /// Temporary save keys until menus exist (ADR-590), Editor and Development builds only: the save key (F5) asks for
    /// a manual save, the load key (F8) asks to load the session's current save generation. The requests are carried
    /// out by the composition root at a stable boundary; results are logged to the Console, there is no UI. Nothing is
    /// loaded at startup by itself. Services arrive through <see cref="Initialize"/> (Manual DI, ADR-569).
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
        }
    }
}
