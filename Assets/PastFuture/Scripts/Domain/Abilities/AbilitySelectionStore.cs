using System;
using System.Collections.Generic;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Abilities
{
    /// <summary>Where the loop is in choosing its one ability (Handover 16-15 SelectionStatus / InitialEffectStatus, ADR-582).</summary>
    public enum AbilitySelectionStatus
    {
        /// <summary>The world was not prepared from a loop definition (unit-test worlds).</summary>
        None = 0,

        /// <summary>The start-room choices are offered; nothing chosen yet.</summary>
        AwaitingSelection = 1,

        /// <summary>One ability was chosen and its initial effect is registered but not yet applied.</summary>
        ApplyingInitialEffect = 2,

        /// <summary>The initial effect has run (whatever its outcome). The choice is final for this loop.</summary>
        Completed = 3,

        /// <summary>Test-fixture definitions only: the loop offers no choice. Not a game route (Handover 1절: undecided).</summary>
        NotOffered = 4,
    }

    /// <summary>How the initial effect of the chosen ability ended (ADR-582).</summary>
    public enum InitialAbilityEffectOutcome
    {
        None = 0,

        /// <summary>The effect's operations were committed together with the completion.</summary>
        Applied = 1,

        /// <summary>No initial effect is defined for the ability yet; only the completion was committed.</summary>
        NoEffectDefined = 2,

        /// <summary>The world refused the effect; the attempt is recorded (16-4 "실제로 수행된 실패 시도").</summary>
        EffectRejected = 3,

        /// <summary>The effect handler threw; the completion is recorded so the loop does not stay blocked.</summary>
        HandlerFault = 4,

        /// <summary>
        /// Test fixtures only: the ability was preselected by the definition and no initial effect ran (ADR-583,
        /// <see cref="AbilitySelectionStatus.Completed"/> without a choice).
        /// </summary>
        SkippedTestOnly = 5,
    }

    /// <summary>
    /// The loop's ability selection state (Handover 16-15 AbilitySelectionState, 16-2 Ability store; ADR-582): the
    /// selector (the protagonist), the offered choices, the chosen ability with the Command and time that chose it, and
    /// the initial effect's status. Part of <see cref="RuntimeWorldState"/> so that the choice and the registration of its
    /// initial effect commit atomically with other world changes. Read here; changed only through
    /// <see cref="AbilitySelectionOperations"/>. Not thread-safe.
    /// </summary>
    public sealed class AbilitySelectionStore
    {
        private State _state = State.Empty;

        internal AbilitySelectionStore()
        {
        }

        public AbilitySelectionStatus Status => _state.Status;

        /// <summary>The only actor who may choose (the protagonist); None before the store is prepared.</summary>
        public EntityId Selector => _state.Selector;

        public IReadOnlyList<AbilityOption> Options => _state.Options;

        /// <summary>The chosen ability, or <see cref="AbilityId.None"/>.</summary>
        public AbilityId Selected => _state.Selected;

        /// <summary>The object that was selected, or None.</summary>
        public EntityId SelectedItem => _state.SelectedItem;

        /// <summary>The Command that made the choice (16-15 SelectionCommandId), or None.</summary>
        public CommandId SelectionCommand => _state.SelectionCommand;

        /// <summary>When the choice was committed (16-15 SelectionTime). Meaningful only after a choice.</summary>
        public GameTime SelectionTime => _state.SelectionTime;

        public InitialAbilityEffectOutcome InitialEffectOutcome => _state.InitialEffectOutcome;

        /// <summary>Why the world refused the initial effect, if it did.</summary>
        public WorldRuleViolation InitialEffectViolation => _state.InitialEffectViolation;

        /// <summary>When the initial effect completed. Meaningful only when <see cref="Status"/> is Completed.</summary>
        public GameTime InitialEffectTime => _state.InitialEffectTime;

        public bool TryGetOptionByItem(EntityId item, out AbilityOption option)
        {
            foreach (var candidate in _state.Options)
            {
                if (candidate.SelectionItem == item)
                {
                    option = candidate;
                    return true;
                }
            }

            option = default;
            return false;
        }

        internal State Current => _state;

        internal void Set(State state) => _state = state ?? throw new ArgumentNullException(nameof(state));

        /// <summary>Immutable snapshot of the store; operations replace it whole and undo restores the previous one.</summary>
        internal sealed class State
        {
            internal static readonly State Empty = new State(
                AbilitySelectionStatus.None,
                EntityId.None,
                Array.Empty<AbilityOption>(),
                AbilityId.None,
                EntityId.None,
                CommandId.None,
                GameTime.Start,
                InitialAbilityEffectOutcome.None,
                WorldRuleViolation.None,
                GameTime.Start);

            internal State(
                AbilitySelectionStatus status,
                EntityId selector,
                AbilityOption[] options,
                AbilityId selected,
                EntityId selectedItem,
                CommandId selectionCommand,
                GameTime selectionTime,
                InitialAbilityEffectOutcome initialEffectOutcome,
                WorldRuleViolation initialEffectViolation,
                GameTime initialEffectTime)
            {
                Status = status;
                Selector = selector;
                Options = options;
                Selected = selected;
                SelectedItem = selectedItem;
                SelectionCommand = selectionCommand;
                SelectionTime = selectionTime;
                InitialEffectOutcome = initialEffectOutcome;
                InitialEffectViolation = initialEffectViolation;
                InitialEffectTime = initialEffectTime;
            }

            internal AbilitySelectionStatus Status { get; }

            internal EntityId Selector { get; }

            internal AbilityOption[] Options { get; }

            internal AbilityId Selected { get; }

            internal EntityId SelectedItem { get; }

            internal CommandId SelectionCommand { get; }

            internal GameTime SelectionTime { get; }

            internal InitialAbilityEffectOutcome InitialEffectOutcome { get; }

            internal WorldRuleViolation InitialEffectViolation { get; }

            internal GameTime InitialEffectTime { get; }

            internal State Offered(EntityId selector, AbilityOption[] options) =>
                new State(AbilitySelectionStatus.AwaitingSelection, selector, options, Selected, SelectedItem, SelectionCommand, SelectionTime, InitialEffectOutcome, InitialEffectViolation, InitialEffectTime);

            internal State NotOffered(EntityId selector) =>
                new State(AbilitySelectionStatus.NotOffered, selector, Array.Empty<AbilityOption>(), Selected, SelectedItem, SelectionCommand, SelectionTime, InitialEffectOutcome, InitialEffectViolation, InitialEffectTime);

            internal State Preselected(EntityId selector, AbilityId ability, GameTime time) =>
                new State(AbilitySelectionStatus.Completed, selector, Array.Empty<AbilityOption>(), ability, EntityId.None, CommandId.None, time, InitialAbilityEffectOutcome.SkippedTestOnly, WorldRuleViolation.None, time);

            internal State Chosen(AbilityOption option, CommandId command, GameTime time) =>
                new State(AbilitySelectionStatus.ApplyingInitialEffect, Selector, Options, option.Ability, option.SelectionItem, command, time, InitialEffectOutcome, InitialEffectViolation, InitialEffectTime);

            internal State EffectCompleted(InitialAbilityEffectOutcome outcome, WorldRuleViolation violation, GameTime time) =>
                new State(AbilitySelectionStatus.Completed, Selector, Options, Selected, SelectedItem, SelectionCommand, SelectionTime, outcome, violation, time);
        }
    }
}
