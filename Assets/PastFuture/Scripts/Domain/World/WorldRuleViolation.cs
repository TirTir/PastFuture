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
    }
}
