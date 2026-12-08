using PastFuture.Application.Abilities;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Appointments;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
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
    /// M3 step 6 play-scene fixture (ADR-598): the causal chain of <see cref="CausalChainTestContent"/> (pot → injury →
    /// care → appointment → handoff) with a release late enough for a person to step in. Only the release time and the
    /// sender's first walk differ; entity ids, care, appointment and the other values are those of the step 5 fixture.
    /// The play scene runs it at a game clock scale of 1 (Bootstrap). Provisional test values: no formal NPC/EVT/evidence
    /// id, hospital or default scene.
    /// </summary>
    public static class CausalChainPlayContent
    {
        public const string AppointmentId = CausalChainTestContent.AppointmentId;
        public static readonly ContentVersion Version = new ContentVersion("PastFuture.Test.CausalChainPlay", 1);
        public static readonly EntityId Player = CausalChainTestContent.Player;
        public static readonly EntityId Sender = CausalChainTestContent.Sender;
        public static readonly EntityId Recipient = CausalChainTestContent.Recipient;
        public static readonly EntityId Pot = CausalChainTestContent.Pot;

        /// <summary>07:00:30: thirty seconds at clock scale 1 to find the pot and reach it with telekinesis.</summary>
        public static readonly GameTime ReleaseAt = new GameTime(30000);

        /// <summary>The sender walks 0.1 m under the pot from 07:00:01 and arrives at 07:00:41, after the release.</summary>
        public static readonly GameDuration SenderWalk = new GameDuration(40000);

        public static readonly WorldPosition PotStart = new WorldPosition(0, 5, 0);

        public static SessionDefinition CreateSession() =>
            new SessionDefinition(Version,
                new LoopDefinition("Loop.Test.CausalChainPlay", Player, AbilitySelectionPolicy.PreselectedTestOnly,
                    new[] { new AbilityDefinition(TelekinesisAbility.Id, CausalChainTestContent.SelectionItem, "Test Pencil Holder", "Telekinesis") }, null,
                    new[] { Sender, Recipient },
                    new[]
                    {
                        new NpcRoutineDefinition("Test.ChainPlay.Sender", Sender, new WorldPosition(0, 0, 0), new[]
                        {
                            new NpcRoutineStep("Test.Walk", new GameTime(1000), new WorldPosition(0.1f, 0, 0), SenderWalk, new GameDuration(1000)),
                            new NpcRoutineStep("Test.Meet", new GameTime(60000), CausalChainTestContent.Meeting, new GameDuration(30000), new GameDuration(10000)),
                        }),
                        new NpcRoutineDefinition("Test.ChainPlay.Recipient", Recipient, new WorldPosition(4, 0, 0), new[]
                        {
                            new NpcRoutineStep("Test.Meet", new GameTime(1000), new WorldPosition(10, 0, 1), new GameDuration(30000), new GameDuration(10000)),
                        }),
                    },
                    new[]
                    {
                        new FallingHazardDefinition(Pot, ReleaseAt, new HazardBodyState(PotStart, BodyRotation.Identity,
                            new WorldPosition(0, 0, 0), new WorldPosition(0, 0, 0)), new ItemMass(4000), 3f),
                    },
                    new[]
                    {
                        new CareProfile(Sender, CausalChainTestContent.Hospital, CausalChainTestContent.Wait, CausalChainTestContent.Transport,
                            CausalChainTestContent.Treatment, CausalChainTestContent.ReturnTravel),
                    },
                    new[]
                    {
                        new AppointmentDefinition(AppointmentId, Sender, Recipient, CausalChainTestContent.Meeting, CausalChainTestContent.OpensAt,
                            CausalChainTestContent.DefaultClosesAt, 2f, CausalChainTestContent.Information, CausalChainTestContent.DeliveryDelay),
                    }));
    }
}
