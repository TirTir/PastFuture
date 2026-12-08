using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Causality
{
    /// <summary>
    /// One committed causal fact (ADR-597). This management record is not an observer's knowledge or a proof of a
    /// counterfactual future. SourceKey is interpreted by its owning module; parents are actual earlier trace nodes.
    /// </summary>
    public sealed class CausalTraceNode
    {
        private readonly IReadOnlyList<long> _parentIds;

        internal CausalTraceNode(long id, string occurrence, string rule, string kind, EntityId subject,
            EntityId related, string sourceKey, GameTime time, long executionSequence, long transactionId,
            long revision, IEnumerable<long> parentIds)
        {
            if (id <= 0 || string.IsNullOrWhiteSpace(occurrence) || string.IsNullOrWhiteSpace(rule)
                || string.IsNullOrWhiteSpace(kind) || !subject.IsValid || string.IsNullOrWhiteSpace(sourceKey)
                || executionSequence <= 0 || transactionId <= 0 || revision <= 0)
                throw new ArgumentException("A trace node needs a valid identity, source and committed execution.");

            var parents = new List<long>(parentIds ?? throw new ArgumentNullException(nameof(parentIds)));
            parents.Sort();
            for (var i = 0; i < parents.Count; i++)
            {
                if (parents[i] <= 0 || parents[i] >= id || (i > 0 && parents[i] == parents[i - 1]))
                    throw new ArgumentException("Trace parents must be distinct, positive earlier node ids.", nameof(parentIds));
            }

            Id = id;
            Occurrence = occurrence;
            Rule = rule;
            Kind = kind;
            Subject = subject;
            Related = related;
            SourceKey = sourceKey;
            Time = time;
            ExecutionSequence = executionSequence;
            TransactionId = transactionId;
            Revision = revision;
            _parentIds = parents.AsReadOnly();
        }

        public long Id { get; }
        public string Occurrence { get; }
        public string Rule { get; }
        public string Kind { get; }
        public EntityId Subject { get; }
        public EntityId Related { get; }
        public string SourceKey { get; }
        public GameTime Time { get; }
        public long ExecutionSequence { get; }
        public long TransactionId { get; }
        public long Revision { get; }
        public IReadOnlyList<long> ParentIds => _parentIds;
    }

    /// <summary>
    /// Actual trace of one world, in id order. Only operations change it. Occurrence keys are retained for the entire
    /// loop so replayed work cannot create a second causal effect. It is not passed to NPC/knowledge facades.
    /// </summary>
    public sealed class CausalTraceStore
    {
        private readonly SortedDictionary<long, CausalTraceNode> _nodes = new SortedDictionary<long, CausalTraceNode>();
        private readonly Dictionary<string, long> _byOccurrence = new Dictionary<string, long>(StringComparer.Ordinal);

        internal CausalTraceStore() { }

        public long NextId { get; private set; } = 1;
        public int Count => _nodes.Count;
        public IReadOnlyList<CausalTraceNode> Nodes => new List<CausalTraceNode>(_nodes.Values).AsReadOnly();
        public bool TryGet(long id, out CausalTraceNode node) => _nodes.TryGetValue(id, out node);

        public bool TryGetByOccurrence(string occurrence, out CausalTraceNode node)
        {
            node = null;
            return occurrence != null && _byOccurrence.TryGetValue(occurrence, out var id) && _nodes.TryGetValue(id, out node);
        }

        internal CausalTraceNode LastOrNull()
        {
            CausalTraceNode last = null;
            foreach (var node in _nodes.Values) last = node;
            return last;
        }

        internal void Add(CausalTraceNode node)
        {
            var nextId = checked(node.Id + 1);
            _nodes.Add(node.Id, node);
            _byOccurrence.Add(node.Occurrence, node.Id);
            NextId = nextId;
        }

        internal void Remove(CausalTraceNode node, long previousNextId)
        {
            _nodes.Remove(node.Id);
            _byOccurrence.Remove(node.Occurrence);
            NextId = previousNextId;
        }

        internal void RestoreNextId(long nextId) => NextId = nextId;
    }
}
