using System;
using PastFuture.Application.Abilities;
using PastFuture.Application.Content;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.World;

namespace PastFuture.Bootstrap
{
    /// <summary>
    /// What the running game starts with, chosen by the scene Play started in (ADR-598, ADR-601). Since M4 step 1 the
    /// Bootstrap scene and the start room start the main scenario (<see cref="MainScenarioContent"/>, the start-room
    /// choice); from Bootstrap the start room is loaded next. The other scenes keep test fixtures, which are not game
    /// content: the M1 test room offers no choice so it runs at once, AB_009 is preselected so it can use telekinesis
    /// (ADR-583, its initial effect does not run), and its protagonist is the test room's player entity.
    /// </summary>
    internal static class DevelopmentContent
    {
        /// <summary>The player entity of M1_TestRoom (M1TestSceneBuilder.PlayerEntityId, TestFixture range).</summary>
        internal static readonly EntityId TestRoomPlayer = new EntityId(900001);

        internal static readonly ContentVersion TestRoomVersion = new ContentVersion("PastFuture.Test.M1TestRoom", 3);

        /// <summary>Name of the M3 causal chain play scene (M3CausalChainSceneBuilder.ScenePath, ADR-598).</summary>
        internal const string CausalChainSceneName = "M3_CausalChain";

        /// <summary>Game clock scale of the causal chain play scene: real time, so a person can step in (ADR-598).</summary>
        internal const double CausalChainClockScale = 1.0;

        /// <summary>Name of the Bootstrap scene (Build 0, ADR-569).</summary>
        internal const string BootstrapSceneName = "Bootstrap";

        /// <summary>Name of the start room scene (StartRoomSceneBuilder.ScenePath, Build 1, ADR-601).</summary>
        internal const string StartRoomSceneName = "StartRoom";

        /// <summary>
        /// The definition the running game starts with when Play starts in <paramref name="sceneName"/>: Bootstrap and the
        /// start room the main scenario at the default clock scale (ADR-601; from Bootstrap the start room is loaded
        /// next), the M3 causal chain scene its own fixture (ADR-598), every other scene (M1_TestRoom, test runner
        /// scenes) the M1 test room as before.
        /// </summary>
        internal static DevelopmentStartup StartupFor(string sceneName)
        {
            switch (sceneName)
            {
                case BootstrapSceneName:
                    return new DevelopmentStartup("Main", MainScenarioContent.CreateSessionDefinition(), null, StartRoomSceneName);
                case StartRoomSceneName:
                case "ResidentialLane":
                case "HarborTest":
                case "PersistentGameplay":
                    return new DevelopmentStartup("Main", MainScenarioContent.CreateSessionDefinition(), null);
                case CausalChainSceneName:
                    return new DevelopmentStartup(CausalChainSceneName, CausalChainPlayContent.CreateSession(), CausalChainClockScale);
                default:
                    return TestRoomStartup();
            }
        }

        /// <summary>The M1 test room fixture (AB_009 preselected, protagonist 900001).</summary>
        internal static DevelopmentStartup TestRoomStartup() => new DevelopmentStartup("M1TestRoom", CreateTestRoomSession(), null);

        internal static SessionDefinition CreateTestRoomSession() =>
            new SessionDefinition(
                TestRoomVersion,
                new LoopDefinition(
                    "Loop.Test.M1TestRoom",
                    TestRoomPlayer,
                    AbilitySelectionPolicy.PreselectedTestOnly,
                    new[] { Telekinesis() },
                    Array.Empty<ScheduledEventDefinition>(),playerStart:PlayerPose.At(new WorldPosition(0,0.05f,-1.5f))));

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
        internal DevelopmentStartup(string name, SessionDefinition definition, double? clockScale, string firstScene = null)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Definition = definition ?? throw new ArgumentNullException(nameof(definition));
            ClockScale = clockScale;
            FirstScene = string.IsNullOrEmpty(firstScene) ? null : firstScene;
        }

        /// <summary>
        /// The gameplay scene the GameBootstrapper loads after creating the root (ADR-601: the start room from Bootstrap),
        /// or null to stay in the scene Play started in.
        /// </summary>
        internal string FirstScene { get; }

        internal string Name { get; }

        internal SessionDefinition Definition { get; }

        internal double? ClockScale { get; }
    }
}
