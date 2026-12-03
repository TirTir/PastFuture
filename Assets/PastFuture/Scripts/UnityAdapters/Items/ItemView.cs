using PastFuture.UnityAdapters.Entities;

namespace PastFuture.UnityAdapters.Items
{
    /// <summary>
    /// Presentation of a pick-up-able item (ADR-574). Shows the placement that the Domain decided:
    /// held (kinematic, no collider, attached to a hold anchor) or in the world (simulated rigidbody).
    /// It never decides placement itself.
    /// </summary>
    [UnityEngine.DisallowMultipleComponent]
    [UnityEngine.RequireComponent(typeof(EntityView))]
    [UnityEngine.RequireComponent(typeof(UnityEngine.Rigidbody))]
    public sealed class ItemView : UnityEngine.MonoBehaviour
    {
        private EntityView _entity;
        private UnityEngine.Rigidbody _body;
        private UnityEngine.Collider[] _colliders;

        public EntityView Entity => _entity != null ? _entity : (_entity = GetComponent<EntityView>());

        /// <summary>True while shown as held.</summary>
        public bool IsShownHeld { get; private set; }

        private void Awake()
        {
            _entity = GetComponent<EntityView>();
            _body = GetComponent<UnityEngine.Rigidbody>();
            _colliders = GetComponentsInChildren<UnityEngine.Collider>(true);
        }

        /// <summary>Attaches the item to <paramref name="anchor"/> with physics and collisions off.</summary>
        public void ShowHeld(UnityEngine.Transform anchor)
        {
            if (anchor == null)
            {
                throw new System.ArgumentNullException(nameof(anchor));
            }

            if (!_body.isKinematic)
            {
                _body.linearVelocity = UnityEngine.Vector3.zero;
                _body.angularVelocity = UnityEngine.Vector3.zero;
            }

            _body.isKinematic = true;
            SetCollidersEnabled(false);
            transform.SetParent(anchor, false);
            transform.localPosition = UnityEngine.Vector3.zero;
            transform.localRotation = UnityEngine.Quaternion.identity;
            IsShownHeld = true;
        }

        /// <summary>Releases the item at the given pose; physics takes over from there.</summary>
        public void ShowInWorld(UnityEngine.Vector3 position, UnityEngine.Quaternion rotation)
        {
            transform.SetParent(null, true);
            transform.SetPositionAndRotation(position, rotation);
            SetCollidersEnabled(true);
            _body.isKinematic = false;
            _body.linearVelocity = UnityEngine.Vector3.zero;
            _body.angularVelocity = UnityEngine.Vector3.zero;
            IsShownHeld = false;
        }

        private void SetCollidersEnabled(bool enabled)
        {
            foreach (var collider in _colliders)
            {
                collider.enabled = enabled;
            }
        }
    }
}
