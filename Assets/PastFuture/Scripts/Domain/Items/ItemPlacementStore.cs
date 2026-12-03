using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;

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
