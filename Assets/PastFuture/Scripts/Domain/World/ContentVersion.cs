using System;

namespace PastFuture.Domain.World
{
    /// <summary>
    /// Which content a world was built from (Handover 16-2 Metadata.ContentVersion, 16-15 SessionDefinition
    /// ScenarioId/Version; ADR-581). Recorded on the world so that saves (M2 step 7) can tell which definitions they
    /// belong to. <see cref="None"/> marks worlds that were not built from a definition (unit-test worlds).
    /// </summary>
    public readonly struct ContentVersion : IEquatable<ContentVersion>
    {
        public static readonly ContentVersion None = default;

        public ContentVersion(string scenarioId, int version)
        {
            if (string.IsNullOrEmpty(scenarioId))
            {
                throw new ArgumentException("Scenario id must not be empty.", nameof(scenarioId));
            }

            if (version <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(version), version, "Content version must be positive.");
            }

            ScenarioId = scenarioId;
            Version = version;
        }

        public string ScenarioId { get; }

        public int Version { get; }

        public bool IsValid => !string.IsNullOrEmpty(ScenarioId);

        public bool Equals(ContentVersion other) => string.Equals(ScenarioId, other.ScenarioId, StringComparison.Ordinal) && Version == other.Version;

        public override bool Equals(object obj) => obj is ContentVersion other && Equals(other);

        public override int GetHashCode() => ((ScenarioId == null ? 0 : StringComparer.Ordinal.GetHashCode(ScenarioId)) * 397) ^ Version;

        public override string ToString() => IsValid ? $"{ScenarioId}@{Version}" : "Content#None";

        public static bool operator ==(ContentVersion left, ContentVersion right) => left.Equals(right);

        public static bool operator !=(ContentVersion left, ContentVersion right) => !left.Equals(right);
    }
}
