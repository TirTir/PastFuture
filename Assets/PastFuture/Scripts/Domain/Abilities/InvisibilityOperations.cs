using System;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Abilities
{
    /// <summary>
    /// Change-set operations of AB_006 (ADR-617): the ability's living owner is invisible once at a time, until it ends it or
    /// the duration is over. What the others then notice is decided where they perceive, not here.
    /// </summary>
    public static class InvisibilityOperations
    {
        public static WorldOperation Begin(EntityId actor, CommandId command, bool initial = false) => new BeginOperation(actor, command, initial);

        /// <summary>The owner ends its own use. The initial moment cannot be ended.</summary>
        public static WorldOperation Stop(long id, EntityId actor, CommandId command) =>
            new EndOperation(id, actor, AbilityActivationEndReason.Released, command);

        /// <summary>The invisibility reached <see cref="InvisibilityState.ExpiresAt"/>.</summary>
        public static WorldOperation Expire(long id) =>
            new EndOperation(id, EntityId.None, AbilityActivationEndReason.DurationElapsed, CommandId.None);

        private sealed class BeginOperation : WorldOperation
        {
            private readonly EntityId _actor;
            private readonly CommandId _command;
            private readonly bool _initial;

            public BeginOperation(EntityId actor, CommandId command, bool initial)
            {
                if (initial == command.IsValid)
                {
                    throw new ArgumentException("A use needs its Command; the initial moment has none.", nameof(command));
                }

                _actor = actor;
                _command = command;
                _initial = initial;
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var selection = world.Abilities;
                if (selection.Selector != _actor)
                {
                    return WorldRuleViolation.NotAbilityOwner;
                }

                var status = _initial ? AbilitySelectionStatus.ApplyingInitialEffect : AbilitySelectionStatus.Completed;
                if (selection.Selected != InvisibilityAbility.Id || selection.Status != status)
                {
                    return WorldRuleViolation.AbilityNotAvailable;
                }

                if (world.Health.IsDead(_actor))
                {
                    return WorldRuleViolation.ActorDead;
                }

                var store = world.Invisibility;
                if (store.Active != null)
                {
                    return WorldRuleViolation.ActivationLimitReached;
                }

                var activation = 0L;
                if (!_initial)
                {
                    // The use is on the actor itself, so the actor is also its target.
                    var before = world.Activations.Current;
                    activation = before.NextId;
                    world.Activations.Set(before.Started(new AbilityActivation(activation, InvisibilityAbility.Id, _actor, _actor, context.Time,
                        _command, AbilityActivationStatus.Active, context.Time, AbilityActivationEndReason.None, CommandId.None)));
                    context.RecordUndo(() => world.Activations.Set(before));
                    context.Emit(WorldEventType.AbilityActivationStarted, _actor, _actor);
                }

                var id = store.NextId;
                store.Set(checked(id + 1), new InvisibilityState(id, _actor, _initial, activation, context.Time));
                context.RecordUndo(() => store.Set(id, null));
                context.Emit(WorldEventType.InvisibilityChanged, _actor, _actor);
                return WorldRuleViolation.None;
            }
        }

        private sealed class EndOperation : WorldOperation
        {
            private readonly long _id;
            private readonly EntityId _actor;
            private readonly AbilityActivationEndReason _reason;
            private readonly CommandId _command;

            public EndOperation(long id, EntityId actor, AbilityActivationEndReason reason, CommandId command)
            {
                _id = id;
                _actor = actor;
                _reason = reason;
                _command = command;
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var store = world.Invisibility;
                var state = store.Active;
                if (state == null || state.Id != _id)
                {
                    return WorldRuleViolation.UnknownActivation;
                }

                if (_reason == AbilityActivationEndReason.Released && (state.IsInitial || state.Actor != _actor))
                {
                    return WorldRuleViolation.NotActivationOwner;
                }

                if (_reason == AbilityActivationEndReason.DurationElapsed && context.Time < state.ExpiresAt)
                {
                    return WorldRuleViolation.InvisibilityNotExpired;
                }

                if (!state.IsInitial)
                {
                    if (!world.Activations.TryGetActive(state.Activation, out var activation))
                    {
                        return WorldRuleViolation.UnknownActivation;
                    }

                    var before = world.Activations.Current;
                    world.Activations.Set(before.Finished(activation.Ended(context.Time, _reason, _command)));
                    context.RecordUndo(() => world.Activations.Set(before));
                    context.Emit(WorldEventType.AbilityActivationEnded, state.Actor, state.Actor);
                }

                store.Set(store.NextId, null);
                context.RecordUndo(() => store.Set(store.NextId, state));
                context.Emit(WorldEventType.InvisibilityChanged, state.Actor, state.Actor);
                return WorldRuleViolation.None;
            }
        }
    }
}
