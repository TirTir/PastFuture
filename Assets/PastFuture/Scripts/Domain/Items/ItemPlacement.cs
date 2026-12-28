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

        /// <summary>Handed over to an actor who keeps it (ADR-619). Not in the world and not in anyone's hand.</summary>
        SubmittedTo = 3,

        /// <summary>It no longer exists in this loop (ADR-650). Nobody has it, and it never comes back before the next loop.</summary>
        Destroyed = 4,

        /// <summary>Kept out of sight by an actor since the start of the loop (ADR-651), until that actor puts it down.</summary>
        KeptBy = 5,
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

        public static ItemPlacement Destroyed => new ItemPlacement(ItemPlacementKind.Destroyed, EntityId.None);

        public ItemPlacementKind Kind { get; }

        /// <summary>The actor who holds, received or keeps it; None when it lies in the world.</summary>
        public EntityId Holder { get; }

        public static ItemPlacement HeldBy(EntityId actor)
        {
            if (!actor.IsValid)
            {
                throw new ArgumentException("Holder must be a valid entity.", nameof(actor));
            }

            return new ItemPlacement(ItemPlacementKind.HeldBy, actor);
        }

        public static ItemPlacement SubmittedTo(EntityId actor)
        {
            if (!actor.IsValid)
            {
                throw new ArgumentException("Recipient must be a valid entity.", nameof(actor));
            }

            return new ItemPlacement(ItemPlacementKind.SubmittedTo, actor);
        }

        public static ItemPlacement KeptBy(EntityId actor)
        {
            if (!actor.IsValid)
            {
                throw new ArgumentException("Keeper must be a valid entity.", nameof(actor));
            }

            return new ItemPlacement(ItemPlacementKind.KeptBy, actor);
        }

        public bool Equals(ItemPlacement other) => Kind == other.Kind && Holder == other.Holder;

        public override bool Equals(object obj) => obj is ItemPlacement other && Equals(other);

        public override int GetHashCode() => ((int)Kind * 397) ^ Holder.GetHashCode();

        public override string ToString() => Holder.IsValid ? $"{Kind}({Holder})" : Kind.ToString();
    }
}
