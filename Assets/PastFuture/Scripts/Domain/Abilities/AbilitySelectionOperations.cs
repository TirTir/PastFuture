using System;
using System.Collections.Generic;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Abilities
{
    /// <summary>
    /// Change-set operations on the loop's ability selection and their rules (Handover 1절 "한 능력만 선택",
    /// 16-9 "선택→승인→초기 효과 등록→실제 완료", 16-15 "선택/초기 효과 등록 원자화, 중복 선택 및 재실행 금지"; ADR-582):
    /// <list type="bullet">
    /// <item>The choices are prepared once, by the initial world.</item>
    /// <item>Only the selector (the protagonist) chooses, only while the choice is open, and only one of the offered
    /// objects. Choosing moves the loop to "applying the initial effect" in the same commit: the choice and the
    /// registration of its initial effect are one transaction.</item>
    /// <item>A second choice in the same loop is refused, also after the initial effect.</item>
    /// <item>The initial effect completes once, for the chosen ability only.</item>
    /// </list>
    /// </summary>
    public static class AbilitySelectionOperations
    {
        /// <summary>Opens the choice for <paramref name="selector"/>. Initial world only.</summary>
        public static WorldOperation Offer(EntityId selector, IEnumerable<AbilityOption> options)
        {
            if (!selector.IsValid)
            {
                throw new ArgumentException("Selector must be a valid entity.", nameof(selector));
            }

            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            var list = new List<AbilityOption>(options);
            if (list.Count == 0)
            {
                throw new ArgumentException("At least one option is needed.", nameof(options));
            }

            var abilities = new HashSet<AbilityId>();
            var items = new HashSet<EntityId>();
            foreach (var option in list)
            {
                if (!option.Ability.IsValid || !option.SelectionItem.IsValid)
                {
                    throw new ArgumentException("Options need a valid ability and object.", nameof(options));
                }

                if (!abilities.Add(option.Ability) || !items.Add(option.SelectionItem))
                {
                    throw new ArgumentException($"Option {option} repeats an ability or an object.", nameof(options));
                }
            }

            return new OfferOperation(selector, list.ToArray());
        }

        /// <summary>Marks a test-fixture loop that offers no choice. Initial world only.</summary>
        public static WorldOperation OfferNothing(EntityId selector)
        {
            if (!selector.IsValid)
            {
                throw new ArgumentException("Selector must be a valid entity.", nameof(selector));
            }

            return new OfferNothingOperation(selector);
        }

        /// <summary>
        /// Test fixtures only (ADR-583): the loop starts with <paramref name="ability"/> already chosen and completed, without
        /// a choice and without its initial effect. Initial world only.
        /// </summary>
        public static WorldOperation PreselectForTest(EntityId selector, AbilityId ability)
        {
            if (!selector.IsValid)
            {
                throw new ArgumentException("Selector must be a valid entity.", nameof(selector));
            }

            if (!ability.IsValid)
            {
                throw new ArgumentException("Ability must be valid.", nameof(ability));
            }

            return new PreselectOperation(selector, ability);
        }

        /// <summary>
        /// <paramref name="actor"/> chooses the ability of <paramref name="selectionItem"/>, as requested by
        /// <paramref name="command"/>. Registers the initial effect (status ApplyingInitialEffect).
        /// </summary>
        public static WorldOperation Select(EntityId actor, EntityId selectionItem, CommandId command) =>
            new SelectOperation(actor, selectionItem, command);

        /// <summary>Completes the initial effect of <paramref name="ability"/>, which must be the pending one.</summary>
        public static WorldOperation CompleteInitialEffect(
            AbilityId ability,
            InitialAbilityEffectOutcome outcome,
            WorldRuleViolation violation = WorldRuleViolation.None)
        {
            if (!ability.IsValid)
            {
                throw new ArgumentException("Ability must be valid.", nameof(ability));
            }

            if (outcome == InitialAbilityEffectOutcome.None || !Enum.IsDefined(typeof(InitialAbilityEffectOutcome), outcome))
            {
                throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "A completed effect needs an outcome.");
            }

            return new CompleteInitialEffectOperation(ability, outcome, violation);
        }

        private static void Replace(RuntimeWorldState world, WorldOperationContext context, AbilitySelectionStore.State next)
        {
            var store = world.Abilities;
            var before = store.Current;
            store.Set(next);
            context.RecordUndo(() => store.Set(before));
        }

        private static WorldRuleViolation CheckActor(RuntimeWorldState world, EntityId entity)
        {
            if (!world.Entities.TryGetKind(entity, out var kind))
            {
                return WorldRuleViolation.UnknownEntity;
            }

            return kind == EntityKind.Actor ? WorldRuleViolation.None : WorldRuleViolation.EntityKindMismatch;
        }

        private sealed class OfferOperation : WorldOperation
        {
            private readonly EntityId _selector;
            private readonly AbilityOption[] _options;

            public OfferOperation(EntityId selector, AbilityOption[] options)
            {
                _selector = selector;
                _options = options;
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (world.Abilities.Status != AbilitySelectionStatus.None)
                {
                    return WorldRuleViolation.AbilitySelectionAlreadyPrepared;
                }

                var actor = CheckActor(world, _selector);
                if (actor != WorldRuleViolation.None)
                {
                    return actor;
                }

                foreach (var option in _options)
                {
                    if (!world.Entities.Contains(option.SelectionItem))
                    {
                        return WorldRuleViolation.UnknownEntity;
                    }
                }

                Replace(world, context, world.Abilities.Current.Offered(_selector, (AbilityOption[])_options.Clone()));
                return WorldRuleViolation.None;
            }
        }

        private sealed class OfferNothingOperation : WorldOperation
        {
            private readonly EntityId _selector;

            public OfferNothingOperation(EntityId selector) => _selector = selector;

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (world.Abilities.Status != AbilitySelectionStatus.None)
                {
                    return WorldRuleViolation.AbilitySelectionAlreadyPrepared;
                }

                var actor = CheckActor(world, _selector);
                if (actor != WorldRuleViolation.None)
                {
                    return actor;
                }

                Replace(world, context, world.Abilities.Current.NotOffered(_selector));
                return WorldRuleViolation.None;
            }
        }

        private sealed class PreselectOperation : WorldOperation
        {
            private readonly EntityId _selector;
            private readonly AbilityId _ability;

            public PreselectOperation(EntityId selector, AbilityId ability)
            {
                _selector = selector;
                _ability = ability;
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (world.Abilities.Status != AbilitySelectionStatus.None)
                {
                    return WorldRuleViolation.AbilitySelectionAlreadyPrepared;
                }

                var actor = CheckActor(world, _selector);
                if (actor != WorldRuleViolation.None)
                {
                    return actor;
                }

                Replace(world, context, world.Abilities.Current.Preselected(_selector, _ability, context.Time));
                return WorldRuleViolation.None;
            }
        }

        private sealed class SelectOperation : WorldOperation
        {
            private readonly EntityId _actor;
            private readonly EntityId _item;
            private readonly CommandId _command;

            public SelectOperation(EntityId actor, EntityId item, CommandId command)
            {
                _actor = actor;
                _item = item;
                _command = command;
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var store = world.Abilities;
                switch (store.Status)
                {
                    case AbilitySelectionStatus.AwaitingSelection:
                        break;
                    case AbilitySelectionStatus.ApplyingInitialEffect:
                    case AbilitySelectionStatus.Completed:
                        return WorldRuleViolation.AbilityAlreadySelected;
                    default:
                        return WorldRuleViolation.AbilitySelectionNotOpen;
                }

                if (!_actor.IsValid || _actor != store.Selector)
                {
                    return WorldRuleViolation.NotAbilitySelector;
                }

                if (!store.TryGetOptionByItem(_item, out var option))
                {
                    return WorldRuleViolation.NotASelectionItem;
                }

                Replace(world, context, store.Current.Chosen(option, _command, context.Time));
                context.Emit(WorldEventType.AbilitySelected, option.SelectionItem, _actor);
                return WorldRuleViolation.None;
            }
        }

        private sealed class CompleteInitialEffectOperation : WorldOperation
        {
            private readonly AbilityId _ability;
            private readonly InitialAbilityEffectOutcome _outcome;
            private readonly WorldRuleViolation _violation;

            public CompleteInitialEffectOperation(AbilityId ability, InitialAbilityEffectOutcome outcome, WorldRuleViolation violation)
            {
                _ability = ability;
                _outcome = outcome;
                _violation = violation;
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var store = world.Abilities;
                if (store.Status != AbilitySelectionStatus.ApplyingInitialEffect || store.Selected != _ability)
                {
                    return WorldRuleViolation.InitialEffectNotPending;
                }

                Replace(world, context, store.Current.EffectCompleted(_outcome, _violation, context.Time));
                context.Emit(WorldEventType.AbilityInitialEffectCompleted, store.SelectedItem, store.Selector);
                return WorldRuleViolation.None;
            }
        }
    }
}
