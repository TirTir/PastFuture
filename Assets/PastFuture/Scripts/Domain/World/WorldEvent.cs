using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.World
{
    public enum WorldEventType
    {
        EntityRegistered = 1,
        ItemPlacedInWorld = 2,
        ItemPickedUp = 3,
        ItemDropped = 4,
        ItemCameToRest = 5,

        /// <summary>Subject: the selected start-room object; related: the actor who chose (ADR-582).</summary>
        AbilitySelected = 6,

        /// <summary>Subject: the selected object; related: the selector. The initial effect has run (ADR-582).</summary>
        AbilityInitialEffectCompleted = 7,

        /// <summary>Subject: the target item; related: the actor. Telekinetic control began (ADR-583).</summary>
        AbilityActivationStarted = 8,

        /// <summary>Subject: the target item; related: the actor. The control ended; the reason is in the activation history.</summary>
        AbilityActivationEnded = 9,

        /// <summary>Subject: the target item. A one-time physical effect was requested from the physics adapter (ADR-584).</summary>
        PhysicalEffectRequested = 10,

        /// <summary>Subject: the target item. The physics adapter reported the effect's outcome (ADR-584).</summary>
        PhysicalEffectCompleted = 11,

        /// <summary>Subject: the actor. Its death was confirmed (ADR-585).</summary>
        ActorDied = 12,

        /// <summary>Subject: the protagonist. The loop's termination was requested; the world stops here (ADR-585).</summary>
        LoopTerminationRequested = 13,

        /// <summary>Subject: the owner. The owner learned something new in this loop (ADR-586).</summary>
        KnowledgeAcquired = 14,
        NpcInitialized = 15,
        NpcTravelStarted = 16,
        NpcArrived = 17,
        NpcActivityCompleted = 18,
        NpcRoutineInterrupted = 19,
        ObservationRecorded = 20,
        ClaimRecorded = 21,
        MessageSent = 22,
        MessageDelivered = 23,
        MessageRead = 24,
        MessageDeliveryFailed = 25,
        NpcDecisionCommitted = 26,
        NpcMemoryRecorded = 27,
        NpcGoalChanged = 28,
        NpcRelationshipChanged = 29,
        HazardChanged = 30,
        ActorInjured = 31,
        CausalTraceRecorded = 32,
        CareChanged = 33,
        ActorRecovered = 34,
        AppointmentChanged = 35,
        PerceptionChanged = 36,
        PlayerPoseRecorded = 37,
        ItemSpatialRecorded = 38,
        InvestigationChanged = 39,
        CommerceChanged = 40,
        EndingRecorded = 41,
        WindRequested = 42,
        WindResolved = 43,
        TimeStopChanged = 44,
        XRayVisionChanged = 45,

        /// <summary>The protagonist became invisible or visible again (ADR-617).</summary>
        InvisibilityChanged = 46,

        /// <summary>Subject: the device; related: who switched it, by hand or with AB_005 (ADR-618).</summary>
        DeviceSwitched = 47,

        /// <summary>Subject: the camera; related: the NPC it saw (ADR-618).</summary>
        DeviceRecorded = 48,

        /// <summary>Subject: the item; related: who received it (ADR-619).</summary>
        ItemSubmitted = 49,

        /// <summary>Subject: the record card; related: the recorder that wrote it (ADR-623).</summary>
        DeviceRecordCopied = 50,

        /// <summary>Subject: the facility; it opened or closed for business by its hours (ADR-629).</summary>
        FacilityOperatingChanged = 51,

        /// <summary>Subject: the facility; related: who locked or unlocked its door (ADR-629).</summary>
        FacilityLockChanged = 52,

        /// <summary>Subject: the facility; related: who opened or closed its door (ADR-629).</summary>
        FacilityDoorChanged = 53,

        /// <summary>Subject: the actor of an actual crime; related: the facility (ADR-632).</summary>
        CrimeChanged = 54,

        /// <summary>Subject: the officer; related: the case's suspect or None (ADR-632).</summary>
        PoliceCaseChanged = 55,

        /// <summary>Subject: the held person; related: the officer (ADR-633).</summary>
        CustodyChanged = 56,

        /// <summary>Subject: the passenger who boarded or got off; related: the bus (ADR-634).</summary>
        RideChanged = 57,

        /// <summary>Subject: the item; related: who destroyed it (ADR-650).</summary>
        ItemDestroyed = 58,
    }

    /// <summary>
    /// A completed actual fact, produced only by a committed change set (Handover 16-1 Domain Event,
    /// 16-4 DomainEvent; ADR-577 subset). Kept: Sequence, TransactionId, Revision, Time (ADR-578), Type, the
    /// affected entities, and the Command whose change produced it (ADR-579). The other causes are on the change set.
    /// Not yet: Causality trace (M3), changed StateKeys. The loop is the world's. Subscribers receive events from the
    /// SimulationCoordinator after the processing boundary that committed them (ADR-579).
    /// </summary>
    public readonly struct WorldEvent
    {
        public WorldEvent(long sequence, long transactionId, long revision, GameTime time, WorldEventType type, EntityId subject, EntityId related)
            : this(sequence, transactionId, revision, time, CommandId.None, type, subject, related)
        {
        }

        public WorldEvent(
            long sequence,
            long transactionId,
            long revision,
            GameTime time,
            CommandId command,
            WorldEventType type,
            EntityId subject,
            EntityId related)
        {
            Sequence = sequence;
            TransactionId = transactionId;
            Revision = revision;
            Time = time;
            Command = command;
            Type = type;
            Subject = subject;
            Related = related;
        }

        /// <summary>Increasing per world, across all transactions.</summary>
        public long Sequence { get; }

        public long TransactionId { get; }

        /// <summary>World revision after the transaction that produced the event.</summary>
        public long Revision { get; }

        /// <summary>Game time of the transaction.</summary>
        public GameTime Time { get; }

        /// <summary>The Command whose change produced this fact; None for system changes.</summary>
        public CommandId Command { get; }

        public WorldEventType Type { get; }

        /// <summary>The entity the fact is about (the item, the registered entity).</summary>
        public EntityId Subject { get; }

        /// <summary>A second entity involved (the actor who picked up or dropped), else None.</summary>
        public EntityId Related { get; }

        public override string ToString() =>
            Related.IsValid
                ? $"#{Sequence} txn {TransactionId} r{Revision} {Time} {Type} {Subject} by {Related}"
                : $"#{Sequence} txn {TransactionId} r{Revision} {Time} {Type} {Subject}";
    }
}
