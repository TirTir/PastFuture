using System;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Health;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Loops
{
    /// <summary>Why a loop ends (Handover 16-15 LoopTerminationReason). Values are stable (saved later).</summary>
    public enum LoopTerminationReason
    {
        /// <summary>The protagonist actually died (Handover 1절 "사망 ... 새 회차").</summary>
        PlayerDeath = 1,

        /// <summary>The player confirmed a restart (GDD 6.2 자발적인 재시작).</summary>
        VoluntaryRestart = 2,

        // PermanentDeparture (16-15 후보) is undecided and not defined.
    }

    /// <summary>
    /// The loop's requested termination (Handover 16-15 TerminationContext, ADR-585 subset): reason, effective time, what
    /// caused it, the death when the reason is a death, and a voluntary restart that the death superseded at the same
    /// instant. Final revision and sequence are recorded by the archive when the loop is finalized. Immutable.
    /// </summary>
    public sealed class TerminationContext
    {
        public TerminationContext(
            LoopTerminationReason reason,
            GameTime effectiveTime,
            CauseRef cause,
            DeathRecord death = null,
            CauseRef? supersededRestart = null)
        {
            if (!Enum.IsDefined(typeof(LoopTerminationReason), reason))
            {
                throw new ArgumentOutOfRangeException(nameof(reason), reason, "Unknown termination reason.");
            }

            if ((reason == LoopTerminationReason.PlayerDeath) != (death != null))
            {
                throw new ArgumentException("A death record goes with PlayerDeath and only with it.", nameof(death));
            }

            Reason = reason;
            EffectiveTime = effectiveTime;
            Cause = cause;
            Death = death;
            SupersededRestart = supersededRestart;
        }

        public LoopTerminationReason Reason { get; }

        /// <summary>The instant the loop ended. The world does not go on past it (16-15 "사망 이후 미래 시간으로 진행하지 않음").</summary>
        public GameTime EffectiveTime { get; }

        /// <summary>The restart Command, or the cause of the death.</summary>
        public CauseRef Cause { get; }

        /// <summary>The protagonist's death; null for a voluntary restart.</summary>
        public DeathRecord Death { get; }

        /// <summary>A restart requested at the same instant before the death, which the death took precedence over.</summary>
        public CauseRef? SupersededRestart { get; }

        public override string ToString() => $"{Reason} @{EffectiveTime} ({Cause})";
    }
}
