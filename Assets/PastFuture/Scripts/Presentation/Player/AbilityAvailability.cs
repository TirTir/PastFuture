using PastFuture.Application.Abilities;
using PastFuture.Domain.Abilities;

namespace PastFuture.Presentation.Player
{
    /// <summary>
    /// Which offered abilities the start room lets the player choose in this build (M4 step 1, ADR-601). Handover 3.1:
    /// the other eight are not shown as finished. Only AB_009 has a working activation (ADR-583); the rest are shown
    /// as not implemented and their choice is not submitted. This is a presentation gate only: the Domain still offers
    /// all nine (GDD 5.1) and its selection rules are unchanged. Add an ability here when its activation exists.
    /// </summary>
    public static class AbilityAvailability
    {
        public static bool IsPlayable(AbilityId ability) => ability == TelekinesisAbility.Id;
    }
}
