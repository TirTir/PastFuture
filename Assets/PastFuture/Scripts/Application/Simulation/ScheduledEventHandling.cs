using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Application.Simulation
{
    /// <summary>
    /// Plans the effects of one event type when an instance comes due (Handover 16-4 EffectDefinition via the owning
    /// module's ChangeSet; ADR-059/060 titles, ADR-580). Called only by the SimulationCoordinator in phase 4.
    /// Add effect operations to <see cref="ScheduledEventContext.Change"/>; the coordinator appends the completion and
    /// commits both together. If the world refuses the effects, only the completion is committed (outcome
    /// EffectRejected). Do not commit or tick from here; Commands submitted here run at the next boundary.
    /// </summary>
    public interface IScheduledEventHandler
    {
        void Plan(ScheduledEventContext context);
    }

    /// <summary>What an event handler may use while one scheduled event runs (ADR-580).</summary>
    public sealed class ScheduledEventContext
    {
        internal ScheduledEventContext(SimulationCoordinator simulation, ScheduledEvent scheduledEvent, WorldChangeSetBuilder change, long executionSequence)
        {
            Simulation = simulation;
            Event = scheduledEvent;
            Change = change;
            ExecutionSequence = executionSequence;
        }

        /// <summary>The ExecutionSequence this event runs at, for causal trace facts (ADR-599).</summary>
        public long ExecutionSequence { get; }

        public ScheduledEvent Event { get; }

        public RuntimeWorldState World => Simulation.World;

        /// <summary>The event's exact scheduled time, at which its effects are committed.</summary>
        public GameTime Now => Simulation.ProcessingTime;

        /// <summary>The change for this event: its time and the event as a cause are already attached. Only add operations.</summary>
        public WorldChangeSetBuilder Change { get; }

        /// <summary>For submitting follow-up Commands (they run at the next boundary).</summary>
        public SimulationCoordinator Simulation { get; }
    }
}
