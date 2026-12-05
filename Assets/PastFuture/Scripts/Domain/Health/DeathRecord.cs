using System;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Health
{
    /// <summary>
    /// A confirmed death (Handover 16-8 "사망은 Health가 확정하고 Loop lifecycle이 처리", 16-15 DeathCauseRefs; ADR-585):
    /// who, when, a cause key and what caused it. Immutable. Cause keys name the actual cause: test and debug causes use
    /// the <c>Test.</c> and <c>Debug.</c> prefixes; content causes come with the systems that produce them (M3).
    /// </summary>
    public sealed class DeathRecord
    {
        public DeathRecord(EntityId actor, GameTime time, string causeKey, CauseRef cause)
        {
            if (!actor.IsValid)
            {
                throw new ArgumentException("Actor must be valid.", nameof(actor));
            }

            if (string.IsNullOrEmpty(causeKey))
            {
                throw new ArgumentException("A death needs a cause key.", nameof(causeKey));
            }

            Actor = actor;
            Time = time;
            CauseKey = causeKey;
            Cause = cause;
        }

        public EntityId Actor { get; }

        public GameTime Time { get; }

        /// <summary>The actual cause, e.g. <c>Test.FatalAccident</c> or <c>Debug.Death</c>.</summary>
        public string CauseKey { get; }

        /// <summary>The Command or scheduled event whose change confirmed the death.</summary>
        public CauseRef Cause { get; }

        public override string ToString() => $"Death {Actor} @{Time} ({CauseKey}, {Cause})";
    }
}
