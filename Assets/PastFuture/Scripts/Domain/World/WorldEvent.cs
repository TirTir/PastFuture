using PastFuture.Domain.Entities;

namespace PastFuture.Domain.World
{
    public enum WorldEventType
    {
        EntityRegistered = 1,
        ItemPlacedInWorld = 2,
        ItemPickedUp = 3,
        ItemDropped = 4,
        ItemCameToRest = 5,
    }

    /// <summary>
    /// A completed actual fact, produced only by a committed change set (Handover 16-1 Domain Event,
    /// 16-4 DomainEvent; ADR-577 subset). Kept: Sequence, TransactionId, Revision, Type, the affected
    /// entities. Not yet: LoopId/Time (GameClock, M2 step 2), causes and correlation (Command, step 3;
    /// Causality, M3), changed StateKeys. Delivery to subscribers comes with the event queue in step 3.
    /// </summary>
    public readonly struct WorldEvent
    {
        public WorldEvent(long sequence, long transactionId, long revision, WorldEventType type, EntityId subject, EntityId related)
        {
            Sequence = sequence;
            TransactionId = transactionId;
            Revision = revision;
            Type = type;
            Subject = subject;
            Related = related;
        }

        /// <summary>Increasing per world, across all transactions.</summary>
        public long Sequence { get; }

        public long TransactionId { get; }

        /// <summary>World revision after the transaction that produced the event.</summary>
        public long Revision { get; }

        public WorldEventType Type { get; }

        /// <summary>The entity the fact is about (the item, the registered entity).</summary>
        public EntityId Subject { get; }

        /// <summary>A second entity involved (the actor who picked up or dropped), else None.</summary>
        public EntityId Related { get; }

        public override string ToString() =>
            Related.IsValid
                ? $"#{Sequence} txn {TransactionId} r{Revision} {Type} {Subject} by {Related}"
                : $"#{Sequence} txn {TransactionId} r{Revision} {Type} {Subject}";
    }
}
