using System;
using PastFuture.Application.Commands;
using PastFuture.Application.Entities;
using PastFuture.Domain.Entities;

namespace PastFuture.Application.Items
{
    /// <summary>
    /// Payload of a pick-up Command (16-8 discrete interaction, ADR-574, ADR-579). The actor is the envelope's.
    /// Carries what the adapter observed: the item view's binding and the measured distance.
    /// </summary>
    public sealed class PickUpItemCommand : ICommandPayload, IEquatable<PickUpItemCommand>
    {
        public const string TypeName = "Item.PickUp";

        public PickUpItemCommand(EntityBinding itemBinding, float observedDistance)
        {
            ItemBinding = itemBinding;
            ObservedDistance = observedDistance;
        }

        public string CommandType => TypeName;

        public EntityBinding ItemBinding { get; }

        public float ObservedDistance { get; }

        public EntityId Item => ItemBinding.EntityId;

        public bool Equals(PickUpItemCommand other) =>
            other != null && ItemBinding.Equals(other.ItemBinding) && ObservedDistance.Equals(other.ObservedDistance);

        public override bool Equals(object obj) => Equals(obj as PickUpItemCommand);

        public override int GetHashCode() => (ItemBinding.GetHashCode() * 397) ^ ObservedDistance.GetHashCode();

        public override string ToString() => $"{TypeName} {ItemBinding} d={ObservedDistance:0.##}";
    }

    /// <summary>Payload of a drop Command (ADR-574, ADR-579). The actor is the envelope's.</summary>
    public sealed class DropItemCommand : ICommandPayload, IEquatable<DropItemCommand>
    {
        public const string TypeName = "Item.Drop";

        public DropItemCommand(EntityId item)
        {
            Item = item;
        }

        public string CommandType => TypeName;

        public EntityId Item { get; }

        public bool Equals(DropItemCommand other) => other != null && Item == other.Item;

        public override bool Equals(object obj) => Equals(obj as DropItemCommand);

        public override int GetHashCode() => Item.GetHashCode();

        public override string ToString() => $"{TypeName} {Item}";
    }
}
