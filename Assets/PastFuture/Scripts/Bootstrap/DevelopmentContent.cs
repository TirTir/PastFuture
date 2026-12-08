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

        /// <summary>Name of the M3 causal chain play scene (M3CausalChainSceneBuilder.ScenePath, ADR-598).</summary>
        internal const string CausalChainSceneName = "M3_CausalChain";

        /// <summary>Game clock scale of the causal chain play scene: real time, so a person can step in (ADR-598).</summary>
        internal const double CausalChainClockScale = 1.0;

        /// <summary>
        /// The definition the running game starts with when Play starts in <paramref name="sceneName"/> (ADR-598): the M3
        /// causal chain scene gets its own fixture, every other scene (Bootstrap, M1_TestRoom, test runner scenes) the
        /// M1 test room as before.
        /// </summary>
        internal static DevelopmentStartup StartupFor(string sceneName) =>
            sceneName == CausalChainSceneName
                ? new DevelopmentStartup(CausalChainSceneName, CausalChainPlayContent.CreateSession(), CausalChainClockScale)
                : new DevelopmentStartup("M1TestRoom", CreateTestRoomSession(), null);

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

    /// <summary>
    /// What the composition root starts with (ADR-598): the session definition and, for a play scene that needs it, the
    /// game clock scale each new loop starts at. A loaded loop keeps its saved scale. Null keeps the clock default.
    /// </summary>
    internal sealed class DevelopmentStartup
    {
        internal DevelopmentStartup(string name, SessionDefinition definition, double? clockScale)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Definition = definition ?? throw new ArgumentNullException(nameof(definition));
            ClockScale = clockScale;
        }

        internal string Name { get; }

        internal SessionDefinition Definition { get; }

        internal double? ClockScale { get; }
    }
}
