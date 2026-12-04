using System.Collections.Generic;

namespace PastFuture.Domain.Entities
{
    public enum EntityKind
    {
        Actor = 1,
        Item = 2,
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

        internal void Remove(EntityId entity) => _kinds.Remove(entity);
    }
}
