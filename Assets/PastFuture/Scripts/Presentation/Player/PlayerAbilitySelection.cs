using PastFuture.Application.Abilities;
using PastFuture.Application.Commands;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.UnityAdapters.Entities;
using PastFuture.UnityAdapters.Items;

namespace PastFuture.Presentation.Player
{
    /// <summary>
    /// The start-room choice (GDD 1.1 "방의 물건 하나 선택", 5.1; M4 step 1, ADR-601). While the loop awaits the choice
    /// (time held at Day 1 07:00, ADR-581), the Interact key on an offered object in reach submits the existing
    /// <c>Ability.Select</c> Command through <see cref="AbilitySelectionService"/>; the Domain decides. Abilities this build
    /// cannot play (<see cref="AbilityAvailability"/>) are shown as not implemented and never submitted. While the choice is
    /// open the offered objects are not picked up (<see cref="BlocksPickUp"/>); afterwards they are ordinary items.
    /// Reads the world through the service only and never writes it. Services arrive through <see cref="Initialize"/>
    /// (Manual DI, ADR-569); until then it does nothing.
    /// </summary>
    [UnityEngine.DisallowMultipleComponent]
    public sealed class PlayerAbilitySelection : UnityEngine.MonoBehaviour
    {
        /// <summary>How close an offered object must be to be chosen (provisional presentation value, ADR-601).</summary>
        public const float SelectionReach = 2.5f;

        /// <summary>How long the chosen ability stays on screen after the choice, in real seconds.</summary>
        public const float ChosenMessageSeconds = 4f;

        private const string LogPrefix = "[PastFuture.Presentation]";

        [UnityEngine.SerializeField] private FirstPersonPlayerRig rig;
        [UnityEngine.SerializeField] private EntityView actor;
        [UnityEngine.SerializeField] private UnityEngine.Transform viewOrigin;

        private AbilitySelectionService _abilities;
        private CommandId _pending = CommandId.None;
        private AbilityDefinition _submitted;
        private float _chosenShownUntil;

        public bool IsInitialized => _abilities != null;

        /// <summary>True while the loop waits for the start-room choice.</summary>
        public bool IsChoosing => _abilities != null && _abilities.Lifecycle == LoopLifecycleState.AwaitingAbilitySelection;

        /// <summary>The offered object in view and reach, or null.</summary>
        public AbilityDefinition Target { get; private set; }

        /// <summary>Whether <see cref="Target"/> can be chosen in this build.</summary>
        public bool IsTargetPlayable => Target != null && AbilityAvailability.IsPlayable(Target.Id);

        /// <summary>Headline for the selection panel; null when nothing is shown.</summary>
        public string Headline { get; private set; }

        /// <summary>Second line for the selection panel; null when empty.</summary>
        public string Detail { get; private set; }

        /// <summary>The last finished selection Command, for debugging and tests; null before one.</summary>
        public CommandReceipt LastReceipt { get; private set; }

        /// <summary>The last refused attempt (not implemented in this build), or null.</summary>
        public AbilityDefinition LastRefused { get; private set; }

        public void Initialize(AbilitySelectionService abilities)
        {
            _abilities = abilities ?? throw new System.ArgumentNullException(nameof(abilities));
            _pending = CommandId.None;
            _submitted = null;
            Target = null;
            Refresh();
        }

        /// <summary>
        /// True if picking up <paramref name="item"/> must wait: the choice is open and the item is one of the offered
        /// objects, so Interact on it means "choose".
        /// </summary>
        public bool BlocksPickUp(EntityId item)
        {
            if (!IsChoosing)
            {
                return false;
            }

            foreach (var definition in _abilities.Definitions)
            {
                if (definition.SelectionItem == item)
                {
                    return true;
                }
            }

            return false;
        }

        private void Update()
        {
            if (_abilities == null)
            {
                return;
            }

            FinishPending();
            FindTarget();

            if (IsChoosing && _pending == CommandId.None && Target != null && rig != null && rig.InteractPressedThisFrame)
            {
                Choose(Target);
            }

            Refresh();
        }

        private void FindTarget()
        {
            Target = null;
            if (!IsChoosing || viewOrigin == null
                || !InteractionProbe.TryFindItem(viewOrigin.position, viewOrigin.forward, SelectionReach, out var item, out _)
                || !item.Entity.IsBound)
            {
                return;
            }

            foreach (var definition in _abilities.Definitions)
            {
                if (definition.SelectionItem == item.Entity.EntityId)
                {
                    Target = definition;
                    return;
                }
            }
        }

        private void Choose(AbilityDefinition definition)
        {
            if (!AbilityAvailability.IsPlayable(definition.Id))
            {
                LastRefused = definition;
                UnityEngine.Debug.Log($"{LogPrefix} {definition.Id} {definition.AbilityName} is not implemented in this build; not chosen.", this);
                return;
            }

            var submission = _abilities.Select(actor.EntityId, definition.SelectionItem);
            UnityEngine.Debug.Log($"{LogPrefix} Ability choice {definition}: {submission}", this);
            if (submission.IsAccepted)
            {
                _pending = submission.Id;
                _submitted = definition;
            }
        }

        private void FinishPending()
        {
            if (_pending == CommandId.None || !_abilities.TryGetReceipt(_pending, out var receipt))
            {
                return;
            }

            _pending = CommandId.None;
            LastReceipt = receipt;
            UnityEngine.Debug.Log($"{LogPrefix} Ability choice result: {receipt}", this);
            if (receipt.Status == CommandResultStatus.Completed)
            {
                _chosenShownUntil = UnityEngine.Time.unscaledTime + ChosenMessageSeconds;
            }
            else
            {
                _submitted = null;
            }
        }

        private void Refresh()
        {
            if (IsChoosing)
            {
                Headline = "Day 1 07:00 — 방의 물건 하나를 골라 능력을 얻으세요 (시간 정지 중)";
                if (Target == null)
                {
                    Detail = null;
                }
                else if (IsTargetPlayable)
                {
                    Detail = _pending == CommandId.None
                        ? $"[E] {Target.ItemName} — {Target.AbilityName}"
                        : $"{Target.ItemName} — {Target.AbilityName} 선택 중…";
                }
                else
                {
                    Detail = $"{Target.ItemName} — {Target.AbilityName} (미구현: 이 빌드에서는 선택할 수 없음)";
                }

                return;
            }

            if (_submitted != null && UnityEngine.Time.unscaledTime < _chosenShownUntil)
            {
                Headline = $"능력: {_submitted.AbilityName} ({_submitted.ItemName})";
                Detail = null;
                return;
            }

            Headline = null;
            Detail = null;
        }
    }
}
