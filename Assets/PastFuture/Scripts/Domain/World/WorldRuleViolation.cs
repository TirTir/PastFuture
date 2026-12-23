namespace PastFuture.Domain.World
{
    /// <summary>Why an operation of a <see cref="WorldChangeSet"/> was refused. <see cref="None"/> means it was valid.</summary>
    public enum WorldRuleViolation
    {
        None = 0,

        /// <summary>A dynamic-range ID that the loop's <see cref="IdAllocator"/> has not handed out yet.</summary>
        IdNotAllocated = 1,

        /// <summary>The allocator was not where the change set expected it (allocation raced with another commit).</summary>
        IdAllocatorConflict = 2,

        /// <summary>The entity exists with a different <see cref="Entities.EntityKind"/>.</summary>
        EntityKindMismatch = 3,

        /// <summary>The entity does not exist in this world.</summary>
        UnknownEntity = 4,

        /// <summary>The entity has no item placement.</summary>
        UnknownItem = 5,

        InvalidActor = 6,

        /// <summary>Someone already holds the item (no simultaneous possession, 16-2).</summary>
        AlreadyHeld = 7,

        /// <summary>The actor already holds as many items as allowed (provisional: one).</summary>
        HandsFull = 8,

        /// <summary>The actor tried to drop an item it does not hold.</summary>
        NotHolding = 9,

        /// <summary>A resting position was reported for an item that is not lying in the world.</summary>
        NotInWorld = 10,

        /// <summary>No scheduled event with that id.</summary>
        UnknownEvent = 11,

        /// <summary>The scheduled event is already Completed, Cancelled or Faulted (terminal states are not revived).</summary>
        EventNotScheduled = 12,

        /// <summary>An event with the same type and occurrence identity already exists in this loop.</summary>
        DuplicateOccurrence = 13,

        /// <summary>A scheduled time not later than the change's time (no re-entry at the same time, 16-3).</summary>
        ScheduleNotInFuture = 14,

        /// <summary>The event was finished for a ScheduleVersion it no longer has.</summary>
        EventVersionMismatch = 15,

        /// <summary>A deferral that does not move the event later.</summary>
        DeferNotLater = 16,

        /// <summary>The ability choice is not open: the loop offers none or was not prepared (ADR-582).</summary>
        AbilitySelectionNotOpen = 17,

        /// <summary>An ability was already chosen in this loop; one loop, one ability (Handover 1절).</summary>
        AbilityAlreadySelected = 18,

        /// <summary>Only the loop's selector (the protagonist) may choose.</summary>
        NotAbilitySelector = 19,

        /// <summary>The object is not one of the offered start-room objects.</summary>
        NotASelectionItem = 20,

        /// <summary>No initial effect is pending for that ability.</summary>
        InitialEffectNotPending = 21,

        /// <summary>The ability choice was already prepared for this loop.</summary>
        AbilitySelectionAlreadyPrepared = 22,

        /// <summary>The loop's chosen ability is not this one, or its initial effect has not completed (ADR-583).</summary>
        AbilityNotAvailable = 23,

        /// <summary>The actor is not the one who has the loop's ability (the selector).</summary>
        NotAbilityOwner = 24,

        /// <summary>The item's mass is not known, so a weight limit cannot be checked (ADR-583).</summary>
        ItemMassUnknown = 25,

        /// <summary>The item is heavier than the ability may move (GDD 5.1 무게).</summary>
        TooHeavy = 26,

        /// <summary>The actor already controls as many targets as allowed (동시 조작 수).</summary>
        ActivationLimitReached = 27,

        /// <summary>The item is already under someone's telekinesis.</summary>
        AlreadyControlled = 28,

        /// <summary>No active ability activation with that id.</summary>
        UnknownActivation = 29,

        /// <summary>Only the actor who started an activation may end it.</summary>
        NotActivationOwner = 30,

        /// <summary>The item is held up by telekinesis; it is not lying anywhere.</summary>
        ItemUnderTelekinesis = 31,

        /// <summary>The item's mass is already known with a different value.</summary>
        ItemMassConflict = 32,

        /// <summary>No physical effect request with that id (ADR-584).</summary>
        UnknownPhysicalEffect = 33,

        /// <summary>The physical effect request was already completed.</summary>
        PhysicalEffectNotPending = 34,

        /// <summary>The actor's death was already confirmed (ADR-585).</summary>
        ActorAlreadyDead = 35,

        /// <summary>The actor is dead and can no longer act or learn (16-2 "실제 사망 이후 정상 행동 불가").</summary>
        ActorDead = 36,

        /// <summary>The loop's termination was already requested; a loop ends once (ADR-585).</summary>
        LoopAlreadyTerminating = 37,

        /// <summary>Only the loop's protagonist may do this (e.g. restart).</summary>
        NotProtagonist = 38,

        /// <summary>The loop state (protagonist) was already set by the initial world.</summary>
        LoopStateAlreadyInitialized = 39,
        NpcAlreadyRegistered = 40,
        UnknownNpc = 41,
        NpcStateConflict = 42,
        NpcActionNotDue = 43,
        InvalidClaim = 44,
        ClaimNotKnown = 45,
        UnknownMessage = 46,
        MessageNotDue = 47,
        NotMessageRecipient = 48,
        MessageNotDelivered = 49,
        InvalidReply = 50,
        NpcDecisionNotAvailable = 51,
        InvalidHazardObservation = 52,
        ActorIncapacitated = 53,
        InvalidCausalTrace = 54,
        InvalidCare = 55,
        InvalidAppointment = 56,

        /// <summary>A condition evaluation names another time than the change, or the event is not due yet (ADR-599).</summary>
        EventEvaluationMismatch = 57,

        /// <summary>A stimulus, witness or rescue credit does not follow the perception rules (ADR-600).</summary>
        InvalidPerception = 58,
        InvalidPlayerPose = 59,
        InvalidItemSpatial = 60,

        /// <summary>A document, testimony or sighting does not follow the investigation rules or definition (ADR-605).</summary>
        InvalidInvestigation = 61,

        /// <summary>The protagonist is not within reach of the NPC or document (ADR-605).</summary>
        InvestigationOutOfReach = 62,

        /// <summary>The NPC gives no answer yet, or cannot answer in its current state (ADR-605).</summary>
        TestimonyUnavailable = 63,

        /// <summary>A money movement, product or job does not follow the shop rules or definition (ADR-606).</summary>
        InvalidCommerce = 64,

        /// <summary>The protagonist is not within reach of the workplace or product (ADR-606).</summary>
        CommerceOutOfReach = 65,

        /// <summary>The shopkeeper is not attending the shop (ADR-606).</summary>
        ShopUnattended = 66,

        InsufficientFunds = 67,

        /// <summary>An unsold product cannot be taken (ADR-606).</summary>
        ItemNotOwned = 68,

        /// <summary>The job is already being done or was paid this loop (ADR-606).</summary>
        WorkUnavailable = 69,

        AlreadySold = 70,

        /// <summary>The ending is not a known test ending or not the protagonist's (ADR-607).</summary>
        InvalidEnding = 71,

        /// <summary>The ending was already recorded in this loop (ADR-607).</summary>
        EndingAlreadyRecorded = 72,

        InvalidWind = 73,
        WindPending = 74,

        /// <summary>A report or expiry that does not fit the current time stop (ADR-613).</summary>
        InvalidTimeStop = 75,

        /// <summary>The x-ray vision has not reached its end yet (ADR-614).</summary>
        XRayNotExpired = 76,

        /// <summary>The NPC is too far away to read its memory (ADR-615).</summary>
        MemoryOutOfReach = 77,

        /// <summary>The NPC has no unread experience (ADR-615).</summary>
        NoMemoryToRead = 78,

        /// <summary>Nothing unseen that is over happened within reach (ADR-616).</summary>
        NoAfterimageHere = 79,

        /// <summary>The invisibility has time left (ADR-617).</summary>
        InvisibilityNotExpired = 80,

        /// <summary>No such device, or it cannot do this (ADR-618).</summary>
        InvalidDevice = 81,

        /// <summary>The protagonist is too far away from the device (ADR-618).</summary>
        DeviceOutOfReach = 82,

        /// <summary>The breaker that supplies the device is off (ADR-618).</summary>
        DeviceWithoutPower = 83,

        /// <summary>The device is already in the requested state (ADR-618).</summary>
        DeviceUnchanged = 84,

        /// <summary>The camera has nothing that was not read yet (ADR-618).</summary>
        NoRecordingToRead = 85,

        /// <summary>The protagonist has not heard the testimony in this loop, so there is nothing to pass on (ADR-619).</summary>
        NoStatementToReport = 86,

        /// <summary>The assessor was already told the testimony in this loop (ADR-619).</summary>
        StatementAlreadyReported = 87,

        /// <summary>The record card is still blank: there is nothing to read or to hand in (ADR-623).</summary>
        RecordCardBlank = 88,

        /// <summary>No such facility, or the change does not fit its definition (ADR-629).</summary>
        InvalidFacility = 89,

        /// <summary>The protagonist is too far away from the facility's door (ADR-629).</summary>
        FacilityOutOfReach = 90,

        /// <summary>The door is locked and cannot be opened from outside (ADR-629).</summary>
        FacilityLocked = 91,

        /// <summary>The facility is already in the requested state (ADR-629).</summary>
        FacilityUnchanged = 92,

        /// <summary>A transaction key is already recorded for another movement (ADR-631).</summary>
        LedgerKeyConflict = 93,

        /// <summary>A crime, report, case or dispatch change does not fit the actual state (ADR-632).</summary>
        InvalidCrime = 94,

        /// <summary>An arrest or release does not fit the actual state (ADR-633).</summary>
        InvalidCustody = 95,

        /// <summary>A ride change does not fit the actual state (ADR-634).</summary>
        InvalidTransit = 96,

        /// <summary>No bus stands at the stop now (ADR-634).</summary>
        BusNotAtStop = 97,

        /// <summary>The bus door is too far away (ADR-634).</summary>
        BusOutOfReach = 98,

        /// <summary>The actor sits in the bus and cannot do this until it arrives (ADR-634).</summary>
        ActorRiding = 99,

        /// <summary>The actor still holds an object by telekinesis and cannot board (ADR-634).</summary>
        ActorControlling = 100,
    }
}
