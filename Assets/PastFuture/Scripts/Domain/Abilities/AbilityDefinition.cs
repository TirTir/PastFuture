using System;
using PastFuture.Domain.Entities;

namespace PastFuture.Domain.Abilities
{
    /// <summary>
    /// Immutable definition of one selectable ability (Handover 16-9 AbilityDefinition, ADR-582 subset): the ability,
    /// the start-room object that grants it (SelectionItemRef) and the names from GDD 5.1. Activation, duration, cost,
    /// cooldown, effect steps and the initial effect are undecided in the source documents and are not here; the
    /// initial effect is supplied by the Application when it exists (M2 step 5 for AB_009).
    /// </summary>
    public sealed class AbilityDefinition
    {
        public AbilityDefinition(AbilityId id, EntityId selectionItem, string itemName, string abilityName)
        {
            if (!id.IsValid)
            {
                throw new ArgumentException("Ability id must be valid.", nameof(id));
            }

            if (!selectionItem.IsValid)
            {
                throw new ArgumentException("Selection item must be a valid entity.", nameof(selectionItem));
            }

            Id = id;
            SelectionItem = selectionItem;
            ItemName = itemName ?? string.Empty;
            AbilityName = abilityName ?? string.Empty;
        }

        public AbilityId Id { get; }

        /// <summary>The start-room object the player selects to get this ability.</summary>
        public EntityId SelectionItem { get; }

        /// <summary>Name of the object (GDD 5.1 "방의 물건").</summary>
        public string ItemName { get; }

        /// <summary>Name of the ability (GDD 5.1 "능력").</summary>
        public string AbilityName { get; }

        public AbilityOption ToOption() => new AbilityOption(Id, SelectionItem);

        public override string ToString() => $"{Id} {AbilityName} ({ItemName}, {SelectionItem})";
    }

    /// <summary>One choice offered in the start room: an ability and the object that grants it (16-15 AvailableRefs).</summary>
    public readonly struct AbilityOption : IEquatable<AbilityOption>
    {
        public AbilityOption(AbilityId ability, EntityId selectionItem)
        {
            Ability = ability;
            SelectionItem = selectionItem;
        }

        public AbilityId Ability { get; }

        public EntityId SelectionItem { get; }

        public bool Equals(AbilityOption other) => Ability == other.Ability && SelectionItem == other.SelectionItem;

        public override bool Equals(object obj) => obj is AbilityOption other && Equals(other);

        public override int GetHashCode() => (Ability.GetHashCode() * 397) ^ SelectionItem.GetHashCode();

        public override string ToString() => $"{Ability}←{SelectionItem}";
    }
}
