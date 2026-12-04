namespace PastFuture.Domain.Items
{
    public enum ItemPlacementResult
    {
        Completed = 0,
        UnknownItem = 1,
        InvalidActor = 2,

        /// <summary>Someone already holds the item (no simultaneous possession, 16-2).</summary>
        AlreadyHeld = 3,

        /// <summary>The actor already holds as many items as allowed (M1: one).</summary>
        HandsFull = 4,

        /// <summary>The actor tried to drop an item it does not hold.</summary>
        NotHolding = 5,

        /// <summary>A resting position was reported for an item that is not lying in the world.</summary>
        NotInWorld = 6,
    }
}
