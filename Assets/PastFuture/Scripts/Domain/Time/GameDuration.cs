using System;

namespace PastFuture.Domain.Time
{
    /// <summary>A non-negative length of game time in milliseconds (Handover 16-3 GameDuration, ADR-030 title).</summary>
    public readonly struct GameDuration : IEquatable<GameDuration>, IComparable<GameDuration>
    {
        public static readonly GameDuration Zero = default;

        public GameDuration(long milliseconds)
        {
            if (milliseconds < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(milliseconds), milliseconds, "GameDuration must not be negative.");
            }

            Milliseconds = milliseconds;
        }

        public long Milliseconds { get; }

        public static GameDuration FromSeconds(long seconds) => new GameDuration(checked(seconds * GameTime.MillisecondsPerSecond));

        public static GameDuration FromMinutes(long minutes) => new GameDuration(checked(minutes * GameTime.MillisecondsPerMinute));

        public static GameDuration FromHours(long hours) => new GameDuration(checked(hours * GameTime.MillisecondsPerHour));

        public bool Equals(GameDuration other) => Milliseconds == other.Milliseconds;

        public override bool Equals(object obj) => obj is GameDuration other && Equals(other);

        public override int GetHashCode() => Milliseconds.GetHashCode();

        public int CompareTo(GameDuration other) => Milliseconds.CompareTo(other.Milliseconds);

        public override string ToString() => $"{Milliseconds} ms";

        public static bool operator ==(GameDuration left, GameDuration right) => left.Equals(right);

        public static bool operator !=(GameDuration left, GameDuration right) => !left.Equals(right);
    }
}
