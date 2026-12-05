using PastFuture.Domain.Commands;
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

        /// <summary>Subject: the selected start-room object; related: the actor who chose (ADR-582).</summary>
        AbilitySelected = 6,

        /// <summary>Subject: the selected object; related: the selector. The initial effect has run (ADR-582).</summary>
        AbilityInitialEffectCompleted = 7,
    }

    /// <summary>
    /// A completed actual fact, produced only by a committed change set (Handover 16-1 Domain Event,
    /// 16-4 DomainEvent; ADR-577 subset). Kept: Sequence, TransactionId, Revision, Time (ADR-578), Type, the
    /// affected entities, and the Command whose change produced it (ADR-579). The other causes are on the change set.
    /// Not yet: Causality trace (M3), changed StateKeys. The loop is the world's. Subscribers receive events from the
    /// SimulationCoordinator after the processing boundary that committed them (ADR-579).
    /// </summary>
    public readonly struct WorldEvent
    {
        public WorldEvent(long sequence, long transactionId, long revision, GameTime time, WorldEventType type, EntityId subject, EntityId related)
            : this(sequence, transactionId, revision, time, CommandId.None, type, subject, related)
        {
        }

        public WorldEvent(
            long sequence,
            long transactionId,
            long revision,
            GameTime time,
            CommandId command,
            WorldEventType type,
            EntityId subject,
            EntityId related)
        {
            Sequence = sequence;
            TransactionId = transactionId;
            Revision = revision;
            Time = time;
            Command = command;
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

        /// <summary>The Command whose change produced this fact; None for system changes.</summary>
        public CommandId Command { get; }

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
