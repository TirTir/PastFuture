using System;
using System.IO;
using NUnit.Framework;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Application.Entities;
using PastFuture.Application.Loops;
using PastFuture.Application.Persistence;
using PastFuture.Application.Physics;
using PastFuture.Application.Player;
using PastFuture.Application.Prediction;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.Player
{
    // ADR-602. Handover ID 없음. Same source is linked by Unity and headless.
    public sealed class PlayerPoseTests
    {
        private static readonly EntityId Actor=new EntityId(900001),Other=new EntityId(900301);
        private static readonly PlayerPose Start=PlayerPose.At(new WorldPosition(1,0,2),30,-12);
        private readonly ScheduledEventPayloadCodecs _codec=ScheduledEventPayloadCodecs.CreateDefault();
        private SessionRuntime _session;
        private EntityPresentationRegistry _registry;
        private EntityBinding _binding;
        private string _folder;
        private LoopRuntime Loop=>_session.ActiveLoop;
        private PlayerPoseService Service=>Loop.PlayerPoses;
        private sealed class View:IEntityPresentation
        {
            public View(EntityId id)=>EntityId=id;
            public EntityId EntityId { get; }
            public string DebugName=>EntityId.ToString();
        }
        private static SessionDefinition Definition(PlayerPose start=null)=>new SessionDefinition(new ContentVersion("Test.PlayerPose",1),
            new LoopDefinition("Test.PlayerPose",Actor,AbilitySelectionPolicy.NotOfferedTestOnly,null,null,new[]{Other},playerStart:start??Start));
        [SetUp]public void SetUp()
        {
            _session=SessionRuntime.CreateNew(Definition());_session.StartFirstLoop().Simulation.SetTimeScale(1);
            _registry=new EntityPresentationRegistry();_binding=Bind(Actor);
            _folder=Path.Combine(Path.GetTempPath(),"PastFuturePose",Guid.NewGuid().ToString("N"));
        }
        [TearDown]public void TearDown(){_session.Dispose();if(Directory.Exists(_folder))Directory.Delete(_folder,true);}
        private EntityBinding Bind(EntityId actor)
        {Assert.That(_registry.TryBind(actor,new View(actor),out var binding),Is.EqualTo(BindResult.Bound));return binding;}
        private static PlayerPose Pose(float x=3,float yaw=123,float pitch=-24)=>new PlayerPose(new WorldPosition(x,0.1f,-1),yaw,pitch,new WorldPosition(0.25f,-2,1.5f));
        private PlayerPoseObservation Observation(PlayerPose pose=null,long? sequence=null,PhysicsWorldContext? context=null,EntityBinding? binding=null)=>
            new PlayerPoseObservation(context??Service.Context,binding??_binding,sequence??Service.IssueSequence(),pose??Pose());
        private CommandReceipt Execute(CommandSubmission command,bool success=true)
        {
            Assert.That(command.IsAccepted,Is.True,command.ToString());Loop.Simulation.Tick(0);
            Assert.That(Loop.Simulation.TryGetReceipt(command.Id,out var receipt),Is.True);
            if(success)Assert.That(receipt.IsCompleted,Is.True,receipt.ToString());return receipt;
        }
        private byte[] Bytes()=>SaveJson.ToBytes(SessionSnapshots.Capture(_session,_codec));
        private static Exception Failure(Action action){try{action();return null;}catch(Exception e){return e;}}

        [Test]public void InitialPose_IsAuthoredAndDoesNotGiveTheOtherActorAPosition()
        {
            Assert.That(Service.Current.Actor,Is.EqualTo(Actor));Assert.That(Service.Current.Pose,Is.EqualTo(Start));
            Assert.That(Service.Current.Sequence,Is.Zero);Assert.That(Loop.World.Npcs.Count,Is.Zero);
            using var logical=SessionRuntime.CreateNew(NpcRoutineTestContent.CreateSession());logical.StartFirstLoop();
            Assert.That(logical.ActiveLoop.World.PlayerPose.Current,Is.Null);
        }
        [Test]public void CoalescedMotion_OnePendingCommandCommitsOnlyTheNewestActualPose()
        {
            var revision=Loop.World.Revision;var first=Service.Observe(Observation(Pose(3)),_registry);
            var second=Service.Observe(Observation(Pose(4)),_registry);var third=Service.Observe(Observation(Pose(5)),_registry);
            Assert.That(second.Id,Is.EqualTo(first.Id));Assert.That(third.Id,Is.EqualTo(first.Id));
            Assert.That(second.Status,Is.EqualTo(CommandSubmissionStatus.AlreadyQueued));
            Assert.That(Service.Current.Pose,Is.EqualTo(Start));var receipt=Execute(first);
            Assert.That(receipt.Phase,Is.EqualTo(PastFuture.Application.Simulation.SimulationPhase.ActionsAndObservations));
            Assert.That(Service.Current.Pose,Is.EqualTo(Pose(5)));Assert.That(Loop.World.Revision,Is.EqualTo(revision+1));
            Assert.That(Loop.World.Knowledge.Count,Is.Zero);Assert.That(Loop.World.Perception.Stimuli.Count,Is.Zero);
        }
        [Test]public void IdleObservations_DoNotChangeTheWorldAndStillRejectReplays()
        {
            var before=SaveJson.ToBytes(WorldSnapshot.Capture(Loop.World,_codec));var o=Observation(Start);Execute(Service.Observe(o,_registry));
            Assert.That(SaveJson.ToBytes(WorldSnapshot.Capture(Loop.World,_codec)),Is.EqualTo(before));Assert.That(Service.Observe(o,_registry).IsAccepted,Is.False);
        }
        [Test]public void QueuedObservation_RechecksBindingAndDoesNotApplyADestroyedView()
        {
            var submitted=Service.Observe(Observation(),_registry);_registry.Unbind(_binding);
            Assert.That(Execute(submitted,false).Rejection,Is.EqualTo(CommandRejection.StaleBinding));Assert.That(Service.Current.Pose,Is.EqualTo(Start));
        }
        [Test]public void ReboundObserver_GetsANewBatchAndOldQueuedBindingCannotWin()
        {
            var old=Service.Observe(Observation(Pose(3)),_registry);_registry.Unbind(_binding);_binding=Bind(Actor);
            var fresh=Service.Observe(Observation(Pose(7)),_registry);Assert.That(fresh.Id,Is.Not.EqualTo(old.Id));
            Execute(fresh);Assert.That(Loop.Simulation.TryGetReceipt(old.Id,out var receipt),Is.True);
            Assert.That(receipt.Rejection,Is.EqualTo(CommandRejection.StaleBinding));Assert.That(Service.Current.Pose,Is.EqualTo(Pose(7)));
        }
        [Test]public void Observation_FromTheOtherActor_IsRejected()
        {var other=Bind(Other);Assert.That(Service.Observe(Observation(binding:other),_registry).IsAccepted,Is.False);}
        [TestCase("session")] [TestCase("loop")] [TestCase("generation")] [TestCase("past")] [TestCase("future")]
        public void Observation_RejectsAnotherWorldOrObservationTime(string kind)
        {
            Loop.Simulation.Tick(3);var c=Service.Context;
            var bad=new PhysicsWorldContext(kind=="session"?new SessionId(Guid.NewGuid()):c.Session,kind=="loop"?new LoopId(2):c.Loop,
                kind=="generation"?c.Generation+1:c.Generation,new GameTime(c.Time.Milliseconds+(kind=="past"?-1:kind=="future"?1:0)));
            Assert.That(Service.Observe(Observation(context:bad),_registry).IsAccepted,Is.False);Assert.That(Service.Current.Pose,Is.EqualTo(Start));
        }
        [TestCase(0L)] [TestCase(-1L)] [TestCase(long.MaxValue)]
        public void Observation_RejectsInvalidSequence(long sequence)
        {Assert.That(Service.Observe(Observation(sequence:sequence),_registry).IsAccepted,Is.False);}
        [Test]public void SequenceAndObservationTime_CannotRewindTheCommittedPlayer()
        {
            var o=Observation();Execute(Service.Observe(o,_registry));
            Assert.That(Service.Observe(o,_registry).IsAccepted,Is.False);
            var result=Loop.Simulation.Commit(Loop.World.BeginChange(Loop.Simulation.Now).Add(PlayerPoseOperations.Record(Actor,Start,o.Sequence,Loop.Simulation.Now)).Build());
            Assert.That(result.Violation,Is.EqualTo(WorldRuleViolation.InvalidPlayerPose));Assert.That(Service.Current.Pose,Is.EqualTo(o.Pose));
        }
        [Test]public void Handler_RejectsForgedPlayerSource()
        {
            var done=Execute(Service.Observe(Observation(),_registry));
            var forged=Loop.Simulation.Submit(CommandSource.Player,Actor,done.Command.Payload);
            Assert.That(Execute(forged,false).Rejection,Is.EqualTo(CommandRejection.SourceNotAllowed));
        }
        [Test]public void Handler_CannotBorrowAnObservationForAnotherEnvelopeActor()
        {
            var done=Execute(Service.Observe(Observation(),_registry));
            var forged=Loop.Simulation.Submit(CommandSource.PhysicsAdapter,Other,done.Command.Payload);
            Assert.That(Execute(forged,false).Rejection,Is.EqualTo(CommandRejection.UnknownActor));
        }
        [Test]public void Prediction_FromARecordedMovingPose_PreservesTheActualSnapshotAndDoesNotExposeIt()
        {
            Execute(Service.Observe(Observation(),_registry));var before=Bytes();
            var result=new PredictionSandbox(_codec).Predict(_session,GameDuration.FromSeconds(3));
            Assert.That(result.Status,Is.EqualTo(PredictionStatus.Completed),result.Fault);Assert.That(result.Observations,Is.Empty);
            Assert.That(Bytes(),Is.EqualTo(before));Assert.That(Service.Current.Pose,Is.EqualTo(Pose()));
        }
        [Test]public void OldProviderDisposal_CannotUnregisterTheReplacementView()
        {
            var old=_binding;Service.RegisterCheckpointSource(old,_registry,()=>Pose(3));_registry.Unbind(old);
            _binding=Bind(Actor);Service.RegisterCheckpointSource(_binding,_registry,()=>Pose(9));Service.UnregisterCheckpointSource(old,_registry);
            var store=new FileSessionSaveStore(_folder,_session.Id);var saves=new SessionSaveService(store,_codec);
            Assert.That(saves.Save(_session,SaveReasons.Manual).IsSaved,Is.True);Assert.That(Service.Current.Pose,Is.EqualTo(Pose(9)));
        }
        [Test]public void FailingTransaction_RollsBackPoseAndSequenceTogether()
        {
            var before=Bytes();var result=Loop.Simulation.Commit(Loop.World.BeginChange(Loop.Simulation.Now)
                .Add(PlayerPoseOperations.Record(Actor,Pose(),1,Loop.Simulation.Now)).Add(ItemOperations.Drop(new EntityId(900999),Actor)).Build());
            Assert.That(result.IsCommitted,Is.False);Assert.That(Bytes(),Is.EqualTo(before));
        }
        [Test]public void Death_RejectsQueuedAndLaterMotionWithoutChangingTheLastPose()
        {
            var queued=Service.Observe(Observation(),_registry);
            Loop.Simulation.Commit(Loop.World.BeginChange(Loop.Simulation.Now).Add(PastFuture.Domain.Health.HealthOperations.ConfirmDeath(Actor,"Test.Pose.Death",
                PastFuture.Domain.Commands.CauseRef.FromWorldEvent(1))).Build());
            Assert.That(Service.Observe(Observation(Pose(7)),_registry).IsAccepted,Is.False);
            Assert.That(Service.Current.Pose,Is.EqualTo(Start));
            Assert.That(Loop.Simulation.IsPending(queued.Id),Is.True,"The final loop never processes queued motion after death.");
        }
        [Test]public void ChoiceHold_AllowsActualMovementToBeCommittedAtSevenOClock()
        {
            using var session=SessionRuntime.CreateNew(MainScenarioContent.CreateSessionDefinition());var loop=session.StartFirstLoop();
            var registry=new EntityPresentationRegistry();registry.TryBind(loop.Protagonist,new View(loop.Protagonist),out var binding);
            var o=new PlayerPoseObservation(loop.PlayerPoses.Context,binding,loop.PlayerPoses.IssueSequence(),Pose());
            var submitted=loop.PlayerPoses.Observe(o,registry);loop.Simulation.Tick(1);
            Assert.That(loop.Simulation.TryGetReceipt(submitted.Id,out var receipt)&&receipt.IsCompleted,Is.True);
            Assert.That(loop.Simulation.Now,Is.EqualTo(GameTime.Start));Assert.That(loop.World.PlayerPose.Current.Pose,Is.EqualTo(Pose()));
        }
        [Test]public void FileSaveLoad_PreservesCurrentAndInitialPoseAndContinuesInANewGeneration()
        {
            Execute(Service.Observe(Observation(),_registry));Loop.Simulation.Tick(3);
            var store=new FileSessionSaveStore(_folder,_session.Id);var saves=new SessionSaveService(store,_codec);
            Assert.That(saves.Save(_session,SaveReasons.Manual).IsSaved,Is.True);
            using var loaded=SessionSaveService.Load(store,_session.Definition,_codec).Session;
            Assert.That(loaded.ActiveLoop.PlayerPoses.Current.Pose,Is.EqualTo(Pose()));
            Assert.That(loaded.ActiveLoop.PlayerPoses.Current.InitialPose,Is.EqualTo(Start));
            Assert.That(loaded.ActiveLoop.ExecutionGeneration,Is.EqualTo(Loop.ExecutionGeneration+1));
            Assert.That(loaded.ActiveLoop.PlayerPoses.Observe(Observation(),_registry).IsAccepted,Is.False);
            var service=loaded.ActiveLoop.PlayerPoses;var o=new PlayerPoseObservation(service.Context,_binding,service.IssueSequence(),Pose(9));
            var command=service.Observe(o,_registry);loaded.ActiveLoop.Simulation.Tick(0);
            Assert.That(loaded.ActiveLoop.Simulation.TryGetReceipt(command.Id,out var receipt)&&receipt.IsCompleted,Is.True);
            Assert.That(service.Current.Pose,Is.EqualTo(Pose(9)));
        }
        [Test]public void SaveProvider_CapturesCurrentMotionBeforeTheSnapshotAndNeverEntersPrediction()
        {
            var captures=0;Service.RegisterCheckpointSource(_binding,_registry,()=>{captures++;return Pose(8,270,35);});
            var before=Bytes();var result=new PredictionSandbox(_codec).Predict(_session,GameDuration.FromSeconds(3));
            Assert.That(result.Status,Is.EqualTo(PredictionStatus.Completed),result.Fault);Assert.That(captures,Is.Zero);Assert.That(Bytes(),Is.EqualTo(before));
            var store=new FileSessionSaveStore(_folder,_session.Id);var saves=new SessionSaveService(store,_codec);
            Assert.That(saves.Save(_session,SaveReasons.Manual).IsSaved,Is.True);Assert.That(captures,Is.EqualTo(1));
            using var loaded=SessionSaveService.Load(store,_session.Definition,_codec).Session;
            Assert.That(loaded.ActiveLoop.PlayerPoses.Current.Pose,Is.EqualTo(Pose(8,270,35)));
        }
        [Test]public void SaveProvider_StaleBindingIsIgnored_AndCurrentCaptureFailurePreservesThePreviousGeneration()
        {
            var store=new FileSessionSaveStore(_folder,_session.Id);var saves=new SessionSaveService(store,_codec);
            Service.RegisterCheckpointSource(_binding,_registry,()=>throw new InvalidOperationException("capture injection"));
            _registry.Unbind(_binding);Assert.That(saves.Save(_session,SaveReasons.Manual).IsSaved,Is.True);
            _binding=Bind(Actor);Service.RegisterCheckpointSource(_binding,_registry,()=>throw new InvalidOperationException("capture injection"));
            Assert.That(saves.Save(_session,SaveReasons.Manual).Outcome,Is.EqualTo(SaveOutcome.CaptureFailed));
            Assert.That(store.LoadCurrent().Generation,Is.EqualTo(1));
        }
        [Test]public void NewLoop_UsesTheInitialPoseAndRefusesTheOldObserver()
        {
            Execute(Service.Observe(Observation(),_registry));var old=Service;var observation=Observation();
            Execute(Loop.Termination.Restart(Actor));Assert.That(_session.AdvanceToNextLoop().Succeeded,Is.True);
            Assert.That(Service.Current.Pose,Is.EqualTo(Start));Assert.That(Service.Current.Sequence,Is.Zero);
            Assert.That(old.Observe(observation,_registry).IsAccepted,Is.False);Assert.That(Service.Observe(observation,_registry).IsAccepted,Is.False);
        }
        [TestCase("missing")] [TestCase("actor")] [TestCase("sequence")] [TestCase("sequence-max")] [TestCase("time")]
        [TestCase("yaw")] [TestCase("pitch")] [TestCase("nan-position")] [TestCase("infinite-velocity")] [TestCase("missing-values")]
        [TestCase("initial")] [TestCase("initial-zero-sequence")]
        public void CorruptSnapshot_RejectsInvalidPoseOrChangedAuthoredStart(string kind)
        {
            Execute(Service.Observe(Observation(),_registry));var data=SessionSnapshots.Capture(_session,_codec);var p=data.ActiveLoop.World.PlayerPose;
            switch(kind)
            {
                case "missing":data.ActiveLoop.World.PlayerPose=null;break;
                case "actor":p.Actor=Other.Value;break;
                case "sequence":p.Sequence=-1;break;
                case "sequence-max":p.Sequence=long.MaxValue;break;
                case "time":p.ObservedAt=100000;break;
                case "yaw":p.Pose.Yaw=360;break;
                case "pitch":p.Pose.Pitch=91;break;
                case "nan-position":p.Pose.Position.X=float.NaN;break;
                case "infinite-velocity":p.Pose.Velocity.Y=float.PositiveInfinity;break;
                case "missing-values":p.Pose.Velocity=null;break;
                case "initial":p.Initial.Position.X=999;break;
                case "initial-zero-sequence":p.Sequence=0;break;
            }
            Assert.That(Failure(()=>SessionSnapshots.Restore(data,_session.Definition,_codec)),Is.TypeOf<SnapshotException>());
        }
        [TestCase(float.NaN,0)] [TestCase(float.PositiveInfinity,0)] [TestCase(-1,0)] [TestCase(360,0)] [TestCase(0,91)]
        public void Pose_RejectsNonfiniteOrOutOfRangeAngles(float yaw,float pitch)
        {Assert.That(Failure(()=>PlayerPose.At(new WorldPosition(0,0,0),yaw,pitch)),Is.TypeOf<ArgumentException>());}
    }
}
