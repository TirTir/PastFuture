using System;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Perception;
using PastFuture.Domain.Physics;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Abilities
{
    /// <summary>
    /// Change-set operations of telekinetic control and their rules (AB_009; Handover 16-9 "실제 물건 ID, 힘/이동
    /// 제약/자원, 실제 점유와 소유권 분리", GDD 5.1 무게·거리 and the play-style table 동시 조작 수; ADR-583):
    /// <list type="bullet">
    /// <item>Only the actor who chose the ability may use it, and only after its initial effect has completed.</item>
    /// <item>The target is a registered item lying in the world, with a known mass no greater than the limit, that
    /// nobody else controls; the actor controls at most the allowed number of targets.</item>
    /// <item>Control is not possession: the item stays in the world, nobody becomes its holder, and nothing about who it
    /// belongs to changes. Moving it is the physics adapter's work; its resting place comes back as an observation.</item>
    /// <item>Only the actor who started it ends it; a pick-up by hand ends it too (<see cref="ItemOperations.PickUp"/>).</item>
    /// </list>
    /// The limits are parameters (provisional values in the Application, 2026-12-05 user decision); distance is checked
    /// by the Application handler against the adapter's observation, as for picking up.
    /// </summary>
    public static class TelekinesisOperations
    {
        /// <summary><paramref name="actor"/> starts controlling <paramref name="target"/> with <paramref name="ability"/>.</summary>
        public static WorldOperation Begin(
            AbilityId ability,
            EntityId actor,
            EntityId target,
            ItemMass maxMass,
            int maxTargets,
            CommandId command,
            WorldPosition? observedActorPosition = null)
        {
            if (!ability.IsValid)
            {
                throw new ArgumentException("Ability must be valid.", nameof(ability));
            }

            if (maxMass.Grams <= 0)
            {
                throw new ArgumentException("The mass limit must be positive.", nameof(maxMass));
            }

            if (maxTargets < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(maxTargets), maxTargets, "At least one target must be allowed.");
            }

            return new BeginOperation(ability, actor, target, maxMass, maxTargets, command, observedActorPosition);
        }

        /// <summary><paramref name="actor"/> ends its activation <paramref name="activationId"/>.</summary>
        public static WorldOperation End(long activationId, EntityId actor, AbilityActivationEndReason reason, CommandId command)
        {
            if (reason == AbilityActivationEndReason.None || !Enum.IsDefined(typeof(AbilityActivationEndReason), reason))
            {
                throw new ArgumentOutOfRangeException(nameof(reason), reason, "An ended activation needs a reason.");
            }

            return new EndOperation(activationId, actor, reason, command);
        }

        /// <summary>Ends whatever control <paramref name="target"/> is under, if any. For other operations of the same change.</summary>
        internal static void EndControlOf(RuntimeWorldState world, WorldOperationContext context, EntityId target, AbilityActivationEndReason reason)
        {
            if (world.Activations.TryGetActiveOnTarget(target, out var activation))
            {
                Finish(world, context, activation, reason, CommandId.None);
            }
        }

        private static void Finish(
            RuntimeWorldState world,
            WorldOperationContext context,
            AbilityActivation activation,
            AbilityActivationEndReason reason,
            CommandId command)
        {
            var store = world.Activations;
            var before = store.Current;
            store.Set(before.Finished(activation.Ended(context.Time, reason, command)));
            context.RecordUndo(() => store.Set(before));
            context.Emit(WorldEventType.AbilityActivationEnded, activation.Target, activation.Actor);
        }

        private sealed class BeginOperation : WorldOperation
        {
            private readonly AbilityId _ability;
            private readonly EntityId _actor;
            private readonly EntityId _target;
            private readonly ItemMass _maxMass;
            private readonly int _maxTargets;
            private readonly CommandId _command;
            private readonly WorldPosition? _actorPosition;

            public BeginOperation(AbilityId ability, EntityId actor, EntityId target, ItemMass maxMass, int maxTargets, CommandId command,
                WorldPosition? actorPosition)
            {
                _actorPosition = actorPosition;
                _ability = ability;
                _actor = actor;
                _target = target;
                _maxMass = maxMass;
                _maxTargets = maxTargets;
                _command = command;
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (!_actor.IsValid)
                {
                    return WorldRuleViolation.InvalidActor;
                }

                var selection = world.Abilities;
                if (selection.Selector != _actor)
                {
                    return WorldRuleViolation.NotAbilityOwner;
                }

                if (selection.Status != AbilitySelectionStatus.Completed || selection.Selected != _ability)
                {
                    return WorldRuleViolation.AbilityNotAvailable;
                }

                // ADR-634: an object cannot be held from the moving bus.
                if (world.Transit.RideOf(_actor) != null)
                {
                    return WorldRuleViolation.ActorRiding;
                }

                if (!world.Items.TryGetPlacement(_target, out var placement))
                {
                    return WorldRuleViolation.UnknownItem;
                }

                if (placement.Kind != ItemPlacementKind.InWorld)
                {
                    return WorldRuleViolation.NotInWorld;
                }

                // An unsold product of the test shop cannot be moved away (ADR-606).
                if (world.Commerce.IsForSale(_target))
                {
                    return WorldRuleViolation.ItemNotOwned;
                }

                var store = world.Activations;
                if (store.TryGetActiveOnTarget(_target, out _))
                {
                    return WorldRuleViolation.AlreadyControlled;
                }

                if (store.GetActiveBy(_actor).Count >= _maxTargets)
                {
                    return WorldRuleViolation.ActivationLimitReached;
                }

                if (!world.Items.TryGetMass(_target, out var mass))
                {
                    return WorldRuleViolation.ItemMassUnknown;
                }

                if (mass > _maxMass)
                {
                    return WorldRuleViolation.TooHeavy;
                }

                var before = store.Current;
                var activation = new AbilityActivation(
                    before.NextId,
                    _ability,
                    _actor,
                    _target,
                    context.Time,
                    _command,
                    AbilityActivationStatus.Active,
                    context.Time,
                    AbilityActivationEndReason.None,
                    CommandId.None);
                store.Set(before.Started(activation));
                context.RecordUndo(() => store.Set(before));

                // No longer lying where it last rested.
                var resting = world.Items.GetRestingPositionOrNull(_target);
                if (resting.HasValue)
                {
                    world.Items.SetRestingPosition(_target, null);
                    PastFuture.Domain.Items.ItemSpatialOperations.Wake(world,context,_target);
                    context.RecordUndo(() => world.Items.SetRestingPosition(_target, resting));
                }

                context.Emit(WorldEventType.AbilityActivationStarted, _target, _actor);

                // A hazard that starts moving with nothing touching it is a visible phenomenon (ADR-600). The actor's
                // observed position lets a witness see who stood there; nobody sees the ability itself.
                if (world.FallingHazards.TryGet(_target, out var hazard))
                {
                    var duringFall = hazard.Status == FallingHazardStatus.ReleaseRequested || hazard.Status == FallingHazardStatus.Falling;
                    PerceptionOperations.RecordStimulus(world, context, StimulusKind.AnomalousMotion, _target, _actor, hazard.Body.Position,
                        _actorPosition, context.Time, duringFall);
                }

                return WorldRuleViolation.None;
            }
        }

        private sealed class EndOperation : WorldOperation
        {
            private readonly long _activationId;
            private readonly EntityId _actor;
            private readonly AbilityActivationEndReason _reason;
            private readonly CommandId _command;

            public EndOperation(long activationId, EntityId actor, AbilityActivationEndReason reason, CommandId command)
            {
                _activationId = activationId;
                _actor = actor;
                _reason = reason;
                _command = command;
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                // A time stop, an x-ray sight and an invisibility have their own ends (ADR-613, ADR-614, ADR-617).
                if (!world.Activations.TryGetActive(_activationId, out var activation) || activation.Ability == TimeControlAbility.Id
                    || activation.Ability == XRayAbility.Id || activation.Ability == InvisibilityAbility.Id)
                {
                    return WorldRuleViolation.UnknownActivation;
                }

                if (activation.Actor != _actor)
                {
                    return WorldRuleViolation.NotActivationOwner;
                }

                Finish(world, context, activation, _reason, _command);
                return WorldRuleViolation.None;
            }
        }
    }
}
