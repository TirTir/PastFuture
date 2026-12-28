using System;
using PastFuture.Application.Abilities;
using PastFuture.Application.Simulation;
using PastFuture.Application.Npcs;
using PastFuture.Application.Knowledge;
using PastFuture.Application.Physics;
using PastFuture.Application.Player;
using PastFuture.Application.Items;
using PastFuture.Application.Medical;
using PastFuture.Application.Appointments;
using PastFuture.Application.Events;
using PastFuture.Application.Perception;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Application.Loops
{
    /// <summary>
    /// One loop (Handover 16-15 LoopRuntimeState; ADR-581, ADR-585 subset): its id and execution generation, definition,
    /// actual world, the clock and coordinator that are the world's single writer, the ability choice, how it ends, and
    /// the knowledge inherited when it started. Created only by <see cref="SessionRuntime"/> from a validated candidate
    /// world. Construction is activation and awakening: the loop's services are created and nothing else runs yet. Then
    /// the lifecycle is read from the world (<see cref="LoopLifecycle"/>) up to TerminationRequested; the session's
    /// transition marks Finalizing, Archived or TransitionFaulted. A loop that is no longer active refuses everything
    /// (<see cref="Quiesce"/>).
    /// </summary>
    public sealed class LoopRuntime : IDisposable
    {
        /// <summary>The first generation of a loop. Loading the same loop starts a new generation (16-15, ADR-588).</summary>
        public const long FirstExecutionGeneration = 1;

        private LoopLifecycleState? _sessionState;

        internal LoopRuntime(SessionId session, LoopId id, SessionDefinition definition, RuntimeWorldState world, PersistentKnowledgeStore inherited)
            : this(session, id, definition, world, inherited, new GameClock(), FirstExecutionGeneration)
        {
        }

        /// <summary>
        /// A loop on an existing world and clock: a new loop or a loaded one (a new execution generation, ADR-588), or a
        /// prediction sandbox's copy (ADR-591), which processes one heartbeat per Tick.
        /// </summary>
        internal LoopRuntime(
            SessionId session,
            LoopId id,
            SessionDefinition definition,
            RuntimeWorldState world,
            PersistentKnowledgeStore inherited,
            GameClock clock,
            long executionGeneration,
            int maxHeartbeatsPerTick = SimulationCoordinator.DefaultMaxHeartbeatsPerTick)
        {
            if (definition == null)
            {
                throw new ArgumentNullException(nameof(definition));
            }

            if (world == null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (world.Session != session || world.Loop != id)
            {
                throw new ArgumentException($"{world} is not the world of {session}/{id}.", nameof(world));
            }

            Session = session;
            Id = id;
            Definition = definition.Loop;
            World = world;
            InheritedKnowledge = inherited ?? throw new ArgumentNullException(nameof(inherited));
            if (executionGeneration < FirstExecutionGeneration)
            {
                throw new ArgumentOutOfRangeException(nameof(executionGeneration), executionGeneration, "Generations start at 1.");
            }

            ExecutionGeneration = executionGeneration;
            Simulation = new SimulationCoordinator(World, clock ?? throw new ArgumentNullException(nameof(clock)), maxHeartbeatsPerTick);
            Abilities = new AbilitySelectionService(Simulation, Definition.Abilities);
            Precognition = new PrecognitionService(this);
            Aerokinesis = new AerokinesisService(this);
            TimeControl = new TimeControlService(this);
            XRay = new XRayService(this);
            MemoryReading = new MemoryReadingService(this);
            Retrocognition = new RetrocognitionService(this);
            Invisibility = new InvisibilityService(this);
            Devices = new PastFuture.Application.Devices.DeviceService(this);
            Facilities = new PastFuture.Application.Facilities.FacilityService(this);
            if (Abilities.TryGetDefinition(TelekinesisAbility.Id, out _))
            {
                // AB_009's physical initial effect (ADR-584); AB_007 registers its information request above (ADR-610).
                Abilities.RegisterInitialEffect(TelekinesisAbility.Id, new TelekinesisInitialEffect());
            }

            Termination = new LoopTerminationService(Simulation);
            Knowledge = new KnowledgeService(Simulation, InheritedKnowledge);
            Care = new CareService(Simulation,Definition.CareProfiles);
            SocialDecisions = new NpcSocialDecisionService(Simulation,Knowledge,Definition.Npcs);
            Npcs = new NpcRoutineService(Simulation, Definition.Npcs,SocialDecisions,Definition.City);
            FallingHazards = new FallingHazardService(this);
            Appointments = new AppointmentService(Simulation,Knowledge,Definition.Appointments);
            TestAccident = new PastFuture.Application.Endings.TestAccidentService(Simulation, Definition.Protagonist, Definition.InitialEvents);
            PredestinedDeath = new PastFuture.Application.Endings.PredestinedDeathService(Simulation, Definition.Protagonist, Definition.InitialEvents);
            ConditionalEvents = new ConditionalEventService(Simulation, Definition.InitialEvents, TestAccident.FinishEffects);
            Witnesses = new WitnessService(Simulation, Definition.Perception);
            PlayerPoses = new PlayerPoseService(this);
            Transit = new PastFuture.Application.Transit.TransitService(this);
            VehicleRun = new PastFuture.Application.Transit.VehicleRunService(this);
            ItemSpatial = new ItemSpatialService(this);
            Investigation = new PastFuture.Application.Investigation.InvestigationService(Simulation, Definition.Protagonist, Definition.Investigation, Definition.Devices, InheritedKnowledge.Contains);
            Commerce = new PastFuture.Application.Commerce.CommerceService(Simulation, Definition.Protagonist, Definition.Commerce);
            Payroll = new PastFuture.Application.Commerce.PayrollService(Simulation, Definition.Economy);
            Crime = new PastFuture.Application.Crime.CrimeService(this);
        }

        public SessionId Session { get; }

        public LoopId Id { get; }

        /// <summary>
        /// 16-15 ExecutionGeneration: 1 for a new loop, one more each time the loop is loaded (ADR-588). Services and
        /// callbacks of another generation belong to a closed runtime and are refused (LoopNotActive).
        /// </summary>
        public long ExecutionGeneration { get; }

        public LoopDefinition Definition { get; }

        /// <summary>The loop's actual world. Read it; change it through Commands (ADR-577, ADR-579).</summary>
        public RuntimeWorldState World { get; }

        public SimulationCoordinator Simulation { get; }

        public AbilitySelectionService Abilities { get; }
        public PrecognitionService Precognition { get; }
        public AerokinesisService Aerokinesis { get; }
        public TimeControlService TimeControl { get; }
        public XRayService XRay { get; }
        public MemoryReadingService MemoryReading { get; }
        public RetrocognitionService Retrocognition { get; }
        public InvisibilityService Invisibility { get; }

        /// <summary>The breaker, the cameras and AB_005 (ADR-618); registers nothing without devices.</summary>
        public PastFuture.Application.Devices.DeviceService Devices { get; }

        /// <summary>The facilities' hours, keeper locks and doors (ADR-629); registers nothing without facilities.</summary>
        public PastFuture.Application.Facilities.FacilityService Facilities { get; }

        /// <summary>Restart, debug death and the test accident (ADR-585).</summary>
        public LoopTerminationService Termination { get; }

        public NpcRoutineService Npcs { get; }
        public KnowledgeService Knowledge { get; }
        public NpcSocialDecisionService SocialDecisions { get; }
        public FallingHazardService FallingHazards { get; }
        public CareService Care { get; }
        public AppointmentService Appointments { get; }

        /// <summary>Gates of the loop's condition-gated initial events (ADR-599).</summary>
        public ConditionalEventService ConditionalEvents { get; }

        /// <summary>The test accident and its test endings (ADR-607); registers nothing when the loop has none.</summary>
        public PastFuture.Application.Endings.TestAccidentService TestAccident { get; }

        /// <summary>EVT_010 and END_001 (ADR-649); registers nothing when the loop has none.</summary>
        public PastFuture.Application.Endings.PredestinedDeathService PredestinedDeath { get; }

        /// <summary>Witnessing and perceived rescue (ADR-600); registers nothing when the loop defines no perception.</summary>
        public WitnessService Witnesses { get; }
        public PlayerPoseService PlayerPoses { get; }
        public ItemSpatialService ItemSpatial { get; }

        /// <summary>Talking, reading and sightings of the test investigation (ADR-605); registers nothing without one.</summary>
        public PastFuture.Application.Investigation.InvestigationService Investigation { get; }

        /// <summary>The test shop's job and purchases (ADR-606); registers nothing without one.</summary>
        public PastFuture.Application.Commerce.CommerceService Commerce { get; }

        /// <summary>NPC shifts and payroll (ADR-631); registers nothing without contracts.</summary>
        public PastFuture.Application.Commerce.PayrollService Payroll { get; }

        /// <summary>Trespasses, reports, police cases and dispatches (ADR-632); registers nothing without crimes.</summary>
        public PastFuture.Application.Crime.CrimeService Crime { get; }

        /// <summary>The bus line and its rides (ADR-634); registers nothing without one.</summary>
        public PastFuture.Application.Transit.TransitService Transit { get; }

        /// <summary>Where the loop's driven car is (ADR-649); its definition is null without one.</summary>
        public PastFuture.Application.Transit.VehicleRunService VehicleRun { get; }

        /// <summary>
        /// The session's inherited knowledge as it was when this loop started (ADR-586). What was learned in earlier
        /// loops; not confirmed in this one.
        /// </summary>
        public PersistentKnowledgeStore InheritedKnowledge { get; }

        public EntityId Protagonist => Definition.Protagonist;

        public bool IsTerminationRequested => World.LoopState.IsTerminationRequested;

        /// <summary>False once the session has quiesced the loop (its coordinator is closed).</summary>
        public bool IsActive => !Simulation.IsClosed;

        public LoopLifecycleState Lifecycle => _sessionState ?? LoopLifecycle.Of(World);

        public void Dispose() => Quiesce();

        public override string ToString() => $"{Id} {Lifecycle} ({World})";

        /// <summary>Stops the loop for good: no Commands, ticks, commits, holds or subscriptions (16-15 Quiesce).</summary>
        internal void Quiesce()
        {
            if (!Simulation.IsClosed)
            {
                Simulation.Close();
            }

            Abilities.Dispose();
            Precognition.Dispose();
        }

        internal void MarkTransition(LoopLifecycleState state) => _sessionState = state;
    }
}
