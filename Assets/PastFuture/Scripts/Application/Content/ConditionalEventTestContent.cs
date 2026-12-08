using PastFuture.Application.Abilities;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Medical;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Physics;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Application.Content
{
    /// <summary>
    /// M3 step 7 fixture (ADR-599), explicitly selected by tests: the falling pot and care of the causal chain fixture
    /// (ADR-597) without its appointment, plus one condition-gated test event "Test.Meeting" at the meeting point. Both
    /// NPCs must be capable and within 2 m when it comes due; a death of either cancels it; it may wait inside its window.
    /// Its only effect is the causal fact that it was held (<see cref="EventConditionPolicy.TestTraceOnlyEffect"/>). All
    /// values are provisional fixture values; no formal NPC/EVT/location is defined.
    /// </summary>
    public static class ConditionalEventTestContent
    {
        public const string MeetingType = "Test.Meeting";
        public static readonly EntityId Player = CausalChainTestContent.Player;
        public static readonly EntityId Host = CausalChainTestContent.Sender;
        public static readonly EntityId Guest = CausalChainTestContent.Recipient;
        public static readonly EntityId Pot = CausalChainTestContent.Pot;
        public static readonly WorldPosition Meeting = CausalChainTestContent.Meeting;
        public static readonly GameTime MeetingAt = CausalChainTestContent.OpensAt;
        public static readonly GameDuration LongWindow = GameDuration.FromMinutes(10);
        public static readonly GameDuration ShortWindow = GameDuration.FromSeconds(60);
        public static readonly GameDuration Retry = GameDuration.FromSeconds(10);
        public const float Radius = 2f;

        public static EventConditionPolicy Policy(GameDuration window) =>
            new EventConditionPolicy(
                new[] { new EventParticipant("host", Host), new EventParticipant("guest", Guest) },
                new[]
                {
                    EventConditionDefinition.Capable("host.capable", "host"),
                    EventConditionDefinition.Capable("guest.capable", "guest"),
                    EventConditionDefinition.Within("host.at", "host", Meeting, Radius),
                    EventConditionDefinition.Within("guest.at", "guest", Meeting, Radius),
                },
                new[]
                {
                    EventConditionDefinition.Dead("host.dead", "host"),
                    EventConditionDefinition.Dead("guest.dead", "guest"),
                },
                window,
                Retry,
                testTraceOnlyEffect: true);

        public static SessionDefinition CreateSession(GameDuration? window = null, bool withCare = true) =>
            new SessionDefinition(new ContentVersion("PastFuture.Test.ConditionalEvent", 1),
                new LoopDefinition("Loop.Test.ConditionalEvent", Player, AbilitySelectionPolicy.PreselectedTestOnly,
                    new[] { new AbilityDefinition(TelekinesisAbility.Id, CausalChainTestContent.SelectionItem, "Test Pencil Holder", "Telekinesis") },
                    new[] { new ScheduledEventDefinition(MeetingType, MeetingAt, conditions: Policy(window ?? LongWindow)) },
                    new[] { Host, Guest },
                    new[]
                    {
                        new NpcRoutineDefinition("Test.Chain.Sender", Host, new WorldPosition(0, 0, 0), new[]
                        {
                            new NpcRoutineStep("Test.Walk", new GameTime(1000), new WorldPosition(0.1f, 0, 0), new GameDuration(30000), new GameDuration(1000)),
                            new NpcRoutineStep("Test.Meet", new GameTime(60000), Meeting, new GameDuration(30000), new GameDuration(10000)),
                        }),
                        new NpcRoutineDefinition("Test.Chain.Recipient", Guest, new WorldPosition(4, 0, 0), new[]
                        {
                            new NpcRoutineStep("Test.Meet", new GameTime(1000), new WorldPosition(10, 0, 1), new GameDuration(30000), new GameDuration(10000)),
                        }),
                    },
                    new[]
                    {
                        new FallingHazardDefinition(Pot, new GameTime(5000), new HazardBodyState(new WorldPosition(0, 5, 0), BodyRotation.Identity,
                            new WorldPosition(0, 0, 0), new WorldPosition(0, 0, 0)), new ItemMass(4000), 3f),
                    },
                    withCare
                        ? new[] { new CareProfile(Host, CausalChainTestContent.Hospital, CausalChainTestContent.Wait, CausalChainTestContent.Transport,
                            CausalChainTestContent.Treatment, CausalChainTestContent.ReturnTravel) }
                        : null));
    }
}
