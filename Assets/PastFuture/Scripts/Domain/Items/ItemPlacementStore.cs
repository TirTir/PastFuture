using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Spatial;

namespace PastFuture.Domain.Items
{
    /// <summary>
    /// Authoritative placement of items for M1 (ADR-574). The rules live here: one place per item,
    /// no picking up a held item, only the holder can drop, and at most <see cref="MaxHeldPerActor"/>
    /// items per actor. Only the Application item handler calls the mutating methods; views read through
    /// <see cref="TryGetPlacement"/> / <see cref="GetHeldItems"/>. Moves into M2 WorldState
    /// (Item/Ownership/Containment stores) and its change pipeline. Not thread-safe.
    /// </summary>
    public sealed class ItemPlacementStore
    {
        /// <summary>M1 provisional: the player rig has one hold anchor. Not a game rule from the GDD.</summary>
        public const int MaxHeldPerActor = 1;

        private readonly Dictionary<EntityId, ItemPlacement> _placements = new Dictionary<EntityId, ItemPlacement>();

        // Where an in-world item last came to rest, from physics observations (ADR-575). Unknown until reported;
        // cleared when the item is picked up, because a held item is not lying anywhere.
        private readonly Dictionary<EntityId, WorldPosition> _restingPositions = new Dictionary<EntityId, WorldPosition>();

        public int Count => _placements.Count;

        /// <summary>
        /// Adds an item lying in the world. Returns false if it is already known (its current
        /// placement is kept: a scene reload must not reset the world).
        /// </summary>
        public bool RegisterInWorld(EntityId item)
        {
            if (!item.IsValid)
            {
                throw new ArgumentException("Item must be a valid entity.", nameof(item));
            }

            if (_placements.ContainsKey(item))
            {
                return false;
            }

            _placements.Add(item, ItemPlacement.InWorld);
            return true;
        }

        public bool TryGetPlacement(EntityId item, out ItemPlacement placement) => _placements.TryGetValue(item, out placement);

        /// <summary>Last observed resting position of an in-world item; false while unknown or held.</summary>
        public bool TryGetRestingPosition(EntityId item, out WorldPosition position) => _restingPositions.TryGetValue(item, out position);

        /// <summary>
        /// Records where an in-world item came to rest (a physics result, ADR-575). Rejected for held items:
        /// an observation that arrives after a pick-up describes a state that no longer exists.
        /// </summary>
        public ItemPlacementResult RecordResting(EntityId item, WorldPosition position)
        {
            if (!_placements.TryGetValue(item, out var placement))
            {
                return ItemPlacementResult.UnknownItem;
            }

            if (placement.Kind != ItemPlacementKind.InWorld)
            {
                return ItemPlacementResult.NotInWorld;
            }

            _restingPositions[item] = position;
            return ItemPlacementResult.Completed;
        }

        /// <summary>Inventory as a projection of placements (16-2), sorted by ID.</summary>
        public IReadOnlyList<EntityId> GetHeldItems(EntityId actor)
        {
            var held = new List<EntityId>();
            foreach (var pair in _placements)
            {
                if (pair.Value.Kind == ItemPlacementKind.HeldBy && pair.Value.Holder == actor)
                {
                    held.Add(pair.Key);
                }
            }

            held.Sort();
            return held;
        }

        /// <summary>Validates first and changes nothing unless the result is <see cref="ItemPlacementResult.Completed"/>.</summary>
        public ItemPlacementResult PickUp(EntityId item, EntityId actor)
        {
            if (!actor.IsValid)
            {
                return ItemPlacementResult.InvalidActor;
            }

            if (!_placements.TryGetValue(item, out var placement))
            {
                return ItemPlacementResult.UnknownItem;
            }

            if (placement.Kind == ItemPlacementKind.HeldBy)
            {
                return ItemPlacementResult.AlreadyHeld;
            }

            if (GetHeldItems(actor).Count >= MaxHeldPerActor)
            {
                return ItemPlacementResult.HandsFull;
            }

            _placements[item] = ItemPlacement.HeldBy(actor);
            _restingPositions.Remove(item);
            return ItemPlacementResult.Completed;
        }

        /// <summary>Validates first and changes nothing unless the result is <see cref="ItemPlacementResult.Completed"/>.</summary>
        public ItemPlacementResult Drop(EntityId item, EntityId actor)
        {
            if (!actor.IsValid)
            {
                return ItemPlacementResult.InvalidActor;
            }

            if (!_placements.TryGetValue(item, out var placement))
            {
                return ItemPlacementResult.UnknownItem;
            }

            if (placement.Kind != ItemPlacementKind.HeldBy || placement.Holder != actor)
            {
                return ItemPlacementResult.NotHolding;
            }

            _placements[item] = ItemPlacement.InWorld;
            return ItemPlacementResult.Completed;
        }
    }
}
