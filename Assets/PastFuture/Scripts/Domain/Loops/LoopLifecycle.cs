using PastFuture.Domain.Abilities;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Loops
{
    /// <summary>
    /// Lifecycle of one loop (Handover 16-15, ADR-581 subset up to Running). Values are stable (saved later).
    /// TerminationRequested, Finalizing, Archived and TransitionFaulted come with death and restart (M2 step 6).
    /// </summary>
    public enum LoopLifecycleState
    {
        /// <summary>The candidate world is being built and validated; not active.</summary>
        Preparing = 1,

        /// <summary>The loop was activated. No work yet (wake-up presentation later); passed through at activation.</summary>
        Awakening = 2,

        /// <summary>Time is held at Day 1 07:00 while the player chooses one object (16-15 기본안).</summary>
        AwaitingAbilitySelection = 3,

        /// <summary>The choice is committed; its initial effect runs before free play (16-15).</summary>
        ApplyingInitialAbilityEffect = 4,

        /// <summary>Free play; time flows.</summary>
        Running = 5,
    }

    /// <summary>
    /// Derives the lifecycle of an active loop from its world (ADR-581). The world's ability selection is the single
    /// stored source (16-2: no value stored twice), so the lifecycle and the choice cannot disagree and a loaded world
    /// (step 7) yields the same lifecycle.
    /// </summary>
    public static class LoopLifecycle
    {
        public static LoopLifecycleState Of(RuntimeWorldState world)
        {
            switch (world.Abilities.Status)
            {
                case AbilitySelectionStatus.AwaitingSelection:
                    return LoopLifecycleState.AwaitingAbilitySelection;
                case AbilitySelectionStatus.ApplyingInitialEffect:
                    return LoopLifecycleState.ApplyingInitialAbilityEffect;
                case AbilitySelectionStatus.Completed:
                case AbilitySelectionStatus.NotOffered:
                    return LoopLifecycleState.Running;
                default:
                    return LoopLifecycleState.Preparing;
            }
        }

        /// <summary>True while game time must stand still at the current instant (selection and initial effect).</summary>
        public static bool HoldsTime(LoopLifecycleState state) =>
            state == LoopLifecycleState.AwaitingAbilitySelection || state == LoopLifecycleState.ApplyingInitialAbilityEffect;
    }
}
