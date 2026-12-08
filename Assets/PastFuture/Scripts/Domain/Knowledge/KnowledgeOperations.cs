using System;
using PastFuture.Domain.Entities;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Knowledge
{
    /// <summary>
    /// Change-set operations of knowledge (ADR-586). Only living actors learn; learning what one already knows in this
    /// loop changes nothing (the first acquisition is kept). This legacy key-only path remains unverified for tests/debug;
    /// structured observations/assertions and communication use ClaimOperations (ADR-594), not fabricated sources here.
    /// </summary>
    public static class KnowledgeOperations
    {
        public static WorldOperation Learn(EntityId owner, KnowledgeKey key, KnowledgeChannel channel, KnowledgeClassification classification)
        {
            if (!key.IsValid)
            {
                throw new ArgumentException("Knowledge key must be valid.", nameof(key));
            }

            if (!Enum.IsDefined(typeof(KnowledgeChannel), channel))
            {
                throw new ArgumentOutOfRangeException(nameof(channel), channel, "Unknown channel.");
            }

            if (!Enum.IsDefined(typeof(KnowledgeClassification), classification))
            {
                throw new ArgumentOutOfRangeException(nameof(classification), classification, "Unknown classification.");
            }

            return new LearnOperation(owner, key, channel, classification);
        }

        private sealed class LearnOperation : WorldOperation
        {
            private readonly EntityId _owner;
            private readonly KnowledgeKey _key;
            private readonly KnowledgeChannel _channel;
            private readonly KnowledgeClassification _classification;

            public LearnOperation(EntityId owner, KnowledgeKey key, KnowledgeChannel channel, KnowledgeClassification classification)
            {
                _owner = owner;
                _key = key;
                _channel = channel;
                _classification = classification;
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (!_owner.IsValid || !world.Entities.TryGetKind(_owner, out var kind) || kind != EntityKind.Actor)
                {
                    return WorldRuleViolation.InvalidActor;
                }

                if (world.Health.IsDead(_owner))
                {
                    return WorldRuleViolation.ActorDead;
                }

                var store = world.Knowledge;
                if (store.Knows(_owner, _key))
                {
                    return WorldRuleViolation.None;
                }

                var record = new KnowledgeRecord(store.NextId, _owner, _key, _channel, _classification, context.Time);
                store.Add(record);
                context.RecordUndo(() => store.Remove(record));
                context.Emit(WorldEventType.KnowledgeAcquired, _owner);
                return WorldRuleViolation.None;
            }
        }
    }
}
