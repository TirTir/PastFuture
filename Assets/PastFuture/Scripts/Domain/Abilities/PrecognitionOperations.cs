using System;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Abilities
{
    /// <summary>AB_007's approved one-shot use. The forecast itself is a separate, read-only calculation (ADR-610).</summary>
    public static class PrecognitionOperations
    {
        public static readonly AbilityId Ability = new AbilityId("AB_007");

        public static WorldOperation Activate(EntityId actor, CommandId command)
        {
            if (!command.IsValid) throw new ArgumentException("Precognition requires a player Command.", nameof(command));
            return new ActivateOperation(actor, command);
        }

        private sealed class ActivateOperation : WorldOperation
        {
            private readonly EntityId _actor;
            private readonly CommandId _command;
            internal ActivateOperation(EntityId actor, CommandId command) { _actor = actor; _command = command; }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (_actor != world.Abilities.Selector) return WorldRuleViolation.NotAbilityOwner;
                if (world.Abilities.Selected != Ability || world.Abilities.Status != AbilitySelectionStatus.Completed)
                    return WorldRuleViolation.AbilityNotAvailable;
                if (world.Health.IsDead(_actor)) return WorldRuleViolation.ActorDead;
                var store = world.Activations;
                var before = store.Current;
                var activation = new AbilityActivation(before.NextId, Ability, _actor, _actor, context.Time, _command,
                    AbilityActivationStatus.Active, context.Time, AbilityActivationEndReason.None, CommandId.None);
                store.Set(before.Started(activation).Finished(activation.Ended(context.Time, AbilityActivationEndReason.InstantUse, _command)));
                context.RecordUndo(() => store.Set(before));
                context.Emit(WorldEventType.AbilityActivationStarted, _actor, _actor);
                context.Emit(WorldEventType.AbilityActivationEnded, _actor, _actor);
                return WorldRuleViolation.None;
            }
        }
    }
}
