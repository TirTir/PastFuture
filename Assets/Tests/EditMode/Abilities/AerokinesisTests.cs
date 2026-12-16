using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using PastFuture.Application.Abilities;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Application.Entities;
using PastFuture.Application.Loops;
using PastFuture.Application.Persistence;
using PastFuture.Application.Prediction;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.Abilities
{
    // ADR-612. Same source in Unity/headless; Handover ID 없음. Real physics is tested in PlayMode.
    public sealed class AerokinesisTests
    {
        private readonly ScheduledEventPayloadCodecs _codec=ScheduledEventPayloadCodecs.CreateDefault();
        private readonly List<SessionRuntime> _sessions=new List<SessionRuntime>();
        private SessionRuntime _session;
        private LoopRuntime Loop=>_session.ActiveLoop;
        private AerokinesisService Wind=>Loop.Aerokinesis;
        private EntityPresentationRegistry _registry;
        private EntityBinding _player,_paper;
        private string _folder;
        private static readonly WorldPosition Forward=new WorldPosition(0,0,1), Point=new WorldPosition(0,0,3);
        private long Uses=>Loop.World.Activations.GetUseCount(Loop.Protagonist,AerokinesisAbility.Id);
        private sealed class View : IEntityPresentation
        { public View(EntityId id) {EntityId=id;} public EntityId EntityId {get;} public string DebugName=>"Wind test"; }
        [SetUp] public void SetUp()
        {
            _folder=Path.Combine(Path.GetTempPath(),"PastFutureWind",Guid.NewGuid().ToString("N"));
            _session=SessionRuntime.CreateNew(MainScenarioContent.CreateSessionDefinition());_sessions.Add(_session);
            _session.StartFirstLoop().Simulation.SetTimeScale(1);_registry=new EntityPresentationRegistry();
            _registry.TryBind(Loop.Protagonist,new View(Loop.Protagonist),out _player);
            _registry.TryBind(new EntityId(107),new View(new EntityId(107)),out _paper);
        }
        [TearDown] public void TearDown()
        {foreach(var s in _sessions)s.Dispose();if(Directory.Exists(_folder))Directory.Delete(_folder,true);}
        private CommandReceipt Execute(CommandSubmission command)
        {Assert.That(command.IsAccepted,Is.True,command.ToString());Loop.Simulation.Tick(0);Assert.That(Loop.Simulation.TryGetReceipt(command.Id,out var r),Is.True);return r;}
        private void Choose(int id=108)
        {Assert.That(Execute(Loop.Abilities.Select(Loop.Protagonist,new EntityId(id))).IsCompleted,Is.True);for(var i=0;i<4&&Loop.World.Abilities.Status!=AbilitySelectionStatus.Completed;i++)Loop.Simulation.Tick(0);}
        private void Ready() {Choose();Complete(WindBurstStatus.NoTargets);}
        private CommandSubmission Activate()=>Wind.Activate(_player,default,default,Forward,_registry);
        private void Complete(WindBurstStatus status,params WindTargetObservation[] targets)
        {Assert.That(Execute(Wind.Complete(Wind.Pending.Id,status,targets,_registry)).IsCompleted,Is.True);}
        private SessionSnapshotData Snapshot()=>SessionSnapshots.Capture(_session,_codec);
        private SessionRuntime Restore(SessionSnapshotData data)
        {var s=SessionSnapshots.Restore(data,_session.Definition,_codec);_sessions.Add(s);return s;}
        private static Exception Failure(Action action){try{action();return null;}catch(Exception e){return e;}}
        [Test] public void FanChoice_RequestsOneInitialLocalWind_WithoutAUseOrActualPhysicsOutcome()
        {
            Choose();Assert.That(Loop.World.Abilities.InitialEffectOutcome,Is.EqualTo(InitialAbilityEffectOutcome.Applied));
            Assert.That((Wind.Pending.Id,Wind.Pending.IsInitial,Uses),Is.EqualTo((1L,true,0L)));
            Assert.That(Wind.Pending.Origin,Is.EqualTo(new WorldPosition(1.3f,1.205f,1.5f)));
            Assert.That(Wind.Pending.Targets,Is.Empty);Assert.That(Loop.World.Causality.Count,Is.Zero);
            var copy=Restore(Snapshot());Assert.That(copy.ActiveLoop.Aerokinesis.Pending.Id,Is.EqualTo(1));
            Complete(WindBurstStatus.NoTargets);Loop.Simulation.Tick(0);Assert.That(Wind.Pending,Is.Null);
            Assert.That(Loop.World.Wind.NextId,Is.EqualTo(2));Assert.That(Uses,Is.Zero);
        }
        [Test] public void ManualGust_IsAnInstantUseAndPendingEffect_SeparateFromTheActualOutcome()
        {
            Ready();var command=Activate();Assert.That(Uses,Is.Zero);Assert.That(Execute(command).IsCompleted,Is.True);
            var b=Wind.Pending;Assert.That((b.IsInitial,b.Id,b.Activation,Uses),Is.EqualTo((false,2L,1L,1L)));
            var use=Loop.World.Activations.RecentlyEnded.Single();Assert.That((use.Target,use.EndReason,use.EndCommand),Is.EqualTo((Loop.Protagonist,AbilityActivationEndReason.InstantUse,command.Id)));
            Assert.That(Loop.World.Health.GetInjuries(),Is.Empty);Assert.That(Loop.World.Perception.Stimuli,Is.Empty);
            Complete(WindBurstStatus.Applied,new WindTargetObservation(_paper,Point));
            Assert.That(Wind.Latest.Targets.Single().Item,Is.EqualTo(new EntityId(107)));
            Assert.That(Loop.World.Causality.TryGetByOccurrence(AerokinesisService.TraceKey(b.Id),out var trace),Is.True);
            Assert.That(trace.Kind,Is.EqualTo("Applied"));Assert.That(Loop.World.Health.GetInjuries(),Is.Empty);
            Assert.That(WorldSnapshot.Validate(Loop.World),Is.Empty);
        }
        [TestCase(0)][TestCase(107)][TestCase(109)] public void NoWindAbility_RejectsAUseAndCreatesNoWindHistory(int item)
        {if(item!=0)Choose(item);Assert.That(Execute(Activate()).IsCompleted,Is.False);Assert.That(Uses,Is.Zero);Assert.That(Loop.World.Wind.Bursts,Is.Empty);}
        [Test] public void PendingOrDuplicateInput_CannotCreateMoreUses()
        {
            Choose();Assert.That(Execute(Activate()).Violation,Is.EqualTo(PastFuture.Domain.World.WorldRuleViolation.WindPending));
            Complete(WindBurstStatus.NoTargets);var first=Activate();Assert.That(Activate().Id,Is.EqualTo(first.Id));Execute(first);
            Assert.That(Execute(Activate()).IsCompleted,Is.False);Assert.That(Uses,Is.EqualTo(1));
        }
        [Test] public void AnotherOwnerOrCommandSource_CannotUseTheProtagonistsWind()
        {
            Ready();_registry.TryBind(TestMysteryContent.Resident,new View(TestMysteryContent.Resident),out var npc);
            Assert.That(Execute(Wind.Activate(npc,default,default,Forward,_registry)).IsCompleted,Is.False);
            var payload=new ActivateWindCommand(Wind.Context,_player,default,default,Forward,_registry);
            Assert.That(Execute(Loop.Simulation.Submit(CommandSource.Npc,Loop.Protagonist,payload)).Rejection,Is.EqualTo(CommandRejection.SourceNotAllowed));
            Assert.That(Uses,Is.Zero);
        }
        [TestCase("binding")][TestCase("context")][TestCase("direction")][TestCase("origin")][TestCase("feet")]
        public void InvalidOrStaleActivation_IsRejectedWithoutAUse(string field)
        {
            Ready();var context=Wind.Context;var direction=Forward;var origin=default(WorldPosition);var feet=default(WorldPosition);
            if(field=="binding")_registry.Unbind(_player);
            if(field=="context")context=null;
            if(field=="direction")direction=default;
            if(field=="origin")origin=new WorldPosition(10,0,0);
            if(field=="feet")feet=origin=new WorldPosition(1000,0,0);
            Assert.That(Execute(Loop.Simulation.Submit(CommandSource.Player,Loop.Protagonist,new ActivateWindCommand(context,_player,feet,origin,direction,_registry))).IsCompleted,Is.False);
            Assert.That(Uses,Is.Zero);
        }
        [TestCase("binding")][TestCase("outside")][TestCase("duplicate")][TestCase("emptyApplied")][TestCase("status")][TestCase("id")][TestCase("context")]
        public void InvalidPhysicsReport_IsAtomicAndDoesNotInventAnOutcome(string field)
        {
            Ready();Execute(Activate());var id=Wind.Pending.Id;var context=Wind.Context;var status=WindBurstStatus.Applied;
            var targets=new[]{new WindTargetObservation(_paper,Point)};
            switch(field)
            {
                case "binding":_registry.Unbind(_paper);break;
                case "outside":targets=new[]{new WindTargetObservation(_paper,new WorldPosition(0,0,-3))};break;
                case "duplicate":targets=new[]{targets[0],targets[0]};break;
                case "emptyApplied":targets=Array.Empty<WindTargetObservation>();break;
                case "status":status=(WindBurstStatus)99;break;
                case "id":id++;break;
                case "context":context=null;break;
            }
            var before=SaveJson.ToBytes(Snapshot().ActiveLoop.World);
            Assert.That(Execute(Loop.Simulation.Submit(CommandSource.PhysicsAdapter,EntityId.None,new CompleteWindCommand(context,id,status,targets,_registry))).IsCompleted,Is.False);
            Assert.That(SaveJson.ToBytes(Snapshot().ActiveLoop.World),Is.EqualTo(before));
        }
        [Test] public void CompletionIsConsumedOnce_AndADelayedOldScopeCannotCompleteANewRequest()
        {
            Ready();Execute(Activate());var b=Wind.Pending;var context=Wind.Context;
            Complete(WindBurstStatus.NoTargets);Assert.That(Execute(Wind.Complete(b.Id,WindBurstStatus.NoTargets,null,_registry)).IsCompleted,Is.False);
            var copy=Restore(Snapshot());_session.Dispose();_session=copy;
            _registry.TryBind(TestMysteryContent.Resident,new View(TestMysteryContent.Resident),out _);
            Execute(Activate());var currentId=Wind.Pending.Id;
            Assert.That(Execute(Loop.Simulation.Submit(CommandSource.PhysicsAdapter,EntityId.None,
                new CompleteWindCommand(context,currentId,WindBurstStatus.NoTargets,null,_registry))).IsCompleted,Is.False);
            Assert.That(Wind.Pending.Id,Is.EqualTo(currentId));
        }
        [TestCase(0,0,3,true)][TestCase(0,0,6,true)][TestCase(0,0,6.001f,false)]
        [TestCase(0,0,-1,false)][TestCase(4,0,3,false)][TestCase(1,0,3,true)]
        public void DirectionalRange_ContainsOnlyTheForwardCone(float x,float y,float z,bool inside)
        {
            Ready();Execute(Activate());Assert.That(AerokinesisAbility.Contains(Wind.Pending,new WorldPosition(x,y,z)),Is.EqualTo(inside));
        }
        [Test] public void AirImpulse_UsesMassAndDistance_AndCapsVeryLightBodies()
        {
            Ready();Execute(Activate());var b=Wind.Pending;
            var light=AerokinesisAbility.VelocityChange(b,Point,1);var heavy=AerokinesisAbility.VelocityChange(b,Point,4);
            Assert.That(light.Z,Is.EqualTo(heavy.Z*4).Within(0.00001));
            Assert.That(AerokinesisAbility.VelocityChange(b,Point,0.005f).Z,Is.EqualTo(AerokinesisAbility.MaxVelocityChange));
            Assert.That(AerokinesisAbility.VelocityChange(b,new WorldPosition(0,0,5),1).Z,Is.LessThan(light.Z));
        }
        [Test] public void PhysicsUnavailablePrediction_CopiesThePendingBurst_WithoutResolvingActualPhysics()
        {
            Ready();Execute(Activate());var before=SaveJson.ToBytes(Snapshot());
            Assert.That(new PredictionSandbox(_codec).Predict(_session,GameDuration.FromSeconds(5)).Status,Is.EqualTo(PredictionStatus.PhysicsUnavailable));
            Assert.That(SaveJson.ToBytes(Snapshot()),Is.EqualTo(before));Assert.That(Wind.Pending.Targets,Is.Empty);
        }
        [Test] public void Reduced_FileSaveBeforeAndAfterResolution_RestoresPendingOrCompletedExactlyOnce()
        {
            Ready();Execute(Activate());var store=new FileSessionSaveStore(_folder,_session.Id);var save=new SessionSaveService(store,_codec);
            Assert.That(save.Save(_session,SaveReasons.Manual).IsSaved,Is.True);
            var loaded=SessionSaveService.Load(store,_session.Definition,_codec);Assert.That(loaded.Succeeded,Is.True,loaded.ToString());_sessions.Add(loaded.Session);
            Assert.That(loaded.Session.ActiveLoop.Aerokinesis.Pending.Id,Is.EqualTo(2));
            Complete(WindBurstStatus.Applied,new WindTargetObservation(_paper,Point));
            Assert.That(save.Save(_session,SaveReasons.Manual).IsSaved,Is.True);
            loaded=SessionSaveService.Load(store,_session.Definition,_codec);Assert.That(loaded.Succeeded,Is.True,loaded.ToString());_sessions.Add(loaded.Session);
            Assert.That(loaded.Session.ActiveLoop.Aerokinesis.Pending,Is.Null);Assert.That(loaded.Session.ActiveLoop.World.Wind.Latest.Targets.Count,Is.EqualTo(1));
            Assert.That(loaded.Session.ActiveLoop.World.Activations.GetUseCount(Loop.Protagonist,AerokinesisAbility.Id),Is.EqualTo(1));
        }
        [Test] public void NextLoop_DiscardsWindAndUses_AndRejectsOldCallbacks()
        {
            Ready();Execute(Activate());Complete(WindBurstStatus.NoTargets);var old=Wind;
            Execute(Loop.Termination.Restart(Loop.Protagonist));Assert.That(_session.AdvanceToNextLoop().Succeeded,Is.True);
            Assert.That(Loop.World.Wind.Bursts,Is.Empty);Assert.That(Uses,Is.Zero);Assert.That(Wind.IsAvailable,Is.False);
            Assert.That(old.Complete(2,WindBurstStatus.NoTargets,null,_registry).IsAccepted,Is.False);
            Choose();Assert.That(Wind.Pending.IsInitial,Is.True);Assert.That(Wind.Pending.Id,Is.EqualTo(1));
        }
        [Test] public void CompletedHistoryIsBounded_WhileCountsAndAllocatorStayMonotonic()
        {
            Ready();for(var i=0;i<34;i++){Execute(Activate());Complete(WindBurstStatus.NoTargets);}
            Assert.That(Loop.World.Wind.Bursts.Count,Is.EqualTo(32));Assert.That(Loop.World.Wind.NextId,Is.EqualTo(36));
            Assert.That(Uses,Is.EqualTo(34));var copy=Restore(Snapshot());Assert.That(copy.ActiveLoop.World.Wind.NextId,Is.EqualTo(36));
            Assert.That(Execute(Wind.Complete(1,WindBurstStatus.NoTargets,null,_registry)).IsCompleted,Is.False);
        }
        [TestCase("missing")][TestCase("bursts")][TestCase("nextId")][TestCase("id")][TestCase("owner")][TestCase("direction")]
        [TestCase("range")][TestCase("impulse")][TestCase("command")][TestCase("activation")][TestCase("time")][TestCase("status")]
        [TestCase("targets")][TestCase("targetId")][TestCase("targetPosition")][TestCase("trace")][TestCase("initial")][TestCase("duplicate")][TestCase("activationReason")][TestCase("targetLimit")]
        public void CorruptWindSnapshot_IsRejectedWithoutChangingTheActualWorld(string field)
        {
            Ready();Execute(Activate());Complete(WindBurstStatus.Applied,new WindTargetObservation(_paper,Point));
            var data=Snapshot();var w=data.ActiveLoop.World;var b=w.Wind.Bursts.Last();var before=SaveJson.ToBytes(Snapshot());
            switch(field)
            {
                case "missing":w.Wind=null;break;
                case "bursts":w.Wind.Bursts=null;break;
                case "nextId":w.Wind.NextId++;break;
                case "id":b.Id++;break;
                case "owner":b.Actor=TestMysteryContent.Resident.Value;break;
                case "direction":b.Direction.Z=0;break;
                case "range":b.Range++;break;
                case "impulse":b.Impulse=0;break;
                case "command":b.Command=0;break;
                case "activation":b.Activation++;break;
                case "time":b.CompletedAt++;break;
                case "status":b.Status=999;break;
                case "targets":b.Targets=null;break;
                case "targetId":b.Targets[0].Item=999999;break;
                case "targetPosition":b.Targets[0].Position.Z=-3;break;
                case "trace":w.Causality.Nodes.Last().Kind="InventedRescue";break;
                case "initial":b.IsInitial=true;break;
                case "duplicate":w.Wind.Bursts=new[]{b,b};break;
                case "activationReason":w.Activations.RecentlyEnded.Last().EndReason=(int)AbilityActivationEndReason.Released;break;
                case "targetLimit":b.Targets=Enumerable.Repeat(b.Targets[0],65).ToArray();break;
            }
            Assert.That(Failure(()=>Restore(data)),Is.InstanceOf<SnapshotException>(),field);Assert.That(SaveJson.ToBytes(Snapshot()),Is.EqualTo(before));
        }
        [Test] public void StrictJson_RequiresTheWindStoreAndTargets()
        {
            Ready();var json=Encoding.UTF8.GetString(SaveJson.ToBytes(Snapshot()));
            var changed=json.Replace("\"Targets\": []","\"RemovedTargets\": []");Assert.That(changed,Is.Not.EqualTo(json));
            Assert.That(Failure(()=>SaveJson.FromBytes<SessionSnapshotData>(Encoding.UTF8.GetBytes(changed))),Is.TypeOf<SaveFormatException>());
        }
    }
}
