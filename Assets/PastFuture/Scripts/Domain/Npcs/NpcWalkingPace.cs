using System;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Npcs
{
    /// <summary>
    /// How fast NPCs of a definition walk (ADR-630): real metres per second under a clock running <see cref="ClockScale"/>
    /// game seconds per real second, so an NPC seen walking moves at a human pace. <see cref="MetresPerSecond"/> is the pace
    /// generated routines use; <see cref="MaximumMetresPerSecond"/> is the fastest any authored walk may be (routines written
    /// before the pace walk faster than it). All are content values; Domain does not read the session's clock or the
    /// player's movement settings. Provisional (16-11~13 not available).
    /// </summary>
    public sealed class NpcWalkingPace
    {
        public NpcWalkingPace(double metresPerSecond, double clockScale, double maximumMetresPerSecond)
        {
            if (!(metresPerSecond > 0) || double.IsInfinity(metresPerSecond)) throw new ArgumentOutOfRangeException(nameof(metresPerSecond));
            if (!(clockScale > 0) || double.IsInfinity(clockScale)) throw new ArgumentOutOfRangeException(nameof(clockScale));
            if (!(maximumMetresPerSecond >= metresPerSecond) || double.IsInfinity(maximumMetresPerSecond)) throw new ArgumentOutOfRangeException(nameof(maximumMetresPerSecond));
            MetresPerSecond = metresPerSecond;
            ClockScale = clockScale;
            MaximumMetresPerSecond = maximumMetresPerSecond;
        }

        public double MetresPerSecond { get; }
        public double ClockScale { get; }
        public double MaximumMetresPerSecond { get; }

        /// <summary>Game time to walk <paramref name="route"/> at <see cref="MetresPerSecond"/>.</summary>
        public GameDuration Walking(WalkingRoute route) => (route ?? throw new ArgumentNullException(nameof(route))).EstimateGameDuration(MetresPerSecond, ClockScale);

        /// <summary>The least game time any NPC walk of <paramref name="route"/> may take (at <see cref="MaximumMetresPerSecond"/>).</summary>
        public GameDuration Shortest(WalkingRoute route) => (route ?? throw new ArgumentNullException(nameof(route))).EstimateGameDuration(MaximumMetresPerSecond, ClockScale);

        /// <summary><see cref="Walking"/> rounded up to whole game minutes: what a generated routine gives a walk.</summary>
        public GameDuration WholeMinutes(WalkingRoute route)
        {
            const long minute = 60L * GameTime.MillisecondsPerSecond;
            var ms = Walking(route).Milliseconds;
            return new GameDuration(Math.Max(minute, (ms + minute - 1) / minute * minute));
        }
    }
}
