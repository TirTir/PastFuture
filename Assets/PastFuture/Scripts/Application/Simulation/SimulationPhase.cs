namespace PastFuture.Application.Simulation
{
    /// <summary>
    /// Processing order within one game-time boundary (Handover 16-3 Phase 0~7; ADR-034 title, ADR-579).
    /// Work found at a boundary runs in this order; work created during a boundary waits for the next one, so nothing
    /// re-enters an earlier phase at the same time.
    /// </summary>
    public enum SimulationPhase
    {
        /// <summary>0: lifecycle and integrity: registered <see cref="ILifecycleWork"/> (the initial ability effect, ADR-582).</summary>
        Lifecycle = 0,

        /// <summary>1: logical NPC action completion (ADR-593) and valid observations (physics Commands).</summary>
        ActionsAndObservations = 1,

        /// <summary>2: Commands accepted for this boundary.</summary>
        Commands = 2,

        /// <summary>3: required state reactions (care and appointments, ADR-597).</summary>
        StateReactions = 3,

        /// <summary>4: scheduled events (M2 step 3b).</summary>
        ScheduledEvents = 4,

        /// <summary>5: NPC routine decisions submit Commands for the next boundary (ADR-593).</summary>
        NpcDecisions = 5,

        /// <summary>6: general follow-up. Nothing yet.</summary>
        FollowUp = 6,

        /// <summary>7: endings and records. Nothing yet.</summary>
        EndingAndRecords = 7,
    }
}
