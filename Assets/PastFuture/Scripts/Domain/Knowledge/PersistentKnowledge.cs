using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Knowledge
{
    /// <summary>
    /// Knowledge the player keeps across loops (Handover 16-15 PersistentKnowledgeRecord, ADR-586 subset): origin
    /// session, loop and time, key, channel and classification at acquisition. "이전 미래의 확인은 현재 확인이 아님": a
    /// record says what was learned then, not that it holds in the current loop. Immutable.
    /// </summary>
    public sealed class PersistentKnowledgeRecord
    {
        public PersistentKnowledgeRecord(
            SessionId originSession,
            LoopId originLoop,
            GameTime acquiredTime,
            KnowledgeKey key,
            KnowledgeChannel channel,
            KnowledgeClassification classification)
            : this(originSession, originLoop, acquiredTime, key, channel, classification, null)
        {
        }

        public PersistentKnowledgeRecord(SessionId originSession, LoopId originLoop, GameTime acquiredTime, KnowledgeKey key,
            KnowledgeChannel channel, KnowledgeClassification classification, IEnumerable<PersistentClaimSnapshot> claims)
        {
            if (!originSession.IsValid || !originLoop.IsValid)
            {
                throw new ArgumentException("A persistent record needs its origin session and loop.");
            }

            if (!key.IsValid)
            {
                throw new ArgumentException("Knowledge key must be valid.", nameof(key));
            }

            OriginSession = originSession;
            OriginLoop = originLoop;
            AcquiredTime = acquiredTime;
            Key = key;
            Channel = channel;
            Classification = classification;
            var copy = new List<PersistentClaimSnapshot>(claims ?? Array.Empty<PersistentClaimSnapshot>());
            var seen = new HashSet<long>();
            foreach (var claim in copy)
                if (claim == null || claim.Claim.Key != key || !seen.Add(claim.Claim.Id) || claim.AcquiredAt < acquiredTime)
                    throw new ArgumentException("Invalid inherited claims.", nameof(claims));
            Claims = copy.AsReadOnly();
        }

        public SessionId OriginSession { get; }

        public LoopId OriginLoop { get; }

        public GameTime AcquiredTime { get; }

        public KnowledgeKey Key { get; }

        public KnowledgeChannel Channel { get; }

        public KnowledgeClassification Classification { get; }

        public IReadOnlyList<PersistentClaimSnapshot> Claims { get; }

        public override string ToString() => $"{Key} from {OriginLoop} @{AcquiredTime} ({Channel}, {Classification})";
    }

    /// <summary>
    /// The session's inherited knowledge (Handover 16-15 PersistentKnowledge, 1절 "지식 ... 보존"; ADR-586). Immutable:
    /// a loop transition builds the merged store and the session switches to it in one step together with the archive
    /// record. Merge rule: one record per (origin loop, key); the same key learned in different loops is kept once per
    /// loop, so different futures keep their own origin (LOOP_T032, 16-15 "서로 다른 시간/회차의 주장 보존").
    /// </summary>
    public sealed class PersistentKnowledgeStore
    {
        public static readonly PersistentKnowledgeStore Empty = new PersistentKnowledgeStore(Array.Empty<PersistentKnowledgeRecord>());

        private readonly PersistentKnowledgeRecord[] _records;

        private PersistentKnowledgeStore(PersistentKnowledgeRecord[] records) => _records = records;

        public int Count => _records.Length;

        /// <summary>All records by origin loop, then acquisition order within the loop.</summary>
        public IReadOnlyList<PersistentKnowledgeRecord> Records => _records;

        public bool Contains(KnowledgeKey key) => Array.Exists(_records, r => r.Key == key);
        public InheritedKnowledgeReader ForObserver(EntityId owner, EntityId protagonist) => new InheritedKnowledgeReader(this, owner, protagonist);

        /// <summary>Every record of <paramref name="key"/>, one per origin loop.</summary>
        public IReadOnlyList<PersistentKnowledgeRecord> GetByKey(KnowledgeKey key) => Array.FindAll(_records, r => r.Key == key);

        /// <summary>
        /// What <paramref name="owner"/> learned in <paramref name="world"/>, as records of that loop. The loop's other
        /// state (items, deaths, NPC knowledge) is not carried over (1절 회차 초기화).
        /// </summary>
        public static IReadOnlyList<PersistentKnowledgeRecord> ProjectFrom(RuntimeWorldState world, EntityId owner)
        {
            if (world == null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            var projected = new List<PersistentKnowledgeRecord>();
            var groups = new Dictionary<KnowledgeKey, List<KnowledgeRecord>>();
            var keys = new List<KnowledgeKey>();
            foreach (var record in world.Knowledge.GetKnowledgeOf(owner))
            {
                if (!groups.TryGetValue(record.Key, out var records)) { records = new List<KnowledgeRecord>(); groups.Add(record.Key, records); keys.Add(record.Key); }
                records.Add(record);
            }
            foreach (var key in keys)
            {
                var records = groups[key];
                var first = records[0];
                var claims = new List<PersistentClaimSnapshot>();
                foreach (var record in records) if (record.ClaimId > 0) claims.Add(PersistentClaimSnapshot.Capture(world, record));
                projected.Add(new PersistentKnowledgeRecord(world.Session, world.Loop, first.AcquiredTime, key, first.Channel, first.Classification, claims));
            }

            return projected;
        }

        /// <summary>A new store with <paramref name="additions"/> merged in; this store does not change.</summary>
        public PersistentKnowledgeStore Merged(IEnumerable<PersistentKnowledgeRecord> additions)
        {
            if (additions == null)
            {
                throw new ArgumentNullException(nameof(additions));
            }

            var seen = new HashSet<(LoopId, KnowledgeKey)>();
            var merged = new List<PersistentKnowledgeRecord>(_records.Length);
            foreach (var record in _records)
            {
                seen.Add((record.OriginLoop, record.Key));
                merged.Add(record);
            }

            foreach (var record in additions)
            {
                if (record == null)
                {
                    throw new ArgumentException("Records must not contain null.", nameof(additions));
                }

                if (seen.Add((record.OriginLoop, record.Key)))
                {
                    merged.Add(record);
                }
            }

            // Stable: by origin loop, then the order they came in (List.Sort is not stable, so sort with the index).
            var indexed = new List<(PersistentKnowledgeRecord Record, int Index)>(merged.Count);
            for (var i = 0; i < merged.Count; i++)
            {
                indexed.Add((merged[i], i));
            }

            indexed.Sort((a, b) =>
            {
                var byLoop = a.Record.OriginLoop.CompareTo(b.Record.OriginLoop);
                return byLoop != 0 ? byLoop : a.Index.CompareTo(b.Index);
            });

            var result = new PersistentKnowledgeRecord[indexed.Count];
            for (var i = 0; i < indexed.Count; i++)
            {
                result[i] = indexed[i].Record;
            }

            return new PersistentKnowledgeStore(result);
        }
    }
}
