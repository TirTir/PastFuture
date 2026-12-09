using System.Collections.Generic;
using PastFuture.Application.Entities;
using PastFuture.Application.Physics;
using PastFuture.Domain.Spatial;
using PastFuture.UnityAdapters.Entities;
using PastFuture.UnityAdapters.Items;

namespace PastFuture.UnityAdapters.Physics
{
    /// <summary>
    /// Reports what Unity physics did to one entity (Handover 16-17: actual collision → observation; ADR-575).
    /// Contact begin/end per other collider, and "came to rest" once per movement (including the first
    /// settle after loading). While the body is kinematic (held) it reports nothing and closes its contacts. While an
    /// <see cref="Items.ItemView"/> on it is under telekinesis it reports contacts but no rest: hovering is not resting
    /// (ADR-583); the first rest after the control ends is reported.
    /// Only a currently bound view reports, so a rejected duplicate (UNITY_T024) has no physics authority.
    /// The sink arrives through <see cref="Initialize"/> (Manual DI, ADR-569).
    /// </summary>
    [UnityEngine.DisallowMultipleComponent]
    [UnityEngine.RequireComponent(typeof(EntityView))]
    [UnityEngine.RequireComponent(typeof(UnityEngine.Rigidbody))]
    public sealed class PhysicsObservationReporter : UnityEngine.MonoBehaviour
    {
        private PastFuture.Application.Knowledge.IGameplayPauseState _pause;
        public void InitializeGameplayPause(PastFuture.Application.Knowledge.IGameplayPauseState pause) => _pause = pause;
        /// <summary>Linear speed (m/s) below which the body counts as still.</summary>
        [UnityEngine.SerializeField] private float restSpeed = 0.05f;

        /// <summary>Angular speed (rad/s) below which the body counts as still.</summary>
        [UnityEngine.SerializeField] private float restAngularSpeed = 0.1f;

        /// <summary>Consecutive still physics steps before reporting rest (0.2 s at the 0.02 s step).</summary>
        [UnityEngine.SerializeField] private int restSteps = 10;

        /// <summary>Speed (m/s) above which the body counts as moving again.</summary>
        [UnityEngine.SerializeField] private float moveSpeed = 0.2f;

        private readonly HashSet<UnityEngine.Collider> _contacts = new HashSet<UnityEngine.Collider>();
        private IPhysicsObservationSink _sink;
        private EntityView _entity;
        private UnityEngine.Rigidbody _body;
        private ItemView _item;
        private bool _awaitingRest = true;
        private int _stillSteps;

        public bool IsInitialized => _sink != null;

        /// <summary>Status of the last submission, for debugging and tests.</summary>
        public PhysicsObservationStatus? LastStatus { get; private set; }

        public int SubmittedCount { get; private set; }

        /// <summary>Contacts this reporter considers open (reported began, not yet ended).</summary>
        public int OpenContactCount => _contacts.Count;

        public void Initialize(IPhysicsObservationSink sink)
        {
            _sink = sink ?? throw new System.ArgumentNullException(nameof(sink));
        }

        private void Awake()
        {
            _entity = GetComponent<EntityView>();
            _body = GetComponent<UnityEngine.Rigidbody>();
            _item = GetComponent<ItemView>();
        }

        private void FixedUpdate()
        {
            if (!CanReport())
            {
                return;
            }

            if (_body.isKinematic)
            {
                EndAllContacts();
                _awaitingRest = true;
                _stillSteps = 0;
                return;
            }

            if (_item != null && _item.IsUnderTelekinesis)
            {
                _awaitingRest = true;
                _stillSteps = 0;
                return;
            }

            var linear = _body.linearVelocity.magnitude;
            var still = _body.IsSleeping() || (linear < restSpeed && _body.angularVelocity.magnitude < restAngularSpeed);
            if (still)
            {
                _stillSteps++;
            }
            else
            {
                _stillSteps = 0;
                if (linear > moveSpeed)
                {
                    _awaitingRest = true;
                }
            }

            if (_awaitingRest && _stillSteps >= restSteps)
            {
                _awaitingRest = false;
                Submit(PhysicsObservationType.CameToRest, default, 0, transform.position, 0f);
            }
        }

        private void OnCollisionEnter(UnityEngine.Collision collision)
        {
            if (!CanReport() || !_contacts.Add(collision.collider))
            {
                return;
            }

            var point = collision.contactCount > 0 ? collision.GetContact(0).point : transform.position;
            SubmitContact(PhysicsObservationType.ContactBegan, collision.collider, point, collision.relativeVelocity.magnitude);
        }

        private void OnCollisionExit(UnityEngine.Collision collision)
        {
            if (!CanReport() || !_contacts.Remove(collision.collider))
            {
                return;
            }

            SubmitContact(PhysicsObservationType.ContactEnded, collision.collider, transform.position, collision.relativeVelocity.magnitude);
        }

        private bool CanReport() => _pause?.IsPaused != true && _sink != null && _entity != null && _entity.IsBound;

        private void EndAllContacts()
        {
            if (_contacts.Count == 0)
            {
                return;
            }

            var ended = new List<UnityEngine.Collider>(_contacts);
            _contacts.Clear();
            foreach (var other in ended)
            {
                if (other != null)
                {
                    SubmitContact(PhysicsObservationType.ContactEnded, other, transform.position, 0f);
                }
            }
        }

        private void SubmitContact(PhysicsObservationType type, UnityEngine.Collider other, UnityEngine.Vector3 point, float relativeSpeed)
        {
            var otherView = other.GetComponentInParent<EntityView>();
            var target = otherView != null && otherView.IsBound ? otherView.Binding : default(EntityBinding);
            var objectKey = target.IsNone ? other.GetInstanceID() : 0;
            Submit(type, target, objectKey, point, relativeSpeed);
        }

        private void Submit(PhysicsObservationType type, EntityBinding target, long objectKey, UnityEngine.Vector3 point, float relativeSpeed)
        {
            var step = (long)System.Math.Round(UnityEngine.Time.fixedTimeAsDouble / UnityEngine.Time.fixedDeltaTime);
            var observation = new PhysicsObservation(
                type, _entity.Binding, target, objectKey, step, new WorldPosition(point.x, point.y, point.z), relativeSpeed);
            LastStatus = _sink.Submit(observation);
            SubmittedCount++;
        }
    }
}
