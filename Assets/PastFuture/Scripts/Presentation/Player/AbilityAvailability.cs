using PastFuture.Application.Abilities;
using PastFuture.Domain.Abilities;

namespace PastFuture.Presentation.Player
{
    /// <summary>
    /// Which offered abilities the start room lets the player choose in this build (M4 step 1, ADR-601). Handover 3.1:
    /// unfinished abilities are not shown as finished. AB_001 (ADR-613), AB_002 (ADR-614), AB_003 (ADR-616), AB_004 (ADR-615), AB_005 (ADR-618), AB_006 (ADR-617), AB_007 (ADR-610), AB_008 (ADR-612), AB_009 (ADR-583) have working activations, so since ADR-618 all nine
    /// are playable. An ability missing here is shown as not implemented and its choice is not submitted. This is a presentation gate only: the Domain still offers
    /// all nine (GDD 5.1) and its selection rules are unchanged. Add an ability here when its activation exists.
    /// </summary>
    public static class AbilityAvailability
    {
        public static bool IsPlayable(AbilityId ability) => ability == TelekinesisAbility.Id || ability == TimeControlAbility.Id || ability == XRayAbility.Id || ability == RetrocognitionAbility.Id || ability == MemoryReadingAbility.Id || ability == TechnokinesisAbility.Id || ability == InvisibilityAbility.Id || ability == PrecognitionService.Id || ability == AerokinesisAbility.Id;
    }
}
