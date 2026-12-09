using System;
using System.Collections.Generic;
using PastFuture.Application.Knowledge;

namespace PastFuture.UnityAdapters.Physics
{
    /// <summary>App-owned nested leases suspend automatic physics without changing bodies, game scale or timestep.</summary>
    public sealed class GameplayPauseAdapter : IGameplayPauseAdapter, IDisposable
    {
        private readonly HashSet<Lease> _leases = new HashSet<Lease>();
        private UnityEngine.SimulationMode _previous;
        private bool _disposed;
        public bool IsPaused => _leases.Count > 0;
        public IDisposable Acquire()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(GameplayPauseAdapter));
            if (!IsPaused)
            {
                _previous = UnityEngine.Physics.simulationMode;
                UnityEngine.Physics.simulationMode = UnityEngine.SimulationMode.Script;
            }
            var lease = new Lease(this); _leases.Add(lease); return lease;
        }
        private void Release(Lease lease)
        {
            if (!_leases.Remove(lease)) return;
            if (!IsPaused) UnityEngine.Physics.simulationMode = _previous;
        }
        public void Dispose()
        {
            if (_disposed) return;
            foreach (var lease in new List<Lease>(_leases)) lease.Dispose();
            _disposed = true;
        }
        private sealed class Lease : IDisposable
        {
            private GameplayPauseAdapter _owner;
            public Lease(GameplayPauseAdapter owner) { _owner = owner; }
            public void Dispose() { var owner = _owner; _owner = null; owner?.Release(this); }
        }
    }
}
