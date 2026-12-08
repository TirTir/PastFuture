using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Application.Entities;
using PastFuture.Application.Loops;
using PastFuture.Application.Npcs;
using PastFuture.Application.Persistence;
using PastFuture.Application.Physics;
using PastFuture.Application.Prediction;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Physics;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.Physics
{
    // ADR-596. Shared source in Unity/headless; Handover ID only on the actual duplicate-damage test.
    public sealed class FallingHazardTests
    {
        private static readonly EntityId Pot=FallingPotTestContent.Pot,Npc=FallingPotTestContent.Npc,Other=FallingPotTestContent.OtherNpc;
        private readonly ScheduledEventPayloadCodecs _codec=ScheduledEventPayloadCodecs.CreateDefault();
        private sealed class View : IEntityPresentation
        {
            public View(EntityId entity)=>EntityId=entity;
            public EntityId EntityId { get; }
            public string DebugName=>EntityId.ToString();
        }
        private SessionRuntime _session;
        private EntityPresentationRegistry _registry;
        private EntityBinding _pot,_npc,_other;
        private string _folder;
        private LoopRuntime Loop=>_session.ActiveLoop;
        private FallingHazardState State { get { Assert.That(Loop.FallingHazards.TryGet(Pot,out var s),Is.True);return s;} }
        [SetUp] public void SetUp()
        {
            _session=SessionRuntime.CreateNew(FallingPotTestContent.CreateSession());
            _session.StartFirstLoop().Simulation.SetTimeScale(1);
            _registry=new EntityPresentationRegistry();
            _pot=Bind(Pot); _npc=Bind(Npc); _other=Bind(Other);
            _folder=Path.Combine(Path.GetTempPath(),"PastFutureFallingPot",Guid.NewGuid().ToString("N"));
        }
        [TearDown] public void TearDown(){_session.Dispose();if(Directory.Exists(_folder))Directory.Delete(_folder,true);}
        private EntityBinding Bind(EntityId id){Assert.That(_registry.TryBind(id,new View(id),out var b),Is.EqualTo(BindResult.Bound));return b;}
        private void Release()=>Loop.Simulation.Tick(5);
        private static HazardBodyState Body(float x=0,float y=2,float vy=-7)=>new HazardBodyState(new WorldPosition(x,y,0),BodyRotation.Identity,
            new WorldPosition(0,vy,0),new WorldPosition(0,0.2f,0));
        private FallingHazardObservation Observation(EntityBinding contact,float speed=7,long? sequence=null,bool settled=false,
            PhysicsWorldContext? context=null,HazardBodyState body=null)=>new FallingHazardObservation(context??Loop.FallingHazards.Context,_pot,contact,
                sequence??(State.Sequence+1),body??Body(),settled,speed,State.ReleaseEvent);
        private CommandReceipt Execute(FallingHazardObservation o,bool success=true)
        {
            var submitted=Loop.FallingHazards.Observe(o,_registry);Assert.That(submitted.IsAccepted,Is.True,submitted.ToString());
            Loop.Simulation.Tick(0);Assert.That(Loop.Simulation.TryGetReceipt(submitted.Id,out var result),Is.True);
            if(success)Assert.That(result.IsCompleted,Is.True,result.ToString());return result;
        }
        private byte[] Bytes()=>SaveJson.ToBytes(SessionSnapshots.Capture(_session,_codec));

        [Test] public void ScheduledRelease_WithoutPhysicalContact_NeverInventsDamage()
        {
            Loop.Simulation.Tick(4.999);Assert.That(State.Status,Is.EqualTo(FallingHazardStatus.Armed));
            Loop.Simulation.Tick(0.001);Assert.That(State.Status,Is.EqualTo(FallingHazardStatus.ReleaseRequested));
            var cause=State.ReleaseEvent;Loop.Simulation.Tick(10);
            Assert.That(State.ReleaseEvent,Is.EqualTo(cause));Assert.That(Loop.World.Health.InjuryCount,Is.Zero);
        }
        [TestCase(0f,false)] [TestCase(2.999f,false)] [TestCase(3f,true)] [TestCase(20f,true)]
        public void Contact_UsesTheProvisionalImpactThreshold(float speed,bool injured)
        {
            Release();Execute(Observation(_npc,speed));
            Assert.That(Loop.World.Health.IsIncapacitated(Npc),Is.EqualTo(injured));Assert.That(Loop.World.Health.IsDead(Npc),Is.False);
            Assert.That(Loop.IsTerminationRequested,Is.False);
        }
        [Test] public void Contact_ActualOtherNpc_IsTheVictimRegardlessOfAuthoredExample()
        {
            Release();Execute(Observation(_other));Assert.That(Loop.World.Health.IsIncapacitated(Other),Is.True);
            Assert.That(Loop.World.Health.IsIncapacitated(Npc),Is.False);
        }
        [Test] public void Contact_BeforeRelease_IsOnlyAPhysicsCheckpoint()
        {Execute(Observation(_npc));Assert.That(State.Status,Is.EqualTo(FallingHazardStatus.Armed));Assert.That(Loop.World.Health.InjuryCount,Is.Zero);}
        [Test] public void Contact_WithFloorOrNonNpc_NeverCreatesAnInjury()
        {Release();Execute(Observation(default));Execute(Observation(_pot));Assert.That(Loop.World.Health.InjuryCount,Is.Zero);}
        [Test] public void UNITY_T014_RepeatedContactsAndNewColliderEpisodes_ConsumeDamageOnlyOnce()
        {
            Release();Execute(Observation(_npc));var injury=Loop.World.Health.GetInjuries().Single();
            var origin=Loop.World.Npcs.GetAll().Single(n=>n.Actor==Npc).Origin;
            for(var i=0;i<4;i++)Execute(Observation(_npc));
            Loop.Simulation.Tick(20);
            Assert.That(Loop.World.Health.InjuryCount,Is.EqualTo(1));Assert.That(Loop.World.Health.GetInjuries().Single(),Is.SameAs(injury));
            Assert.That(Loop.World.Npcs.GetAll().Single(n=>n.Actor==Npc).PositionAt(Loop.Simulation.Now),Is.EqualTo(origin));
            Assert.That(Loop.World.Npcs.GetAll().Single(n=>n.Actor==Other).Status,Is.EqualTo(NpcRoutineStatus.Moving));
            Assert.That(Loop.World.Knowledge.Count,Is.Zero);Assert.That(Loop.World.NpcSocial.MindsForValidation(),Is.Empty);
        }
        [TestCase(true)] [TestCase(false)] public void Observation_WithStaleSourceOrTarget_IsRejectedAtReception(bool source)
        {
            Release();var o=Observation(_npc);_registry.Unbind(source?_pot:_npc);var before=Bytes();
            Assert.That(Loop.FallingHazards.Observe(o,_registry).Rejection,Is.EqualTo(CommandRejection.StaleBinding));
            Assert.That(Bytes(),Is.EqualTo(before));
        }
        [TestCase(true)] [TestCase(false)] public void QueuedObservation_RechecksSourceAndTargetAtExecution(bool source)
        {
            Release();var submitted=Loop.FallingHazards.Observe(Observation(_npc),_registry);_registry.Unbind(source?_pot:_npc);Loop.Simulation.Tick(0);
            Assert.That(Loop.Simulation.TryGetReceipt(submitted.Id,out var receipt),Is.True);
            Assert.That(receipt.Rejection,Is.EqualTo(CommandRejection.StaleBinding));Assert.That(Loop.World.Health.InjuryCount,Is.Zero);
        }
        [TestCase("session")] [TestCase("loop")] [TestCase("generation")] [TestCase("past")] [TestCase("future")]
        public void Observation_WithAnotherWorldOrTime_IsRejected(string kind)
        {
            Release();var c=Loop.FallingHazards.Context;
            var bad=new PhysicsWorldContext(kind=="session"?new SessionId(Guid.NewGuid()):c.Session,kind=="loop"?new LoopId(2):c.Loop,
                kind=="generation"?c.Generation+1:c.Generation,new GameTime(c.Time.Milliseconds+(kind=="past"?-1:kind=="future"?1:0)));
            Assert.That(Loop.FallingHazards.Observe(Observation(_npc,context:bad),_registry).IsAccepted,Is.False);
            Assert.That(Loop.World.Health.InjuryCount,Is.Zero);
        }
        [TestCase(float.NaN)] [TestCase(float.PositiveInfinity)] [TestCase(-1f)]
        public void Observation_WithMalformedSpeed_IsRejected(float speed)
        {Release();Assert.That(Loop.FallingHazards.Observe(Observation(_npc,speed),_registry).IsAccepted,Is.False);}
        [Test] public void MovingCheckpoint_CannotBeMisreportedAsSettlement()
        {
            Release();var before=State;
            Assert.That(Execute(Observation(default,settled:true),false).Violation,Is.EqualTo(WorldRuleViolation.InvalidHazardObservation));
            Assert.That(State,Is.SameAs(before));
        }
        [Test] public void ReplayedSequence_IsRejectedAfterTheFirstCheckpoint()
        {Release();var o=Observation(default);Execute(o);Assert.That(Loop.FallingHazards.Observe(o,_registry).IsAccepted,Is.False);}
        [Test] public void HeldPot_AtScheduledRelease_IsUnavailableAndCannotCauseTheAccident()
        {
            Assert.That(Loop.Simulation.Commit(Loop.World.BeginChange(Loop.Simulation.Now).Add(ItemOperations.PickUp(Pot,FallingPotTestContent.Player)).Build()).IsCommitted,Is.True);
            Release();Assert.That(State.Status,Is.EqualTo(FallingHazardStatus.Unavailable));
            Assert.That(Execute(Observation(_npc),false).Violation,Is.EqualTo(WorldRuleViolation.InvalidHazardObservation));
            Assert.That(Loop.World.Health.InjuryCount,Is.Zero);
        }
        [Test] public void QueuedContact_WhenPotBecomesHeld_IsRejectedAtomically()
        {
            Release();var before=State;var submitted=Loop.FallingHazards.Observe(Observation(_npc),_registry);
            Loop.Simulation.Commit(Loop.World.BeginChange(Loop.Simulation.Now).Add(ItemOperations.PickUp(Pot,FallingPotTestContent.Player)).Build());
            Loop.Simulation.Tick(0);Assert.That(Loop.Simulation.TryGetReceipt(submitted.Id,out var receipt),Is.True);
            Assert.That(receipt.IsCompleted,Is.False);Assert.That(State,Is.SameAs(before));Assert.That(Loop.World.Health.InjuryCount,Is.Zero);
        }
        [Test] public void Injury_BlocksAnAlreadyQueuedRoutineCommandAndKeepsOtherNpcIndependent()
        {
            Release();var submitted=Loop.Simulation.Submit(CommandSource.Npc,Npc,new NpcBeginStepCommand(0));
            Execute(Observation(_npc));
            Assert.That(Loop.Simulation.TryGetReceipt(submitted.Id,out var receipt),Is.True);
            Assert.That(receipt.Rejection,Is.EqualTo(CommandRejection.ActorIncapacitated));
            Assert.That(Loop.Knowledge.ForActor(Npc).Assert(new PastFuture.Domain.Knowledge.KnowledgeKey("Test.Injured"),"claim",PastFuture.Domain.Knowledge.KnowledgeTemporalScope.CurrentLoop,0).Rejection,
                Is.EqualTo(CommandRejection.ActorIncapacitated));
            Assert.That(Loop.World.Npcs.GetAll().Single(n=>n.Actor==Npc).Status,Is.EqualTo(NpcRoutineStatus.Interrupted));
        }
        [Test] public void FailedTransaction_RollsBackCheckpointInjuryAndInterruptionTogether()
        {
            Release();var before=Bytes();
            var result=Loop.Simulation.Commit(Loop.World.BeginChange(Loop.Simulation.Now)
                .Add(FallingHazardOperations.Observe(Pot,1,Loop.Simulation.Now,Body(),false,Npc,7,State.ReleaseEvent))
                .Add(ItemOperations.Drop(Pot,FallingPotTestContent.Player)).Build());
            Assert.That(result.IsCommitted,Is.False);Assert.That(Bytes(),Is.EqualTo(before));
        }
        [TestCase("armed")] [TestCase("requested")] [TestCase("falling")] [TestCase("injured")] [TestCase("settled")]
        public void FileSaveLoad_PreservesFlightAndDamageLedgerAtEachBoundary(string stage)
        {
            if(stage!="armed")Release();
            if(stage=="falling"||stage=="injured"||stage=="settled")Execute(Observation(stage=="injured"?_npc:default,body:stage=="settled"?new HazardBodyState(new WorldPosition(0,0.2f,0),BodyRotation.Identity,new WorldPosition(0,0,0),new WorldPosition(0,0,0)):Body(0.1f,3.2f,-4.5f),settled:stage=="settled"));
            var before=Bytes();var state=State;var store=new FileSessionSaveStore(_folder,_session.Id);
            Assert.That(store.Commit(SessionSnapshots.Capture(_session,_codec),SaveReasons.Manual,0).IsCommitted,Is.True);
            using var loaded=SessionSnapshots.Restore(store.LoadCurrent().Snapshot,_session.Definition,_codec);
            Assert.That(loaded.ActiveLoop.ExecutionGeneration,Is.EqualTo(Loop.ExecutionGeneration+1));
            loaded.ActiveLoop.FallingHazards.TryGet(Pot,out var restored);
            Assert.That((restored.Status,restored.Sequence,restored.ReleaseEvent),(Is.EqualTo((state.Status,state.Sequence,state.ReleaseEvent))));
            Assert.That(restored.Body.Position,Is.EqualTo(state.Body.Position));Assert.That(restored.Body.Rotation,Is.EqualTo(state.Body.Rotation));
            Assert.That(restored.Body.Velocity,Is.EqualTo(state.Body.Velocity));Assert.That(restored.Body.AngularVelocity,Is.EqualTo(state.Body.AngularVelocity));
            Assert.That(loaded.ActiveLoop.World.Health.InjuryCount,Is.EqualTo(Loop.World.Health.InjuryCount));
            Assert.That(Bytes(),Is.EqualTo(before));
            if(stage!="armed")
            {
                var c=loaded.ActiveLoop.FallingHazards.Context;
                var o=new FallingHazardObservation(c,_pot,_npc,restored.Sequence+1,Body(),false,8,restored.ReleaseEvent);
                var submit=loaded.ActiveLoop.FallingHazards.Observe(o,_registry);loaded.ActiveLoop.Simulation.Tick(0);
                Assert.That(loaded.ActiveLoop.Simulation.TryGetReceipt(submit.Id,out var receipt),Is.True);Assert.That(receipt.IsCompleted,Is.True,receipt.ToString());
                Assert.That(loaded.ActiveLoop.World.Health.InjuryCount,Is.EqualTo(1));
            }
        }
        [Test] public void NewLoop_ResetsHazardInjuryAndRejectsOldService()
        {
            Release();Execute(Observation(_npc));var old=Loop;var o=Observation(_npc);
            var restart=Loop.Termination.Restart(FallingPotTestContent.Player);Loop.Simulation.Tick(0);
            Assert.That(Loop.Simulation.TryGetReceipt(restart.Id,out var result)&&result.IsCompleted,Is.True);
            Assert.That(_session.AdvanceToNextLoop().Succeeded,Is.True);
            Assert.That(Loop.World.Health.InjuryCount,Is.Zero);Assert.That(State.Status,Is.EqualTo(FallingHazardStatus.Armed));
            Assert.That(old.FallingHazards.Observe(o,_registry).Rejection,Is.EqualTo(CommandRejection.LoopNotActive));
            Assert.That(Loop.FallingHazards.Observe(o,_registry).IsAccepted,Is.False);
        }
        [TestCase(2,PredictionStatus.Completed)] [TestCase(10,PredictionStatus.PhysicsUnavailable)]
        public void Prediction_DoesNotInventPhysicalOutcomesOrMutateTheSource(int seconds,PredictionStatus expected)
        {
            var before=Bytes();var result=new PredictionSandbox(_codec).Predict(_session,GameDuration.FromSeconds(seconds));
            Assert.That(result.Status,Is.EqualTo(expected),result.Fault);Assert.That(result.Observations,Is.Empty);
            Assert.That(result.Assumptions,Does.Contain(PredictionAssumptions.NoPhysics));Assert.That(Bytes(),Is.EqualTo(before));
        }
        [Test] public void Save_ObtainsAndCommitsTheCurrentPhysicalCheckpointBeforeWriting()
        {
            Release();var body=new HazardBodyState(new WorldPosition(2,3,1),new BodyRotation(0,0.6f,0,0.8f),new WorldPosition(1,-4,0),new WorldPosition(0,2,0));
            Loop.FallingHazards.RegisterCheckpointSource(_pot,_registry,()=>Loop.FallingHazards.Observe(Observation(default,body:body),_registry));
            var store=new FileSessionSaveStore(_folder,_session.Id);var saves=new SessionSaveService(store,_codec);
            Assert.That(saves.Save(_session,SaveReasons.Manual).IsSaved,Is.True);
            using var loaded=SessionSnapshots.Restore(store.LoadCurrent().Snapshot,_session.Definition,_codec);
            loaded.ActiveLoop.FallingHazards.TryGet(Pot,out var saved);
            Assert.That(saved.Body.Position,Is.EqualTo(body.Position));Assert.That(saved.Body.Rotation,Is.EqualTo(body.Rotation));
            Assert.That(saved.Body.Velocity,Is.EqualTo(body.Velocity));Assert.That(saved.Body.AngularVelocity,Is.EqualTo(body.AngularVelocity));
        }
        [Test] public void Save_CheckpointBeforeAdapterRelease_DoesNotClaimThePotAlreadyFell()
        {
            Release();Loop.FallingHazards.RegisterCheckpointSource(_pot,_registry,()=>Loop.FallingHazards.Observe(
                new FallingHazardObservation(Loop.FallingHazards.Context,_pot,default,State.Sequence+1,State.Body,false,0,State.ReleaseEvent,false),_registry));
            var saves=new SessionSaveService(new FileSessionSaveStore(_folder,_session.Id),_codec);
            Assert.That(saves.Save(_session,SaveReasons.Manual).IsSaved,Is.True);
            Assert.That(State.Status,Is.EqualTo(FallingHazardStatus.ReleaseRequested));Assert.That(Loop.World.Health.InjuryCount,Is.Zero);
        }
        [Test] public void Save_IgnoresCheckpointSourcesFromDestroyedBindings()
        {
            var called=false;Loop.FallingHazards.RegisterCheckpointSource(_pot,_registry,()=>called=true);_registry.Unbind(_pot);
            var saves=new SessionSaveService(new FileSessionSaveStore(_folder,_session.Id),_codec);
            Assert.That(saves.Save(_session,SaveReasons.Manual).IsSaved,Is.True);Assert.That(called,Is.False);
        }
        [Test] public void Save_WhenPhysicalCaptureFails_PreservesTheCommittedGeneration()
        {
            var store=new FileSessionSaveStore(_folder,_session.Id);var saves=new SessionSaveService(store,_codec);
            Assert.That(saves.Save(_session,SaveReasons.Manual).IsSaved,Is.True);var before=store.LoadCurrent().Generation;
            Loop.FallingHazards.RegisterCheckpointSource(_pot,_registry,()=>throw new InvalidOperationException("capture injection"));
            Assert.That(saves.Save(_session,SaveReasons.Manual).Outcome,Is.EqualTo(SaveOutcome.CaptureFailed));
            Assert.That(store.LoadCurrent().Generation,Is.EqualTo(before));
        }
        [Test] public void InjuryRule_CannotBeInvokedFromAPlayerCommand()
        {
            Release();var done=Execute(Observation(default));
            var forged=Loop.Simulation.Submit(CommandSource.Player,FallingPotTestContent.Player,done.Command.Payload);
            Loop.Simulation.Tick(0);Assert.That(Loop.Simulation.TryGetReceipt(forged.Id,out var receipt),Is.True);
            Assert.That(receipt.Rejection,Is.EqualTo(CommandRejection.SourceNotAllowed));Assert.That(Loop.World.Health.InjuryCount,Is.Zero);
        }
        [Test] public void Contact_AfterNpcDeath_DoesNotTurnADeathIntoANewInjury()
        {
            Release();var death=Loop.Termination.DebugKill(Npc);Loop.Simulation.Tick(0);
            Assert.That(Loop.Simulation.TryGetReceipt(death.Id,out var receipt)&&receipt.IsCompleted,Is.True);
            Execute(Observation(_npc));Assert.That(Loop.World.Health.IsDead(Npc),Is.True);Assert.That(Loop.World.Health.InjuryCount,Is.Zero);
        }

        [TestCase("missing")] [TestCase("mass")] [TestCase("event")] [TestCase("sequence")] [TestCase("time")]
        [TestCase("rotation")] [TestCase("injury-source")] [TestCase("injury-speed")] [TestCase("interruption")]
        public void CorruptFlightOrInjurySnapshot_IsRejected(string kind)
        {
            Release();Execute(Observation(_npc));var data=SessionSnapshots.Capture(_session,_codec);var w=data.ActiveLoop.World;
            switch(kind)
            {
                case "missing":w.FallingHazards=null;break;
                case "mass":w.FallingHazards[0].Mass++;break;
                case "event":w.FallingHazards[0].ReleaseEvent=999;break;
                case "sequence":w.FallingHazards[0].Sequence=-1;break;
                case "time":w.FallingHazards[0].ObservedAt+=10000;break;
                case "rotation":w.FallingHazards[0].Body.Rotation=new float[4];break;
                case "injury-source":w.Injuries[0].Hazard=12345;break;
                case "injury-speed":w.Injuries[0].ImpactSpeed=0;break;
                case "interruption":w.Npcs.Single(n=>n.Actor==Npc.Value).Origin.X+=1;break;
            }
            Exception error=null;try{SessionSnapshots.Restore(data,_session.Definition,_codec);}catch(Exception e){error=e;}
            Assert.That(error,Is.TypeOf<SnapshotException>());
        }
    }
}
