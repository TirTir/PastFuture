using System;
using PastFuture.Domain.Loops;

namespace PastFuture.Application.Loops
{
    /// <summary>What <see cref="SessionRuntime.AdvanceToNextLoop"/> did (ADR-585).</summary>
    public sealed class LoopTransitionResult
    {
        internal LoopTransitionResult(LoopTransitionRecord transition, LoopRuntime activated, Exception error)
        {
            Transition = transition;
            Activated = activated;
            Error = error;
        }

        public LoopTransitionRecord Transition { get; }

        /// <summary>The new active loop; null if the transition failed.</summary>
        public LoopRuntime Activated { get; }

        /// <summary>Why the transition failed; null if it succeeded.</summary>
        public Exception Error { get; }

        public bool Succeeded => Activated != null;

        public override string ToString() => Succeeded ? $"{Transition} → {Activated.Id}" : $"{Transition} failed: {Error?.Message}";
    }
}
