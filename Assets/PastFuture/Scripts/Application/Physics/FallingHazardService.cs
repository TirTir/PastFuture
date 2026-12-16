using System;
using System.Collections.Generic;
using PastFuture.Application.Commands;
using PastFuture.Application.Entities;
using PastFuture.Application.Loops;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Physics;
using PastFuture.Domain.Time;

namespace PastFuture.Application.Physics
{
    public readonly struct PhysicsWorldContext
    {
        public PhysicsWorldContext(SessionId session,LoopId loop,long generation,GameTime time)
        { Session=session; Loop=loop; Generation=generation; Time=time; }
        public SessionId Session { get; }
        public LoopId Loop { get; }
        public long Generation { get; }
        public GameTime Time { get; }
    }

    /// <summary>A bounded fixture's real physics checkpoint and optional actual actor contact. Not an NPC sighting.</summary>
    public sealed class FallingHazardObservation
    {
        public FallingHazardObservation(PhysicsWorldContext context,EntityBinding source,EntityBinding contact,long sequence,
            HazardBodyState body,bool settled,float impactSpeed,long releaseEvent,bool released=true)
        { Context=context; Source=source; Contact=contact; Sequence=sequence; Body=body; Settled=settled;
            ImpactSpeed=impactSpeed; ReleaseEvent=releaseEvent; Released=released; }
        public PhysicsWorldContext Context { get; }
        public EntityBinding Source { get; }
        public EntityBinding Contact { get; }
        public long Sequence { get; }
        public HazardBodyState Body { get; }
        public bool Settled { get; }
        public bool Released { get; }
        public float ImpactSpeed { get; }
        public long ReleaseEvent { get; }
    }

    /// <summary>Loop-owned rules, also registered in the NoPhysics sandbox. A request never fabricates a collision.</summary>
    public sealed class FallingHazardService : IScheduledEventHandler,ICommandHandler
    {
        private readonly LoopRuntime _loop;
        private readonly Dictionary<EntityBinding,(IEntityPresentationRegistry registry,Action capture)> _checkpoints = new Dictionary<EntityBinding,(IEntityPresentationRegistry,Action)>();
        public FallingHazardService(LoopRuntime loop)
        {
            _loop=loop??throw new ArgumentNullException(nameof(loop));
            foreach(var definition in loop.Definition.FallingHazards)
            {
                if(!loop.World.FallingHazards.TryGet(definition.Item,out var state)||state.Definition.ReleaseAt!=definition.ReleaseAt
                    ||!state.Definition.Mass.Equals(definition.Mass)||state.Definition.MinimumImpactSpeed!=definition.MinimumImpactSpeed
                    ||!SameBody(state.Definition.InitialBody,definition.InitialBody))throw new ArgumentException("Saved hazard differs from its definition.");
            }
            if(loop.World.FallingHazards.Count!=loop.Definition.FallingHazards.Count)throw new ArgumentException("Saved hazard count differs.");
            loop.Simulation.RegisterEventHandler(FallingHazardDefinition.EventType,this);
            loop.Simulation.RegisterHandler(ObservationCommand.TypeName,this);
        }
        private static bool SameBody(HazardBodyState a,HazardBodyState b) => a.Position.Equals(b.Position)&&a.Rotation.Equals(b.Rotation)
            &&a.Velocity.Equals(b.Velocity)&&a.AngularVelocity.Equals(b.AngularVelocity);
        public PhysicsWorldContext Context => new PhysicsWorldContext(_loop.Session,_loop.Id,_loop.ExecutionGeneration,_loop.Simulation.Now);
        public bool TryGet(EntityId item,out FallingHazardState state) => _loop.World.FallingHazards.TryGet(item,out state);
        /// <summary>Under telekinesis. An object whose time is stopped is not driven by anyone (ADR-613).</summary>
        public bool IsControlled(EntityId item) => _loop.World.Activations.TryGetActiveOnTarget(item,out var a)
            && a.Ability!=PastFuture.Domain.Abilities.TimeControlAbility.Id;
        public void RegisterCheckpointSource(EntityBinding binding,IEntityPresentationRegistry registry,Action capture)
        {
            if(binding.IsNone||registry==null||capture==null||!registry.IsCurrent(binding))throw new ArgumentException("A current checkpoint source is required.");
            _checkpoints[binding]=(registry,capture);
        }
        public void UnregisterCheckpointSource(EntityBinding binding)=>_checkpoints.Remove(binding);
        /// <summary>Only called outside Tick, at a save safe point. Capture actual bodies, then commit their Commands.</summary>
        public void PrepareSave()
        {
            if(!IsActive||_checkpoints.Count==0)return;
            var stale=new List<EntityBinding>();
            foreach(var source in _checkpoints)
            {
                if(!source.Value.registry.IsCurrent(source.Key)){stale.Add(source.Key);continue;}
                try{source.Value.capture();}
                catch(Exception e){throw new PastFuture.Domain.Persistence.SnapshotException("Physical checkpoint capture failed.",e);}
            }
            foreach(var binding in stale)_checkpoints.Remove(binding);
            _loop.Simulation.Tick(0);
        }
        public bool IsActive => _loop.IsActive&&!_loop.IsTerminationRequested;
        private CommandRejection Validate(FallingHazardObservation o,IEntityPresentationRegistry registry,bool processing)
        {
            if(!IsActive)return CommandRejection.LoopNotActive;
            if(o==null||o.Body==null||registry==null||o.Source.IsNone||o.Sequence<=0||float.IsNaN(o.ImpactSpeed)
                ||float.IsInfinity(o.ImpactSpeed)||o.ImpactSpeed<0)return CommandRejection.InvalidPayload;
            if(o.Context.Session!=_loop.Session||o.Context.Loop!=_loop.Id||o.Context.Generation!=_loop.ExecutionGeneration
                ||o.Context.Time>_loop.Simulation.Now||(!processing&&o.Context.Time!=_loop.Simulation.Now))return CommandRejection.InvalidPayload;
            if(!registry.IsCurrent(o.Source)||(!o.Contact.IsNone&&!registry.IsCurrent(o.Contact)))return CommandRejection.StaleBinding;
            if(!TryGet(o.Source.EntityId,out var state)||state.ReleaseEvent!=o.ReleaseEvent||o.Sequence<=state.Sequence
                ||o.Context.Time<state.ObservedAt)return CommandRejection.InvalidPayload;
            return CommandRejection.None;
        }
        public CommandSubmission Observe(FallingHazardObservation observation,IEntityPresentationRegistry registry)
        {
            var rejection=Validate(observation,registry,false);
            if(rejection!=CommandRejection.None)return new CommandSubmission(CommandSubmissionStatus.Rejected,CommandId.None,rejection);
            var causes=observation.ReleaseEvent>0?new[]{new CauseRef(CauseKind.ScheduledEvent,observation.ReleaseEvent)}:Array.Empty<CauseRef>();
            return _loop.Simulation.Submit(CommandSource.PhysicsAdapter,EntityId.None,new ObservationCommand(observation,registry),causes);
        }
        public void Plan(ScheduledEventContext context)
        {
            if(!(context.Event.Payload is FallingHazardReleasePayload payload))throw new ArgumentException("Missing hazard payload.");
            context.Change.Add(FallingHazardOperations.Release(payload.Item,context.Event.Id.Value));
        }
        public CommandHandlerResult Handle(CommandContext context)
        {
            if(context.Command.Source!=CommandSource.PhysicsAdapter)return CommandHandlerResult.Rejected(CommandRejection.SourceNotAllowed);
            if(!(context.Command.Payload is ObservationCommand command))return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
            var o=command.Observation;
            var rejection=Validate(o,command.Registry,true);
            if(rejection!=CommandRejection.None)return CommandHandlerResult.Rejected(rejection);
            if(o.Context.Time!=context.Command.RequestedTime)return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
            return CommandHandlerResult.FromCommit(context.Commit(context.BeginChange().Add(FallingHazardOperations.Observe(o.Source.EntityId,
                o.Sequence,o.Context.Time,o.Body,o.Settled,o.Contact.EntityId,o.ImpactSpeed,o.ReleaseEvent,o.Released)).Build()));
        }
        private sealed class ObservationCommand : ICommandPayload
        {
            public const string TypeName="Physics.FallingHazardObservation";
            public ObservationCommand(FallingHazardObservation observation,IEntityPresentationRegistry registry){Observation=observation;Registry=registry;}
            public FallingHazardObservation Observation { get; }
            public IEntityPresentationRegistry Registry { get; }
            public string CommandType=>TypeName;
        }
    }
}
