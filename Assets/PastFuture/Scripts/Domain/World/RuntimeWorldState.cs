using System;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Player;
using PastFuture.Domain.Causality;
using PastFuture.Domain.Medical;
using PastFuture.Domain.Appointments;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Health;
using PastFuture.Domain.Items;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Communication;
using PastFuture.Domain.Perception;
using PastFuture.Domain.Physics;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.World
{
    /// <summary>
    /// The actual current world of one loop (Handover 16-2 RuntimeWorldState, ADR-577). Holds the metadata
    /// (SessionId, LoopId, ContentVersion (ADR-581), WorldRevision) and the logical stores implemented so far:
    /// <see cref="Entities"/>, <see cref="Items"/>, the <see cref="Ids"/> allocator, the <see cref="Schedule"/> of events
    /// (ADR-580), the <see cref="Abilities"/> selection (ADR-582), the ability <see cref="Activations"/> (ADR-583) and the
    /// one-time <see cref="PhysicalEffects"/> (ADR-584), the loop's own state with its termination (<see cref="LoopState"/>), the
    /// actors' <see cref="Health"/> (ADR-585) and what actors learned in this loop (<see cref="Knowledge"/>, ADR-586). Everyone may read the stores; the only way to
    /// change them is <see cref="Commit"/>, which applies a <see cref="WorldChangeSet"/> atomically:
    /// check loop, expected revision and game time → apply operations in order → on any refusal or exception undo all
    /// of them → if something changed, increase the revision once, assign a transaction ID and seal the events.
    /// Refused, read-only and no-effect calls do not increase the revision.
    /// In the running game the Application SimulationCoordinator is the single caller (Single Writer, ADR-578).
    /// The game clock is not part of the revision: time passing is not a world change. Not thread-safe; main
    /// thread only. The remaining stores of 16-2 are added when they exist.
    /// </summary>
    public sealed class RuntimeWorldState
    {
        private bool _committing;
        private long _lastEventSequence;

        public RuntimeWorldState(SessionId session, LoopId loop)
            : this(session, loop, ContentVersion.None)
        {
        }

        /// <param name="content">The content the world is built from; None for worlds not built from a definition.</param>
        public RuntimeWorldState(SessionId session, LoopId loop, ContentVersion content)
        {
            if (!session.IsValid)
            {
                throw new ArgumentException("Session must be valid.", nameof(session));
            }

            if (!loop.IsValid)
            {
                throw new ArgumentException("Loop must be valid.", nameof(loop));
            }

            Session = session;
            Loop = loop;
            Content = content;
            Entities = new EntityRegistry();
            Items = new ItemPlacementStore();
            Ids = new IdAllocator();
            Schedule = new EventScheduleStore();
            Abilities = new AbilitySelectionStore();
            Activations = new AbilityActivationStore();
            PhysicalEffects = new PhysicalEffectStore();
            Wind = new WindBurstStore();
            TimeStops = new TimeStopStore();
            XRay = new XRayVisionStore();
            MemoryReads = new MemoryReadStore();
            Afterimages = new AfterimageStore();
            Invisibility = new InvisibilityStore();
            Devices = new PastFuture.Domain.Devices.DeviceStore();
            Facilities = new PastFuture.Domain.Facilities.FacilityStore();
            Crime = new PastFuture.Domain.Crime.CrimeStore();
            Transit = new PastFuture.Domain.Transit.TransitStore();
            LoopState = new LoopStateStore();
            Health = new HealthStore();
            Knowledge = new KnowledgeStore();
            Npcs = new NpcStore();
            KnowledgeSources = new KnowledgeSourceStore();
            Communication = new CommunicationStore();
            NpcSocial = new NpcSocialStore();
            FallingHazards = new FallingHazardStore();
            Causality = new CausalTraceStore();
            Care = new CareStore();
            Appointments = new AppointmentStore();
            Perception = new PerceptionStore();
            PlayerPose = new PlayerPoseStore();
            Investigation = new PastFuture.Domain.Investigation.InvestigationStore();
            Commerce = new PastFuture.Domain.Commerce.CommerceStore();
            Endings = new PastFuture.Domain.Endings.EndingStore();
        }

        public SessionId Session { get; }

        public LoopId Loop { get; }

        /// <summary>The content this world was built from (16-2 Metadata.ContentVersion, ADR-581).</summary>
        public ContentVersion Content { get; }

        /// <summary>Increases by one per committed change set. Starts at 0.</summary>
        public long Revision { get; private set; }

        /// <summary>ID of the last committed transaction, 0 before the first.</summary>
        public long LastTransactionId { get; private set; }

        /// <summary>Game time of the last committed transaction; Day 1 07:00 before the first.</summary>
        public GameTime LastCommitTime { get; private set; }

        public EntityRegistry Entities { get; }

        public ItemPlacementStore Items { get; }

        public IdAllocator Ids { get; }

        /// <summary>Scheduled events of this loop (ADR-580).</summary>
        public EventScheduleStore Schedule { get; }

        /// <summary>The loop's ability choice and its initial effect (ADR-582).</summary>
        public AbilitySelectionStore Abilities { get; }

        /// <summary>Uses of the loop's ability: active controls, recent history, use counts (ADR-583).</summary>
        public AbilityActivationStore Activations { get; }

        /// <summary>One-time physical effects for the physics adapter (ADR-584).</summary>
        public PhysicalEffectStore PhysicalEffects { get; }
        public WindBurstStore Wind { get; }

        /// <summary>The one object whose own time is stopped (AB_001, ADR-613).</summary>
        public TimeStopStore TimeStops { get; }

        /// <summary>The protagonist's running x-ray sight (AB_002, ADR-614).</summary>
        public XRayVisionStore XRay { get; }

        /// <summary>The NPC memories the protagonist read (AB_004, ADR-615).</summary>
        public MemoryReadStore MemoryReads { get; }

        /// <summary>The past events the protagonist saw (AB_003, ADR-616).</summary>
        public AfterimageStore Afterimages { get; }

        /// <summary>The protagonist's running invisibility (AB_006, ADR-617).</summary>
        public InvisibilityStore Invisibility { get; }

        /// <summary>Lights, cameras and breakers with their recordings (ADR-618).</summary>
        public PastFuture.Domain.Devices.DeviceStore Devices { get; }

        /// <summary>The loop's facilities: business, lock and door (ADR-629).</summary>
        public PastFuture.Domain.Facilities.FacilityStore Facilities { get; }

        /// <summary>Actual crimes, witnesses, police cases and dispatches (ADR-632).</summary>
        public PastFuture.Domain.Crime.CrimeStore Crime { get; }

        /// <summary>Actual bus rides (ADR-634). Where the bus is follows from the timetable and is not state.</summary>
        public PastFuture.Domain.Transit.TransitStore Transit { get; }

        /// <summary>The protagonist and the requested termination of this loop (ADR-585).</summary>
        public LoopStateStore LoopState { get; }

        /// <summary>Confirmed deaths of this loop's actors (ADR-585).</summary>
        public HealthStore Health { get; }

        /// <summary>What actors learned in this loop (ADR-586). Knowledge kept across loops is the session's.</summary>
        public KnowledgeStore Knowledge { get; }

        public NpcStore Npcs { get; }

        public KnowledgeSourceStore KnowledgeSources { get; }
        public CommunicationStore Communication { get; }
        public NpcSocialStore NpcSocial { get; }
        public FallingHazardStore FallingHazards { get; }
        public CausalTraceStore Causality { get; }
        public CareStore Care { get; }
        public AppointmentStore Appointments { get; }

        /// <summary>Stimuli, witnesses and perceived rescues (ADR-600).</summary>
        public PerceptionStore Perception { get; }
        public PlayerPoseStore PlayerPose { get; }

        /// <summary>Documents, given testimonies and the protagonist's sightings of the test investigation (ADR-605).</summary>
        public PastFuture.Domain.Investigation.InvestigationStore Investigation { get; }

        /// <summary>Money, the test shop's products and the protagonist's job (ADR-606).</summary>
        public PastFuture.Domain.Commerce.CommerceStore Commerce { get; }

        /// <summary>The endings recorded in this loop (ADR-607). The session keeps those of earlier loops.</summary>
        public PastFuture.Domain.Endings.EndingStore Endings { get; }

        /// <summary>Sequence number of the last committed world event, 0 before the first.</summary>
        public long LastEventSequence => _lastEventSequence;

        /// <summary>Starts a change plan against the current revision, happening at <paramref name="time"/>.</summary>
        public WorldChangeSetBuilder BeginChange(GameTime time) => new WorldChangeSetBuilder(Loop, Revision, time, Ids.NextValue);

        public WorldCommitResult Commit(WorldChangeSet changeSet)
        {
            if (changeSet == null)
            {
                throw new ArgumentNullException(nameof(changeSet));
            }

            if (_committing)
            {
                // 16-1: no recursive state changes from inside a change.
                throw new InvalidOperationException("Commit called while another commit is being applied.");
            }

            if (changeSet.Loop != Loop)
            {
                return WorldCommitResult.Refused(WorldCommitStatus.WrongLoop, Revision);
            }

            if (changeSet.ExpectedRevision.HasValue && changeSet.ExpectedRevision.Value != Revision)
            {
                return WorldCommitResult.Refused(WorldCommitStatus.RevisionConflict, Revision);
            }

            if (changeSet.Time < LastCommitTime)
            {
                return WorldCommitResult.Refused(WorldCommitStatus.TimeBehindWorld, Revision);
            }

            var context = new WorldOperationContext(changeSet.Time);
            _committing = true;
            try
            {
                var operations = changeSet.Operations;
                for (var i = 0; i < operations.Count; i++)
                {
                    WorldRuleViolation violation;
                    try
                    {
                        violation = operations[i].Apply(this, context);
                    }
                    catch
                    {
                        context.UndoAll();
                        throw;
                    }

                    if (violation != WorldRuleViolation.None)
                    {
                        context.UndoAll();
                        return WorldCommitResult.RejectedAt(i, violation, Revision);
                    }
                }

                if (!context.Changed)
                {
                    return WorldCommitResult.Unchanged(Revision);
                }

                Revision++;
                LastTransactionId++;
                LastCommitTime = changeSet.Time;
                var events = context.SealEvents(LastTransactionId, Revision, changeSet.Time, changeSet.Command, ref _lastEventSequence);
                return WorldCommitResult.Committed(LastTransactionId, Revision, events);
            }
            finally
            {
                _committing = false;
            }
        }

        /// <summary>Sets the commit counters of a world rebuilt from a snapshot, before anything else uses it (ADR-588).</summary>
        internal void RestoreCounters(long revision, long lastTransactionId, GameTime lastCommitTime, long lastEventSequence)
        {
            Revision = revision;
            LastTransactionId = lastTransactionId;
            LastCommitTime = lastCommitTime;
            _lastEventSequence = lastEventSequence;
        }

        public override string ToString() => $"World {Session}/{Loop} r{Revision}";
    }
}
