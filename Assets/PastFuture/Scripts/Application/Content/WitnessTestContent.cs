using System.Collections.Generic;
using PastFuture.Application.Abilities;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Appointments;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Medical;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Perception;
using PastFuture.Domain.Physics;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Application.Content
{
    /// <summary>Where the bystander stands relative to the walls of <see cref="WitnessTestContent"/> (ADR-600).</summary>
    public enum WitnessLayout
    {
        /// <summary>The bystander sees the pot high in the air and the player next to it.</summary>
        Visible = 1,

        /// <summary>A low wall hides the player from the bystander; the pot above it is still visible.</summary>
        ActorHidden = 2,

        /// <summary>A tall wall hides the pot and the player from the bystander.</summary>
        FullyHidden = 3,

        /// <summary>No bystander. The sender and recipient never see the player behind the common wall.</summary>
        Absent = 4,
    }

    /// <summary>
    /// M3 step 8 fixture (ADR-600), explicitly selected by tests: the step 5 causal chain (pot → injury → care → appointment
    /// → handoff) plus a bystander NPC and fixture walls for the witness rule. A common low wall at x = -3 keeps the sender
    /// and recipient from seeing a player standing at <see cref="PlayerSpot"/>. All positions, the 15 m radius, the
    /// 1.6 m eye/1.0 m body heights and the +5 rescue trust are provisional fixture values.
    /// </summary>
    public static class WitnessTestContent
    {
        public const string AppointmentId = CausalChainTestContent.AppointmentId;
        public static readonly EntityId Player = CausalChainTestContent.Player;
        public static readonly EntityId Sender = CausalChainTestContent.Sender;
        public static readonly EntityId Recipient = CausalChainTestContent.Recipient;
        public static readonly EntityId Bystander = new EntityId(900303);
        public static readonly EntityId Pot = CausalChainTestContent.Pot;
        public static readonly WorldPosition BystanderSpot = new WorldPosition(-6, 0, -4);

        /// <summary>Where the tests (and the play scene's guide) put the player when it uses telekinesis.</summary>
        public static readonly WorldPosition PlayerSpot = new WorldPosition(-6, 0, 0);

        public const float Radius = 15f;
        public const float EyeHeight = 1.6f;
        public const float BodyHeight = 1.0f;
        public const int RescueTrust = 5;

        public static readonly OccluderBox CommonWall = new OccluderBox(new WorldPosition(-3.2f, 0, -10), new WorldPosition(-2.8f, 2.5f, 10));
        public static readonly OccluderBox LowWall = new OccluderBox(new WorldPosition(-8, 0, -2.2f), new WorldPosition(-4, 2.5f, -1.8f));
        public static readonly OccluderBox TallWall = new OccluderBox(new WorldPosition(-8, 0, -2.2f), new WorldPosition(-1, 10, -1.8f));

        public static IReadOnlyList<OccluderBox> Occluders(WitnessLayout layout)
        {
            switch (layout)
            {
                case WitnessLayout.ActorHidden: return new[] { CommonWall, LowWall };
                case WitnessLayout.FullyHidden: return new[] { CommonWall, TallWall };
                default: return new[] { CommonWall };
            }
        }

        public static PerceptionProfile Profile(WitnessLayout layout) => new PerceptionProfile(Radius, EyeHeight, BodyHeight, Occluders(layout), RescueTrust);

        public static SessionDefinition CreateSession(WitnessLayout layout = WitnessLayout.Visible)
        {
            var withBystander = layout != WitnessLayout.Absent;
            var actors = withBystander ? new[] { Sender, Recipient, Bystander } : new[] { Sender, Recipient };
            var npcs = new List<NpcRoutineDefinition>
            {
                new NpcRoutineDefinition("Test.Witness.Sender", Sender, new WorldPosition(0, 0, 0), new[]
                {
                    new NpcRoutineStep("Test.Walk", new GameTime(1000), new WorldPosition(0.1f, 0, 0), new GameDuration(30000), new GameDuration(1000)),
                    new NpcRoutineStep("Test.Meet", new GameTime(60000), CausalChainTestContent.Meeting, new GameDuration(30000), new GameDuration(10000)),
                }),
                new NpcRoutineDefinition("Test.Witness.Recipient", Recipient, new WorldPosition(4, 0, 0), new[]
                {
                    new NpcRoutineStep("Test.Meet", new GameTime(1000), new WorldPosition(10, 0, 1), new GameDuration(30000), new GameDuration(10000)),
                }),
            };
            if (withBystander)
                npcs.Add(new NpcRoutineDefinition("Test.Witness.Bystander", Bystander, BystanderSpot, new[]
                {
                    new NpcRoutineStep("Test.Wait", new GameTime(1000), BystanderSpot, new GameDuration(1000), new GameDuration(600000)),
                }));
            return new SessionDefinition(new ContentVersion("PastFuture.Test.Witness", 1),
                new LoopDefinition("Loop.Test.Witness", Player, AbilitySelectionPolicy.PreselectedTestOnly,
                    new[] { new AbilityDefinition(TelekinesisAbility.Id, CausalChainTestContent.SelectionItem, "Test Pencil Holder", "Telekinesis") }, null,
                    actors, npcs,
                    new[]
                    {
                        new FallingHazardDefinition(Pot, new GameTime(5000), new HazardBodyState(new WorldPosition(0, 5, 0), BodyRotation.Identity,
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
                    },
                    Profile(layout)));
        }
    }
}
