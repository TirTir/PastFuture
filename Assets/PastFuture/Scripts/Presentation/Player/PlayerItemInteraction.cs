using PastFuture.Application.Entities;
using PastFuture.Application.Items;
using PastFuture.UnityAdapters.Entities;
using PastFuture.UnityAdapters.Items;

namespace PastFuture.Presentation.Player
{
    /// <summary>
    /// Turns the Interact key into one pick-up or drop request (Handover 16-8, ADR-574): drop when the
    /// actor holds an item, otherwise pick up the item in view. Placement changes only through
    /// <see cref="ItemInteractionService"/>. The request is a Command that runs at the next simulation boundary
    /// (ADR-579), so this view keeps the pending result, ignores Interact until it is final, and shows a completed
    /// result then. Services arrive through <see cref="Initialize"/> (Manual DI, ADR-569); until then it does nothing.
    /// </summary>
    [UnityEngine.DisallowMultipleComponent]
    public sealed class PlayerItemInteraction : UnityEngine.MonoBehaviour
    {
        private const string LogPrefix = "[PastFuture.Presentation]";

        [UnityEngine.SerializeField] private FirstPersonPlayerRig rig;
        [UnityEngine.SerializeField] private EntityView actor;
        [UnityEngine.SerializeField] private UnityEngine.Transform viewOrigin;
        [UnityEngine.SerializeField] private UnityEngine.Transform holdAnchor;

        // Start room only (ADR-601): while the choice is open, Interact on an offered object means "choose", not pick up.
        // Null on rigs without a start-room choice (M1, M3), which keep the behaviour above.
        [UnityEngine.SerializeField] private PlayerAbilitySelection abilitySelection;

        private ItemInteractionService _items;
        private IEntityPresentationRegistry _presentations;
        private ItemInteractionResult? _pending;
        private bool _pendingIsPickUp;

        public bool IsInitialized => _items != null;

        /// <summary>Result of the last request (Pending until the Command is processed), for debugging and tests.</summary>
        public ItemInteractionResult? LastResult { get; private set; }

        public void Initialize(ItemInteractionService items, IEntityPresentationRegistry presentations)
        {
            _items = items ?? throw new System.ArgumentNullException(nameof(items));
            _presentations = presentations ?? throw new System.ArgumentNullException(nameof(presentations));
            ShowHeldItemsFromState();
        }

        private void Update()
        {
            if (_items == null)
            {
                return;
            }

            if (_pending.HasValue && !FinishPending())
            {
                return;
            }

            if (rig == null || !rig.InteractPressedThisFrame)
            {
                return;
            }

            // E at the open bus door boards it, and hands wait while riding (ADR-634).
            var transit = GetComponent<PlayerTransit>();
            if (transit != null && transit.ClaimsInteract)
            {
                return;
            }

            // E on an NPC that can be asked is a talk request (ADR-605), not a drop or pick-up.
            var investigation = GetComponent<PlayerInvestigation>();
            if (investigation != null && investigation.ClaimsInteract)
            {
                return;
            }

            // E on the shopkeeper or an unsold product belongs to the shop (ADR-606).
            var commerce = GetComponent<PlayerCommerce>();
            if (commerce != null && commerce.IsInitialized && commerce.ClaimsInteract)
            {
                return;
            }

            // E on a breaker within reach moves it (ADR-618).
            var devices = GetComponent<PlayerDevices>();
            if (devices != null && devices.ClaimsInteract)
            {
                return;
            }

            // E on a facility door within reach works the door (ADR-629).
            var facilities = GetComponent<PlayerFacilities>();
            if (facilities != null && facilities.ClaimsInteract)
            {
                return;
            }

            var held = _items.GetHeldItems(actor.EntityId);
            if (held.Count > 0)
            {
                Drop(held[0]);
            }
            else
            {
                TryPickUpInView();
            }
        }

        private void TryPickUpInView()
        {
            if (!InteractionProbe.TryFindItem(viewOrigin.position, viewOrigin.forward, out var item, out var distance))
            {
                return;
            }

            if (abilitySelection != null && abilitySelection.BlocksPickUp(item.Entity.EntityId))
            {
                return;
            }

            Track(_items.PickUp(new PickUpItemRequest(actor.EntityId, item.Entity.Binding, distance)), isPickUp: true);
        }

        private void Drop(Domain.Entities.EntityId item)
        {
            Track(_items.Drop(new DropItemRequest(actor.EntityId, item)), isPickUp: false);
        }

        private void Track(ItemInteractionResult result, bool isPickUp)
        {
            Report(result);
            if (result.IsPending)
            {
                _pending = result;
                _pendingIsPickUp = isPickUp;
                return;
            }

            Show(result, isPickUp);
        }

        /// <summary>Returns true once the pending request is final (and shown), false while it still waits.</summary>
        private bool FinishPending()
        {
            var result = _items.Refresh(_pending.Value);
            if (result.IsPending)
            {
                return false;
            }

            _pending = null;
            Report(result);
            Show(result, _pendingIsPickUp);
            return true;
        }

        private void Show(ItemInteractionResult result, bool isPickUp)
        {
            if (!result.IsCompleted || !TryGetItemView(result.Item, out var view))
            {
                return;
            }

            if (isPickUp)
            {
                view.ShowHeld(holdAnchor);
            }
            else
            {
                view.ShowInWorld(holdAnchor.position, holdAnchor.rotation);
            }
        }

        /// <summary>After a scene (re)load, shows items the Domain says this actor holds.</summary>
        private void ShowHeldItemsFromState()
        {
            foreach (var item in _items.GetHeldItems(actor.EntityId))
            {
                if (TryGetItemView(item, out var view) && !view.IsShownHeld)
                {
                    view.ShowHeld(holdAnchor);
                }
            }
        }

        private bool TryGetItemView(Domain.Entities.EntityId item, out ItemView view)
        {
            view = null;
            return _presentations.TryGetPresentation(item, out var presentation)
                   && presentation is EntityView entityView
                   && (view = entityView.GetComponent<ItemView>()) != null;
        }

        private void Report(ItemInteractionResult result)
        {
            LastResult = result;
            UnityEngine.Debug.Log($"{LogPrefix} Item interaction: {result}", this);
        }
    }
}
