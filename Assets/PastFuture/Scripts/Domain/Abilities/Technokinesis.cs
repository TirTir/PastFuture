using PastFuture.Domain.Time;

namespace PastFuture.Domain.Abilities
{
    /// <summary>
    /// AB_005: using one electronic device without touching it (ADR-618). It does only what the device itself can do now:
    /// a device without power does nothing, and a camera has only what it really recorded. Numbers are provisional.
    /// </summary>
    public static class TechnokinesisAbility
    {
        public static readonly AbilityId Id = new AbilityId("AB_005");

        /// <summary>Horizontal metres between the protagonist and the device.</summary>
        public const float Range = 8f;

        /// <summary>Game time the chosen monitor makes the room light flicker: 2 real seconds at 20×.</summary>
        public const long FlickerMilliseconds = 40_000;

        /// <summary>Game time of each dark or lit part. One flash per real second at 20×, well below what is unsafe to look at.</summary>
        public const long FlickerPartMilliseconds = 10_000;

        public static bool IsFlickering(GameTime startedAt, GameTime now) =>
            now >= startedAt && now.Milliseconds - startedAt.Milliseconds < FlickerMilliseconds;

        /// <summary>True in the dark parts of the flicker. It starts dark and ends lit.</summary>
        public static bool IsDark(GameTime startedAt, GameTime now) =>
            IsFlickering(startedAt, now) && (now.Milliseconds - startedAt.Milliseconds) / FlickerPartMilliseconds % 2 == 0;
    }
}
