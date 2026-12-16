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
    /// Change-set operations of AB_001 and their rules (ADR-613): the ability's living owner stops one free item in the
    /// world at a time; the adapter reports once what it froze; the stop ends by release, by its duration or because the
    /// item was picked up. Forces received while stopped are never stored, so ending gives back exactly the frozen motion.
    /// A stop decides no damage and no rescue: those come from what physics does afterwards.
    /// </summary>
    public static class TimeControlOperations
    {
        public static WorldOperation Begin(EntityId actor, WorldPosition actorPosition, EntityId item, CommandId command, bool initial = false) =>
            new BeginOperation(actor, actorPosition, item, command, initial);

        public static WorldOperation Freeze(long id, ItemSpatialPose pose) => new FreezeOperation(id, pose);

        /// <summary>The owner ends its own use. The initial stop cannot be released.</summary>
        public static WorldOperation Release(long id, EntityId actor, CommandId command) =>
            new EndOperation(id, actor, AbilityActivationEndReason.Released, command);

        /// <summary>The stop reached <see cref="TimeStop.ExpiresAt"/>.</summary>
        public static WorldOperation Expire(long id) =>
            new EndOperation(id, EntityId.None, AbilityActivationEndReason.DurationElapsed, CommandId.None);

        /// <summary>A hand took the item: the stop ends and the old motion is dropped. For the pick-up's own change.</summary>
        internal static void EndForPickUp(RuntimeWorldState world, WorldOperationContext context, EntityId item)
        {
            if (world.TimeStops.IsStopped(item))
            {
                End(world, context, AbilityActivationEndReason.TargetPickedUp, CommandId.None, resume: false);
            }
        }

        private static void End(RuntimeWorldState world, WorldOperationContext context, AbilityActivationEndReason reason, CommandId command, bool resume)
        {
            var store = world.TimeStops;
            var stop = store.Active;
            store.Set(store.NextId, null);
            context.RecordUndo(() => store.Set(store.NextId, stop));

            if (!stop.IsInitial && world.Activations.TryGetActive(stop.Activation, out var activation))
            {
                var before = world.Activations.Current;
                world.Activations.Set(before.Finished(activation.Ended(context.Time, reason, command)));
                context.RecordUndo(() => world.Activations.Set(before));
                context.Emit(WorldEventType.AbilityActivationEnded, stop.Item, stop.Actor);
            }

            if (resume && stop.IsFrozen)
            {
                SetMotion(world, context, stop.Item, stop.Frozen);
            }

            context.Emit(WorldEventType.TimeStopChanged, stop.Item, stop.Actor);
        }

        /// <summary>Writes the body state the stop decides: at rest in place while frozen, the old motion when it ends.</summary>
        private static void SetMotion(RuntimeWorldState world, WorldOperationContext context, EntityId item, ItemSpatialPose pose)
        {
            if (world.Items.TryGetSpatial(item, out var spatial))
            {
                world.Items.SetSpatial(item, new ItemSpatialState(spatial.Initial, pose, checked(spatial.Sequence + 1), context.Time));
                context.RecordUndo(() => world.Items.SetSpatial(item, spatial));
                context.Emit(WorldEventType.ItemSpatialRecorded, item);
            }

            if (world.FallingHazards.TryGet(item, out var hazard))
            {
                // The sequence belongs to the adapter's observations; keep it so that its next report is still accepted.
                var r = pose.Rotation;
                var body = new HazardBodyState(pose.Position, new BodyRotation(r.X, r.Y, r.Z, r.W), pose.Velocity, pose.AngularVelocity);
                world.FallingHazards.Set(new FallingHazardState(hazard.Definition, hazard.Status, body, hazard.Sequence, hazard.ObservedAt, hazard.ReleaseEvent));
                context.RecordUndo(() => world.FallingHazards.Set(hazard));
                context.Emit(WorldEventType.HazardChanged, item);
            }
        }

        private sealed class BeginOperation : WorldOperation
        {
            private readonly EntityId _actor;
            private readonly WorldPosition _actorPosition;
            private readonly EntityId _item;
            private readonly CommandId _command;
            private readonly bool _initial;

            public BeginOperation(EntityId actor, WorldPosition actorPosition, EntityId item, CommandId command, bool initial)
            {
                if (initial == command.IsValid)
                {
                    throw new ArgumentException("A use needs its Command; the initial stop has none.", nameof(command));
                }

                _actor = actor;
                _actorPosition = actorPosition;
                _item = item;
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
                if (selection.Selected != TimeControlAbility.Id || selection.Status != status)
                {
                    return WorldRuleViolation.AbilityNotAvailable;
                }

                if (world.Health.IsDead(_actor))
                {
                    return WorldRuleViolation.ActorDead;
                }

                if (!world.Items.TryGetPlacement(_item, out var placement))
                {
                    return WorldRuleViolation.UnknownItem;
                }

                if (placement.Kind != ItemPlacementKind.InWorld)
                {
                    return WorldRuleViolation.NotInWorld;
                }

                if (world.Commerce.IsForSale(_item))
                {
                    return WorldRuleViolation.ItemNotOwned;
                }

                var store = world.TimeStops;
                if (store.Active != null)
                {
                    return WorldRuleViolation.ActivationLimitReached;
                }

                var activation = 0L;
                if (!_initial)
                {
                    var before = world.Activations.Current;
                    activation = before.NextId;
                    world.Activations.Set(before.Started(new AbilityActivation(activation, TimeControlAbility.Id, _actor, _item, context.Time,
                        _command, AbilityActivationStatus.Active, context.Time, AbilityActivationEndReason.None, CommandId.None)));
                    context.RecordUndo(() => world.Activations.Set(before));
                    context.Emit(WorldEventType.AbilityActivationStarted, _item, _actor);
                }

                var id = store.NextId;
                store.Set(checked(id + 1), new TimeStop(id, _actor, _actorPosition, _item, _initial, activation, context.Time, null));
                context.RecordUndo(() => store.Set(id, null));
                ItemSpatialOperations.Wake(world, context, _item);
                context.Emit(WorldEventType.TimeStopChanged, _item, _actor);
                return WorldRuleViolation.None;
            }
        }

        private sealed class FreezeOperation : WorldOperation
        {
            private readonly long _id;
            private readonly ItemSpatialPose _pose;

            public FreezeOperation(long id, ItemSpatialPose pose)
            {
                _id = id;
                _pose = pose ?? throw new ArgumentNullException(nameof(pose));
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var store = world.TimeStops;
                var stop = store.Active;
                if (stop == null || stop.Id != _id || stop.IsFrozen || _pose.Sleeping)
                {
                    return WorldRuleViolation.InvalidTimeStop;
                }

                var frozen = stop.FrozenAs(_pose);
                store.Set(store.NextId, frozen);
                context.RecordUndo(() => store.Set(store.NextId, stop));
                SetMotion(world, context, stop.Item, new ItemSpatialPose(_pose.Position, _pose.Rotation, default, default, false));
                context.Emit(WorldEventType.TimeStopChanged, stop.Item, stop.Actor);

                // Only a body that stops in mid-motion looks strange; an object at rest shows nothing (ADR-600, ADR-613).
                if (frozen.WasMoving)
                {
                    var duringFall = world.FallingHazards.TryGet(stop.Item, out var hazard)
                        && (hazard.Status == FallingHazardStatus.ReleaseRequested || hazard.Status == FallingHazardStatus.Falling);
                    PerceptionOperations.RecordStimulus(world, context, StimulusKind.AnomalousMotion, stop.Item, stop.Actor, _pose.Position,
                        stop.ActorPosition, context.Time, duringFall);
                }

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
                var stop = world.TimeStops.Active;
                if (stop == null || stop.Id != _id)
                {
                    return WorldRuleViolation.UnknownActivation;
                }

                if (_reason == AbilityActivationEndReason.Released && (stop.IsInitial || stop.Actor != _actor))
                {
                    return WorldRuleViolation.NotActivationOwner;
                }

                if (_reason == AbilityActivationEndReason.DurationElapsed && context.Time < stop.ExpiresAt)
                {
                    return WorldRuleViolation.InvalidTimeStop;
                }

                End(world, context, _reason, _command, resume: true);
                return WorldRuleViolation.None;
            }
        }
    }
}
