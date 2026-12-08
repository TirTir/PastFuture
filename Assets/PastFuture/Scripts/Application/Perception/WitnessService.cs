using System;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Perception;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Application.Perception
{
    /// <summary>
    /// Phase 3 work of the loop's perception rule (ADR-600): resolves each recorded stimulus into actual witnesses, then
    /// credits perceived rescues of hazards that settled without injury. Registered by <see cref="Loops.LoopRuntime"/>
    /// only when the loop defines perception, so a prediction sandbox runs the same rule.
    /// </summary>
    public sealed class WitnessService : IStateReactionWork
    {
        public WitnessService(SimulationCoordinator simulation, PerceptionProfile profile)
        {
            if (simulation == null) throw new ArgumentNullException(nameof(simulation));
            var saved = simulation.World.Perception.Profile;
            if (profile == null)
            {
                if (saved != null) throw new ArgumentException("The saved world has perception that its definition does not.");
                return;
            }

            if (!profile.Equals(saved)) throw new ArgumentException("Saved perception differs from its definition.");
            simulation.RegisterStateReactionWork(this);
        }

        public string Name => "Perception.Witness";

        public bool HasWork(RuntimeWorldState world, GameTime time)
        {
            foreach (var stimulus in world.Perception.Stimuli) if (!stimulus.IsResolved && stimulus.Time <= time) return true;
            return PerceptionOperations.PendingRescues(world).Count > 0;
        }

        public void React(StateReactionContext context)
        {
            var change = context.BeginChange();
            foreach (var stimulus in context.World.Perception.Stimuli)
                if (!stimulus.IsResolved && stimulus.Time <= context.Now) change.Add(PerceptionOperations.Resolve(stimulus.Id, context.ExecutionSequence));
            foreach (var hazard in context.World.FallingHazards.GetAll())
                if (PerceptionOperations.IsRescued(context.World, hazard.Item)) change.Add(PerceptionOperations.CreditRescue(hazard.Item, context.ExecutionSequence));
            var result = context.Commit(change.Build());
            if (!result.IsCommitted && result.Status != WorldCommitStatus.NoChange)
                throw new InvalidOperationException("Perception reaction failed: " + result);
        }
    }
}
