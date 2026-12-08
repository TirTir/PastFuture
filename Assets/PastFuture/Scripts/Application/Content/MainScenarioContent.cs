using System;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.World;

namespace PastFuture.Application.Content
{
    /// <summary>
    /// Code-defined content of the main scenario so far (ADR-581, ADR-582), until the content pipeline
    /// (ScriptableObject → Content Compiler, Handover 16-17) exists. Builds new immutable definitions on each call; holds
    /// no state.
    /// <para>
    /// Fixed EntityIds (ContentFixed range, 2026-12-05 user decision): the protagonist is 1, the start-room objects of
    /// AB_001~009 are 101~109. Ability IDs, objects and names are GDD 5.1; the bed is not a choice. NPC_002~016 are 2~16
    /// (2026-12-08 user decision, ADR-599, <see cref="MainScenarioCast"/>); they are reserved, not yet actors of this loop.
    /// Initial events: none yet (EVT_001 is the lifecycle; EVT_002~010 are unauthored source rows in
    /// <see cref="MainScenarioEvents"/>, not scheduled, see <see cref="ScheduledEventDefinition"/>).
    /// </para>
    /// </summary>
    public static class MainScenarioContent
    {
        public const string ScenarioId = "PastFuture.Main";
        public const string LoopDefinitionId = "Loop.Main";

        public static readonly ContentVersion Version = new ContentVersion(ScenarioId, 1);

        public static readonly EntityId Protagonist = new EntityId(1);

        public static SessionDefinition CreateSessionDefinition() =>
            new SessionDefinition(
                Version,
                new LoopDefinition(LoopDefinitionId, Protagonist, AbilitySelectionPolicy.ChooseOne, CreateAbilities(), Array.Empty<ScheduledEventDefinition>()));

        /// <summary>GDD 5.1 AB_001~009 in ID order.</summary>
        public static AbilityDefinition[] CreateAbilities() => new[]
        {
            Ability("AB_001", 101, "시계", "시간 조작"),
            Ability("AB_002", 102, "안경", "투시"),
            Ability("AB_003", 103, "거울", "과거 관찰"),
            Ability("AB_004", 104, "책", "기억 탐색"),
            Ability("AB_005", 105, "모니터", "전자기기 제어"),
            Ability("AB_006", 106, "커튼", "투명화"),
            Ability("AB_007", 107, "종이", "미래 예지"),
            Ability("AB_008", 108, "선풍기", "바람 조작"),
            Ability("AB_009", 109, "연필꽂이", "염력"),
        };

        private static AbilityDefinition Ability(string id, long item, string itemName, string abilityName) =>
            new AbilityDefinition(new AbilityId(id), new EntityId(item), itemName, abilityName);
    }
}
