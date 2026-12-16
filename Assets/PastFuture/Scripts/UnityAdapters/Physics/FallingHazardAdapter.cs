using System;
using System.Collections.Generic;
using PastFuture.Application.Commands;
using PastFuture.Application.Entities;
using PastFuture.Application.Physics;
using PastFuture.Domain.Physics;
using PastFuture.Domain.Spatial;
using PastFuture.UnityAdapters.Entities;
using PastFuture.UnityAdapters.Items;

namespace PastFuture.UnityAdapters.Physics
{
    /// <summary>Physics authority while this fixture body is bound. Publishes checkpoints; restores only on binding.</summary>
    [UnityEngine.DisallowMultipleComponent]
    [UnityEngine.RequireComponent(typeof(EntityView),typeof(UnityEngine.Rigidbody),typeof(ItemView))]
    public sealed class FallingHazardAdapter : UnityEngine.MonoBehaviour
    {
        private PastFuture.Application.Knowledge.IGameplayPauseState _pause;
        public void InitializeGameplayPause(PastFuture.Application.Knowledge.IGameplayPauseState pause) => _pause = pause;
        private FallingHazardService _service;
        private IEntityPresentationRegistry _registry;
        private EntityView _entity;
        private ItemView _item;
        private UnityEngine.Rigidbody _body;
        private long _sequence;
        private EntityBinding _registeredBinding;
        private bool _released;
        private readonly HashSet<UnityEngine.Collider> _contacts=new HashSet<UnityEngine.Collider>();
        public CommandSubmission LastSubmission { get; private set; }
        public void Initialize(FallingHazardService service,IEntityPresentationRegistry registry)
        {
            if(_service!=null&&_entity!=null)_service.UnregisterCheckpointSource(_registeredBinding);
            _service=service??throw new ArgumentNullException(nameof(service));
            _registry=registry??throw new ArgumentNullException(nameof(registry));
            _entity=GetComponent<EntityView>(); _item=GetComponent<ItemView>(); _body=GetComponent<UnityEngine.Rigidbody>();
            if(!_entity.IsBound||!service.TryGet(_entity.EntityId,out var state))throw new ArgumentException("A bound registered hazard is required.");
            _sequence=state.Sequence; _contacts.Clear();
            _body.isKinematic=false;
            _body.position=Vector(state.Body.Position);
            _body.rotation=new UnityEngine.Quaternion(state.Body.Rotation.X,state.Body.Rotation.Y,state.Body.Rotation.Z,state.Body.Rotation.W);
            _body.mass=(float)state.Definition.Mass.Kilograms;
            _body.collisionDetectionMode=UnityEngine.CollisionDetectionMode.ContinuousDynamic;
            _body.linearVelocity=Vector(state.Body.Velocity); _body.angularVelocity=Vector(state.Body.AngularVelocity);
            _released=state.Status!=FallingHazardStatus.Armed&&state.Status!=FallingHazardStatus.ReleaseRequested;
            _body.isKinematic=((state.Status==FallingHazardStatus.Armed||state.Status==FallingHazardStatus.ReleaseRequested)
                &&!service.IsControlled(_entity.EntityId))||_item.IsShownHeld;
            if(service.IsControlled(_entity.EntityId))_item.BeginTelekinesis();
            _body.useGravity=!_item.IsUnderTelekinesis;
            _registeredBinding=_entity.Binding;
            service.RegisterCheckpointSource(_registeredBinding,registry,CaptureCheckpoint);
        }
        private void FixedUpdate()=>Step();
        /// <summary>Call before the physics step. Tests may drive a script simulation with this same method.</summary>
        public void Step()
        {
            if(_pause?.IsPaused == true || _service==null||!_service.IsActive||!_entity.IsBound||!_service.TryGet(_entity.EntityId,out var state))return;
            if(_service.IsControlled(_entity.EntityId))_item.BeginTelekinesis();else _item.EndTelekinesis();
            // Frozen in its own time: it neither falls nor hits anything; a due release waits for the resume (ADR-613).
            if(_item.IsShownHeld||_item.IsTimeStopped){_contacts.Clear();return;}
            if(!_released&&state.Status==FallingHazardStatus.ReleaseRequested)
            {
                _released=true; _body.isKinematic=false; _body.WakeUp();
            }
            if(state.Status==FallingHazardStatus.Armed)
                _body.isKinematic=!_item.IsUnderTelekinesis;
            Publish(default,0);
        }
        public void CaptureCheckpoint()
        {
            if(_pause?.IsPaused != true && _service!=null&&_service.IsActive&&_entity.IsBound&&!_item.IsShownHeld)Publish(default,0);
        }
        private void OnDestroy(){if(_service!=null)_service.UnregisterCheckpointSource(_registeredBinding);}
        private void OnCollisionEnter(UnityEngine.Collision collision)
        {
            if(_pause?.IsPaused == true || _service==null||!_service.IsActive||!_entity.IsBound||_item.IsTimeStopped||!_contacts.Add(collision.collider))return;
            var view=collision.collider.GetComponentInParent<EntityView>();
            Publish(view!=null&&view.IsBound?view.Binding:default,collision.relativeVelocity.magnitude);
        }
        private void OnCollisionExit(UnityEngine.Collision collision)=>_contacts.Remove(collision.collider);
        private void Publish(EntityBinding contact,float speed)
        {
            if(!_service.TryGet(_entity.EntityId,out var state))return;
            var q=_body.rotation;
            var body=new HazardBodyState(Position(_body.position),new BodyRotation(q.x,q.y,q.z,q.w),
                Position(_body.linearVelocity),Position(_body.angularVelocity));
            // Actual Unity sleep, not a game-time threshold. Controlled hover is never settlement.
            var settled=_released&&!_item.IsUnderTelekinesis&&!_item.IsTimeStopped&&_body.IsSleeping();
            LastSubmission=_service.Observe(new FallingHazardObservation(_service.Context,_entity.Binding,contact,++_sequence,
                body,settled,speed,state.ReleaseEvent,_released),_registry);
        }
        private static WorldPosition Position(UnityEngine.Vector3 p)=>new WorldPosition(p.x,p.y,p.z);
        private static UnityEngine.Vector3 Vector(WorldPosition p)=>new UnityEngine.Vector3(p.X,p.Y,p.Z);
    }
}
