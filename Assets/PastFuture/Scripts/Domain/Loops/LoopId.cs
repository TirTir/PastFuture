using System;

namespace PastFuture.Domain.Loops
{
    /// <summary>
    /// Identity of one loop (one actual current world) within a session (Handover 16-15 LoopRuntimeState).
    /// The value is the loop's sequence number in its session: the first selectable loop is Loop 001.
    /// Unique only together with the <see cref="SessionId"/>; references across loops use
    /// <see cref="Entities.LoopEntityRef"/>.
    /// </summary>
    public readonly struct LoopId : IEquatable<LoopId>, IComparable<LoopId>
    {
        public static readonly LoopId None = default;

        /// <summary>Loop 001, the first loop in which an ability can be selected (16-15).</summary>
        public static readonly LoopId First = new LoopId(1);

        public LoopId(int sequence)
        {
            if (sequence <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(sequence), sequence, "Loop sequence must be positive.");
            }

            Sequence = sequence;
        }

        public int Sequence { get; }

        public bool IsValid => Sequence > 0;

        public bool Equals(LoopId other) => Sequence == other.Sequence;

        public override bool Equals(object obj) => obj is LoopId other && Equals(other);

        public override int GetHashCode() => Sequence;

        public int CompareTo(LoopId other) => Sequence.CompareTo(other.Sequence);

        public override string ToString() => IsValid ? $"Loop#{Sequence:000}" : "Loop#None";

        public static bool operator ==(LoopId left, LoopId right) => left.Equals(right);

        public static bool operator !=(LoopId left, LoopId right) => !left.Equals(right);
    }
}
