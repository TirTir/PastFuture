using System;

namespace PastFuture.Domain.Time
{
    /// <summary>
    /// A point on the loop's logical clock: milliseconds since Day 1 07:00 (Handover 16-3 GameTime, ADR-029 title).
    /// Independent of Unity's real, presentation and physics clocks. Never negative: the loop starts at Day 1 07:00.
    /// </summary>
    public readonly struct GameTime : IEquatable<GameTime>, IComparable<GameTime>
    {
        public const long MillisecondsPerSecond = 1000;
        public const long MillisecondsPerMinute = 60 * MillisecondsPerSecond;
        public const long MillisecondsPerHour = 60 * MillisecondsPerMinute;
        public const long MillisecondsPerDay = 24 * MillisecondsPerHour;

        /// <summary>Clock time of day at <see cref="Start"/>: 07:00.</summary>
        public const long StartTimeOfDayMilliseconds = 7 * MillisecondsPerHour;

        /// <summary>Day 1 07:00, the start of every loop (Handover 1절).</summary>
        public static readonly GameTime Start = default;

        public GameTime(long milliseconds)
        {
            if (milliseconds < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(milliseconds), milliseconds, "GameTime starts at Day 1 07:00 (0).");
            }

            Milliseconds = milliseconds;
        }

        /// <summary>Milliseconds since Day 1 07:00.</summary>
        public long Milliseconds { get; }

        /// <summary>Calendar day, 1-based.</summary>
        public int Day => (int)(1 + ((Milliseconds + StartTimeOfDayMilliseconds) / MillisecondsPerDay));

        /// <summary>Milliseconds since midnight of <see cref="Day"/>.</summary>
        public long TimeOfDayMilliseconds => (Milliseconds + StartTimeOfDayMilliseconds) % MillisecondsPerDay;

        public int Hour => (int)(TimeOfDayMilliseconds / MillisecondsPerHour);

        public int Minute => (int)(TimeOfDayMilliseconds % MillisecondsPerHour / MillisecondsPerMinute);

        public int Second => (int)(TimeOfDayMilliseconds % MillisecondsPerMinute / MillisecondsPerSecond);

        /// <summary>The game time at the given day and clock time. Earlier than Day 1 07:00 is refused.</summary>
        public static GameTime At(int day, int hour, int minute, int second = 0)
        {
            if (day < 1 || hour < 0 || hour > 23 || minute < 0 || minute > 59 || second < 0 || second > 59)
            {
                throw new ArgumentOutOfRangeException(nameof(day), $"Invalid day/time: day {day} {hour}:{minute}:{second}.");
            }

            var sinceDay1Midnight = ((day - 1) * MillisecondsPerDay)
                + (hour * MillisecondsPerHour) + (minute * MillisecondsPerMinute) + (second * MillisecondsPerSecond);
            return new GameTime(sinceDay1Midnight - StartTimeOfDayMilliseconds);
        }

        public GameTime Add(GameDuration duration) => new GameTime(checked(Milliseconds + duration.Milliseconds));

        /// <summary>The duration from <paramref name="earlier"/> to this time. Refused if <paramref name="earlier"/> is later.</summary>
        public GameDuration Since(GameTime earlier) => new GameDuration(Milliseconds - earlier.Milliseconds);

        public bool Equals(GameTime other) => Milliseconds == other.Milliseconds;

        public override bool Equals(object obj) => obj is GameTime other && Equals(other);

        public override int GetHashCode() => Milliseconds.GetHashCode();

        public int CompareTo(GameTime other) => Milliseconds.CompareTo(other.Milliseconds);

        public override string ToString()
        {
            var ms = TimeOfDayMilliseconds % MillisecondsPerSecond;
            return ms == 0
                ? $"Day {Day} {Hour:00}:{Minute:00}:{Second:00}"
                : $"Day {Day} {Hour:00}:{Minute:00}:{Second:00}.{ms:000}";
        }

        public static GameTime operator +(GameTime time, GameDuration duration) => time.Add(duration);

        public static GameDuration operator -(GameTime later, GameTime earlier) => later.Since(earlier);

        public static bool operator ==(GameTime left, GameTime right) => left.Equals(right);

        public static bool operator !=(GameTime left, GameTime right) => !left.Equals(right);

        public static bool operator <(GameTime left, GameTime right) => left.Milliseconds < right.Milliseconds;

        public static bool operator >(GameTime left, GameTime right) => left.Milliseconds > right.Milliseconds;

        public static bool operator <=(GameTime left, GameTime right) => left.Milliseconds <= right.Milliseconds;

        public static bool operator >=(GameTime left, GameTime right) => left.Milliseconds >= right.Milliseconds;
    }
}
