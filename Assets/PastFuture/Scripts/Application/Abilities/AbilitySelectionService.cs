using System;
using System.Collections.Generic;
using PastFuture.Application.Commands;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Application.Abilities
{
    /// <summary>
    /// The loop's start-room choice (Handover 16-9 "선택→승인→초기 효과 등록→실제 완료", 16-15; ADR-582):
    /// <list type="bullet">
    /// <item><see cref="SelectAbilityCommand"/> (<c>Ability.Select</c>) commits the choice and registers its initial
    /// effect in one transaction (Domain rules in <see cref="AbilitySelectionOperations"/>).</item>
    /// <item>At the next boundary, phase 0 runs the initial effect of the chosen ability once, caused by the selection
    /// Command, and commits its completion. Abilities without an effect handler complete with NoEffectDefined.</item>
    /// <item>While the loop waits for the choice or its initial effect, game time is held at the current instant
    /// (16-15 기본안 "시작 방 선택 중 Day 1 07:00 동결"); Commands are still processed. The hold follows the world, so a
    /// service created over a world in any state holds exactly when it should.</item>
    /// </list>
    /// One per loop; dispose it with the loop.
    /// </summary>
    public sealed class AbilitySelectionService : IDisposable
    {
        public const string HoldReason = "Loop.AbilitySelection";

        private readonly SimulationCoordinator _simulation;
        private readonly Dictionary<AbilityId, AbilityDefinition> _definitions = new Dictionary<AbilityId, AbilityDefinition>();
        private readonly List<AbilityDefinition> _ordered = new List<AbilityDefinition>();
        private readonly Dictionary<AbilityId, IInitialAbilityEffectHandler> _effects = new Dictionary<AbilityId, IInitialAbilityEffectHandler>();
        private GameClock.HoldToken _hold;
        private bool _disposed;

        public AbilitySelectionService(SimulationCoordinator simulation, IEnumerable<AbilityDefinition> definitions)
        {
            _simulation = simulation ?? throw new ArgumentNullException(nameof(simulation));
            if (definitions == null)
            {
                throw new ArgumentNullException(nameof(definitions));
            }

            foreach (var definition in definitions)
            {
                if (definition == null)
                {
                    throw new ArgumentException("Definitions must not contain null.", nameof(definitions));
                }

                _definitions.Add(definition.Id, definition);
                _ordered.Add(definition);
            }

            foreach (var option in simulation.World.Abilities.Options)
            {
                if (!_definitions.TryGetValue(option.Ability, out var definition) || definition.SelectionItem != option.SelectionItem)
                {
                    throw new ArgumentException($"The world offers {option}, which the definitions do not describe.", nameof(definitions));
                }
            }

            simulation.RegisterHandler(SelectAbilityCommand.TypeName, new SelectHandler());
            simulation.RegisterLifecycleWork(new InitialEffectWork(this));
            UpdateHold();
        }

        public IReadOnlyList<AbilityDefinition> Definitions => _ordered;

        /// <summary>True while this service holds game time (choice or initial effect pending).</summary>
        public bool IsHoldingTime => _hold != null && _hold.IsActive;

        public LoopLifecycleState Lifecycle => LoopLifecycle.Of(_simulation.World);

        public bool TryGetDefinition(AbilityId ability, out AbilityDefinition definition) => _definitions.TryGetValue(ability, out definition);

        /// <summary>Supplies the initial effect of one defined ability. One handler per ability.</summary>
        public void RegisterInitialEffect(AbilityId ability, IInitialAbilityEffectHandler handler)
        {
            if (!_definitions.ContainsKey(ability))
            {
                throw new ArgumentException($"{ability} is not defined for this loop.", nameof(ability));
            }

            if (handler == null)
            {
                throw new ArgumentNullException(nameof(handler));
            }

            if (_effects.ContainsKey(ability))
            {
                throw new InvalidOperationException($"An initial effect for {ability} is already registered.");
            }

            _effects.Add(ability, handler);
        }

        /// <summary>Submits the player's choice of <paramref name="selectionItem"/>. The result comes with the receipt.</summary>
        public CommandSubmission Select(EntityId actor, EntityId selectionItem) =>
            _simulation.Submit(CommandSource.Player, actor, new SelectAbilityCommand(selectionItem));

        /// <summary>The receipt of a choice once it was processed (ADR-601, for the start-room view).</summary>
        public bool TryGetReceipt(CommandId command, out CommandReceipt receipt) => _simulation.TryGetReceipt(command, out receipt);

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _hold?.Dispose();
            _hold = null;
        }

        private void UpdateHold()
        {
            if (_disposed)
            {
                return;
            }

            var holds = LoopLifecycle.HoldsTime(LoopLifecycle.Of(_simulation.World));
            if (holds && _hold == null)
            {
                _hold = _simulation.HoldTime(HoldReason);
            }
            else if (!holds && _hold != null)
            {
                _hold.Dispose();
                _hold = null;
            }
        }

        private sealed class SelectHandler : ICommandHandler
        {
            public CommandHandlerResult Handle(CommandContext context)
            {
                if (!(context.Command.Payload is SelectAbilityCommand command))
                {
                    return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
                }

                var change = context.BeginChange()
                    .Add(AbilitySelectionOperations.Select(context.Command.Actor, command.SelectionItem, context.Command.Id))
                    .Build();
                return CommandHandlerResult.FromCommit(context.Commit(change));
            }
        }

        private sealed class InitialEffectWork : ILifecycleWork
        {
            private readonly AbilitySelectionService _service;

            public InitialEffectWork(AbilitySelectionService service) => _service = service;

            public string Name => "Ability.InitialEffect";

            public bool HasWork(RuntimeWorldState world) => world.Abilities.Status == AbilitySelectionStatus.ApplyingInitialEffect;

            public void Run(LifecycleContext context)
            {
                var store = context.World.Abilities;
                var ability = store.Selected;
                var cause = CauseRef.FromCommand(store.SelectionCommand);
                if (!_service._effects.TryGetValue(ability, out var handler))
                {
                    CompleteOnly(context, cause, ability, InitialAbilityEffectOutcome.NoEffectDefined, WorldRuleViolation.None);
                }
                else
                {
                    var change = context.BeginChange().CausedBy(cause);
                    var planned = false;
                    try
                    {
                        handler.Plan(new InitialAbilityEffectContext(_service._definitions[ability], context.World, context.Now, change));
                        planned = true;
                    }
                    catch (Exception e)
                    {
                        context.ReportFault(e);
                        CompleteOnly(context, cause, ability, InitialAbilityEffectOutcome.HandlerFault, WorldRuleViolation.None);
                    }

                    if (planned)
                    {
                        change.Add(AbilitySelectionOperations.CompleteInitialEffect(ability, InitialAbilityEffectOutcome.Applied));
                        var result = context.Commit(change.Build());
                        if (!result.IsCommitted)
                        {
                            // A real attempt the world refused: record the attempt only (16-4).
                            CompleteOnly(context, cause, ability, InitialAbilityEffectOutcome.EffectRejected, result.Violation);
                        }
                    }
                }

                _service.UpdateHold();
            }

            private static void CompleteOnly(
                LifecycleContext context,
                CauseRef cause,
                AbilityId ability,
                InitialAbilityEffectOutcome outcome,
                WorldRuleViolation violation)
            {
                var result = context.Commit(context.BeginChange()
                    .CausedBy(cause)
                    .Add(AbilitySelectionOperations.CompleteInitialEffect(ability, outcome, violation))
                    .Build());
                if (!result.IsCommitted)
                {
                    throw new InvalidOperationException($"Could not complete the initial effect of {ability}: {result}.");
                }
            }
        }
    }
}
