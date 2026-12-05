using PastFuture.Domain.Entities;

namespace PastFuture.Domain.Loops
{
    /// <summary>
    /// The loop's own state inside its world (Handover 16-15 LoopRuntimeState: protagonist and TerminationContext;
    /// ADR-585): who the protagonist is, set once by the initial world, and the requested termination, if any. Once a
    /// termination is requested the world is final: the simulation stops and only the loop transition follows. Read
    /// here; changed only through <see cref="LoopOperations"/> and the protagonist's death.
    /// </summary>
    public sealed class LoopStateStore
    {
        internal LoopStateStore()
        {
        }

        /// <summary>The player's actor of this loop; None before the initial world sets it.</summary>
        public EntityId Protagonist { get; private set; }

        public bool IsInitialized => Protagonist.IsValid;

        /// <summary>The requested termination, or null while the loop goes on.</summary>
        public TerminationContext Termination { get; private set; }

        public bool IsTerminationRequested => Termination != null;

        internal void SetProtagonist(EntityId protagonist) => Protagonist = protagonist;

        internal void SetTermination(TerminationContext termination) => Termination = termination;
    }
}
