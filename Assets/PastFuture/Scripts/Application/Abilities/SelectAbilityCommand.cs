using System;
using PastFuture.Application.Commands;
using PastFuture.Domain.Entities;

namespace PastFuture.Application.Abilities
{
    /// <summary>
    /// Payload of the start-room choice (GDD 13.4, Handover 16-15 SelectionCommandId; ADR-582): the actor (the envelope's)
    /// chooses the ability of the object it interacted with. Rules are checked when processed.
    /// </summary>
    public sealed class SelectAbilityCommand : ICommandPayload, IEquatable<SelectAbilityCommand>
    {
        public const string TypeName = "Ability.Select";

        public SelectAbilityCommand(EntityId selectionItem)
        {
            SelectionItem = selectionItem;
        }

        public string CommandType => TypeName;

        public EntityId SelectionItem { get; }

        public bool Equals(SelectAbilityCommand other) => other != null && SelectionItem == other.SelectionItem;

        public override bool Equals(object obj) => Equals(obj as SelectAbilityCommand);

        public override int GetHashCode() => SelectionItem.GetHashCode();

        public override string ToString() => $"{TypeName} {SelectionItem}";
    }
}
