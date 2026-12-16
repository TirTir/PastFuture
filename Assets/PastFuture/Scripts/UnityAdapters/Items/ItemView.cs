using PastFuture.UnityAdapters.Entities;

namespace PastFuture.UnityAdapters.Items
{
    /// <summary>
    /// Presentation of a pick-up-able item (ADR-574). Shows the placement that the Domain decided:
    /// held (kinematic, no collider, attached to a hold anchor) or in the world (simulated rigidbody).
    /// It never decides placement itself. Also carries out approved physical work on the body (ADR-583, ADR-584):
    /// telekinetic control (no gravity, driven towards a target point, collisions stay on) and a one-time lift.
    /// Provisional tuning values; none come from the GDD.
    /// </summary>
    [UnityEngine.DisallowMultipleComponent]
    [UnityEngine.RequireComponent(typeof(EntityView))]
    [UnityEngine.RequireComponent(typeof(UnityEngine.Rigidbody))]
    public sealed class ItemView : UnityEngine.MonoBehaviour
    {
        private EntityView _entity;
        private UnityEngine.Rigidbody _body;
        private UnityEngine.Collider[] _colliders;
        private UnityEngine.RigidbodyInterpolation _worldInterpolation;
        private bool _kinematicBeforeStop;

        public EntityView Entity => _entity != null ? _entity : (_entity = GetComponent<EntityView>());

        /// <summary>True while shown as held.</summary>
        public bool IsShownHeld { get; private set; }

        /// <summary>Speed (m/s) per metre of distance to the target point while under telekinesis. Provisional.</summary>
        public const float TelekinesisGain = 8f;

        /// <summary>Top speed (m/s) of an item under telekinesis. Provisional.</summary>
        public const float TelekinesisMaxSpeed = 6f;

        /// <summary>Upward speed change (m/s) of the one-time telekinetic lift: about 0.3 m up and back. Provisional.</summary>
        public const float LiftSpeed = 2.5f;

        /// <summary>True while a telekinetic control drives the body (gravity off, collisions on).</summary>
        public bool IsUnderTelekinesis { get; private set; }

        /// <summary>True while the body is frozen in place by a time stop (AB_001, ADR-613). Collisions stay on.</summary>
        public bool IsTimeStopped { get; private set; }

        /// <summary>The body's mass in kilograms, which the scene declares to the Domain (ADR-583).</summary>
        public float Mass => (_body != null ? _body : GetComponent<UnityEngine.Rigidbody>()).mass;

        private void Awake()
        {
            _entity = GetComponent<EntityView>();
            _body = GetComponent<UnityEngine.Rigidbody>();
            _worldInterpolation=_body.interpolation;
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
            // A held body follows the animated/CharacterController hierarchy. World-space interpolation would
            // otherwise keep its old physics pose and counteract the parent's motion (ADR-603 carrying regression).
            _body.interpolation=UnityEngine.RigidbodyInterpolation.None;
            SetCollidersEnabled(false);
            IsTimeStopped = false;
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
            IsTimeStopped = false;
            _body.isKinematic = false;
            _body.interpolation=_worldInterpolation;
            _body.linearVelocity = UnityEngine.Vector3.zero;
            _body.angularVelocity = UnityEngine.Vector3.zero;
            IsShownHeld = false;
        }

        /// <summary>
        /// Freezes the body where it is as an immovable obstacle (ADR-592, ADR-613). Forces and impacts it receives are
        /// lost. The caller reads the motion first and gives it back to <see cref="EndTimeStop"/>.
        /// </summary>
        public void BeginTimeStop()
        {
            if (IsTimeStopped || IsShownHeld)
            {
                return;
            }

            _kinematicBeforeStop = _body.isKinematic;
            _body.isKinematic = true;
            IsTimeStopped = true;
        }

        /// <summary>Lets the body go on with the given motion. Does nothing when it is not frozen (picked up, replaced).</summary>
        public void EndTimeStop(UnityEngine.Vector3 velocity, UnityEngine.Vector3 angularVelocity)
        {
            if (!IsTimeStopped)
            {
                return;
            }

            IsTimeStopped = false;
            _body.isKinematic = _kinematicBeforeStop;
            if (_body.isKinematic)
            {
                return;
            }

            _body.WakeUp();
            _body.linearVelocity = velocity;
            _body.angularVelocity = angularVelocity;
        }

        /// <summary>Starts showing telekinetic control: gravity off, physics and collisions stay on.</summary>
        public void BeginTelekinesis()
        {
            if (IsUnderTelekinesis)
            {
                return;
            }

            _body.useGravity = false;
            _body.WakeUp();
            IsUnderTelekinesis = true;
        }

        /// <summary>Ends telekinetic control: gravity back on; physics takes over from where the item is.</summary>
        public void EndTelekinesis()
        {
            if (!IsUnderTelekinesis)
            {
                return;
            }

            _body.useGravity = true;
            _body.WakeUp();
            IsUnderTelekinesis = false;
        }

        /// <summary>
        /// One physics step of telekinetic control: sets the velocity towards <paramref name="target"/> (proportional to the
        /// distance, capped) and damps spin. Collisions are resolved by the physics engine, so walls stop the item.
        /// </summary>
        public void DriveTowards(UnityEngine.Vector3 target)
        {
            if (!IsUnderTelekinesis || _body.isKinematic)
            {
                return;
            }

            var velocity = (target - _body.position) * TelekinesisGain;
            _body.linearVelocity = UnityEngine.Vector3.ClampMagnitude(velocity, TelekinesisMaxSpeed);
            _body.angularVelocity *= 0.9f;
        }

        /// <summary>
        /// The one-time telekinetic lift (ADR-584): an upward speed change and a slight tilt; gravity brings the item down.
        /// Returns false, and does nothing, when the item is not free to move (held).
        /// </summary>
        public bool TryApplyLift()
        {
            if (_body.isKinematic || IsShownHeld)
            {
                return false;
            }

            _body.WakeUp();
            _body.AddForce(UnityEngine.Vector3.up * LiftSpeed, UnityEngine.ForceMode.VelocityChange);
            _body.AddTorque(new UnityEngine.Vector3(0.6f, 0f, 0.3f), UnityEngine.ForceMode.VelocityChange);
            return true;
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
