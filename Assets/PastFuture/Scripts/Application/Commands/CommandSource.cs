namespace PastFuture.Application.Commands
{
    /// <summary>Who submitted a Command (Handover 16-4 SourceType; ADR-049 title, ADR-579).</summary>
    public enum CommandSource
    {
        Player = 1,
        Npc = 2,

        /// <summary>A validated physics observation that changes the world (16-17); processed in phase 1.</summary>
        PhysicsAdapter = 3,

        ScheduledEvent = 4,
        System = 5,
        Debug = 6,
    }
}
