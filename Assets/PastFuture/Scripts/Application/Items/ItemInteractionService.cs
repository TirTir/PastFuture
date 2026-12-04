using System;
using System.Collections.Generic;
using PastFuture.Application.Entities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;

namespace PastFuture.Application.Items
{
    /// <summary>
    /// The single entry point that changes item placement in M1 (ADR-574). Checks what only the
    /// request can tell (binding still current, observed reach) and then applies the Domain rules
    /// atomically: either the placement changes and <see cref="ItemInteractionStatus.Completed"/> is
    /// returned, or nothing changes. Views update only after a completed result. Main thread only.
    /// M2 replaces the direct store calls with Commands through the SimulationCoordinator.
    /// </summary>
    public sealed class ItemInteractionService
    {
        /// <summary>M1 provisional reach in metres (16-8 Reach; no value in the source).</summary>
        public const float DefaultMaxReach = 2.0f;

        private readonly ItemPlacementStore _store;
        private readonly IEntityPresentationRegistry _presentations;

        public ItemInteractionService(ItemPlacementStore store, IEntityPresentationRegistry presentations, float maxReach = DefaultMaxReach)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _presentations = presentations ?? throw new ArgumentNullException(nameof(presentations));
            if (maxReach <= 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(maxReach), maxReach, "Reach must be positive.");
            }

            MaxReach = maxReach;
        }

        public float MaxReach { get; }

        /// <summary>
        /// M1 only: declares an item that a loaded scene presents. Keeps an existing placement
        /// (a scene reload is not a world reset). In M2 the initial world, not the scene, seeds items.
        /// </summary>
        public bool RegisterWorldItem(EntityId item) => _store.RegisterInWorld(item);

        public bool IsItem(EntityId entity) => _store.TryGetPlacement(entity, out _);

        public bool TryGetPlacement(EntityId item, out ItemPlacement placement) => _store.TryGetPlacement(item, out placement);

        public IReadOnlyList<EntityId> GetHeldItems(EntityId actor) => _store.GetHeldItems(actor);

        /// <summary>Where an in-world item last came to rest, as reported by physics (ADR-575).</summary>
        public bool TryGetRestingPosition(EntityId item, out Domain.Spatial.WorldPosition position) => _store.TryGetRestingPosition(item, out position);

        public ItemInteractionResult PickUp(PickUpItemRequest request)
        {
            var item = request.ItemBinding.EntityId;
            if (!_presentations.IsCurrent(request.ItemBinding))
            {
                return new ItemInteractionResult(ItemInteractionStatus.StaleBinding, item, default);
            }

            if (float.IsNaN(request.ObservedDistance) || request.ObservedDistance < 0f || request.ObservedDistance > MaxReach)
            {
                return new ItemInteractionResult(ItemInteractionStatus.OutOfReach, item, default);
            }

            return FromPlacement(item, _store.PickUp(item, request.Actor));
        }

        public ItemInteractionResult Drop(DropItemRequest request)
        {
            return FromPlacement(request.Item, _store.Drop(request.Item, request.Actor));
        }

        private static ItemInteractionResult FromPlacement(EntityId item, ItemPlacementResult result)
        {
            return result == ItemPlacementResult.Completed
                ? new ItemInteractionResult(ItemInteractionStatus.Completed, item, result)
                : new ItemInteractionResult(ItemInteractionStatus.RuleRejected, item, result);
        }
    }
}
