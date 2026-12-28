using System;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Items
{
    /// <summary>
    /// Change-set operations on item placement and their rules (ADR-574 rules, ADR-577 pipeline):
    /// one place per item, a held item cannot be picked up, only the holder can drop, at most
    /// <see cref="ItemPlacementStore.MaxHeldPerActor"/> items per actor, resting positions only for items
    /// lying in the world and not held up by telekinesis, one mass per item (ADR-583). Picking up an item that someone
    /// controls by telekinesis ends that control in the same change (a hand takes the item; ADR-583).
    /// </summary>
    public static class ItemOperations
    {
        /// <summary>
        /// Puts a registered item into the world. A no-op if the item already has a placement: a scene reload
        /// must not reset it. Refused if the entity is not registered as an item.
        /// </summary>
        public static WorldOperation PlaceInWorld(EntityId item)
        {
            if (!item.IsValid)
            {
                throw new ArgumentException("Item must be a valid entity.", nameof(item));
            }

            return new PlaceInWorldOperation(item);
        }

        public static WorldOperation PickUp(EntityId item, EntityId actor) => new PickUpOperation(item, actor);

        public static WorldOperation Drop(EntityId item, EntityId actor) => new DropOperation(item, actor);

        /// <summary>
        /// Records where an in-world item came to rest (a physics result, ADR-575). Refused for held items:
        /// an observation that arrives after a pick-up describes a state that no longer exists.
        /// A no-op if the position is the same as the recorded one.
        /// </summary>
        public static WorldOperation RecordResting(EntityId item, WorldPosition position) => new RecordRestingOperation(item, position);

        /// <summary>
        /// Declares the mass of a registered item (ADR-583). A no-op if the same mass is already known (a scene reload);
        /// a different mass is refused with <see cref="WorldRuleViolation.ItemMassConflict"/>.
        /// </summary>
        public static WorldOperation DeclareMass(EntityId item, ItemMass mass)
        {
            if (!item.IsValid)
            {
                throw new ArgumentException("Item must be a valid entity.", nameof(item));
            }

            if (mass.Grams <= 0)
            {
                throw new ArgumentException("Mass must be positive.", nameof(mass));
            }

            return new DeclareMassOperation(item, mass);
        }

        /// <summary>
        /// An item lying in the world ceases to exist (ADR-650). What was read in it stays known. The caller checks who does it
        /// and why; abilities that act on the item end as when it is picked up.
        /// </summary>
        public static WorldOperation Destroy(EntityId item, EntityId actor) => new DestroyOperation(item, actor);

        /// <summary>
        /// At the start of a loop, an actor keeps an item out of sight (ADR-651). Its spatial state stays the place where it
        /// will be put down.
        /// </summary>
        public static WorldOperation Keep(EntityId item, EntityId actor) => new KeepOperation(item, actor);

        /// <summary>The keeper puts the item down at its authored place (ADR-651). The caller checks why.</summary>
        internal static WorldRuleViolation PutDownKept(RuntimeWorldState world, WorldOperationContext context, EntityId item, EntityId keeper)
        {
            if (!world.Items.TryGetPlacement(item, out var placement)) return WorldRuleViolation.UnknownItem;
            if (!placement.Equals(ItemPlacement.KeptBy(keeper))) return WorldRuleViolation.NotHolding;
            SetPlacement(world, context, item, ItemPlacement.InWorld);
            context.Emit(WorldEventType.ItemPlacedInWorld, item);
            return WorldRuleViolation.None;
        }

        /// <summary>Moves an item from its holder's hand into the recipient's keeping (ADR-619). The caller checks the rules.</summary>
        internal static void HandOver(RuntimeWorldState world, WorldOperationContext context, EntityId item, EntityId recipient)
        {
            SetPlacement(world, context, item, ItemPlacement.SubmittedTo(recipient));
            context.Emit(WorldEventType.ItemSubmitted, item, recipient);
        }

        private static void SetPlacement(RuntimeWorldState world, WorldOperationContext context, EntityId item, ItemPlacement placement)
        {
            var store = world.Items;
            var before = store.GetPlacementOrNull(item);
            store.SetPlacement(item, placement);
            context.RecordUndo(() => store.SetPlacement(item, before));
        }

        private static void SetResting(RuntimeWorldState world, WorldOperationContext context, EntityId item, WorldPosition? position)
        {
            var store = world.Items;
            var before = store.GetRestingPositionOrNull(item);
            if (Nullable.Equals(before, position))
            {
                return;
            }

            store.SetRestingPosition(item, position);
            context.RecordUndo(() => store.SetRestingPosition(item, before));
        }

        private sealed class PlaceInWorldOperation : WorldOperation
        {
            private readonly EntityId _item;

            public PlaceInWorldOperation(EntityId item) => _item = item;

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (!world.Entities.TryGetKind(_item, out var kind))
                {
                    return WorldRuleViolation.UnknownEntity;
                }

                if (kind != EntityKind.Item)
                {
                    return WorldRuleViolation.EntityKindMismatch;
                }

                if (world.Items.TryGetPlacement(_item, out _))
                {
                    return WorldRuleViolation.None;
                }

                SetPlacement(world, context, _item, ItemPlacement.InWorld);
                context.Emit(WorldEventType.ItemPlacedInWorld, _item);
                return WorldRuleViolation.None;
            }
        }

        private sealed class PickUpOperation : WorldOperation
        {
            private readonly EntityId _item;
            private readonly EntityId _actor;

            public PickUpOperation(EntityId item, EntityId actor)
            {
                _item = item;
                _actor = actor;
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (!_actor.IsValid)
                {
                    return WorldRuleViolation.InvalidActor;
                }

                if (world.Transit.RideOf(_actor) != null)
                {
                    return WorldRuleViolation.ActorRiding;
                }

                if (!world.Items.TryGetPlacement(_item, out var placement))
                {
                    return WorldRuleViolation.UnknownItem;
                }

                if (placement.Kind == ItemPlacementKind.HeldBy)
                {
                    return WorldRuleViolation.AlreadyHeld;
                }

                if (placement.Kind != ItemPlacementKind.InWorld)
                {
                    return WorldRuleViolation.NotInWorld;
                }

                // An unsold product of the test shop cannot be taken (ADR-606).
                if (world.Commerce.IsForSale(_item))
                {
                    return WorldRuleViolation.ItemNotOwned;
                }

                if (world.Items.CountHeldBy(_actor) >= ItemPlacementStore.MaxHeldPerActor)
                {
                    return WorldRuleViolation.HandsFull;
                }

                TimeControlOperations.EndForPickUp(world, context, _item);

                // A held item is not under telekinesis: the hand wins, the control ends first (ADR-583).
                TelekinesisOperations.EndControlOf(world, context, _item, AbilityActivationEndReason.TargetPickedUp);
                ItemSpatialOperations.Wake(world,context,_item);
                SetPlacement(world, context, _item, ItemPlacement.HeldBy(_actor));
                SetResting(world, context, _item, null);
                context.Emit(WorldEventType.ItemPickedUp, _item, _actor);
                return WorldRuleViolation.None;
            }
        }

        private sealed class DestroyOperation : WorldOperation
        {
            private readonly EntityId _item;
            private readonly EntityId _actor;

            public DestroyOperation(EntityId item, EntityId actor)
            {
                _item = item;
                _actor = actor;
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (!world.Items.TryGetPlacement(_item, out var placement))
                {
                    return WorldRuleViolation.UnknownItem;
                }

                if (placement.Kind != ItemPlacementKind.InWorld)
                {
                    return WorldRuleViolation.NotInWorld;
                }

                TimeControlOperations.EndForPickUp(world, context, _item);
                TelekinesisOperations.EndControlOf(world, context, _item, AbilityActivationEndReason.TargetPickedUp);
                ItemSpatialOperations.Wake(world, context, _item);
                SetPlacement(world, context, _item, ItemPlacement.Destroyed);
                SetResting(world, context, _item, null);
                context.Emit(WorldEventType.ItemDestroyed, _item, _actor);
                return WorldRuleViolation.None;
            }
        }

        private sealed class KeepOperation : WorldOperation
        {
            private readonly EntityId _item;
            private readonly EntityId _actor;

            public KeepOperation(EntityId item, EntityId actor)
            {
                _item = item;
                _actor = actor;
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (!world.Entities.TryGetKind(_actor, out var kind) || kind != EntityKind.Actor)
                {
                    return WorldRuleViolation.InvalidActor;
                }

                if (!world.Items.TryGetPlacement(_item, out var placement))
                {
                    return WorldRuleViolation.UnknownItem;
                }

                if (placement.Kind != ItemPlacementKind.InWorld || context.Time != PastFuture.Domain.Time.GameTime.Start)
                {
                    return WorldRuleViolation.NotInWorld;
                }

                SetPlacement(world, context, _item, ItemPlacement.KeptBy(_actor));
                return WorldRuleViolation.None;
            }
        }

        private sealed class DropOperation : WorldOperation
        {
            private readonly EntityId _item;
            private readonly EntityId _actor;

            public DropOperation(EntityId item, EntityId actor)
            {
                _item = item;
                _actor = actor;
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (!_actor.IsValid)
                {
                    return WorldRuleViolation.InvalidActor;
                }

                if (!world.Items.TryGetPlacement(_item, out var placement))
                {
                    return WorldRuleViolation.UnknownItem;
                }

                if (placement.Kind != ItemPlacementKind.HeldBy || placement.Holder != _actor)
                {
                    return WorldRuleViolation.NotHolding;
                }

                // ADR-634: nothing is put down in the moving bus.
                if (world.Transit.RideOf(_actor) != null)
                {
                    return WorldRuleViolation.ActorRiding;
                }

                SetPlacement(world, context, _item, ItemPlacement.InWorld);
                context.Emit(WorldEventType.ItemDropped, _item, _actor);
                return WorldRuleViolation.None;
            }
        }

        private sealed class RecordRestingOperation : WorldOperation
        {
            private readonly EntityId _item;
            private readonly WorldPosition _position;

            public RecordRestingOperation(EntityId item, WorldPosition position)
            {
                _item = item;
                _position = position;
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (!world.Items.TryGetPlacement(_item, out var placement))
                {
                    return WorldRuleViolation.UnknownItem;
                }

                if (placement.Kind != ItemPlacementKind.InWorld)
                {
                    return WorldRuleViolation.NotInWorld;
                }

                if (world.Activations.TryGetActiveOnTarget(_item, out _))
                {
                    // Held up by telekinesis: still is not resting (ADR-583).
                    return WorldRuleViolation.ItemUnderTelekinesis;
                }

                if (world.Items.TryGetRestingPosition(_item, out var current) && current.Equals(_position))
                {
                    return WorldRuleViolation.None;
                }

                if(world.Items.TryGetSpatial(_item,out _))return WorldRuleViolation.None;

                SetResting(world, context, _item, _position);
                context.Emit(WorldEventType.ItemCameToRest, _item);
                return WorldRuleViolation.None;
            }
        }

        private sealed class DeclareMassOperation : WorldOperation
        {
            private readonly EntityId _item;
            private readonly ItemMass _mass;

            public DeclareMassOperation(EntityId item, ItemMass mass)
            {
                _item = item;
                _mass = mass;
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (!world.Items.TryGetPlacement(_item, out _))
                {
                    return WorldRuleViolation.UnknownItem;
                }

                var store = world.Items;
                if (store.TryGetMass(_item, out var known))
                {
                    return known == _mass ? WorldRuleViolation.None : WorldRuleViolation.ItemMassConflict;
                }

                store.SetMass(_item, _mass);
                context.RecordUndo(() => store.SetMass(_item, null));
                return WorldRuleViolation.None;
            }
        }
    }
}
