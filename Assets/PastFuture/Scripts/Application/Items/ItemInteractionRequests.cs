using PastFuture.Application.Entities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.World;

namespace PastFuture.Application.Items
{
    /// <summary>
    /// One pick-up attempt (16-8: a discrete Command, not merged continuous input). The adapter fills in
    /// what it observed: the item's presentation binding and the measured distance. The handler re-checks both.
    /// </summary>
    public readonly struct PickUpItemRequest
    {
        public PickUpItemRequest(EntityId actor, EntityBinding itemBinding, float observedDistance)
        {
            Actor = actor;
            ItemBinding = itemBinding;
            ObservedDistance = observedDistance;
        }

        public EntityId Actor { get; }

        /// <summary>Binding token of the item view that was hit; stale tokens are rejected (UNITY_T023).</summary>
        public EntityBinding ItemBinding { get; }

        /// <summary>Metres from the actor's view origin to the item, as measured by the adapter.</summary>
        public float ObservedDistance { get; }
    }

    public readonly struct DropItemRequest
    {
        public DropItemRequest(EntityId actor, EntityId item)
        {
            Actor = actor;
            Item = item;
        }

        public EntityId Actor { get; }

        public EntityId Item { get; }
    }

    public enum ItemInteractionStatus
    {
        Completed = 0,

        /// <summary>The item binding is not current (old scene, destroyed or duplicate view).</summary>
        StaleBinding = 1,

        OutOfReach = 2,

        /// <summary>Rejected by the Domain placement rules; see <see cref="ItemInteractionResult.Violation"/>.</summary>
        RuleRejected = 3,

        /// <summary>The world changed between planning and commit (ADR-577). Nothing changed; the request may be retried.</summary>
        Conflict = 4,
    }

    public readonly struct ItemInteractionResult
    {
        public ItemInteractionResult(ItemInteractionStatus status, EntityId item, WorldRuleViolation violation)
        {
            Status = status;
            Item = item;
            Violation = violation;
        }

        public ItemInteractionStatus Status { get; }

        public EntityId Item { get; }

        /// <summary>The Domain rule that refused the request when <see cref="Status"/> is RuleRejected, else None.</summary>
        public WorldRuleViolation Violation { get; }

        public bool IsCompleted => Status == ItemInteractionStatus.Completed;

        public override string ToString() =>
            Status == ItemInteractionStatus.RuleRejected ? $"{Status}({Violation}) {Item}" : $"{Status} {Item}";
    }
}
