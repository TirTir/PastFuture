using System;
using PastFuture.Domain.Physics;

namespace PastFuture.Application.Abilities
{
    /// <summary>
    /// AB_009's initial effect (GDD 5.2 "염력의 주변 물체 이동", 13.4 "염력은 책상 물품"; ADR-584): right after the choice, the
    /// chosen pencil holder itself gives a short telekinetic lift. The effect is a real physical event: the Domain approves
    /// a one-time <see cref="PhysicalEffectKind.TelekineticLift"/> on the selection object, the physics adapter carries it
    /// out, and where the object lands comes back as an observation. Other desk items join when the start room's content
    /// defines them (no new content IDs before that, 2026-12-05 user decision).
    /// </summary>
    public sealed class TelekinesisInitialEffect : IInitialAbilityEffectHandler
    {
        public void Plan(InitialAbilityEffectContext context)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            context.Change.Add(PhysicalEffectOperations.Request(
                PhysicalEffectKind.TelekineticLift,
                context.Ability.SelectionItem,
                TelekinesisAbility.InitialEffectOccurrence));
        }
    }
}
