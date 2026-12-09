using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Knowledge
{
    /// <summary>What was known then. Neither private provenance nor a current-world claim handle is exposed.</summary>
    public sealed class RememberedClaimView
    {
        internal RememberedClaimView(PersistentKnowledgeRecord record, PersistentClaimSnapshot snapshot, PersistentKnowledgeStore source = null, EntityId owner = default)
        {
            OriginSession = record.OriginSession; OriginLoop = record.OriginLoop; Key = record.Key; Value = snapshot?.Claim.Value;
            Speaker = snapshot?.Claim.Speaker ?? EntityId.None; AcquiredAt = snapshot?.AcquiredAt ?? record.AcquiredTime;
            Verification = snapshot?.Verification ?? KnowledgeVerification.Unverified;
            Scope = snapshot?.Claim.Scope ?? KnowledgeTemporalScope.CurrentLoop; OccurrenceTime = snapshot?.Claim.OccurrenceTime ?? 0;
            Source = source; Owner = owner;
        }
        internal PersistentKnowledgeStore Source { get; }
        internal EntityId Owner { get; }
        public bool HasClaim => Value != null;
        public SessionId OriginSession { get; }
        public LoopId OriginLoop { get; }
        public KnowledgeKey Key { get; }
        public string Value { get; }
        public EntityId Speaker { get; }
        public GameTime AcquiredAt { get; }
        public KnowledgeVerification Verification { get; }
        public KnowledgeTemporalScope Scope { get; }
        public long OccurrenceTime { get; }
        public bool IsCurrentConfirmation => false;
    }

    public sealed class InheritedKnowledgeReader
    {
        private readonly PersistentKnowledgeStore _store;
        private readonly bool _enabled;
        internal InheritedKnowledgeReader(PersistentKnowledgeStore store, EntityId owner, EntityId protagonist)
        { _store = store; Owner = owner; _enabled = owner == protagonist; }
        public EntityId Owner { get; }
        public bool Remembers(KnowledgeKey key) => _enabled && _store.Contains(key);
        public bool Owns(RememberedClaimView view) => _enabled && view != null && ReferenceEquals(view.Source, _store) && view.Owner == Owner;
        public IReadOnlyList<RememberedClaimView> GetAll()
        {
            var result = new List<RememberedClaimView>();
            if (_enabled)
                foreach (var record in _store.Records)
                {
                    if (record.Claims.Count == 0) result.Add(new RememberedClaimView(record, null, _store, Owner));
                    foreach (var snapshot in record.Claims)
                        if (snapshot.Owner == Owner) result.Add(new RememberedClaimView(record, snapshot, _store, Owner));
                }
            return result.AsReadOnly();
        }
        public IReadOnlyList<RememberedClaimView> GetClaims(KnowledgeKey key)
        {
            var result = new List<RememberedClaimView>();
            if (_enabled)
                foreach (var record in _store.GetByKey(key))
                    foreach (var snapshot in record.Claims)
                        if (snapshot.Owner == Owner) result.Add(new RememberedClaimView(record, snapshot, _store, Owner));
            return result.AsReadOnly();
        }
    }
}
