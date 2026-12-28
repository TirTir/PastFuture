using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Knowledge
{
    public enum KnowledgeTemporalScope { Historical = 1, CurrentLoop = 2, Predictive = 3 }
    /// <summary>Recalled (ADR-615): someone else's memory read with AB_004; not a fact and possibly incomplete.
    /// Afterimage (ADR-616): the past of a place seen with AB_003; not a present sighting.
    /// DeviceRecord (ADR-618): what a camera recorded, read with AB_005 or from a record card (ADR-623); not seen by its reader.</summary>
    public enum KnowledgeVerification { Unverified = 1, DirectObservation = 2, Reported = 3, Recalled = 4, Afterimage = 5, DeviceRecord = 6 }

    /// <summary>A recorded first-person experience, not a lookup of hidden truth: arriving somewhere (ADR-594) or taking part in a scheduled event (ADR-647).</summary>
    public sealed class ObservationRecord
    {
        public ObservationRecord(long id, EntityId observer, KnowledgeKey key, string value, GameTime time, WorldPosition position, string occurrence)
        {
            if (id <= 0 || !observer.IsValid || !key.IsValid || string.IsNullOrEmpty(value) || string.IsNullOrEmpty(occurrence))
                throw new ArgumentException("Invalid observation.");
            Id = id; Observer = observer; Key = key; Value = value; Time = time; Position = position; Occurrence = occurrence;
        }
        public long Id { get; }
        public EntityId Observer { get; }
        public KnowledgeKey Key { get; }
        public string Value { get; }
        public GameTime Time { get; }
        public WorldPosition Position { get; }
        public string Occurrence { get; }
    }

    /// <summary>Immutable assertion. Parent/root ids are actual provenance for validation, never automatic observer knowledge.</summary>
    public sealed class ClaimRecord
    {
        public ClaimRecord(long id, KnowledgeKey key, string value, EntityId speaker, GameTime assertedAt,
            KnowledgeTemporalScope scope, long occurrenceTime, long observationId, long parentId, long rootId, long messageId = 0)
        {
            if (id <= 0 || !key.IsValid || string.IsNullOrEmpty(value) || !speaker.IsValid
                || !Enum.IsDefined(typeof(KnowledgeTemporalScope), scope) || observationId < 0 || parentId < 0 || rootId <= 0 || rootId > id
                || (parentId == 0 ? rootId != id : parentId >= id || rootId > parentId)
                || (observationId > 0 && parentId > 0)
                || messageId < 0 || (parentId > 0) != (messageId > 0)
                || (scope == KnowledgeTemporalScope.Historical ? occurrenceTime > 0 : occurrenceTime < 0)
                || (scope != KnowledgeTemporalScope.Predictive && occurrenceTime > assertedAt.Milliseconds))
                throw new ArgumentException("Invalid claim or temporal scope.");
            Id = id; Key = key; Value = value; Speaker = speaker; AssertedAt = assertedAt; Scope = scope;
            OccurrenceTime = occurrenceTime; ObservationId = observationId; ParentId = parentId; RootId = rootId;
            MessageId = messageId;
        }
        public long Id { get; }
        public KnowledgeKey Key { get; }
        public string Value { get; }
        public EntityId Speaker { get; }
        public GameTime AssertedAt { get; }
        public KnowledgeTemporalScope Scope { get; }
        /// <summary>Signed milliseconds relative to loop start. Historical statements may refer to the fixed past.</summary>
        public long OccurrenceTime { get; }
        public long ObservationId { get; }
        public long ParentId { get; }
        public long RootId { get; }
        public long MessageId { get; }
    }

    public sealed class KnowledgeSourceStore
    {
        private readonly SortedDictionary<long, ObservationRecord> _observations = new SortedDictionary<long, ObservationRecord>();
        private readonly SortedDictionary<long, ClaimRecord> _claims = new SortedDictionary<long, ClaimRecord>();
        internal KnowledgeSourceStore() { }
        public long NextObservationId { get; private set; } = 1;
        public long NextClaimId { get; private set; } = 1;
        internal IReadOnlyList<ObservationRecord> Observations => new List<ObservationRecord>(_observations.Values);
        internal IReadOnlyList<ClaimRecord> Claims => new List<ClaimRecord>(_claims.Values);
        internal bool TryGetClaim(long id, out ClaimRecord claim) => _claims.TryGetValue(id, out claim);
        internal bool TryGetObservation(long id, out ObservationRecord observation) => _observations.TryGetValue(id, out observation);
        internal bool HasOccurrence(EntityId observer, string occurrence)
        {
            foreach (var observation in _observations.Values) if (observation.Observer == observer && observation.Occurrence == occurrence) return true;
            return false;
        }
        internal void Add(ObservationRecord observation) { _observations.Add(observation.Id, observation); NextObservationId = observation.Id + 1; }
        internal void Add(ClaimRecord claim) { _claims.Add(claim.Id, claim); NextClaimId = claim.Id + 1; }
        internal void RemoveObservation(long id) { _observations.Remove(id); NextObservationId = id; }
        internal void RemoveClaim(long id) { _claims.Remove(id); NextClaimId = id; }
        internal void RestoreCounters(long observation, long claim) { NextObservationId = observation; NextClaimId = claim; }
    }

    /// <summary>Only the acquired statement and perceived immediate source; no private provenance ids or original observation.</summary>
    public sealed class KnownClaimView
    {
        internal KnownClaimView(KnowledgeSourceStore source, KnowledgeRecord knowledge, ClaimRecord claim)
        { KnowledgeId = knowledge.Id; ClaimId = claim?.Id ?? 0; Key = knowledge.Key; Value = claim?.Value; Speaker = claim?.Speaker ?? EntityId.None;
          Scope = claim?.Scope ?? KnowledgeTemporalScope.CurrentLoop; OccurrenceTime = claim?.OccurrenceTime ?? 0; AcquiredAt = knowledge.AcquiredTime; Verification = knowledge.Verification; Source = source; Owner = knowledge.Owner; }
        internal KnowledgeSourceStore Source { get; }
        internal EntityId Owner { get; }
        public long KnowledgeId { get; }
        public long ClaimId { get; }
        public bool HasClaim => ClaimId > 0;
        public KnowledgeKey Key { get; }
        public string Value { get; }
        public EntityId Speaker { get; }
        public KnowledgeTemporalScope Scope { get; }
        public long OccurrenceTime { get; }
        public GameTime AcquiredAt { get; }
        public KnowledgeVerification Verification { get; }
    }

    public sealed class ObserverKnowledgeReader
    {
        private readonly KnowledgeStore _knowledge;
        private readonly KnowledgeSourceStore _sources;
        internal ObserverKnowledgeReader(EntityId owner, KnowledgeStore knowledge, KnowledgeSourceStore sources)
        { Owner = owner; _knowledge = knowledge; _sources = sources; }
        public EntityId Owner { get; }
        public bool Knows(KnowledgeKey key) => _knowledge.Knows(Owner, key);
        public bool Owns(KnownClaimView view) => view != null && ReferenceEquals(view.Source, _sources) && view.Owner == Owner;
        public IReadOnlyList<KnownClaimView> GetAll()
        {
            var result = new List<KnownClaimView>();
            foreach (var record in _knowledge.GetKnowledgeOf(Owner))
            {
                ClaimRecord claim = null;
                if (record.ClaimId > 0 && !_sources.TryGetClaim(record.ClaimId, out claim)) continue;
                result.Add(new KnownClaimView(_sources, record, claim));
            }
            return result.AsReadOnly();
        }
        public IReadOnlyList<KnownClaimView> GetClaims(KnowledgeKey key)
        {
            var result = new List<KnownClaimView>();
            foreach (var record in _knowledge.GetKnowledgeOf(Owner))
                if (record.Key == key && record.ClaimId > 0 && _sources.TryGetClaim(record.ClaimId, out var claim)) result.Add(new KnownClaimView(_sources, record, claim));
            return result.AsReadOnly();
        }
    }
}
