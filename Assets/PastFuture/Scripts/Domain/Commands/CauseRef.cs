using System;

namespace PastFuture.Domain.Commands
{
    public enum CauseKind
    {
        /// <summary>A Command of the same loop; <see cref="CauseRef.Id"/> is its CommandId value.</summary>
        Command = 1,

        /// <summary>A committed world event of the same loop; the Id is its sequence number.</summary>
        WorldEvent = 2,

        /// <summary>A scheduled event instance of the same loop; the Id is its ScheduledEventId value (ADR-580).</summary>
        ScheduledEvent = 3,
    }

    /// <summary>
    /// A reference to something that caused a change (Handover 16-2 WorldChangeSet "causes", 16-4 CauseReferences;
    /// ADR-579 subset). Only references within the same loop so far. Causality rules and trace nodes come in M3 (16-5).
    /// </summary>
    public readonly struct CauseRef : IEquatable<CauseRef>
    {
        public CauseRef(CauseKind kind, long id)
        {
            if (!Enum.IsDefined(typeof(CauseKind), kind))
            {
                throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown cause kind.");
            }

            if (id <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(id), id, "Cause id must be positive.");
            }

            Kind = kind;
            Id = id;
        }

        public CauseKind Kind { get; }

        public long Id { get; }

        public static CauseRef FromCommand(CommandId command) =>
            command.IsValid ? new CauseRef(CauseKind.Command, command.Value) : throw new ArgumentException("Command must be valid.", nameof(command));

        public static CauseRef FromWorldEvent(long sequence) => new CauseRef(CauseKind.WorldEvent, sequence);

        public static CauseRef FromScheduledEvent(Scheduling.ScheduledEventId id) =>
            id.IsValid ? new CauseRef(CauseKind.ScheduledEvent, id.Value) : throw new ArgumentException("Event must be valid.", nameof(id));

        public bool Equals(CauseRef other) => Kind == other.Kind && Id == other.Id;

        public override bool Equals(object obj) => obj is CauseRef other && Equals(other);

        public override int GetHashCode() => ((int)Kind * 397) ^ Id.GetHashCode();

        public override string ToString() => $"{Kind}#{Id}";
    }
}
