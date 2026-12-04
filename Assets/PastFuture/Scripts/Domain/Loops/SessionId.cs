using System;

namespace PastFuture.Domain.Loops
{
    /// <summary>
    /// Identity of one time-loop experience (Handover 16-1 Session, 16-15 SessionRuntimeState).
    /// Wraps a non-empty GUID. The Domain never creates one by itself: the caller supplies the value,
    /// so tests and restores stay deterministic. The Session lifecycle that owns it comes in M2 step 4.
    /// </summary>
    public readonly struct SessionId : IEquatable<SessionId>
    {
        public static readonly SessionId None = default;

        public SessionId(Guid value)
        {
            if (value == Guid.Empty)
            {
                throw new ArgumentException("SessionId must not be empty.", nameof(value));
            }

            Value = value;
        }

        public Guid Value { get; }

        public bool IsValid => Value != Guid.Empty;

        public bool Equals(SessionId other) => Value.Equals(other.Value);

        public override bool Equals(object obj) => obj is SessionId other && Equals(other);

        public override int GetHashCode() => Value.GetHashCode();

        public override string ToString() => IsValid ? $"Session#{Value:N}" : "Session#None";

        public static bool operator ==(SessionId left, SessionId right) => left.Equals(right);

        public static bool operator !=(SessionId left, SessionId right) => !left.Equals(right);
    }
}
