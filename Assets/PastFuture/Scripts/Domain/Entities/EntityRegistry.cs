using System.Collections.Generic;

namespace PastFuture.Domain.Entities
{
    public enum EntityKind
    {
        Actor = 1,
        Item = 2,

        /// <summary>A fixed electronic device or breaker (ADR-618). It has no item placement.</summary>
        Device = 3,

        /// <summary>A fixed facility with an entrance (ADR-629). It has no item placement.</summary>
        Facility = 4,

        /// <summary>A vehicle (ADR-634). Its place follows from its timetable; it has no item placement.</summary>
        Vehicle = 5,
    }

    /// <summary>
    /// Which entities exist in the current loop's world and what kind each is (Handover 16-2 EntityRegistry,
    /// ADR-577). Part of <see cref="World.RuntimeWorldState"/>: read here, changed only by committing a
    /// <see cref="World.WorldChangeSet"/>. Kind-specific state lives in the owning store (items:
    /// <see cref="Items.ItemPlacementStore"/>). Not thread-safe.
    /// </summary>
    public sealed class EntityRegistry
    {
        private readonly Dictionary<EntityId, EntityKind> _kinds = new Dictionary<EntityId, EntityKind>();

        internal EntityRegistry()
        {
        }

        public int Count => _kinds.Count;

        public bool Contains(EntityId entity) => _kinds.ContainsKey(entity);

        public bool TryGetKind(EntityId entity, out EntityKind kind) => _kinds.TryGetValue(entity, out kind);

        internal void Add(EntityId entity, EntityKind kind) => _kinds.Add(entity, kind);

        /// <summary>Every entity by id (snapshots, ADR-588).</summary>
        internal List<KeyValuePair<EntityId, EntityKind>> GetAllSorted()
        {
            var all = new List<KeyValuePair<EntityId, EntityKind>>(_kinds);
            all.Sort((a, b) => a.Key.CompareTo(b.Key));
            return all;
        }

        internal void Remove(EntityId entity) => _kinds.Remove(entity);
    }
}
