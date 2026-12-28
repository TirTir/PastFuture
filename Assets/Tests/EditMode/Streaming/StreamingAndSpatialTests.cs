using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Application.Entities;
using PastFuture.Application.Items;
using PastFuture.Application.Loops;
using PastFuture.Application.Persistence;
using PastFuture.Application.Physics;
using PastFuture.Application.Prediction;
using PastFuture.Application.Streaming;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.Streaming
{
    // ADR-603. Same source runs in Unity and headless; no invented Handover test IDs.
    public sealed class StreamingAndSpatialTests
    {
        private SessionRuntime _session;
        private readonly EntityId _item=new EntityId(104);
        private EntityPresentationRegistry _registry;private EntityBinding _binding;
        private readonly ScheduledEventPayloadCodecs _codecs=ScheduledEventPayloadCodecs.CreateDefault();
        private string _folder;
        private LoopRuntime Loop=>_session.ActiveLoop;
        private ItemSpatialService Service=>Loop.ItemSpatial;
        private sealed class View:IEntityPresentation
        {public View(EntityId id)=>EntityId=id;public EntityId EntityId{get;}public string DebugName=>"Spatial test";}
        [SetUp]public void Setup()
        {
            _session=SessionRuntime.CreateNew(MainScenarioContent.CreateSessionDefinition());_session.StartFirstLoop();
            _registry=new EntityPresentationRegistry();_registry.TryBind(_item,new View(_item),out _binding);
            _folder=Path.Combine(Path.GetTempPath(),"PastFutureSpatial",Guid.NewGuid().ToString("N"));
        }
        [TearDown]public void Cleanup(){_session.Dispose();if(Directory.Exists(_folder))Directory.Delete(_folder,true);}
        private static ItemSpatialPose Pose(float z=-24,bool sleeping=false)=>new ItemSpatialPose(new WorldPosition(0,0.5f,z),new WorldRotation(0,1,0,0),
            sleeping?default:new WorldPosition(1,-2,3),sleeping?default:new WorldPosition(0,2,1),sleeping);
        private ItemSpatialState Current(){Assert.That(Service.TryGet(_item,out var state),Is.True);return state;}
        private ItemSpatialObservation Observation(ItemSpatialPose pose=null,long? sequence=null,PhysicsWorldContext? context=null,EntityBinding? binding=null)=>
            new ItemSpatialObservation(context??Service.Context,binding??_binding,sequence??Service.IssueSequence(_item),Service.Placement(_item),pose??Pose());
        private CommandReceipt Execute(CommandSubmission command)
        {Assert.That(command.IsAccepted,Is.True,command.ToString());Loop.Simulation.Tick(0);Assert.That(Loop.Simulation.TryGetReceipt(command.Id,out var result),Is.True);return result;}
        private byte[] Bytes()=>SaveJson.ToBytes(WorldSnapshot.Capture(Loop.World,_codecs));
        private static Exception Failure(Action action){try{action();return null;}catch(Exception e){return e;}}

        [Test]public void InitialDefinitions_SeedNineSpatialItemsWithoutInventingOtherFixturePositions()
        {
            Assert.That(Loop.World.Items.SpatialItems.Count,Is.EqualTo(16));Assert.That(MainScenarioContent.Version.Version,Is.EqualTo(32));
            Assert.That(InitialWorldBuilder.Validate(Loop.World,_session.Definition),Is.Empty);
            using var other=SessionRuntime.CreateNew(NpcRoutineTestContent.CreateSession());other.StartFirstLoop();
            Assert.That(other.ActiveLoop.World.Items.SpatialItems,Is.Empty);
        }
        [Test]public void CoalescedPose_OnlyTheNewestRotationAndVelocitiesAreCommitted()
        {
            var first=Service.Observe(Observation(Pose(-12)),_registry);var last=Service.Observe(Observation(Pose(-24)),_registry);
            Assert.That(last.Id,Is.EqualTo(first.Id));Assert.That(last.Status,Is.EqualTo(CommandSubmissionStatus.AlreadyQueued));
            Assert.That(Execute(first).IsCompleted,Is.True);Assert.That(Current().Pose,Is.EqualTo(Pose(-24)));
            Assert.That(Loop.World.Knowledge.Count,Is.EqualTo(Loop.Definition.InitialClaims.Count),"only what others knew before (ADR-647)");Assert.That(Loop.World.Perception.Stimuli.Count,Is.Zero);
        }
        [Test]public void IdenticalObservation_DoesNotChangeWorldButItsReplayIsRejected()
        {
            var o=Observation(Current().Pose);var bytes=Bytes();Assert.That(Execute(Service.Observe(o,_registry)).IsCompleted,Is.True);
            Assert.That(Bytes(),Is.EqualTo(bytes));Assert.That(Service.Observe(o,_registry).IsAccepted,Is.False);
        }
        [Test]public void QueuedBinding_IsRevalidatedAndReplacementGetsAnotherBatch()
        {
            var old=Service.Observe(Observation(),_registry);_registry.Unbind(_binding);_registry.TryBind(_item,new View(_item),out _binding);
            var fresh=Service.Observe(Observation(Pose(-30)),_registry);Assert.That(fresh.Id,Is.Not.EqualTo(old.Id));
            Assert.That(Execute(fresh).IsCompleted,Is.True);Loop.Simulation.TryGetReceipt(old.Id,out var rejected);
            Assert.That(rejected.Rejection,Is.EqualTo(CommandRejection.StaleBinding));Assert.That(Current().Pose,Is.EqualTo(Pose(-30)));
        }
        [TestCase("session")][TestCase("loop")][TestCase("generation")][TestCase("future")][TestCase("past")]
        public void ContextMismatch_IsRejected(string kind)
        {
            if(kind=="past"){Loop.Abilities.Select(Loop.Protagonist,new EntityId(104));Loop.Simulation.Tick(0);Loop.Simulation.Tick(0);Loop.Simulation.Tick(1);}
            var c=Service.Context;
            var context=new PhysicsWorldContext(kind=="session"?new SessionId(Guid.NewGuid()):c.Session,kind=="loop"?new LoopId(2):c.Loop,
                kind=="generation"?c.Generation+1:c.Generation,kind=="future"?new GameTime(c.Time.Milliseconds+1):kind=="past"?new GameTime(c.Time.Milliseconds-1):c.Time);
            Assert.That(Service.Observe(Observation(context:context),_registry).IsAccepted,Is.False);
        }
        [TestCase(0)][TestCase(-1)][TestCase(long.MaxValue)]public void InvalidSequence_IsRejected(long sequence)
        {Assert.That(Service.Observe(Observation(sequence:sequence),_registry).IsAccepted,Is.False);}
        [Test]public void PendingPlacement_IsRecheckedAtExecution()
        {
            var command=Service.Observe(Observation(),_registry);
            Loop.Simulation.Commit(Loop.Simulation.BeginChange().Add(ItemOperations.PickUp(_item,Loop.Protagonist)).Build());
            Assert.That(Execute(command).Rejection,Is.EqualTo(CommandRejection.InvalidPayload));
        }
        [Test]public void SleepingPosition_IsAProjectionAndLegacyRestCannotOverwriteIt()
        {
            Assert.That(Execute(Service.Observe(Observation(Pose(-24,true)),_registry)).IsCompleted,Is.True);
            Assert.That(Loop.World.Items.TryGetRestingPosition(_item,out var rest)&&rest.Equals(Pose().Position),Is.True);
            Loop.Simulation.Commit(Loop.Simulation.BeginChange().Add(ItemOperations.RecordResting(_item,new WorldPosition(9,0,0))).Build());
            Assert.That(Current().Pose,Is.EqualTo(Pose(-24,true)));
            Loop.Simulation.Commit(Loop.Simulation.BeginChange().Add(ItemOperations.PickUp(_item,Loop.Protagonist)).Build());
            Assert.That(Loop.World.Items.TryGetRestingPosition(_item,out _),Is.False);
        }
        [Test]public void AFailedChange_RollsBackPoseSequenceAndRestProjection()
        {
            var bytes=Bytes();var change=Loop.Simulation.BeginChange().Add(ItemSpatialOperations.Record(_item,Pose(),1,Loop.Simulation.Now))
                .Add(ItemOperations.Drop(new EntityId(999999),Loop.Protagonist)).Build();
            Assert.That(Loop.Simulation.Commit(change).IsCommitted,Is.False);Assert.That(Bytes(),Is.EqualTo(bytes));
        }
        [Test]public void SaveCheckpoint_PreservesMotionAndLoadRejectsPreviousExecutionObservation()
        {
            var old=Observation();Service.Register(_binding,_registry,()=>Pose(-30));
            var store=new FileSessionSaveStore(_folder,_session.Id);var saves=new SessionSaveService(store,_codecs);
            Assert.That(saves.Save(_session,SaveReasons.Manual).IsSaved,Is.True);
            using var loaded=SessionSaveService.Load(store,_session.Definition,_codecs).Session;
            Assert.That(loaded,Is.Not.Null);loaded.ActiveLoop.ItemSpatial.TryGet(_item,out var state);
            Assert.That(state.Pose,Is.EqualTo(Pose(-30)));Assert.That(loaded.ActiveLoop.ItemSpatial.Observe(old,_registry).IsAccepted,Is.False);
        }
        [Test]public void ProviderReplacement_OldDisposalCannotRemoveTheCurrentSource()
        {
            var old=_binding;Service.Register(old,_registry,()=>Pose(-12));_registry.Unbind(old);_registry.TryBind(_item,new View(_item),out _binding);
            Service.Register(_binding,_registry,()=>Pose(-30));Service.Unregister(old,_registry);Service.PrepareSave();
            Assert.That(Current().Pose,Is.EqualTo(Pose(-30)));
        }
        [Test]public void CaptureFailure_PreservesTheCommittedFileGeneration()
        {
            var store=new FileSessionSaveStore(_folder,_session.Id);var saves=new SessionSaveService(store,_codecs);
            Assert.That(saves.Save(_session,SaveReasons.Manual).IsSaved,Is.True);
            Service.Register(_binding,_registry,()=>throw new InvalidOperationException("injected capture failure"));
            Assert.That(saves.Save(_session,SaveReasons.Manual).Outcome,Is.EqualTo(SaveOutcome.CaptureFailed));Assert.That(store.LoadCurrent().Generation,Is.EqualTo(1));
        }
        [Test]public void Prediction_NeverCallsTheLiveProviderOrChangesItsActualItem()
        {
            Loop.Abilities.Select(Loop.Protagonist,new EntityId(104));Loop.Simulation.Tick(0);Loop.Simulation.Tick(0);
            var calls=0;Service.Register(_binding,_registry,()=>{calls++;return Pose();});var bytes=Bytes();
            var result=new PredictionSandbox(_codecs).Predict(_session,GameDuration.FromSeconds(3));
            Assert.That(result.Status,Is.EqualTo(PredictionStatus.Completed),result.Fault);Assert.That(calls,Is.Zero);Assert.That(Bytes(),Is.EqualTo(bytes));
        }
        [Test]public void Restart_UsesInitialItemsAndRejectsPreviousLoopObservations()
        {
            Execute(Service.Observe(Observation(),_registry));var old=Service;var observation=Observation();
            Assert.That(Execute(Loop.Termination.Restart(Loop.Protagonist)).IsCompleted,Is.True);
            Assert.That(_session.AdvanceToNextLoop().Succeeded,Is.True);Assert.That(Current().Pose,Is.EqualTo(Current().Initial));
            Assert.That(old.Observe(observation,_registry).IsAccepted,Is.False);Assert.That(Service.Observe(observation,_registry).IsAccepted,Is.False);
        }
        [TestCase("rotation")][TestCase("nan")][TestCase("velocity")][TestCase("initial")][TestCase("missing")][TestCase("sequence")][TestCase("time")][TestCase("duplicate-position")]
        public void CorruptSpatialSnapshot_IsRefused(string kind)
        {
            Execute(Service.Observe(Observation(),_registry));var data=SessionSnapshots.Capture(_session,_codecs);ItemData item=null;
            foreach(var d in data.ActiveLoop.World.Items)if(d.Id==_item.Value)item=d;
            switch(kind)
            {
                case "rotation":item.Spatial.Pose.Rotation.W=20;break;
                case "nan":item.Spatial.Pose.Position.X=float.NaN;break;
                case "velocity":item.Spatial.Pose.Sleeping=true;break;
                case "initial":item.Spatial.Initial.Position.X+=1;break;
                case "missing":item.Spatial=null;break;
                case "sequence":item.Spatial.Sequence=-1;break;
                case "time":item.Spatial.ObservedAt=long.MaxValue;break;
                case "duplicate-position":item.RestingPosition=new PositionData();break;
            }
            Assert.That(Failure(()=>SessionSnapshots.Restore(data,_session.Definition,_codecs)),Is.InstanceOf<SnapshotException>());
        }
        [TestCase(0,0,0,0)][TestCase(0,0,0,2)][TestCase(float.NaN,0,0,1)][TestCase(float.PositiveInfinity,0,0,1)]
        public void InvalidQuaternion_CannotEnterTheWorld(float x,float y,float z,float w)
        {Assert.That(Failure(()=>new WorldRotation(x,y,z,w)),Is.InstanceOf<ArgumentException>());}

        // The room, the lane and the harbor side: the residential road (ADR-643) and its alley (ADR-644) are near the room too and are left out here, so that
        // each test still sees one neighbour at a time.
        private static IEnumerable<RegionDefinition> Regions()
        {foreach(var r in SliceRegions.Create())if(r.Id!=SliceRegions.WestRoad&&r.Id!=SliceRegions.NorthAlley)yield return r;}
        private static void Complete(RegionStreamingPolicy p,RegionRequest r)
        {Assert.That(p.Begin(r),Is.True);if(r.Load){Assert.That(p.Loaded(r),Is.True);Assert.That(p.Binding(r),Is.True);}Assert.That(p.Complete(r),Is.True);}
        [Test]public void RegionPolicy_PreloadsNeighborButKeepsThePlayerRegionFirstAndOneOperationAtATime()
        {
            var p=new RegionStreamingPolicy(Regions());p.Update(default,SliceRegions.Room,null,0);
            var room=p.Next();Assert.That(room.Region.Id,Is.EqualTo(SliceRegions.Room));Assert.That(p.Next(),Is.Null);
            Assert.That(p.Complete(room),Is.False,"Cannot grant physics authority before binding.");Complete(p,room);
            var lane=p.Next();Assert.That(lane.Region.Id,Is.EqualTo(SliceRegions.Lane));Complete(p,lane);
        }
        // ADR-628: the far lane point moved from z -30 to -27 so the test harbor (from z -36) stays beyond preload distance.
        [Test]public void RegionPolicy_HysteresisAndMinimumResidencePreventBoundaryThrash()
        {
            var p=new RegionStreamingPolicy(Regions());p.Update(default,SliceRegions.Room,null,0);Complete(p,p.Next());Complete(p,p.Next());
            p.Update(new WorldPosition(0,0,-27),SliceRegions.Lane,null,1);Assert.That(p.Next(),Is.Null);
            p.Update(new WorldPosition(0,0,-12),SliceRegions.Lane,null,3);Assert.That(p.Next(),Is.Null,"Inside unload distance, beyond preload distance.");
            p.Update(new WorldPosition(0,0,-27),SliceRegions.Lane,null,4);var unload=p.Next();Assert.That(unload.Load,Is.False);Complete(p,unload);
            p.Update(new WorldPosition(0,0,-12),SliceRegions.Lane,null,5);Assert.That(p.Next(),Is.Null);
            p.Update(new WorldPosition(0,0,-9),SliceRegions.Lane,null,6);Assert.That(p.Next().Region.Id,Is.EqualTo(SliceRegions.Room));
        }
        [Test]public void RegionPin_KeepsAnOtherwiseDistantPhysicalRegionResident()
        {
            var p=new RegionStreamingPolicy(Regions());p.Update(default,SliceRegions.Room,null,0);Complete(p,p.Next());Complete(p,p.Next());
            p.Update(new WorldPosition(0,0,-27),SliceRegions.Lane,new HashSet<string>{SliceRegions.Room},3);Assert.That(p.Next(),Is.Null);
            p.Update(new WorldPosition(0,0,-27),SliceRegions.Lane,null,4);Assert.That(p.Next().Load,Is.False);
        }
        [Test]public void FailedLoad_IsNotRetriedEveryFrameAndExplicitRetryCreatesANewRequest()
        {
            var p=new RegionStreamingPolicy(Regions());p.Update(default,SliceRegions.Room,null,0);var old=p.Next();p.Begin(old);p.Fail(old,"injected");
            Assert.That(p.Get(SliceRegions.Room).Status,Is.EqualTo(RegionStatus.Faulted));
            var neighbor=p.Next();Complete(p,neighbor);Assert.That(p.Next(),Is.Null);
            p.Retry(SliceRegions.Room);var retry=p.Next();Assert.That(retry.Sequence,Is.GreaterThan(old.Sequence));Assert.That(p.Complete(old),Is.False);Complete(p,retry);
        }
        [Test]public void CancelledOrForeignCompletion_CannotActivateARegion()
        {
            var p=new RegionStreamingPolicy(Regions());p.Update(default,SliceRegions.Room,null,0);var old=p.Next();p.Begin(old);p.Dispose();
            Assert.That(p.Loaded(old),Is.False);Assert.That(p.Complete(old),Is.False);Assert.That(p.Next(),Is.Null);
            var fresh=new RegionStreamingPolicy(Regions());fresh.Update(default,SliceRegions.Room,null,0);fresh.Begin(fresh.Next());Assert.That(fresh.Loaded(old),Is.False);
        }
        [Test]public void DistantPresentationUnload_DoesNotResetOrStopLogicalNpcRoutines()
        {
            using var actual=SessionRuntime.CreateNew(NpcRoutineTestContent.CreateSession());var loop=actual.StartFirstLoop();loop.Simulation.SetTimeScale(1);
            var p=new RegionStreamingPolicy(Regions());p.Update(default,SliceRegions.Room,null,0);Complete(p,p.Next());Complete(p,p.Next());
            loop.Simulation.Tick(4);loop.World.Npcs.TryGet(NpcRoutineTestContent.FirstNpc,out var before);
            var start=before.PositionAt(loop.Simulation.Now);
            p.Update(new WorldPosition(0,0,-27),SliceRegions.Lane,null,4);Complete(p,p.Next());
            loop.Simulation.Tick(4);loop.World.Npcs.TryGet(NpcRoutineTestContent.FirstNpc,out var after);
            Assert.That(after.PositionAt(loop.Simulation.Now),Is.Not.EqualTo(start));
            var position=after.PositionAt(loop.Simulation.Now);
            p.Update(default,SliceRegions.Room,null,8);Complete(p,p.Next());
            loop.World.Npcs.TryGet(NpcRoutineTestContent.FirstNpc,out var rebound);
            Assert.That(rebound.PositionAt(loop.Simulation.Now),Is.EqualTo(position));
        }
    }
}
