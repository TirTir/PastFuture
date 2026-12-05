using System;
using PastFuture.Application.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Scheduling;

namespace PastFuture.Application.Loops
{
    /// <summary>The protagonist's confirmed voluntary restart (GDD 6.2, ADR-585). The confirmation itself is presentation.</summary>
    public sealed class RestartLoopCommand : ICommandPayload, IEquatable<RestartLoopCommand>
    {
        public const string TypeName = "Loop.Restart";

        public string CommandType => TypeName;

        public bool Equals(RestartLoopCommand other) => other != null;

        public override bool Equals(object obj) => Equals(obj as RestartLoopCommand);

        public override int GetHashCode() => TypeName.GetHashCode();

        public override string ToString() => TypeName;
    }

    /// <summary>
    /// Development only (ADR-585): confirms the death of <see cref="Target"/> with <see cref="CauseKey"/>. Accepted only
    /// from <see cref="CommandSource.Debug"/>. Stands in for real causes of death until health and accidents exist (M3).
    /// </summary>
    public sealed class DebugDeathCommand : ICommandPayload, IEquatable<DebugDeathCommand>
    {
        public const string TypeName = "Debug.Death";

        /// <summary>The cause key recorded for a debug death.</summary>
        public const string DefaultCauseKey = "Debug.Death";

        public DebugDeathCommand(EntityId target, string causeKey = DefaultCauseKey)
        {
            if (string.IsNullOrEmpty(causeKey))
            {
                throw new ArgumentException("A death needs a cause key.", nameof(causeKey));
            }

            Target = target;
            CauseKey = causeKey;
        }

        public string CommandType => TypeName;

        public EntityId Target { get; }

        public string CauseKey { get; }

        public bool Equals(DebugDeathCommand other) => other != null && Target == other.Target && string.Equals(CauseKey, other.CauseKey, StringComparison.Ordinal);

        public override bool Equals(object obj) => Equals(obj as DebugDeathCommand);

        public override int GetHashCode() => (Target.GetHashCode() * 397) ^ StringComparer.Ordinal.GetHashCode(CauseKey);

        public override string ToString() => $"{TypeName} {Target} ({CauseKey})";
    }

    /// <summary>
    /// Payload of the test-only fatal accident (<see cref="TestFatalAccident.EventType"/>, ADR-585): who dies when it comes
    /// due. Not the scheduled accident of the main scenario (Day 2 19:00 is a conditional event, M3).
    /// </summary>
    public sealed class TestFatalAccidentPayload : IScheduledEventPayload
    {
        public TestFatalAccidentPayload(EntityId victim)
        {
            if (!victim.IsValid)
            {
                throw new ArgumentException("Victim must be valid.", nameof(victim));
            }

            Victim = victim;
        }

        public EntityId Victim { get; }

        public override string ToString() => $"victim {Victim}";
    }
}
