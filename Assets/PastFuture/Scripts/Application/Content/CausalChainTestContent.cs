using PastFuture.Application.Abilities;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Appointments;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Medical;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Physics;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Application.Content
{
    /// <summary>
    /// M3 step 5 fixture (ADR-597), explicitly selected by tests: the falling pot can injure the sender on its way, care
    /// delays the sender's routine, and an authored appointment decides whether one test claim is handed over. All
    /// durations are provisional fixture values; no formal NPC/EVT/evidence id, hospital or default scene is defined.
    /// </summary>
    public static class CausalChainTestContent
    {
        public const string AppointmentId = "Test.Appointment.Handoff";
        public static readonly EntityId Player = FallingPotTestContent.Player;
        public static readonly EntityId Sender = FallingPotTestContent.Npc;
        public static readonly EntityId Recipient = FallingPotTestContent.OtherNpc;
        public static readonly EntityId Pot = FallingPotTestContent.Pot;
        public static readonly EntityId SelectionItem = new EntityId(900109);
        public static readonly WorldPosition Hospital = new WorldPosition(50, 0, 0);
        public static readonly WorldPosition Meeting = new WorldPosition(10, 0, 0);
        public static readonly GameTime OpensAt = new GameTime(100000);
        public static readonly GameTime DefaultClosesAt = new GameTime(240000);
        public static readonly GameDuration Wait = new GameDuration(10000);
        public static readonly GameDuration Transport = new GameDuration(60000);
        public static readonly GameDuration Treatment = new GameDuration(120000);
        public static readonly GameDuration ReturnTravel = new GameDuration(60000);
        public static readonly GameDuration DeliveryDelay = new GameDuration(1000);

        /// <summary>The sender's own arrival at its first stop: a claim it knows only by actually arriving there.</summary>
        public static KnowledgeKey Information => ClaimOperations.ArrivalKey(Sender, 0);

        public static SessionDefinition CreateSession(GameTime? closesAt = null, bool withCare = true) =>
            new SessionDefinition(new ContentVersion("PastFuture.Test.CausalChain", 1),
                new LoopDefinition("Loop.Test.CausalChain", Player, AbilitySelectionPolicy.PreselectedTestOnly,
                    new[] { new AbilityDefinition(TelekinesisAbility.Id, SelectionItem, "Test Pencil Holder", "Telekinesis") }, null,
                    new[] { Sender, Recipient },
                    new[]
                    {
                        new NpcRoutineDefinition("Test.Chain.Sender", Sender, new WorldPosition(0, 0, 0), new[]
                        {
                            new NpcRoutineStep("Test.Walk", new GameTime(1000), new WorldPosition(0.1f, 0, 0), new GameDuration(30000), new GameDuration(1000)),
                            new NpcRoutineStep("Test.Meet", new GameTime(60000), Meeting, new GameDuration(30000), new GameDuration(10000)),
                        }),
                        new NpcRoutineDefinition("Test.Chain.Recipient", Recipient, new WorldPosition(4, 0, 0), new[]
                        {
                            new NpcRoutineStep("Test.Meet", new GameTime(1000), new WorldPosition(10, 0, 1), new GameDuration(30000), new GameDuration(10000)),
                        }),
                    },
                    new[]
                    {
                        new FallingHazardDefinition(Pot, new GameTime(5000), new HazardBodyState(new WorldPosition(0, 5, 0), BodyRotation.Identity,
                            new WorldPosition(0, 0, 0), new WorldPosition(0, 0, 0)), new ItemMass(4000), 3f),
                    },
                    withCare ? new[] { new CareProfile(Sender, Hospital, Wait, Transport, Treatment, ReturnTravel) } : null,
                    new[]
                    {
                        new AppointmentDefinition(AppointmentId, Sender, Recipient, Meeting, OpensAt, closesAt ?? DefaultClosesAt, 2f,
                            Information, DeliveryDelay),
                    }));
    }
}
