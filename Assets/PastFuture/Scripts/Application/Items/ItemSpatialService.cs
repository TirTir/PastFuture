using System;
using System.Collections.Generic;
using PastFuture.Application.Commands;
using PastFuture.Application.Entities;
using PastFuture.Application.Loops;
using PastFuture.Application.Physics;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Persistence;

namespace PastFuture.Application.Items
{
    public sealed class ItemSpatialObservation
    {
        public ItemSpatialObservation(PhysicsWorldContext context,EntityBinding source,long sequence,ItemPlacement placement,ItemSpatialPose pose)
        {Context=context;Source=source;Sequence=sequence;Placement=placement;Pose=pose;}
        public PhysicsWorldContext Context { get; }
        public EntityBinding Source { get; }
        public long Sequence { get; }
        public ItemPlacement Placement { get; }
        public ItemSpatialPose Pose { get; }
    }

    /// <summary>Loop-scoped coalescing writer and checkpoint providers. No engine or streaming handles.</summary>
    public sealed class ItemSpatialService : ICommandHandler
    {
        private readonly LoopRuntime _loop;
        private readonly Dictionary<EntityId,long> _received=new Dictionary<EntityId,long>();
        private readonly Dictionary<EntityId,long> _issued=new Dictionary<EntityId,long>();
        private readonly Dictionary<long,Batch> _batches=new Dictionary<long,Batch>();
        private readonly Dictionary<EntityId,long> _pending=new Dictionary<EntityId,long>();
        private readonly Dictionary<EntityId,Provider> _providers=new Dictionary<EntityId,Provider>();
        private long _batch;
        public ItemSpatialService(LoopRuntime loop)
        {
            _loop=loop??throw new ArgumentNullException(nameof(loop));
            var expected=new HashSet<EntityId>();
            foreach(var d in loop.Definition.SpatialItems)
            {
                expected.Add(d.Item);
                if(!loop.World.Items.TryGetSpatial(d.Item,out var state)||!state.Initial.Equals(d.Initial))throw new ArgumentException("Saved spatial item differs from its definition.");
                _received[d.Item]=_issued[d.Item]=state.Sequence;
            }
            foreach(var item in loop.World.Items.SpatialItems)
                if(!expected.Contains(item))throw new ArgumentException("Unexpected spatial item.");
            loop.Simulation.RegisterHandler(Flush.TypeName,this);
        }
        public PhysicsWorldContext Context=>new PhysicsWorldContext(_loop.Session,_loop.Id,_loop.ExecutionGeneration,_loop.Simulation.Now);
        public bool IsActive=>_loop.IsActive&&!_loop.IsTerminationRequested;
        public bool TryGet(EntityId item,out ItemSpatialState state)=>_loop.World.Items.TryGetSpatial(item,out state);
        public ItemPlacement Placement(EntityId item)
        {if(!_loop.World.Items.TryGetPlacement(item,out var p))throw new ArgumentException("Unknown item.");return p;}
        public long IssueSequence(EntityId item)
        {if(!_issued.TryGetValue(item,out var value)||!TryGet(item,out var state))throw new ArgumentException("Item has no spatial state.");return _issued[item]=checked(Math.Max(value,state.Sequence)+1);}
        private CommandRejection Validate(ItemSpatialObservation o,IEntityPresentationRegistry registry,bool processing)
        {
            if(!IsActive)return CommandRejection.LoopNotActive;
            if(o==null||o.Pose==null||registry==null||!TryGet(o.Source.EntityId,out var state)||o.Sequence<=state.Sequence||o.Sequence<=0||o.Sequence==long.MaxValue)return CommandRejection.InvalidPayload;
            if(o.Context.Session!=_loop.Session||o.Context.Loop!=_loop.Id||o.Context.Generation!=_loop.ExecutionGeneration||o.Context.Time<state.ObservedAt
                ||o.Context.Time>_loop.Simulation.Now||(!processing&&o.Context.Time!=_loop.Simulation.Now)||!Placement(o.Source.EntityId).Equals(o.Placement))return CommandRejection.InvalidPayload;
            return registry.IsCurrent(o.Source)?CommandRejection.None:CommandRejection.StaleBinding;
        }
        public CommandSubmission Observe(ItemSpatialObservation o,IEntityPresentationRegistry registry)
        {
            var rejection=Validate(o,registry,false);
            if(rejection==CommandRejection.None&&o.Placement.Kind==ItemPlacementKind.Destroyed)rejection=CommandRejection.InvalidPayload;
            if(rejection==CommandRejection.None&&o.Sequence<=_received[o.Source.EntityId])rejection=CommandRejection.InvalidPayload;
            if(rejection!=CommandRejection.None)return new CommandSubmission(CommandSubmissionStatus.Rejected,CommandId.None,rejection);
            var item=o.Source.EntityId;
            if(_pending.TryGetValue(item,out var pending)&&_batches.TryGetValue(pending,out var batch)
                &&batch.Latest.Source.Equals(o.Source)&&ReferenceEquals(batch.Registry,registry)&&_loop.Simulation.IsPending(batch.Command))
            {batch.Latest=o;Accept(o);return new CommandSubmission(CommandSubmissionStatus.AlreadyQueued,batch.Command,CommandRejection.None);}
            var id=checked(++_batch);var result=_loop.Simulation.Submit(CommandSource.PhysicsAdapter,_loop.Protagonist,new Flush(id));
            if(result.IsAccepted){_batches.Add(id,new Batch{Latest=o,Registry=registry,Command=result.Id});_pending[item]=id;Accept(o);}
            return result;
        }
        private void Accept(ItemSpatialObservation o)
        {_received[o.Source.EntityId]=o.Sequence;_issued[o.Source.EntityId]=Math.Max(_issued[o.Source.EntityId],o.Sequence);}
        public CommandHandlerResult Handle(CommandContext c)
        {
            if(c.Command.Source!=CommandSource.PhysicsAdapter)return CommandHandlerResult.Rejected(CommandRejection.SourceNotAllowed);
            if(c.Command.Actor!=_loop.Protagonist||!(c.Command.Payload is Flush f)||!_batches.TryGetValue(f.Batch,out var batch))return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
            _batches.Remove(f.Batch);var o=batch.Latest;
            if(_pending.TryGetValue(o.Source.EntityId,out var pending)&&pending==f.Batch)_pending.Remove(o.Source.EntityId);
            var rejection=Validate(o,batch.Registry,true);
            if(rejection!=CommandRejection.None)return CommandHandlerResult.Rejected(rejection);
            return CommandHandlerResult.FromCommit(c.Commit(c.BeginChange().Add(ItemSpatialOperations.Record(o.Source.EntityId,o.Pose,o.Sequence,o.Context.Time)).Build()));
        }
        public void Register(EntityBinding binding,IEntityPresentationRegistry registry,Func<ItemSpatialPose> capture)
        {
            if(registry==null||capture==null||!registry.IsCurrent(binding)||!TryGet(binding.EntityId,out _))throw new ArgumentException("A current spatial item is required.");
            if(_providers.TryGetValue(binding.EntityId,out var old)&&old.Registry.IsCurrent(old.Binding)
                &&(!old.Binding.Equals(binding)||!ReferenceEquals(old.Registry,registry)))throw new InvalidOperationException("An item already has a provider.");
            _providers[binding.EntityId]=new Provider{Binding=binding,Registry=registry,Capture=capture};
        }
        public void Unregister(EntityBinding binding,IEntityPresentationRegistry registry)
        {if(_providers.TryGetValue(binding.EntityId,out var p)&&p.Binding.Equals(binding)&&ReferenceEquals(p.Registry,registry))_providers.Remove(binding.EntityId);}
        public void PrepareSave()
        {
            if(!IsActive)return;
            try
            {
                var commands=new List<CommandId>();
                foreach(var p in new List<Provider>(_providers.Values))
                {
                    // The view of a destroyed item is removed at the next step (ADR-650); it has no place to record any more.
                    if(!p.Registry.IsCurrent(p.Binding)||Placement(p.Binding.EntityId).Kind==ItemPlacementKind.Destroyed){Unregister(p.Binding,p.Registry);continue;}
                    var result=Observe(new ItemSpatialObservation(Context,p.Binding,IssueSequence(p.Binding.EntityId),Placement(p.Binding.EntityId),p.Capture()),p.Registry);
                    if(!result.IsAccepted)throw new SnapshotException("Item checkpoint rejected: "+result);
                    commands.Add(result.Id);
                }
                if(commands.Count==0)return;
                _loop.Simulation.Tick(0);
                foreach(var id in commands)
                    if(!_loop.Simulation.TryGetReceipt(id,out var receipt)||!receipt.IsCompleted)throw new SnapshotException("Item checkpoint did not complete.");
            }
            catch(SnapshotException){throw;}
            catch(Exception e){throw new SnapshotException("Item checkpoint failed.",e);}
        }
        private sealed class Provider {public EntityBinding Binding;public IEntityPresentationRegistry Registry;public Func<ItemSpatialPose> Capture;}
        private sealed class Batch {public ItemSpatialObservation Latest;public IEntityPresentationRegistry Registry;public CommandId Command;}
        private sealed class Flush:ICommandPayload,IEquatable<Flush>
        {
            public const string TypeName="Item.RecordSpatial";
            public Flush(long batch)=>Batch=batch;
            public long Batch { get; }
            public string CommandType=>TypeName;
            public bool Equals(Flush other)=>other!=null&&Batch==other.Batch;
            public override bool Equals(object obj)=>Equals(obj as Flush);
            public override int GetHashCode()=>Batch.GetHashCode();
        }
    }
}
