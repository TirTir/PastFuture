using System;
using PastFuture.Domain.Entities;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Causality
{
    public static class CausalTraceOperations
    {
        /// <summary>
        /// Records a causal fact alongside its owning module's effect. Existing identical occurrence is a no-op;
        /// another semantic payload with that occurrence is a conflict. Metadata always describes the first commit.
        /// </summary>
        public static WorldOperation Record(string occurrence, string rule, string kind, EntityId subject,
            EntityId related, string sourceKey, long executionSequence, params long[] parents) =>
            new RecordOperation(occurrence, rule, kind, subject, related, sourceKey, executionSequence, parents);

        private sealed class RecordOperation : WorldOperation
        {
            private readonly string _occurrence, _rule, _kind, _sourceKey;
            private readonly EntityId _subject, _related;
            private readonly long _executionSequence;
            private readonly long[] _parents;

            public RecordOperation(string occurrence, string rule, string kind, EntityId subject, EntityId related,
                string sourceKey, long executionSequence, long[] parents)
            {
                _occurrence = occurrence;
                _rule = rule;
                _kind = kind;
                _subject = subject;
                _related = related;
                _sourceKey = sourceKey;
                _executionSequence = executionSequence;
                // Caller-owned arrays must not be able to change a queued change set.
                _parents = parents == null ? null : (long[])parents.Clone();
                if (_parents != null) Array.Sort(_parents);
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (string.IsNullOrWhiteSpace(_occurrence) || string.IsNullOrWhiteSpace(_rule)
                    || string.IsNullOrWhiteSpace(_kind) || string.IsNullOrWhiteSpace(_sourceKey)
                    || !_subject.IsValid || !world.Entities.TryGetKind(_subject, out _)
                    || (_related.IsValid && !world.Entities.TryGetKind(_related, out _))
                    || _executionSequence <= 0 || _parents == null)
                    return WorldRuleViolation.InvalidCausalTrace;

                var store = world.Causality;
                if (store.TryGetByOccurrence(_occurrence, out var existing))
                {
                    if (existing.Rule != _rule || existing.Kind != _kind || existing.Subject != _subject
                        || existing.Related != _related || existing.SourceKey != _sourceKey
                        || existing.ParentIds.Count != _parents.Length)
                        return WorldRuleViolation.InvalidCausalTrace;
                    for (var i = 0; i < _parents.Length; i++)
                        if (existing.ParentIds[i] != _parents[i]) return WorldRuleViolation.InvalidCausalTrace;
                    return WorldRuleViolation.None;
                }

                if (store.NextId <= 0 || store.NextId == long.MaxValue || world.LastTransactionId == long.MaxValue
                    || world.Revision == long.MaxValue)
                    return WorldRuleViolation.InvalidCausalTrace;

                var last = store.LastOrNull();
                if (last != null && (last.Time > context.Time || last.ExecutionSequence > _executionSequence
                    || (last.TransactionId == world.LastTransactionId + 1 && last.ExecutionSequence != _executionSequence)))
                    return WorldRuleViolation.InvalidCausalTrace;

                for (var i = 0; i < _parents.Length; i++)
                {
                    if (_parents[i] <= 0 || _parents[i] >= store.NextId || (i > 0 && _parents[i] == _parents[i - 1])
                        || !store.TryGet(_parents[i], out var parent) || parent.Time > context.Time
                        || parent.ExecutionSequence > _executionSequence)
                        return WorldRuleViolation.InvalidCausalTrace;
                }

                var previousNextId = store.NextId;
                var node = new CausalTraceNode(previousNextId, _occurrence, _rule, _kind, _subject, _related,
                    _sourceKey, context.Time, _executionSequence, world.LastTransactionId + 1, world.Revision + 1, _parents);
                store.Add(node);
                context.RecordUndo(() => store.Remove(node, previousNextId));
                context.Emit(WorldEventType.CausalTraceRecorded, _subject, _related);
                return WorldRuleViolation.None;
            }
        }
    }
}
