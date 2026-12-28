using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Spatial;

namespace PastFuture.Domain.Items
{
    /// <summary>
    /// Item placement store of the loop's world (ADR-574, moved into <see cref="World.RuntimeWorldState"/> by
    /// ADR-577; 16-2 Item/Containment subset). Read here; changed only by committing change sets built from
    /// <see cref="ItemOperations"/>, which also hold the rules. Inventory (<see cref="GetHeldItems"/>) is a
    /// projection of placements. Not thread-safe.
    /// </summary>
    public sealed class ItemPlacementStore
    {
        /// <summary>Provisional (ADR-574): the player rig has one hold anchor. Not a game rule from the GDD.</summary>
        public const int MaxHeldPerActor = 1;

        private readonly Dictionary<EntityId, ItemPlacement> _placements = new Dictionary<EntityId, ItemPlacement>();

        // Where an in-world item last came to rest, from physics observations (ADR-575). Unknown until reported;
        // cleared when the item is picked up, because a held item is not lying anywhere.
        private readonly Dictionary<EntityId, WorldPosition> _restingPositions = new Dictionary<EntityId, WorldPosition>();

        // Mass of each item whose mass is known (ADR-583). Declared once; unknown masses stay unknown.
        private readonly Dictionary<EntityId, ItemMass> _masses = new Dictionary<EntityId, ItemMass>();
        private readonly Dictionary<EntityId, ItemSpatialState> _spatial = new Dictionary<EntityId, ItemSpatialState>();
        public bool TryGetSpatial(EntityId item, out ItemSpatialState state) => _spatial.TryGetValue(item,out state);
        public IReadOnlyList<EntityId> SpatialItems
        {get{var ids=new List<EntityId>(_spatial.Keys);ids.Sort();return ids.AsReadOnly();}}
        internal void SetSpatial(EntityId item,ItemSpatialState state)
        {if(state==null)_spatial.Remove(item);else _spatial[item]=state;}

        internal ItemPlacementStore()
        {
        }

        public int Count => _placements.Count;

        public bool TryGetPlacement(EntityId item, out ItemPlacement placement) => _placements.TryGetValue(item, out placement);

        /// <summary>Last observed resting position of an in-world item; false while unknown or held.</summary>
        public bool TryGetRestingPosition(EntityId item, out WorldPosition position)
        {
            if(_spatial.TryGetValue(item,out var spatial))
            {
                position=spatial.Pose.Position;
                return spatial.Pose.Sleeping && _placements.TryGetValue(item,out var placement) && placement.Kind==ItemPlacementKind.InWorld;
            }
            return _restingPositions.TryGetValue(item,out position);
        }

        /// <summary>The item's mass, if it was declared (ADR-583).</summary>
        public bool TryGetMass(EntityId item, out ItemMass mass) => _masses.TryGetValue(item, out mass);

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

        /// <summary>What no longer exists in this loop (ADR-650), sorted by ID.</summary>
        public IReadOnlyList<EntityId> DestroyedItems
        {
            get
            {
                var gone = new List<EntityId>();
                foreach (var pair in _placements) if (pair.Value.Kind == ItemPlacementKind.Destroyed) gone.Add(pair.Key);
                gone.Sort();
                return gone.AsReadOnly();
            }
        }

        internal int CountHeldBy(EntityId actor)
        {
            var count = 0;
            foreach (var placement in _placements.Values)
            {
                if (placement.Kind == ItemPlacementKind.HeldBy && placement.Holder == actor)
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>Sets or, with null, removes the placement. Change-set operations only.</summary>
        internal void SetPlacement(EntityId item, ItemPlacement? placement)
        {
            if (placement.HasValue)
            {
                _placements[item] = placement.Value;
            }
            else
            {
                _placements.Remove(item);
            }
        }

        /// <summary>Sets or, with null, clears the resting position. Change-set operations only.</summary>
        internal void SetRestingPosition(EntityId item, WorldPosition? position)
        {
            if(_spatial.ContainsKey(item))return;
            if (position.HasValue)
            {
                _restingPositions[item] = position.Value;
            }
            else
            {
                _restingPositions.Remove(item);
            }
        }

        /// <summary>Sets or, with null, removes the mass. Change-set operations only.</summary>
        internal void SetMass(EntityId item, ItemMass? mass)
        {
            if (mass.HasValue)
            {
                _masses[item] = mass.Value;
            }
            else
            {
                _masses.Remove(item);
            }
        }

        /// <summary>Items with a placement, by id (snapshots, ADR-588).</summary>
        internal List<EntityId> GetItemsSorted()
        {
            var items = new List<EntityId>(_placements.Keys);
            items.Sort();
            return items;
        }

        /// <summary>Items with a resting position or a mass but no placement; a consistent store has none (ADR-588).</summary>
        internal List<EntityId> GetDetachedStateItems()
        {
            var items = new List<EntityId>();
            foreach(var item in _spatial.Keys)if(!_placements.ContainsKey(item))items.Add(item);
            foreach (var item in _restingPositions.Keys)
            {
                if (!_placements.ContainsKey(item))
                {
                    items.Add(item);
                }
            }

            foreach (var item in _masses.Keys)
            {
                if (!_placements.ContainsKey(item) && !items.Contains(item))
                {
                    items.Add(item);
                }
            }

            items.Sort();
            return items;
        }

        internal ItemPlacement? GetPlacementOrNull(EntityId item) =>
            _placements.TryGetValue(item, out var placement) ? placement : (ItemPlacement?)null;

        internal WorldPosition? GetRestingPositionOrNull(EntityId item) =>
            TryGetRestingPosition(item, out var position) ? position : (WorldPosition?)null;
    }
}
