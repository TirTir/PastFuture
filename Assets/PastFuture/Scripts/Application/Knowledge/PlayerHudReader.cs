using PastFuture.Application.Abilities;
using PastFuture.Application.Items;
using PastFuture.Application.Loops;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Time;

namespace PastFuture.Application.Knowledge
{
    /// <summary>Only player-visible status and the item the adapter actually probed. No world/store escapes to the HUD.</summary>
    public sealed class PlayerHudReader
    {
        private readonly LoopRuntime _loop;
        private readonly ItemInteractionService _items;
        private readonly TelekinesisService _telekinesis;
        public PlayerHudReader(LoopRuntime loop, ItemInteractionService items, TelekinesisService telekinesis)
        { _loop = loop; _items = items; _telekinesis = telekinesis; }

        /// <summary>"[E] 말 걸기" for an NPC the protagonist can ask within reach (ADR-605). No answer or truth is shown.</summary>
        public string TalkHint(EntityId npc, float distance) =>
            IsActive && !IsChoosing && _loop.Investigation.CanTalkTo(npc) && distance <= _loop.Investigation.Reach ? "[E] 말 걸기" : null;

        /// <summary>"[R] 읽기" for a held document, or for an aimed-at document within reach (ADR-605).</summary>
        public string ReadHint(EntityId item, float distance, bool held)
        {
            if (!IsActive || IsChoosing || !_loop.Investigation.IsDocument(item)) return null;
            return held || distance <= _loop.Investigation.Reach ? "[R] 읽기" : null;
        }
        public GameTime Time => _loop.Simulation.Now;
        public int LoopSequence => _loop.Id.Sequence;
        public bool IsChoosing => _loop.Lifecycle == LoopLifecycleState.AwaitingAbilitySelection;
        public bool IsActive => _loop.IsActive && !_loop.IsTerminationRequested;
        public string AbilityName => _loop.Abilities.TryGetDefinition(_loop.World.Abilities.Selected, out var definition) ? definition.AbilityName : null;
        public bool IsControlling => _telekinesis.TryGetActive(_loop.Protagonist, out _);
        public float ProbeDistance => _telekinesis.Range;
        public string Hint(EntityId target, float distance)
        {
            if (!IsActive || IsChoosing) return null;
            var hint = _items.GetHeldItems(_loop.Protagonist).Count > 0 ? "[E] 놓기" : null;
            if (target.IsValid && _items.TryGetPlacement(target, out var placement) && placement.Kind == ItemPlacementKind.InWorld)
            {
                if (distance <= _items.MaxReach && hint == null) hint = "[E] 줍기";
                if (!IsControlling && _telekinesis.IsAvailableTo(_loop.Protagonist) && distance <= _telekinesis.Range
                    && _loop.World.Items.TryGetMass(target, out var mass) && mass.CompareTo(_telekinesis.MaxMass) <= 0)
                    hint = Join(hint, "[F] 염력");
            }
            return IsControlling ? Join(hint, "[F] 염력 놓기") : hint;
        }
        private static string Join(string a, string b) => string.IsNullOrEmpty(a) ? b : a + "   " + b;
    }
}
