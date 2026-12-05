using System;

namespace PastFuture.Domain.Knowledge
{
    /// <summary>
    /// What a piece of knowledge is about (ADR-586). Stands for the claim/information refs of Handover 16-7 and 16-15
    /// until propositions and claims exist (M3): an opaque, ordinal string. Test content uses the <c>Test.</c> prefix.
    /// </summary>
    public readonly struct KnowledgeKey : IEquatable<KnowledgeKey>, IComparable<KnowledgeKey>
    {
        public KnowledgeKey(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                throw new ArgumentException("Knowledge key must not be empty.", nameof(value));
            }

            Value = value;
        }

        public string Value { get; }

        public bool IsValid => !string.IsNullOrEmpty(Value);

        public bool Equals(KnowledgeKey other) => string.Equals(Value, other.Value, StringComparison.Ordinal);

        public override bool Equals(object obj) => obj is KnowledgeKey other && Equals(other);

        public override int GetHashCode() => Value == null ? 0 : StringComparer.Ordinal.GetHashCode(Value);

        public int CompareTo(KnowledgeKey other) => string.CompareOrdinal(Value, other.Value);

        public override string ToString() => Value ?? "Knowledge#None";

        public static bool operator ==(KnowledgeKey left, KnowledgeKey right) => left.Equals(right);

        public static bool operator !=(KnowledgeKey left, KnowledgeKey right) => !left.Equals(right);
    }
}
