using System;

namespace PastFuture.Domain.Commands
{
    /// <summary>
    /// Identity of one Command within a loop (Handover 16-4 CommandEnvelope.CommandId, ADR-049/052 titles, ADR-579).
    /// Positive values only; <see cref="None"/> (0) means "not caused by a Command". Values are issued in order by
    /// the Application SimulationCoordinator; the Domain never makes one up.
    /// </summary>
    public readonly struct CommandId : IEquatable<CommandId>, IComparable<CommandId>
    {
        public static readonly CommandId None = default;

        public CommandId(long value)
        {
            if (value <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "CommandId must be positive.");
            }

            Value = value;
        }

        public long Value { get; }

        public bool IsValid => Value > 0;

        public bool Equals(CommandId other) => Value == other.Value;

        public override bool Equals(object obj) => obj is CommandId other && Equals(other);

        public override int GetHashCode() => Value.GetHashCode();

        public int CompareTo(CommandId other) => Value.CompareTo(other.Value);

        public override string ToString() => IsValid ? $"Cmd#{Value}" : "Cmd#None";

        public static bool operator ==(CommandId left, CommandId right) => left.Equals(right);

        public static bool operator !=(CommandId left, CommandId right) => !left.Equals(right);
    }
}
