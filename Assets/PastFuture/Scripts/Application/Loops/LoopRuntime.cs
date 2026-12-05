using System;
using PastFuture.Application.Abilities;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Application.Loops
{
    /// <summary>
    /// One running loop (Handover 16-15 LoopRuntimeState, ADR-581 subset): its id, definition, actual world, the clock and
    /// coordinator that are the world's single writer, and the ability choice. Created only by
    /// <see cref="SessionRuntime"/>. Construction is the lifecycle up to activation: Preparing (build and validate a fresh
    /// candidate world) → Awakening (create the simulation and loop services; no other work yet) → AwaitingAbilitySelection
    /// with time held, or Running for test-fixture definitions without a choice. After that the lifecycle is read from the
    /// world (<see cref="LoopLifecycle"/>). ExecutionGeneration, RNG and termination come in step 6.
    /// </summary>
    public sealed class LoopRuntime : IDisposable
    {
        internal LoopRuntime(SessionId session, LoopId id, SessionDefinition definition)
        {
            if (definition == null)
            {
                throw new ArgumentNullException(nameof(definition));
            }

            Id = id;
            Definition = definition.Loop;
            World = InitialWorldBuilder.Build(session, id, definition);
            Simulation = new SimulationCoordinator(World, new GameClock());
            Abilities = new AbilitySelectionService(Simulation, Definition.Abilities);
            if (Abilities.TryGetDefinition(TelekinesisAbility.Id, out _))
            {
                // AB_009's initial effect (ADR-584). The other eight have none yet (NoEffectDefined, ADR-582).
                Abilities.RegisterInitialEffect(TelekinesisAbility.Id, new TelekinesisInitialEffect());
            }
        }

        public LoopId Id { get; }

        public LoopDefinition Definition { get; }

        /// <summary>The loop's actual world. Read it; change it through Commands (ADR-577, ADR-579).</summary>
        public RuntimeWorldState World { get; }

        public SimulationCoordinator Simulation { get; }

        public AbilitySelectionService Abilities { get; }

        public EntityId Protagonist => Definition.Protagonist;

        public LoopLifecycleState Lifecycle => LoopLifecycle.Of(World);

        public void Dispose() => Abilities.Dispose();

        public override string ToString() => $"{Id} {Lifecycle} ({World})";
    }
}
