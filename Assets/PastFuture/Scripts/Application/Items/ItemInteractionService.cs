using System;
using System.Collections.Generic;
using PastFuture.Application.Entities;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.World;

namespace PastFuture.Application.Items
{
    /// <summary>
    /// Entry point for item placement changes (ADR-574). Checks what only the request can tell (binding still
    /// current, observed reach), then commits a <see cref="WorldChangeSet"/> through the <see cref="SimulationCoordinator"/>
    /// (ADR-577, ADR-578): either
    /// the placement changes and <see cref="ItemInteractionStatus.Completed"/> is returned, or nothing changes.
    /// Views update only after a completed result. Main thread only.
    /// M2 step 3 turns these requests into Commands through the SimulationCoordinator.
    /// </summary>
    public sealed class ItemInteractionService
    {
        /// <summary>Provisional reach in metres (16-8 Reach; no value in the source).</summary>
        public const float DefaultMaxReach = 2.0f;

        private readonly SimulationCoordinator _simulation;
        private readonly IEntityPresentationRegistry _presentations;

        public ItemInteractionService(SimulationCoordinator simulation, IEntityPresentationRegistry presentations, float maxReach = DefaultMaxReach)
        {
            _simulation = simulation ?? throw new ArgumentNullException(nameof(simulation));
            _presentations = presentations ?? throw new ArgumentNullException(nameof(presentations));
            if (maxReach <= 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(maxReach), maxReach, "Reach must be positive.");
            }

            MaxReach = maxReach;
        }

        public float MaxReach { get; }

        /// <summary>
        /// M1/M2 interim: declares an item that a loaded scene presents, by registering the entity as an item and
        /// placing it in the world. Returns true only if that changed the world; an item that already exists keeps
        /// its placement (a scene reload is not a world reset). The initial world will seed items instead (M2 step 4/6).
        /// </summary>
        public bool RegisterWorldItem(EntityId item)
        {
            if (!item.IsValid)
            {
                throw new ArgumentException("Item must be a valid entity.", nameof(item));
            }

            var change = _simulation.BeginChange()
                .Add(EntityOperations.Register(item, EntityKind.Item))
                .Add(ItemOperations.PlaceInWorld(item))
                .Build();
            return _simulation.Commit(change).IsCommitted;
        }

        public bool IsItem(EntityId entity) => _simulation.World.Items.TryGetPlacement(entity, out _);

        public bool TryGetPlacement(EntityId item, out ItemPlacement placement) => _simulation.World.Items.TryGetPlacement(item, out placement);

        public IReadOnlyList<EntityId> GetHeldItems(EntityId actor) => _simulation.World.Items.GetHeldItems(actor);

        /// <summary>Where an in-world item last came to rest, as reported by physics (ADR-575).</summary>
        public bool TryGetRestingPosition(EntityId item, out WorldPosition position) => _simulation.World.Items.TryGetRestingPosition(item, out position);

        public ItemInteractionResult PickUp(PickUpItemRequest request)
        {
            var item = request.ItemBinding.EntityId;
            if (!_presentations.IsCurrent(request.ItemBinding))
            {
                return new ItemInteractionResult(ItemInteractionStatus.StaleBinding, item, WorldRuleViolation.None);
            }

            if (float.IsNaN(request.ObservedDistance) || request.ObservedDistance < 0f || request.ObservedDistance > MaxReach)
            {
                return new ItemInteractionResult(ItemInteractionStatus.OutOfReach, item, WorldRuleViolation.None);
            }

            return Commit(item, ItemOperations.PickUp(item, request.Actor));
        }

        public ItemInteractionResult Drop(DropItemRequest request)
        {
            return Commit(request.Item, ItemOperations.Drop(request.Item, request.Actor));
        }

        private ItemInteractionResult Commit(EntityId item, WorldOperation operation)
        {
            var result = _simulation.Commit(_simulation.BeginChange().Add(operation).Build());
            switch (result.Status)
            {
                case WorldCommitStatus.Committed:
                case WorldCommitStatus.NoChange:
                    return new ItemInteractionResult(ItemInteractionStatus.Completed, item, WorldRuleViolation.None);
                case WorldCommitStatus.Rejected:
                    return new ItemInteractionResult(ItemInteractionStatus.RuleRejected, item, result.Violation);
                default:
                    return new ItemInteractionResult(ItemInteractionStatus.Conflict, item, WorldRuleViolation.None);
            }
        }
    }
}
