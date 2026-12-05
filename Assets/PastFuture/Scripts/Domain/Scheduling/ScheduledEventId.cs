using System;

namespace PastFuture.Domain.Scheduling
{
    /// <summary>
    /// Identity of one scheduled event instance within a loop (Handover 16-4 EventInstance.Id, ADR-580). Positive values
    /// only, handed out in order by the world's <see cref="EventScheduleStore"/> when a schedule operation commits.
    /// </summary>
    public readonly struct ScheduledEventId : IEquatable<ScheduledEventId>, IComparable<ScheduledEventId>
    {
        public static readonly ScheduledEventId None = default;

        public ScheduledEventId(long value)
        {
            if (value <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "ScheduledEventId must be positive.");
            }

            Value = value;
        }

        public long Value { get; }

        public bool IsValid => Value > 0;

        public bool Equals(ScheduledEventId other) => Value == other.Value;

        public override bool Equals(object obj) => obj is ScheduledEventId other && Equals(other);

        public override int GetHashCode() => Value.GetHashCode();

        public int CompareTo(ScheduledEventId other) => Value.CompareTo(other.Value);

        public override string ToString() => IsValid ? $"Evt#{Value}" : "Evt#None";

        public static bool operator ==(ScheduledEventId left, ScheduledEventId right) => left.Equals(right);

        public static bool operator !=(ScheduledEventId left, ScheduledEventId right) => !left.Equals(right);
    }
}
