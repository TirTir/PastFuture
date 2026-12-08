using System.Collections.Generic;
using PastFuture.Domain.Entities;

namespace PastFuture.Domain.Knowledge
{
    /// <summary>
    /// What actors learned in the current loop (Handover 16-2 Knowledge store; ADR-586 subset). Sparse; one record per
    /// acquired claim; first acquisition per owner/key remains available through TryGet (ADR-594). Starts empty in every new loop: knowledge carried over from earlier
    /// loops is the session's <see cref="PersistentKnowledgeStore"/>, not a confirmation in this loop (16-15). Read here;
    /// changed only through <see cref="KnowledgeOperations"/>.
    /// </summary>
    public sealed class KnowledgeStore
    {
        private readonly Dictionary<EntityId, SortedDictionary<long, KnowledgeRecord>> _byOwner =
            new Dictionary<EntityId, SortedDictionary<long, KnowledgeRecord>>();

        private readonly Dictionary<(EntityId, KnowledgeKey), KnowledgeRecord> _byKey =
            new Dictionary<(EntityId, KnowledgeKey), KnowledgeRecord>();

        internal KnowledgeStore()
        {
        }

        public int Count { get; private set; }

        /// <summary>The id the next record gets.</summary>
        public long NextId { get; private set; } = 1;

        public bool Knows(EntityId owner, KnowledgeKey key) => _byKey.ContainsKey((owner, key));

        public bool TryGet(EntityId owner, KnowledgeKey key, out KnowledgeRecord record) => _byKey.TryGetValue((owner, key), out record);

        internal bool KnowsClaim(EntityId owner, long claim)
        {
            foreach (var record in GetKnowledgeOf(owner)) if (record.ClaimId == claim) return true;
            return false;
        }

        public ObserverKnowledgeReader ForObserver(EntityId owner, KnowledgeSourceStore sources) => new ObserverKnowledgeReader(owner, this, sources);

        /// <summary>What <paramref name="owner"/> learned in this loop, in acquisition order.</summary>
        public IReadOnlyList<KnowledgeRecord> GetKnowledgeOf(EntityId owner) =>
            _byOwner.TryGetValue(owner, out var records) ? new List<KnowledgeRecord>(records.Values) : new List<KnowledgeRecord>();

        internal void Add(KnowledgeRecord record)
        {
            if (!_byOwner.TryGetValue(record.Owner, out var records))
            {
                records = new SortedDictionary<long, KnowledgeRecord>();
                _byOwner.Add(record.Owner, records);
            }

            records.Add(record.Id, record);
            if (!_byKey.ContainsKey((record.Owner, record.Key))) _byKey.Add((record.Owner, record.Key), record);
            Count++;
            NextId = record.Id + 1;
        }

        /// <summary>Every record of every owner, by id (snapshots, ADR-588).</summary>
        internal List<KnowledgeRecord> GetAll()
        {
            var all = new List<KnowledgeRecord>();
            foreach (var records in _byOwner.Values) all.AddRange(records.Values);
            all.Sort((a, b) => a.Id.CompareTo(b.Id));
            return all;
        }

        internal void RestoreNextId(long next) => NextId = next;

        internal void Remove(KnowledgeRecord record)
        {
            if (_byKey.TryGetValue((record.Owner, record.Key), out var first) && first.Id == record.Id) _byKey.Remove((record.Owner, record.Key));
            Count--;
            if (_byOwner.TryGetValue(record.Owner, out var records))
            {
                records.Remove(record.Id);
                if (records.Count == 0)
                {
                    _byOwner.Remove(record.Owner);
                }
            }

            NextId = record.Id;
        }
    }
}
