using System;
using PastFuture.Application.Loops;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Time;

namespace PastFuture.Application.Knowledge
{
    public interface IGameplayPauseState { bool IsPaused { get; } }
    public interface IGameplayPauseAdapter : IGameplayPauseState { IDisposable Acquire(); }

    /// <summary>One current view lease; old panel callbacks cannot control its replacement.</summary>
    public sealed class NotebookBinding : IDisposable
    {
        private NotebookService _service;
        internal NotebookBinding(NotebookService service, Func<bool> canOpen) { _service = service; CanOpen = canOpen; }
        internal Func<bool> CanOpen { get; }
        internal bool IsActive => _service != null;
        public bool RequestOpen() => _service != null && _service.RequestOpen(this);
        public void Close() { _service?.Close(this); }
        public void Dispose() { var service = _service; _service = null; service?.Release(this); }
    }

    /// <summary>Logical notebook pause and journal lifetime. Bootstrap activates requests after frame checkpoints.</summary>
    public sealed class NotebookService : IDisposable
    {
        private readonly SessionRuntime _session;
        private readonly LoopRuntime _loop;
        private readonly IGameplayPauseAdapter _physics;
        private readonly Func<bool> _canOpen;
        private NotebookBinding _binding;
        private bool _requested, _disposed;
        private GameClock.PauseToken _pause;
        private IDisposable _physicsPause;
        public NotebookService(SessionRuntime session, IGameplayPauseAdapter physics, Func<bool> canOpen)
        { _session = session; _loop = session.ActiveLoop; _physics = physics; _canOpen = canOpen; }

        public JournalWorkspace Journal { get; private set; }
        public bool IsOpen => Journal != null;
        public string Error { get; private set; }
        public NotebookBinding Bind(Func<bool> canOpen)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(NotebookService));
            if (_binding != null) throw new InvalidOperationException("A notebook already has a current view.");
            return _binding = new NotebookBinding(this, canOpen ?? throw new ArgumentNullException(nameof(canOpen)));
        }
        internal bool RequestOpen(NotebookBinding binding)
        {
            if (!Current(binding) || IsOpen || !binding.CanOpen() || !_canOpen()) return false;
            _requested = true; Error = null; return true;
        }
        private bool Current(NotebookBinding binding) => !_disposed && binding != null && ReferenceEquals(binding, _binding) && binding.IsActive
            && !_session.IsDisposed && ReferenceEquals(_session.ActiveLoop, _loop) && _loop.IsActive && !_loop.IsTerminationRequested;

        public void ProcessOpenRequest()
        {
            if (!_requested) return;
            if (!Current(_binding) || !_canOpen() || !_binding.CanOpen()) { _requested = false; return; }
            if (!_session.IsAtSafePoint) return;
            try
            {
                _loop.PlayerPoses.PrepareSave();
                _loop.ItemSpatial.PrepareSave();
                _loop.FallingHazards.PrepareSave();
                if (!_session.IsAtSafePoint || _loop.IsTerminationRequested) return;
                _pause = _loop.Simulation.Pause("Notebook");
                _physicsPause = _physics.Acquire();
                Journal = _session.OpenJournal(_loop.Protagonist);
                _requested = false;
            }
            catch (SnapshotException)
            { CloseCore(); Error = "노트를 열지 못했습니다. 다시 시도해 주세요."; }
            catch { CloseCore(); throw; }
        }
        internal void Close(NotebookBinding binding) { if (ReferenceEquals(binding, _binding)) CloseCore(); }
        internal void Release(NotebookBinding binding)
        { if (!ReferenceEquals(binding, _binding)) return; CloseCore(); _binding = null; }
        private void CloseCore()
        {
            _requested = false;
            Journal?.Dispose(); Journal = null;
            try { _physicsPause?.Dispose(); }
            finally { _physicsPause = null; _pause?.Dispose(); _pause = null; }
        }
        public void Dispose() { if (_disposed) return; CloseCore(); _disposed = true; _binding = null; }
    }
}
