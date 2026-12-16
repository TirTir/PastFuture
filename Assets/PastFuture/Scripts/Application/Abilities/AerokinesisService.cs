using System;
using System.Collections.Generic;
using PastFuture.Application.Commands;
using PastFuture.Application.Entities;
using PastFuture.Application.Loops;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Causality;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Spatial;

namespace PastFuture.Application.Abilities
{
    /// <summary>Opaque capability of one runtime, never saved or accepted by another loop/execution.</summary>
    public sealed class WindContext { internal WindContext() { } }
    public sealed class ActivateWindCommand : ICommandPayload, IEquatable<ActivateWindCommand>
    {
        public const string TypeName="Aerokinesis.Activate";
        public ActivateWindCommand(WindContext context,EntityBinding actor,WorldPosition feet,WorldPosition origin,
            WorldPosition direction,IEntityPresentationRegistry registry)
        { Context=context;Actor=actor;Feet=feet;Origin=origin;Direction=direction;Registry=registry; }
        public string CommandType=>TypeName;
        public WindContext Context { get; }
        public EntityBinding Actor { get; }
        public WorldPosition Feet { get; }
        public WorldPosition Origin { get; }
        public WorldPosition Direction { get; }
        public IEntityPresentationRegistry Registry { get; }
        public bool Equals(ActivateWindCommand other)=>other!=null&&ReferenceEquals(Context,other.Context)&&Actor.Equals(other.Actor)
            &&Feet.Equals(other.Feet)&&Origin.Equals(other.Origin)&&Direction.Equals(other.Direction)&&ReferenceEquals(Registry,other.Registry);
        public override bool Equals(object obj)=>Equals(obj as ActivateWindCommand);
        public override int GetHashCode()=>Actor.GetHashCode()^Origin.GetHashCode()^Direction.GetHashCode();
    }
    public sealed class WindTargetObservation
    {
        public WindTargetObservation(EntityBinding binding,WorldPosition position) { Binding=binding;Position=position; }
        public EntityBinding Binding { get; }
        public WorldPosition Position { get; }
    }
    public sealed class CompleteWindCommand : ICommandPayload, IEquatable<CompleteWindCommand>
    {
        public const string TypeName="Aerokinesis.Complete";
        public CompleteWindCommand(WindContext context,long id,WindBurstStatus status,IEnumerable<WindTargetObservation> targets,IEntityPresentationRegistry registry)
        { Context=context;Id=id;Status=status;Targets=new List<WindTargetObservation>(targets??Array.Empty<WindTargetObservation>()).AsReadOnly();Registry=registry; }
        public string CommandType=>TypeName;
        public WindContext Context { get; }
        public long Id { get; }
        public WindBurstStatus Status { get; }
        public IReadOnlyList<WindTargetObservation> Targets { get; }
        public IEntityPresentationRegistry Registry { get; }
        public bool Equals(CompleteWindCommand other)
        {
            if(other==null||!ReferenceEquals(Context,other.Context)||Id!=other.Id||Status!=other.Status||!ReferenceEquals(Registry,other.Registry)||Targets.Count!=other.Targets.Count)return false;
            for(var i=0;i<Targets.Count;i++) if(Targets[i]==null||other.Targets[i]==null||!Targets[i].Binding.Equals(other.Targets[i].Binding)||!Targets[i].Position.Equals(other.Targets[i].Position))return false;
            return true;
        }
        public override bool Equals(object obj)=>Equals(obj as CompleteWindCommand);
        public override int GetHashCode()=>Id.GetHashCode()^(int)Status;
    }
    /// <summary>AB_008's commands and checkpoint reporting. Present in actual loops and isolated sandboxes.</summary>
    public sealed class AerokinesisService : ICommandHandler
    {
        private readonly LoopRuntime _loop;
        private CommandId _queued;
        private long _lastBoundary=-1;
        private Action _flushReports;
        public AerokinesisService(LoopRuntime loop)
        {
            _loop=loop??throw new ArgumentNullException(nameof(loop));
            loop.Simulation.RegisterHandler(ActivateWindCommand.TypeName,this);
            loop.Simulation.RegisterHandler(CompleteWindCommand.TypeName,this);
            if(loop.Abilities.TryGetDefinition(AerokinesisAbility.Id,out _))loop.Abilities.RegisterInitialEffect(AerokinesisAbility.Id,new InitialEffect());
        }
        public WindContext Context { get; }=new WindContext();
        public bool IsActive=>_loop.IsActive&&!_loop.IsTerminationRequested;
        public bool IsAvailable=>IsActive&&_loop.World.Abilities.Selected==AerokinesisAbility.Id
            &&_loop.World.Abilities.Status==AbilitySelectionStatus.Completed;
        public WindBurst Pending=>IsActive?_loop.World.Wind.Pending:null;
        public WindBurst Latest=>IsActive?_loop.World.Wind.Latest:null;
        public bool IsEligible(WindBurst burst,EntityId item,WorldPosition position)
        {
            return IsActive&&burst!=null&&ReferenceEquals(Pending,burst)&&AerokinesisAbility.Contains(burst,position)
                &&!(burst.IsInitial&&item==_loop.World.Abilities.SelectedItem)
                &&_loop.World.Items.TryGetPlacement(item,out var p)&&p.Kind==ItemPlacementKind.InWorld
                &&_loop.World.Items.TryGetMass(item,out _);
        }
        public bool TryGetMass(EntityId item,out ItemMass mass)=>_loop.World.Items.TryGetMass(item,out mass);
        public CommandSubmission Activate(EntityBinding actor,WorldPosition feet,WorldPosition origin,WorldPosition direction,IEntityPresentationRegistry registry)
        {
            if(actor.EntityId==_loop.Protagonist&&_queued.IsValid&&_loop.Simulation.IsPending(_queued))return new CommandSubmission(CommandSubmissionStatus.AlreadyQueued,_queued,CommandRejection.None);
            var result=_loop.Simulation.Submit(CommandSource.Player,actor.EntityId,new ActivateWindCommand(Context,actor,feet,origin,direction,registry));
            if(result.IsAccepted&&actor.EntityId==_loop.Protagonist)_queued=result.Id;return result;
        }
        public CommandSubmission Complete(long id,WindBurstStatus status,IEnumerable<WindTargetObservation> targets,IEntityPresentationRegistry registry)=>
            _loop.Simulation.Submit(CommandSource.PhysicsAdapter,EntityId.None,new CompleteWindCommand(Context,id,status,targets,registry));
        public bool IsPending(CommandId command)=>_loop.Simulation.IsPending(command);
        public bool TryGetReceipt(CommandId command,out CommandReceipt receipt)=>_loop.Simulation.TryGetReceipt(command,out receipt);
        public void RegisterReportFlusher(Action flush)
        { if(_flushReports!=null)throw new InvalidOperationException("Wind already has an adapter.");_flushReports=flush??throw new ArgumentNullException(nameof(flush)); }
        public void PrepareSave()
        { if(IsActive)_flushReports?.Invoke(); }
        public CommandHandlerResult Handle(CommandContext c)
        {
            if(c.Command.Payload is ActivateWindCommand a)
            {
                if(c.Command.Source!=CommandSource.Player)return CommandHandlerResult.Rejected(CommandRejection.SourceNotAllowed);
                if(!ReferenceEquals(a.Context,Context)||a.Registry==null||a.Actor.EntityId!=c.Command.Actor||!AerokinesisAbility.IsDirection(a.Direction)
                    ||a.Origin.DistanceTo(a.Feet)>2.5f||_lastBoundary==_loop.Simulation.BoundaryCount)return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
                if(!a.Registry.IsCurrent(a.Actor))return CommandHandlerResult.Rejected(CommandRejection.StaleBinding);
                var pose=c.World.PlayerPose.Current;
                if(pose!=null&&a.Feet.DistanceTo(pose.Pose.Position)>2.5f)return CommandHandlerResult.Rejected(CommandRejection.OutOfReach);
                var change=c.BeginChange().Add(AerokinesisOperations.Request(c.Command.Actor,a.Feet,a.Origin,a.Direction,c.Command.Id));
                var result=c.Commit(change.Build());if(result.IsCommitted)_lastBoundary=_loop.Simulation.BoundaryCount;
                return CommandHandlerResult.FromCommit(result);
            }
            if(!(c.Command.Payload is CompleteWindCommand p)||c.Command.Source!=CommandSource.PhysicsAdapter)return CommandHandlerResult.Rejected(CommandRejection.SourceNotAllowed);
            if(!ReferenceEquals(p.Context,Context)||p.Registry==null||p.Targets.Count>WindBurstStore.MaxTargets)return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
            var burst=Pending;
            if(burst==null||p.Id!=burst.Id)return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
            var targets=new List<WindTarget>();
            foreach(var t in p.Targets)
            {
                if(t==null||!p.Registry.IsCurrent(t.Binding))return CommandHandlerResult.Rejected(CommandRejection.StaleBinding);
                if(!IsEligible(burst,t.Binding.EntityId,t.Position))return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
                targets.Add(new WindTarget(t.Binding.EntityId,t.Position));
            }
            var plan=c.BeginChange().Add(AerokinesisOperations.Complete(p.Id,p.Status,targets));
            plan.Add(CausalTraceOperations.Record(TraceKey(p.Id),"Aerokinesis.Resolve",p.Status.ToString(),burst.Actor,EntityId.None,
                "Wind."+p.Id,_loop.Simulation.ExecutionSequence));
            return CommandHandlerResult.FromCommit(c.Commit(plan.Build()));
        }
        public static string TraceKey(long id)=>"Aerokinesis.Resolve."+id;
        private sealed class InitialEffect : IInitialAbilityEffectHandler
        {
            public void Plan(InitialAbilityEffectContext c)
            {
                var feet=c.World.PlayerPose.Current?.Pose.Position??default;
                var fan=c.World.Items.TryGetSpatial(c.Ability.SelectionItem,out var spatial)?spatial.Pose.Position:feet;
                c.Change.Add(AerokinesisOperations.Request(c.Selector,feet,new WorldPosition(fan.X,fan.Y+1f,fan.Z),new WorldPosition(0,0,1),CommandId.None,true));
            }
        }
    }
}
