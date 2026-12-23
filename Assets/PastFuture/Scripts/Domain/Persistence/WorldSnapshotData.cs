namespace PastFuture.Domain.Persistence
{
    // Plain save DTOs of one loop's world (Handover 16-16 "버전 있는 순수 C# DTO", ADR-588). Only data: public properties,
    // no logic, no engine types. Ids, times (game milliseconds) and enums are stored as numbers; ability ids, keys and
    // types as strings. Reference-typed members that may be absent are null; arrays are never null in a valid snapshot.
    // WorldSnapshot captures and restores them and checks their meaning. Changing a field changes the module schema
    // version (WorldSnapshot.SchemaVersion).

    public sealed class WorldSnapshotData
    {
        public string Session { get; set; }

        public int Loop { get; set; }

        public ContentVersionData Content { get; set; }

        public long Revision { get; set; }

        public long LastTransactionId { get; set; }

        public long LastCommitTime { get; set; }

        public long LastEventSequence { get; set; }

        public long NextDynamicId { get; set; }

        public EntityData[] Entities { get; set; }

        public ItemData[] Items { get; set; }

        public ScheduleData Schedule { get; set; }

        public AbilitySelectionData AbilitySelection { get; set; }

        public ActivationStoreData Activations { get; set; }

        public PhysicalEffectStoreData PhysicalEffects { get; set; }
        public WindStoreData Wind { get; set; }
        public TimeStopStoreData TimeStops { get; set; }
        public XRayStoreData XRay { get; set; }
        public MemoryReadStoreData MemoryReads { get; set; }
        public AfterimageStoreData Afterimages { get; set; }
        public InvisibilityStoreData Invisibility { get; set; }
        public DeviceStoreData Devices { get; set; }

        /// <summary>World schema 25 (ADR-629).</summary>
        public FacilityStoreData Facilities { get; set; }

        /// <summary>World schema 28 (ADR-632).</summary>
        public CrimeStoreData Crime { get; set; }

        /// <summary>World schema 30 (ADR-634).</summary>
        public TransitStoreData Transit { get; set; }

        public LoopStateData LoopState { get; set; }

        public DeathData[] Deaths { get; set; }

        public KnowledgeStoreData Knowledge { get; set; }

        public NpcData[] Npcs { get; set; }
        public KnowledgeSourcesData KnowledgeSources { get; set; }
        public CommunicationData Communication { get; set; }
        public NpcSocialData NpcSocial { get; set; }
        public FallingHazardData[] FallingHazards { get; set; }
        public InjuryData[] Injuries { get; set; }
        public CausalTraceData Causality { get; set; }
        public CareData Care { get; set; }
        public AppointmentData[] Appointments { get; set; }
        public PerceptionData Perception { get; set; }
        public PlayerPoseData PlayerPose { get; set; }
        public InvestigationData Investigation { get; set; }
        public CommerceData Commerce { get; set; }

        /// <summary>World schema 13 (ADR-607): this loop's ending records; empty when none.</summary>
        public EndingData[] Endings { get; set; }
    }

    public sealed class NpcData
    {
        public long Actor { get; set; }
        public string Routine { get; set; }
        public int StepCount { get; set; }
        public int StepIndex { get; set; }
        public int Status { get; set; }
        public PositionData Origin { get; set; }
        public PositionData Destination { get; set; }
        public long StartedAt { get; set; }
        public long EndsAt { get; set; }

        /// <summary>The corners of a routine walk (ADR-630); empty, never null, for a straight walk or no walk.</summary>
        public PositionData[] Via { get; set; }
    }

    public sealed class ContentVersionData
    {
        /// <summary>Null for a world not built from a definition (ContentVersion.None).</summary>
        public string ScenarioId { get; set; }

        public int Version { get; set; }
    }

    public sealed class EntityData
    {
        public long Id { get; set; }

        public int Kind { get; set; }
    }

    public sealed class PositionData
    {
        public float X { get; set; }

        public float Y { get; set; }

        public float Z { get; set; }
    }

    public sealed class ItemData
    {
        public long Id { get; set; }

        public int Placement { get; set; }

        /// <summary>0 unless held.</summary>
        public long Holder { get; set; }

        public PositionData RestingPosition { get; set; }

        public long? MassGrams { get; set; }
        public ItemSpatialData Spatial { get; set; }
    }

    public sealed class CauseData
    {
        public int Kind { get; set; }

        public long Id { get; set; }
    }

    public sealed class ScheduleData
    {
        public long NextId { get; set; }

        public long NextEntrySequence { get; set; }

        public ScheduledEventData[] Events { get; set; }

        public QueueEntryData[] Queue { get; set; }
    }

    public sealed class ScheduledEventData
    {
        public long Id { get; set; }

        public string EventType { get; set; }

        public string OccurrenceIdentity { get; set; }

        /// <summary>The payload as text from the event type's codec; null for events without one.</summary>
        public string Payload { get; set; }

        public long CreatedTime { get; set; }

        public long OriginalTime { get; set; }

        public long ScheduledTime { get; set; }

        public int Priority { get; set; }

        public long ScheduleVersion { get; set; }

        public int Deferrals { get; set; }

        public int Status { get; set; }

        public int Outcome { get; set; }

        public int EffectViolation { get; set; }

        public long? FinishedTime { get; set; }

        public long ExecutionSequence { get; set; }

        /// <summary>The last condition evaluation of a gated event, or null (ADR-599, schema 7).</summary>
        public EventEvaluationData LastEvaluation { get; set; }
    }

    public sealed class EventEvaluationData
    {
        public long Time { get; set; }

        public int Decision { get; set; }

        public EventConditionCheckData[] Checks { get; set; }
    }

    public sealed class EventConditionCheckData
    {
        public string ConditionId { get; set; }

        public int Result { get; set; }

        public string Reason { get; set; }

        public long Actor { get; set; }
    }

    public sealed class QueueEntryData
    {
        public long Time { get; set; }

        public int Priority { get; set; }

        public long Sequence { get; set; }

        public long EventId { get; set; }

        public long Version { get; set; }
    }

    public sealed class AbilityOptionData
    {
        public string Ability { get; set; }

        public long SelectionItem { get; set; }
    }

    public sealed class AbilitySelectionData
    {
        public int Status { get; set; }

        public long Selector { get; set; }

        public AbilityOptionData[] Options { get; set; }

        /// <summary>Null while nothing is selected.</summary>
        public string Selected { get; set; }

        public long SelectedItem { get; set; }

        public long SelectionCommand { get; set; }

        public long SelectionTime { get; set; }

        public int InitialEffectOutcome { get; set; }

        public int InitialEffectViolation { get; set; }

        public long InitialEffectTime { get; set; }
    }

    public sealed class ActivationData
    {
        public long Id { get; set; }

        public string Ability { get; set; }

        public long Actor { get; set; }

        public long Target { get; set; }

        public long StartTime { get; set; }

        public long StartCommand { get; set; }

        public int Status { get; set; }

        public long EndTime { get; set; }

        public int EndReason { get; set; }

        public long EndCommand { get; set; }
    }

    public sealed class AbilityUsageData
    {
        public long Actor { get; set; }

        public string Ability { get; set; }

        public long Count { get; set; }
    }

    public sealed class ActivationStoreData
    {
        public long NextId { get; set; }

        public ActivationData[] Active { get; set; }

        public ActivationData[] RecentlyEnded { get; set; }

        public AbilityUsageData[] Usage { get; set; }
    }

    public sealed class PhysicalEffectData
    {
        public long Id { get; set; }

        public int Kind { get; set; }

        public long Target { get; set; }

        public string OccurrenceKey { get; set; }

        public long RequestTime { get; set; }

        public int Status { get; set; }

        public long CompletedTime { get; set; }
    }

    public sealed class PhysicalEffectStoreData
    {
        public long NextId { get; set; }

        public PhysicalEffectData[] Requests { get; set; }
    }

    public sealed class DeathData
    {
        public long Actor { get; set; }

        public long Time { get; set; }

        public string CauseKey { get; set; }

        public CauseData Cause { get; set; }
    }

    public sealed class TerminationData
    {
        public int Reason { get; set; }

        public long EffectiveTime { get; set; }

        public CauseData Cause { get; set; }

        /// <summary>Only with PlayerDeath.</summary>
        public DeathData Death { get; set; }

        public CauseData SupersededRestart { get; set; }
    }

    public sealed class LoopStateData
    {
        public long Protagonist { get; set; }

        /// <summary>Null while the loop runs.</summary>
        public TerminationData Termination { get; set; }
    }

    public sealed class KnowledgeRecordData
    {
        public long Id { get; set; }

        public long Owner { get; set; }

        public string Key { get; set; }

        public int Channel { get; set; }

        public int Classification { get; set; }

        public long AcquiredTime { get; set; }
        public long ClaimId { get; set; }
        public int Verification { get; set; }
    }

    public sealed class KnowledgeStoreData
    {
        public long NextId { get; set; }

        public KnowledgeRecordData[] Records { get; set; }
    }

    public sealed class ClockData
    {
        public long CommittedTime { get; set; }

        public long PendingTimeBudget { get; set; }

        public double FractionalRemainder { get; set; }

        public double Scale { get; set; }

        public long TickIndex { get; set; }
    }
}
