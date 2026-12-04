using PastFuture.Domain.Entities;
using PastFuture.Domain.Time;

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
    /// 16-4 DomainEvent; ADR-577 subset). Kept: Sequence, TransactionId, Revision, Time (ADR-578), Type, the
    /// affected entities. Not yet: causes and correlation (Command, M2 step 3; Causality, M3), changed StateKeys.
    /// The loop is the world's. Delivery to subscribers comes with the event queue in step 3.
    /// </summary>
    public readonly struct WorldEvent
    {
        public WorldEvent(long sequence, long transactionId, long revision, GameTime time, WorldEventType type, EntityId subject, EntityId related)
        {
            Sequence = sequence;
            TransactionId = transactionId;
            Revision = revision;
            Time = time;
            Type = type;
            Subject = subject;
            Related = related;
        }

        /// <summary>Increasing per world, across all transactions.</summary>
        public long Sequence { get; }

        public long TransactionId { get; }

        /// <summary>World revision after the transaction that produced the event.</summary>
        public long Revision { get; }

        /// <summary>Game time of the transaction.</summary>
        public GameTime Time { get; }

        public WorldEventType Type { get; }

        /// <summary>The entity the fact is about (the item, the registered entity).</summary>
        public EntityId Subject { get; }

        /// <summary>A second entity involved (the actor who picked up or dropped), else None.</summary>
        public EntityId Related { get; }

        public override string ToString() =>
            Related.IsValid
                ? $"#{Sequence} txn {TransactionId} r{Revision} {Time} {Type} {Subject} by {Related}"
                : $"#{Sequence} txn {TransactionId} r{Revision} {Time} {Type} {Subject}";
    }
}
