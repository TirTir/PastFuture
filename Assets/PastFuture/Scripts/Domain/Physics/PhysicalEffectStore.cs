using System;
using System.Collections.Generic;

namespace PastFuture.Domain.Physics
{
    /// <summary>
    /// One-time physical effects of the loop (ADR-584): every request with its status, by id and by occurrence key. Kept
    /// whole, because the occurrence keys are what keeps an effect from repeating; only system effects (initial ability
    /// effects) create requests so far, so the store stays small. Part of <see cref="World.RuntimeWorldState"/>; read here,
    /// changed only through <see cref="PhysicalEffectOperations"/>. Not thread-safe.
    /// </summary>
    public sealed class PhysicalEffectStore
    {
        private readonly SortedDictionary<long, PhysicalEffectRequest> _requests = new SortedDictionary<long, PhysicalEffectRequest>();
        private readonly Dictionary<string, long> _byOccurrence = new Dictionary<string, long>(StringComparer.Ordinal);

        internal PhysicalEffectStore()
        {
        }

        public int Count => _requests.Count;

        /// <summary>The id the next request will get.</summary>
        public long NextRequestId { get; private set; } = 1;

        public bool TryGet(long id, out PhysicalEffectRequest request) => _requests.TryGetValue(id, out request);

        public bool TryGetByOccurrence(string occurrenceKey, out PhysicalEffectRequest request)
        {
            request = null;
            return occurrenceKey != null
                   && _byOccurrence.TryGetValue(occurrenceKey, out var id)
                   && _requests.TryGetValue(id, out request);
        }

        /// <summary>Requests still waiting for the physics adapter, oldest first.</summary>
        public IReadOnlyList<PhysicalEffectRequest> GetPending()
        {
            var pending = new List<PhysicalEffectRequest>();
            foreach (var request in _requests.Values)
            {
                if (request.IsPending)
                {
                    pending.Add(request);
                }
            }

            return pending;
        }

        internal void Add(PhysicalEffectRequest request)
        {
            _requests.Add(request.Id, request);
            _byOccurrence.Add(request.OccurrenceKey, request.Id);
            NextRequestId = request.Id + 1;
        }

        internal void Remove(PhysicalEffectRequest request, long previousNextId)
        {
            _requests.Remove(request.Id);
            _byOccurrence.Remove(request.OccurrenceKey);
            NextRequestId = previousNextId;
        }

        internal void Replace(PhysicalEffectRequest request) => _requests[request.Id] = request;

        /// <summary>Every request by id (snapshots, ADR-588).</summary>
        internal List<PhysicalEffectRequest> GetAll() => new List<PhysicalEffectRequest>(_requests.Values);

        internal void RestoreNextRequestId(long next) => NextRequestId = next;
    }
}
