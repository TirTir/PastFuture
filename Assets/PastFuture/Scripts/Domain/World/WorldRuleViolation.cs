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
    }
}
