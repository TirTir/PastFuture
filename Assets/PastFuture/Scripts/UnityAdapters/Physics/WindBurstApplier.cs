using System;
using System.Collections.Generic;
using PastFuture.Application.Abilities;
using PastFuture.Application.Entities;
using PastFuture.Application.Knowledge;
using PastFuture.Application.Loops;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Spatial;
using PastFuture.UnityAdapters.Entities;
using PastFuture.UnityAdapters.Items;

namespace PastFuture.UnityAdapters.Physics
{
    /// <summary>One physical impulse per approved burst. Reports are flushed before velocity checkpoints (ADR-612).</summary>
    public sealed class WindBurstApplier
    {
        private readonly LoopRuntime _loop;
        private readonly AerokinesisService _wind;
        private readonly IEntityPresentationRegistry _registry;
        private readonly IGameplayPauseState _pause;
        private readonly UnityEngine.PhysicsScene _physics;
        private readonly UnityEngine.Collider[] _overlap=new UnityEngine.Collider[512];
        private readonly UnityEngine.RaycastHit[] _hits=new UnityEngine.RaycastHit[512];
        private long _appliedId;
        private CommandId _reportCommand;
        private WindBurstStatus _status;
        private IReadOnlyList<WindTargetObservation> _targets;
        public WindBurstApplier(LoopRuntime loop,IEntityPresentationRegistry registry,IGameplayPauseState pause=null,UnityEngine.PhysicsScene? physicsScene=null)
        {
            _loop=loop??throw new ArgumentNullException(nameof(loop));_wind=loop.Aerokinesis;
            _registry=registry??throw new ArgumentNullException(nameof(registry));_pause=pause;
            _physics=physicsScene??UnityEngine.Physics.defaultPhysicsScene;
            _wind.RegisterReportFlusher(FlushReports);
        }
        public int AppliedBurstCount { get; private set; }
        public int LastAffectedCount { get; private set; }
        public void Step()
        {
            if(_pause?.IsPaused==true||!_wind.IsActive)return;
            var burst=_wind.Pending;
            if(burst==null)return;
            if(_appliedId==burst.Id) {Report();return;}
            var candidates=new SortedDictionary<long,ItemView>();
            var overlaps=_physics.OverlapSphere(Vector(burst.Origin),burst.Range,_overlap,~0,UnityEngine.QueryTriggerInteraction.Ignore);
            for(var i=0;i<overlaps;i++)
            {
                var collider=_overlap[i];
                var view=collider.GetComponentInParent<ItemView>();
                if(view==null||!view.Entity.IsBound||!_registry.IsCurrent(view.Entity.Binding))continue;
                var body=view.GetComponent<UnityEngine.Rigidbody>();
                var at=Position(body.position);
                if(body.isKinematic||view.IsShownHeld||!_wind.IsEligible(burst,view.Entity.EntityId,at)
                    ||!_wind.TryGetMass(view.Entity.EntityId,out var mass)||Math.Abs(body.mass-(float)mass.Kilograms)>0.001f
                    ||Blocked(burst,view,body.position))continue;
                candidates[view.Entity.EntityId.Value]=view;
            }
            _appliedId=burst.Id;_reportCommand=CommandId.None;var applied=new List<WindTargetObservation>();
            _status=overlaps==_overlap.Length||candidates.Count>WindBurstStore.MaxTargets?WindBurstStatus.TargetLimit:WindBurstStatus.NoTargets;
            if(overlaps<_overlap.Length&&candidates.Count<=WindBurstStore.MaxTargets)
                foreach(var view in candidates.Values)
                {
                    var body=view.GetComponent<UnityEngine.Rigidbody>();var at=Position(body.position);
                    var delta=AerokinesisAbility.VelocityChange(burst,at,body.mass);
                    // An impulse changes velocity immediately; the next physics step resolves gravity and collisions.
                    // No deferred AddForce accumulator can escape the F5 velocity checkpoint.
                    body.WakeUp();body.linearVelocity+=Vector(delta);
                    applied.Add(new WindTargetObservation(view.Entity.Binding,at));
                }
            _targets=applied.AsReadOnly();LastAffectedCount=applied.Count;
            if(applied.Count>0){_status=WindBurstStatus.Applied;AppliedBurstCount++;}
            Report();
        }
        private bool Blocked(WindBurst burst,ItemView target,UnityEngine.Vector3 point)
        {
            var origin=Vector(burst.Origin);var delta=point-origin;var distance=delta.magnitude;
            var hits=_physics.Raycast(origin,delta.normalized,_hits,distance,~0,UnityEngine.QueryTriggerInteraction.Ignore);
            if(hits==_hits.Length)return true;
            for(var i=0;i<hits;i++)
            {
                var hit=_hits[i];
                if(hit.collider.GetComponentInParent<ItemView>()==target)continue;
                var entity=hit.collider.GetComponentInParent<EntityView>();
                if(entity!=null&&entity.EntityId==burst.Actor)continue;
                if(hit.distance<distance-0.001f)return true;
            }
            return false;
        }
        private void Report()
        {
            if(_wind.Pending?.Id!=_appliedId||(_reportCommand.IsValid&&_wind.IsPending(_reportCommand)))return;
            if(_reportCommand.IsValid&&_wind.TryGetReceipt(_reportCommand,out var receipt)&&!receipt.IsCompleted)
            {
                // The old physical body is gone or no longer free. Never replay its impulse on the replacement view.
                _status=WindBurstStatus.Interrupted;_targets=Array.Empty<WindTargetObservation>();
            }
            var result=_wind.Complete(_appliedId,_status,_targets,_registry);
            _reportCommand=result.IsAccepted?result.Id:CommandId.None;
        }
        public void FlushReports()
        {
            if(!_wind.IsActive||_appliedId==0||_wind.Pending?.Id!=_appliedId)return;
            for(var i=0;i<3&&_wind.Pending?.Id==_appliedId;i++) {Report();_loop.Simulation.Tick(0);}
            if(_wind.Pending?.Id==_appliedId)throw new SnapshotException("Wind physics report did not reach a stable boundary.");
        }
        private static WorldPosition Position(UnityEngine.Vector3 p)=>new WorldPosition(p.x,p.y,p.z);
        private static UnityEngine.Vector3 Vector(WorldPosition p)=>new UnityEngine.Vector3(p.X,p.Y,p.Z);
    }
}
