using System;
using PastFuture.Application.Abilities;
using PastFuture.Application.Content;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.World;

namespace PastFuture.Bootstrap
{
    /// <summary>
    /// Test-fixture definitions the running game starts with until a start-room scene exists (ADR-581, 2026-12-05 user
    /// decision). Not game content: the loop offers no ability choice so the M1 test room runs at once, AB_009 is
    /// preselected so the test room can use telekinesis (ADR-583, its initial effect does not run), and the protagonist is
    /// the test room's player entity. The main scenario's definitions are
    /// <see cref="Application.Content.MainScenarioContent"/>.
    /// </summary>
    internal static class DevelopmentContent
    {
        /// <summary>The player entity of M1_TestRoom (M1TestSceneBuilder.PlayerEntityId, TestFixture range).</summary>
        internal static readonly EntityId TestRoomPlayer = new EntityId(900001);

        internal static readonly ContentVersion TestRoomVersion = new ContentVersion("PastFuture.Test.M1TestRoom", 2);

        internal static SessionDefinition CreateTestRoomSession() =>
            new SessionDefinition(
                TestRoomVersion,
                new LoopDefinition(
                    "Loop.Test.M1TestRoom",
                    TestRoomPlayer,
                    AbilitySelectionPolicy.PreselectedTestOnly,
                    new[] { Telekinesis() },
                    Array.Empty<ScheduledEventDefinition>()));

        private static AbilityDefinition Telekinesis()
        {
            foreach (var ability in MainScenarioContent.CreateAbilities())
            {
                if (ability.Id == TelekinesisAbility.Id)
                {
                    return ability;
                }
            }

            throw new InvalidOperationException("The main scenario does not define AB_009.");
        }
    }
}
