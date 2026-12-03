using System;
using PastFuture.Domain.Entities;

namespace PastFuture.Domain.Items
{
    public enum ItemPlacementKind
    {
        /// <summary>Lying in the world. Where exactly is the physics/presentation side's concern in M1.</summary>
        InWorld = 1,

        /// <summary>Held by an actor (16-8 "held").</summary>
        HeldBy = 2,
    }

    /// <summary>
    /// Where one item is (ADR-574, M1 subset of 16-2 Location/Containment). Legal owner, custodian,
    /// containers and exact world position are not modelled yet (M2 WorldState).
    /// </summary>
    public readonly struct ItemPlacement : IEquatable<ItemPlacement>
    {
        private ItemPlacement(ItemPlacementKind kind, EntityId holder)
        {
            Kind = kind;
            Holder = holder;
        }

        public static ItemPlacement InWorld => new ItemPlacement(ItemPlacementKind.InWorld, EntityId.None);

        public ItemPlacementKind Kind { get; }

        /// <summary>The holding actor when <see cref="Kind"/> is <see cref="ItemPlacementKind.HeldBy"/>, else None.</summary>
        public EntityId Holder { get; }

        public static ItemPlacement HeldBy(EntityId actor)
        {
            if (!actor.IsValid)
            {
                throw new ArgumentException("Holder must be a valid entity.", nameof(actor));
            }

            return new ItemPlacement(ItemPlacementKind.HeldBy, actor);
        }

        public bool Equals(ItemPlacement other) => Kind == other.Kind && Holder == other.Holder;

        public override bool Equals(object obj) => obj is ItemPlacement other && Equals(other);

        public override int GetHashCode() => ((int)Kind * 397) ^ Holder.GetHashCode();

        public override string ToString() => Kind == ItemPlacementKind.HeldBy ? $"HeldBy({Holder})" : "InWorld";
    }
}
