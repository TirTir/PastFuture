using System;
using System.Collections.Generic;
using PastFuture.Domain.Causality;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Persistence
{
    public sealed class CausalTraceData
    {
        public long NextId { get; set; }
        public CausalTraceNodeData[] Nodes { get; set; }
    }

    public sealed class CausalTraceNodeData
    {
        public long Id { get; set; }
        public string Occurrence { get; set; }
        public string Rule { get; set; }
        public string Kind { get; set; }
        public long Subject { get; set; }
        public long Related { get; set; }
        public string SourceKey { get; set; }
        public long Time { get; set; }
        public long ExecutionSequence { get; set; }
        public long TransactionId { get; set; }
        public long Revision { get; set; }
        public long[] ParentIds { get; set; }
    }

    internal static class CausalTraceSnapshots
    {
        internal static CausalTraceData Capture(CausalTraceStore store)
        {
            var nodes = new List<CausalTraceNodeData>();
            foreach (var node in store.Nodes)
            {
                var parents = new long[node.ParentIds.Count];
                for (var i = 0; i < parents.Length; i++) parents[i] = node.ParentIds[i];
                nodes.Add(new CausalTraceNodeData
                {
                    Id = node.Id, Occurrence = node.Occurrence, Rule = node.Rule, Kind = node.Kind,
                    Subject = node.Subject.Value, Related = node.Related.Value, SourceKey = node.SourceKey,
                    Time = node.Time.Milliseconds, ExecutionSequence = node.ExecutionSequence,
                    TransactionId = node.TransactionId, Revision = node.Revision, ParentIds = parents,
                });
            }
            return new CausalTraceData { NextId = store.NextId, Nodes = nodes.ToArray() };
        }

        internal static void Restore(CausalTraceStore store, CausalTraceData data)
        {
            WorldSnapshot.Require(data, "causal trace");
            foreach (var value in WorldSnapshot.Require(data.Nodes, "causal trace nodes"))
            {
                var node = WorldSnapshot.Require(value, "causal trace node");
                if (store.TryGet(node.Id, out _) || store.TryGetByOccurrence(node.Occurrence, out _))
                    throw new SnapshotException("Duplicate causal trace id or occurrence.");
                if (node.Related < 0) throw new SnapshotException("Invalid causal related entity.");
                store.Add(new CausalTraceNode(node.Id, node.Occurrence, node.Rule, node.Kind, new EntityId(node.Subject),
                    node.Related == 0 ? EntityId.None : new EntityId(node.Related), node.SourceKey,
                    new GameTime(node.Time), node.ExecutionSequence, node.TransactionId, node.Revision,
                    WorldSnapshot.Require(node.ParentIds, "causal trace parents")));
            }
            store.RestoreNextId(data.NextId);
        }

        internal static void Validate(RuntimeWorldState world, List<string> errors)
        {
            var store = world.Causality;
            var expectedId = 1L;
            CausalTraceNode previous = null;
            var occurrences = new HashSet<string>(StringComparer.Ordinal);
            foreach (var node in store.Nodes)
            {
                if (node.Id != expectedId || node.Id >= store.NextId || !occurrences.Add(node.Occurrence)
                    || !world.Entities.TryGetKind(node.Subject, out _)
                    || (node.Related.IsValid && !world.Entities.TryGetKind(node.Related, out _))
                    || node.Time > world.LastCommitTime || node.TransactionId > world.LastTransactionId
                    || node.Revision > world.Revision)
                    errors.Add("Invalid causal trace identity, owner, allocator or commit source.");

                if (previous != null && (node.Time < previous.Time || node.ExecutionSequence < previous.ExecutionSequence
                    || node.TransactionId < previous.TransactionId || node.Revision < previous.Revision
                    || (node.TransactionId == previous.TransactionId
                        && (node.Revision != previous.Revision || node.Time != previous.Time
                            || node.ExecutionSequence != previous.ExecutionSequence))))
                    errors.Add("Causal trace is not in committed execution order.");

                var previousParent = 0L;
                foreach (var id in node.ParentIds)
                {
                    if (id <= previousParent || id >= node.Id || !store.TryGet(id, out var parent)
                        || parent.Time > node.Time || parent.ExecutionSequence > node.ExecutionSequence
                        || parent.TransactionId > node.TransactionId || parent.Revision > node.Revision)
                        errors.Add("Causal trace has an invalid, missing or later parent.");
                    previousParent = id;
                }
                expectedId++;
                previous = node;
            }
            if (store.NextId != expectedId) errors.Add("Causal trace allocator does not follow its retained history.");
        }
    }
}
