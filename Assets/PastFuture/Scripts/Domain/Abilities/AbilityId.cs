using System;

namespace PastFuture.Domain.Abilities
{
    /// <summary>
    /// Content ID of an ability (GDD 5.1 AB_001~009, Handover 16-9 AbilityId; ADR-582). Compared ordinally.
    /// The IDs themselves are content and never changed (Handover 1절).
    /// </summary>
    public readonly struct AbilityId : IEquatable<AbilityId>, IComparable<AbilityId>
    {
        public static readonly AbilityId None = default;

        public AbilityId(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                throw new ArgumentException("Ability id must not be empty.", nameof(value));
            }

            Value = value;
        }

        public string Value { get; }

        public bool IsValid => !string.IsNullOrEmpty(Value);

        public bool Equals(AbilityId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);

        public override bool Equals(object obj) => obj is AbilityId other && Equals(other);

        public override int GetHashCode() => Value == null ? 0 : StringComparer.Ordinal.GetHashCode(Value);

        public int CompareTo(AbilityId other) => string.CompareOrdinal(Value, other.Value);

        public override string ToString() => IsValid ? Value : "Ability#None";

        public static bool operator ==(AbilityId left, AbilityId right) => left.Equals(right);

        public static bool operator !=(AbilityId left, AbilityId right) => !left.Equals(right);
    }
}
