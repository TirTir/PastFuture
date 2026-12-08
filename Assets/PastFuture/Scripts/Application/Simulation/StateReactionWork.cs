using System;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
namespace PastFuture.Application.Simulation
{
    public interface IStateReactionWork
    {
        string Name { get; }
        bool HasWork(RuntimeWorldState world,GameTime time);
        void React(StateReactionContext context);
    }
    public sealed class StateReactionContext
    {
        private readonly SimulationCoordinator _simulation;
        private bool _committed;
        internal StateReactionContext(SimulationCoordinator simulation,long sequence){_simulation=simulation;ExecutionSequence=sequence;}
        public RuntimeWorldState World=>_simulation.World;
        public GameTime Now=>_simulation.ProcessingTime;
        public long ExecutionSequence { get; }
        public WorldChangeSetBuilder BeginChange()=>World.BeginChange(Now);
        public WorldCommitResult Commit(WorldChangeSet change)
        {
            if(_committed||_simulation.CurrentPhase!=SimulationPhase.StateReactions)throw new InvalidOperationException("State reactions commit once in phase 3.");
            _committed=true;return _simulation.CommitForStateReaction(change);
        }
    }
}
