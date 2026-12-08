using System;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Application.Simulation
{
    /// <summary>Logical NPC actions complete in phase 1; decisions in phase 5 submit Commands for the next boundary.</summary>
    public interface INpcSimulationWork
    {
        GameTime? NextBoundaryAfter(GameTime time);
        bool HasActionCompletions(GameTime time);
        void CompleteActions(NpcActionContext context);
        bool HasDecisions(GameTime time);
        void Decide(GameTime time);
    }

    public sealed class NpcActionContext
    {
        private readonly SimulationCoordinator _simulation;
        private bool _committed;
        internal NpcActionContext(SimulationCoordinator simulation) => _simulation = simulation;
        public GameTime Now => _simulation.ProcessingTime;
        public long ExecutionSequence => _simulation.ExecutionSequence;
        public WorldChangeSetBuilder BeginChange() => _simulation.World.BeginChange(Now);
        public WorldCommitResult Commit(WorldChangeSet change)
        {
            if (_committed || _simulation.CurrentPhase != SimulationPhase.ActionsAndObservations)
                throw new InvalidOperationException("NPC action completion may commit once in phase 1.");
            _committed = true;
            return _simulation.CommitForNpcAction(change);
        }
    }
}
