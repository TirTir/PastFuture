using System;
using System.Collections.Generic;
using PastFuture.Application.Commands;
using PastFuture.Application.Entities;
using PastFuture.Application.Loops;
using PastFuture.Application.Physics;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Player;

namespace PastFuture.Application.Player
{
    public sealed class PlayerPoseObservation
    {
        public PlayerPoseObservation(PhysicsWorldContext context,EntityBinding source,long sequence,PlayerPose pose)
        {Context=context;Source=source;Sequence=sequence;Pose=pose;}
        public PhysicsWorldContext Context { get; }
        public EntityBinding Source { get; }
        public long Sequence { get; }
        public PlayerPose Pose { get; }
    }
    /// <summary>One coalesced observation batch per current binding. Commands contain stable batch ids, not mutable payloads.</summary>
    public sealed class PlayerPoseService:ICommandHandler
    {
        private readonly LoopRuntime _loop;
        private readonly Dictionary<long,Batch> _batches=new Dictionary<long,Batch>();
        private long _issuedSequence,_receivedSequence,_nextBatch,_pendingBatch;
        private EntityBinding _captureBinding;
        private IEntityPresentationRegistry _captureRegistry;
        private Func<PlayerPose> _capture;
        public PlayerPoseService(LoopRuntime loop)
        {
            _loop=loop??throw new ArgumentNullException(nameof(loop));
            var state=loop.World.PlayerPose.Current;var initial=loop.Definition.PlayerStart;
            if((initial==null)!=(state==null)||(state!=null&&(state.Actor!=loop.Protagonist
                ||!state.InitialPose.Equals(initial))))throw new ArgumentException("Saved player start differs from the definition.");
            _issuedSequence=_receivedSequence=state?.Sequence??0;
            loop.Simulation.RegisterHandler(FlushCommand.TypeName,this);
        }
        public PlayerPoseState Current=>_loop.World.PlayerPose.Current;
        public bool IsActive=>_loop.IsActive&&!_loop.IsTerminationRequested;
        public PhysicsWorldContext Context=>new PhysicsWorldContext(_loop.Session,_loop.Id,_loop.ExecutionGeneration,_loop.Simulation.Now);
        public long IssueSequence()=>checked(++_issuedSequence);
        private CommandRejection Validate(PlayerPoseObservation o,IEntityPresentationRegistry registry,bool processing)
        {
            if(!IsActive)return CommandRejection.LoopNotActive;
            if(o==null||o.Pose==null||Current==null||registry==null||o.Source.IsNone||o.Source.EntityId!=_loop.Protagonist
                ||o.Sequence<=Current.Sequence||o.Sequence<=0||o.Sequence==long.MaxValue)return CommandRejection.InvalidPayload;
            if(o.Context.Session!=_loop.Session||o.Context.Loop!=_loop.Id||o.Context.Generation!=_loop.ExecutionGeneration
                ||o.Context.Time>_loop.Simulation.Now||o.Context.Time<Current.ObservedAt||(!processing&&o.Context.Time!=_loop.Simulation.Now))return CommandRejection.InvalidPayload;
            if(!registry.IsCurrent(o.Source))return CommandRejection.StaleBinding;
            if(_loop.World.Health.IsDead(o.Source.EntityId))return CommandRejection.ActorDead;
            return CommandRejection.None;
        }
        public CommandSubmission Observe(PlayerPoseObservation observation,IEntityPresentationRegistry registry)
        {
            var rejection=Validate(observation,registry,false);
            if(rejection==CommandRejection.None&&observation.Sequence<=_receivedSequence)rejection=CommandRejection.InvalidPayload;
            if(rejection!=CommandRejection.None)return new CommandSubmission(CommandSubmissionStatus.Rejected,CommandId.None,rejection);
            if(_batches.TryGetValue(_pendingBatch,out var queued)&&queued.Latest.Source.Equals(observation.Source)
                &&ReferenceEquals(queued.Registry,registry)&&_loop.Simulation.IsPending(queued.Command))
            {
                queued.Latest=observation;_receivedSequence=observation.Sequence;_issuedSequence=Math.Max(_issuedSequence,_receivedSequence);
                return new CommandSubmission(CommandSubmissionStatus.AlreadyQueued,queued.Command,CommandRejection.None);
            }
            var id=checked(++_nextBatch);var submission=_loop.Simulation.Submit(CommandSource.PhysicsAdapter,_loop.Protagonist,new FlushCommand(id));
            if(submission.IsAccepted)
            {
                _batches.Add(id,new Batch{Latest=observation,Registry=registry,Command=submission.Id});_pendingBatch=id;
                _receivedSequence=observation.Sequence;_issuedSequence=Math.Max(_issuedSequence,_receivedSequence);
            }
            return submission;
        }
        public CommandHandlerResult Handle(CommandContext context)
        {
            if(context.Command.Source!=CommandSource.PhysicsAdapter)return CommandHandlerResult.Rejected(CommandRejection.SourceNotAllowed);
            if(context.Command.Actor!=_loop.Protagonist)return CommandHandlerResult.Rejected(CommandRejection.UnknownActor);
            if(!(context.Command.Payload is FlushCommand command)||!_batches.TryGetValue(command.Batch,out var batch))return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
            _batches.Remove(command.Batch);if(_pendingBatch==command.Batch)_pendingBatch=0;
            var o=batch.Latest;var rejection=Validate(o,batch.Registry,true);
            if(rejection!=CommandRejection.None)return CommandHandlerResult.Rejected(rejection);
            return CommandHandlerResult.FromCommit(context.Commit(context.BeginChange().Add(PlayerPoseOperations.Record(o.Source.EntityId,o.Pose,o.Sequence,o.Context.Time)).Build()));
        }
        public void RegisterCheckpointSource(EntityBinding binding,IEntityPresentationRegistry registry,Func<PlayerPose> capture)
        {
            if(Current==null||binding.EntityId!=Current.Actor||registry==null||capture==null||!registry.IsCurrent(binding))throw new ArgumentException("A bound protagonist is required.");
            if(_capture!=null&&_captureRegistry.IsCurrent(_captureBinding)&&(!binding.Equals(_captureBinding)||!ReferenceEquals(registry,_captureRegistry)))
                throw new InvalidOperationException("The protagonist already has a current pose provider.");
            _captureBinding=binding;_captureRegistry=registry;_capture=capture;
        }
        public void UnregisterCheckpointSource(EntityBinding binding,IEntityPresentationRegistry registry)
        {if(binding.Equals(_captureBinding)&&ReferenceEquals(registry,_captureRegistry)){_capture=null;_captureRegistry=null;_captureBinding=default;}}
        public void PrepareSave()
        {
            if(!IsActive||_capture==null)return;
            if(!_captureRegistry.IsCurrent(_captureBinding)){_capture=null;_captureRegistry=null;return;}
            try
            {
                var result=Observe(new PlayerPoseObservation(Context,_captureBinding,IssueSequence(),_capture()),_captureRegistry);
                if(!result.IsAccepted)throw new SnapshotException("Player checkpoint was rejected: "+result);
                _loop.Simulation.Tick(0);
                if(!_loop.Simulation.TryGetReceipt(result.Id,out var receipt)||!receipt.IsCompleted)throw new SnapshotException("Player checkpoint did not complete.");
            }
            catch(SnapshotException){throw;}
            catch(Exception e){throw new SnapshotException("Player checkpoint capture failed.",e);}
        }
        private sealed class Batch
        {public PlayerPoseObservation Latest;public IEntityPresentationRegistry Registry;public CommandId Command;}
        private sealed class FlushCommand:ICommandPayload,IEquatable<FlushCommand>
        {
            public const string TypeName="Player.RecordPose";
            public FlushCommand(long batch)=>Batch=batch;
            public long Batch { get; }
            public string CommandType=>TypeName;
            public bool Equals(FlushCommand other)=>other!=null&&Batch==other.Batch;
            public override bool Equals(object obj)=>Equals(obj as FlushCommand);
            public override int GetHashCode()=>Batch.GetHashCode();
        }
    }
}
