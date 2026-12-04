using System;
using PastFuture.Domain.Entities;

namespace PastFuture.Domain.World
{
    /// <summary>
    /// Hands out dynamic <see cref="EntityId"/>s for one loop (Handover 16-2 IdAllocator, ADR-018 title, ADR-577).
    /// IDs start at <see cref="EntityIdRanges.DynamicMin"/>, only increase and are never reused within the loop,
    /// even after the entity is gone. Allocation is part of a change set: <see cref="WorldChangeSetBuilder"/>
    /// reserves IDs and the commit advances the allocator in the same transaction, so a rejected change set
    /// leaves it untouched. The state to save is <see cref="NextValue"/>.
    /// </summary>
    public sealed class IdAllocator
    {
        internal IdAllocator(long nextValue = EntityIdRanges.DynamicMin)
        {
            if (nextValue < EntityIdRanges.DynamicMin)
            {
                throw new ArgumentOutOfRangeException(nameof(nextValue), nextValue, "Dynamic IDs start at EntityIdRanges.DynamicMin.");
            }

            NextValue = nextValue;
        }

        /// <summary>The value the next allocation will get. Every dynamic ID below it has been handed out.</summary>
        public long NextValue { get; private set; }

        public bool HasAllocated(EntityId id) =>
            EntityIdRanges.Classify(id) == EntityIdRange.Dynamic && id.Value < NextValue;

        internal void Set(long nextValue) => NextValue = nextValue;
    }

    /// <summary>Operations on the loop's entity set and ID allocator.</summary>
    public static class EntityOperations
    {
        /// <summary>
        /// Adds an entity of the given kind. A no-op if it already exists with that kind; refused if it exists with
        /// another kind, or if it is a dynamic ID the allocator has not handed out.
        /// </summary>
        public static WorldOperation Register(EntityId entity, EntityKind kind)
        {
            if (!entity.IsValid)
            {
                throw new ArgumentException("Entity must be valid.", nameof(entity));
            }

            if (!Enum.IsDefined(typeof(EntityKind), kind))
            {
                throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown entity kind.");
            }

            return new RegisterEntityOperation(entity, kind);
        }

        /// <summary>Moves the allocator from <paramref name="expectedNext"/> to <paramref name="newNext"/>. Added by the builder.</summary>
        internal static WorldOperation AdvanceAllocator(long expectedNext, long newNext) => new AdvanceAllocatorOperation(expectedNext, newNext);

        private sealed class RegisterEntityOperation : WorldOperation
        {
            private readonly EntityId _entity;
            private readonly EntityKind _kind;

            public RegisterEntityOperation(EntityId entity, EntityKind kind)
            {
                _entity = entity;
                _kind = kind;
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (world.Entities.TryGetKind(_entity, out var existing))
                {
                    return existing == _kind ? WorldRuleViolation.None : WorldRuleViolation.EntityKindMismatch;
                }

                if (EntityIdRanges.Classify(_entity) == EntityIdRange.Dynamic && !world.Ids.HasAllocated(_entity))
                {
                    return WorldRuleViolation.IdNotAllocated;
                }

                world.Entities.Add(_entity, _kind);
                context.RecordUndo(() => world.Entities.Remove(_entity));
                context.Emit(WorldEventType.EntityRegistered, _entity);
                return WorldRuleViolation.None;
            }
        }

        private sealed class AdvanceAllocatorOperation : WorldOperation
        {
            private readonly long _expectedNext;
            private readonly long _newNext;

            public AdvanceAllocatorOperation(long expectedNext, long newNext)
            {
                if (newNext <= expectedNext)
                {
                    throw new ArgumentOutOfRangeException(nameof(newNext), newNext, "The allocator only moves forward.");
                }

                _expectedNext = expectedNext;
                _newNext = newNext;
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var ids = world.Ids;
                if (ids.NextValue != _expectedNext)
                {
                    return WorldRuleViolation.IdAllocatorConflict;
                }

                ids.Set(_newNext);
                context.RecordUndo(() => ids.Set(_expectedNext));
                return WorldRuleViolation.None;
            }
        }
    }
}
