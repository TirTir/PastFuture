using PastFuture.Domain.Abilities;
using PastFuture.Domain.Items;

namespace PastFuture.Application.Abilities
{
    /// <summary>
    /// AB_009 연필꽂이 염력 / Telekinesis (GDD 5.1; Handover 16-9 "대표 첫 구현 능력"; ADR-583). The limits are provisional
    /// values approved on 2026-12-05 for the first implementation; the GDD names the limits (무게, 거리, 동시 조작 수) but
    /// gives no numbers. Cost, cooldown and duration are not used (undecided, Handover 3절 P2).
    /// </summary>
    public static class TelekinesisAbility
    {
        /// <summary>The content ID (GDD 5.1). Same as in <see cref="Content.MainScenarioContent"/>.</summary>
        public static readonly AbilityId Id = new AbilityId("AB_009");

        /// <summary>Provisional range in metres: farther than the 2 m reach, a little more than the 6 m test room.</summary>
        public const float DefaultRange = 8f;

        /// <summary>Provisional mass limit: 5 kg (the test room's cup is 0.3 kg, its box 1.5 kg).</summary>
        public static readonly ItemMass DefaultMaxMass = new ItemMass(5000);

        /// <summary>Provisional: one target at a time.</summary>
        public const int DefaultMaxTargets = 1;

        /// <summary>The occurrence key of AB_009's initial effect; one per loop (ADR-584).</summary>
        public const string InitialEffectOccurrence = "Ability.InitialEffect/AB_009";
    }
}
