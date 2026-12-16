using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Abilities;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Application.Entities;
using PastFuture.Application.Items;
using PastFuture.Application.Knowledge;
using PastFuture.Application.Loops;
using PastFuture.Application.Persistence;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Perception;
using PastFuture.Domain.Physics;
using PastFuture.Domain.Persistence;
using PastFuture.Bootstrap;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.World;
using PastFuture.UnityAdapters.Entities;
using PastFuture.UnityAdapters.Items;
using PastFuture.UnityAdapters.Physics;
using UnityEngine.TestTools;

namespace PastFuture.Tests.PlayMode.Physics
{
    // ADR-612. Local physics scenes; real force, collisions, checkpoint velocity and scoped reports.
    public sealed class AerokinesisPlayModeTests
    {
        private sealed class Pause : IGameplayPauseState {public bool IsPaused {get;set;}}
        private sealed class Rig
        {
            public SessionRuntime Session;
            public UnityEngine.SceneManagement.Scene Scene;
            public UnityEngine.PhysicsScene Physics;
            public EntityPresentationRegistry Registry=new EntityPresentationRegistry();
            public WindBurstApplier Applier;
            public Pause Pause=new Pause();
            public EntityView Actor;
            public LoopRuntime Loop=>Session.ActiveLoop;
        }
        private readonly List<Rig> _rigs=new List<Rig>();
        private readonly ScheduledEventPayloadCodecs _codec=ScheduledEventPayloadCodecs.CreateDefault();
        private string _folder;
        private Rig Create(SessionRuntime session=null,SessionDefinition definition=null)
        {
            var r=new Rig{Session=session??SessionRuntime.CreateNew(definition??MainScenarioContent.CreateSessionDefinition())};
            if(r.Session.ActiveLoop==null)r.Session.StartFirstLoop();r.Loop.Simulation.SetTimeScale(1);
            r.Scene=UnityEngine.SceneManagement.SceneManager.CreateScene("WindPhysics-"+Guid.NewGuid().ToString("N"),
                new UnityEngine.SceneManagement.CreateSceneParameters(UnityEngine.SceneManagement.LocalPhysicsMode.Physics3D));
            r.Physics=UnityEngine.PhysicsSceneExtensions.GetPhysicsScene(r.Scene);_rigs.Add(r);
            r.Actor=Entity(r,new UnityEngine.GameObject("Wind actor"),r.Loop.Protagonist);
            if(r.Loop.World.Abilities.Status!=AbilitySelectionStatus.Completed)
            {
                Execute(r,r.Loop.Abilities.Select(r.Loop.Protagonist,new EntityId(108)));
                for(var i=0;i<4&&r.Loop.World.Abilities.Status!=AbilitySelectionStatus.Completed;i++)r.Loop.Simulation.Tick(0);
                Execute(r,r.Loop.Aerokinesis.Complete(1,WindBurstStatus.NoTargets,null,r.Registry));
            }
            r.Applier=new WindBurstApplier(r.Loop,r.Registry,r.Pause,r.Physics);return r;
        }
        private static EntityView Entity(Rig r,UnityEngine.GameObject go,EntityId id)
        {
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go,r.Scene);
            var entity=go.AddComponent<EntityView>();entity.SetUnboundEntityId(id);Assert.That(entity.BindTo(r.Registry),Is.EqualTo(BindResult.Bound));return entity;
        }
        private static ItemView Body(Rig r,long id,UnityEngine.Vector3? position=null)
        {
            var go=UnityEngine.GameObject.CreatePrimitive(UnityEngine.PrimitiveType.Cube);go.name="Wind body "+id;go.transform.localScale=UnityEngine.Vector3.one*0.2f;
            var entity=Entity(r,go,new EntityId(id));var body=go.AddComponent<UnityEngine.Rigidbody>();
            Assert.That(r.Loop.World.Items.TryGetMass(entity.EntityId,out var mass),Is.True);body.mass=(float)mass.Kilograms;
            body.useGravity=false;body.linearDamping=0;body.angularDamping=0;var item=go.AddComponent<ItemView>();
            if(r.Loop.World.Items.TryGetSpatial(entity.EntityId,out var state))
            {
                body.position=Vector(state.Pose.Position);body.linearVelocity=Vector(state.Pose.Velocity);
                var reporter=go.AddComponent<ItemSpatialReporter>();reporter.enabled=false;reporter.Initialize(r.Loop.ItemSpatial,r.Registry);
            }
            if(position.HasValue)body.position=position.Value;UnityEngine.Physics.SyncTransforms();return item;
        }
        private static CommandReceipt Execute(Rig r,CommandSubmission c)
        {Assert.That(c.IsAccepted,Is.True,c.ToString());r.Loop.Simulation.Tick(0);Assert.That(r.Loop.Simulation.TryGetReceipt(c.Id,out var receipt),Is.True);return receipt;}
        private static void Activate(Rig r,WorldPosition? origin=null,WorldPosition? direction=null)
        {
            var at=origin??new WorldPosition(0,2,0);var feet=new WorldPosition(at.X,at.Y-1.6f,at.Z);
            Assert.That(Execute(r,r.Loop.Aerokinesis.Activate(r.Actor.Binding,feet,at,direction??new WorldPosition(0,0,1),r.Registry)).IsCompleted,Is.True);
        }
        private static UnityEngine.Vector3 Vector(WorldPosition p)=>new UnityEngine.Vector3(p.X,p.Y,p.Z);
        [UnityTearDown] public IEnumerator TearDown()
        {
            foreach(var r in _rigs){r.Session.Dispose();yield return UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(r.Scene);}
            _rigs.Clear();if(_folder!=null&&Directory.Exists(_folder))Directory.Delete(_folder,true);
        }
        [UnityTest] public IEnumerator UNITY_T034_WindImpulse_RespectsMassOcclusionPlacementAndOneApplicationPerBody()
        {
            var r=Create();var paper=Body(r,107,new UnityEngine.Vector3(0,2,2));paper.gameObject.AddComponent<UnityEngine.SphereCollider>().radius=0.45f;
            var fan=Body(r,108,new UnityEngine.Vector3(1,2,3));
            var behind=Body(r,102,new UnityEngine.Vector3(0,2,-2));var outside=Body(r,103,new UnityEngine.Vector3(0,2,6.2f));
            var held=Body(r,109,new UnityEngine.Vector3(0.8f,2,2));held.ShowHeld(r.Actor.transform);
            var immovable=Body(r,106,new UnityEngine.Vector3(1,2,2));immovable.GetComponent<UnityEngine.Rigidbody>().isKinematic=true;
            var hidden=Body(r,101,new UnityEngine.Vector3(-1,2,3));
            var wall=UnityEngine.GameObject.CreatePrimitive(UnityEngine.PrimitiveType.Cube);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(wall,r.Scene);wall.transform.position=new UnityEngine.Vector3(-0.5f,2,1.5f);wall.transform.localScale=new UnityEngine.Vector3(0.3f,2,0.2f);
            UnityEngine.Physics.SyncTransforms();Activate(r);var burst=r.Loop.Aerokinesis.Pending;r.Applier.Step();
            var paperVelocity=paper.GetComponent<UnityEngine.Rigidbody>().linearVelocity;var fanVelocity=fan.GetComponent<UnityEngine.Rigidbody>().linearVelocity;
            Assert.That(paperVelocity.z,Is.EqualTo(6).Within(0.0001));
            var expected=AerokinesisAbility.VelocityChange(burst,new WorldPosition(1,2,3),3);
            Assert.That(fanVelocity.z,Is.EqualTo(expected.Z).Within(0.0001));
            foreach(var item in new[]{behind,outside,held,hidden})Assert.That(item.GetComponent<UnityEngine.Rigidbody>().linearVelocity,Is.EqualTo(UnityEngine.Vector3.zero),item.name);
            r.Applier.Step();Assert.That(paper.GetComponent<UnityEngine.Rigidbody>().linearVelocity,Is.EqualTo(paperVelocity));
            r.Loop.Aerokinesis.PrepareSave();r.Applier.Step();Assert.That(paper.GetComponent<UnityEngine.Rigidbody>().linearVelocity,Is.EqualTo(paperVelocity));
            Assert.That(r.Loop.Aerokinesis.Latest.Targets.Select(t=>t.Item.Value),Is.EquivalentTo(new[]{107L,108L}));
            Assert.That(r.Loop.World.Causality.TryGetByOccurrence(AerokinesisService.TraceKey(burst.Id),out _),Is.True);
            r.Physics.Simulate(0.02f);Assert.That(paper.GetComponent<UnityEngine.Rigidbody>().position.z,Is.GreaterThan(2));yield return null;
        }
        [UnityTest] public IEnumerator PausedNotebookState_DefersThePhysicalImpulseUntilResume()
        {
            var r=Create();var paper=Body(r,107,new UnityEngine.Vector3(0,2,2));Activate(r);r.Pause.IsPaused=true;
            r.Applier.Step();Assert.That(paper.GetComponent<UnityEngine.Rigidbody>().linearVelocity,Is.EqualTo(UnityEngine.Vector3.zero));
            Assert.That(r.Loop.Aerokinesis.Pending,Is.Not.Null);r.Pause.IsPaused=false;r.Applier.Step();r.Loop.Aerokinesis.PrepareSave();
            Assert.That(paper.GetComponent<UnityEngine.Rigidbody>().linearVelocity.z,Is.GreaterThan(0));yield return null;
        }
        [UnityTest] public IEnumerator LocalPhysicsScenes_AreIsolatedWhenBodiesShareTheSameCoordinates()
        {
            var first=Create();var a=Body(first,107,new UnityEngine.Vector3(0,2,2));
            var second=Create();var b=Body(second,107,new UnityEngine.Vector3(0,2,2));Activate(first);first.Applier.Step();first.Loop.Aerokinesis.PrepareSave();
            Assert.That(a.GetComponent<UnityEngine.Rigidbody>().linearVelocity.z,Is.GreaterThan(0));
            Assert.That(b.GetComponent<UnityEngine.Rigidbody>().linearVelocity,Is.EqualTo(UnityEngine.Vector3.zero));yield return null;
        }
        [UnityTest] public IEnumerator BindingLostAfterForce_InterruptsTheReportWithoutPushingTheReplacementBody()
        {
            var r=Create();var first=Body(r,107,new UnityEngine.Vector3(0,2,2));Activate(r);r.Applier.Step();
            Assert.That(first.GetComponent<UnityEngine.Rigidbody>().linearVelocity.z,Is.GreaterThan(0));r.Registry.Unbind(first.Entity.Binding);
            UnityEngine.Object.DestroyImmediate(first.gameObject);var second=Body(r,107,new UnityEngine.Vector3(0,2,2));
            r.Loop.Simulation.Tick(0);r.Applier.Step();r.Loop.Aerokinesis.PrepareSave();
            Assert.That(r.Loop.Aerokinesis.Latest.Status,Is.EqualTo(WindBurstStatus.Interrupted));
            Assert.That(second.GetComponent<UnityEngine.Rigidbody>().linearVelocity,Is.EqualTo(UnityEngine.Vector3.zero));
            Assert.That(r.Applier.AppliedBurstCount,Is.EqualTo(1));yield return null;
        }
        [UnityTest] public IEnumerator FileSaveAfterForce_PreservesImmediateVelocityAndNeverReplaysTheImpulse()
        {
            var r=Create();var item=Body(r,107,new UnityEngine.Vector3(0,2,2));Activate(r);r.Applier.Step();
            _folder=Path.Combine(Path.GetTempPath(),"PastFutureWindApplied",Guid.NewGuid().ToString("N"));
            var store=SessionSaveStoreFactory.Create(_folder,r.Session.Id);var saves=new SessionSaveService(store,_codec);
            Assert.That(saves.Save(r.Session,SaveReasons.Manual).Outcome,Is.EqualTo(SaveOutcome.NotAtSafePoint));
            r.Loop.Aerokinesis.PrepareSave();var velocity=item.GetComponent<UnityEngine.Rigidbody>().linearVelocity;
            Assert.That(velocity.z,Is.EqualTo(6).Within(0.0001));
            Assert.That(saves.Save(r.Session,SaveReasons.Manual).IsSaved,Is.True);
            var load=SessionSaveService.Load(store,r.Session.Definition,_codec);Assert.That(load.Succeeded,Is.True,load.ToString());
            var restored=Create(load.Session);var body=Body(restored,107);restored.Applier.Step();
            Assert.That(body.GetComponent<UnityEngine.Rigidbody>().linearVelocity,Is.EqualTo(velocity));
            Assert.That(restored.Applier.AppliedBurstCount,Is.Zero);Assert.That(restored.Loop.Aerokinesis.Pending,Is.Null);yield return null;
        }
        [UnityTest] public IEnumerator FileSaveBeforePhysics_RestoresThePendingImpulseAndAppliesItOnce()
        {
            var r=Create();Body(r,107,new UnityEngine.Vector3(0,2,2));Activate(r);
            _folder=Path.Combine(Path.GetTempPath(),"PastFutureWindPending",Guid.NewGuid().ToString("N"));
            var store=SessionSaveStoreFactory.Create(_folder,r.Session.Id);var saves=new SessionSaveService(store,_codec);
            Assert.That(saves.Save(r.Session,SaveReasons.Manual).IsSaved,Is.True);
            var load=SessionSaveService.Load(store,r.Session.Definition,_codec);Assert.That(load.Succeeded,Is.True,load.ToString());
            var restored=Create(load.Session);var item=Body(restored,107);restored.Applier.Step();restored.Loop.Aerokinesis.PrepareSave();
            var velocity=item.GetComponent<UnityEngine.Rigidbody>().linearVelocity;restored.Applier.Step();
            Assert.That(velocity.z,Is.EqualTo(6).Within(0.0001));Assert.That(item.GetComponent<UnityEngine.Rigidbody>().linearVelocity,Is.EqualTo(velocity));yield return null;
        }
        private static SessionDefinition FallDefinition(bool visible)
        {
            var original=FallingPotTestContent.CreateSession().Loop;
            return new SessionDefinition(new ContentVersion("PastFuture.Test.WindFall",visible?1:2),
                new LoopDefinition("Loop.Test.WindFall",original.Protagonist,AbilitySelectionPolicy.PreselectedTestOnly,
                    new[]{new AbilityDefinition(AerokinesisAbility.Id,new EntityId(900108),"Test Fan","Wind")},null,
                    original.InitialActors,original.Npcs,original.FallingHazards,perception:new PerceptionProfile(15,1.6f,1,
                        visible?Array.Empty<OccluderBox>():new[]{new OccluderBox(new WorldPosition(1,-1,-2),new WorldPosition(2,10,2))},5)));
        }
        private static FallingHazardAdapter Hazard(Rig r)
        {
            var item=Body(r,FallingPotTestContent.Pot.Value,new UnityEngine.Vector3(0,5,0));
            var hazard=item.gameObject.AddComponent<FallingHazardAdapter>();hazard.enabled=false;hazard.Initialize(r.Loop.FallingHazards,r.Registry);return hazard;
        }
        private static NpcBodyAdapter[] Npcs(Rig r)
        {
            var result=new List<NpcBodyAdapter>();
            foreach(var id in r.Loop.Definition.InitialActors)
            {
                var go=new UnityEngine.GameObject("Wind fall NPC");Entity(r,go,id);
                var collider=go.AddComponent<UnityEngine.CapsuleCollider>();collider.height=2;collider.radius=0.35f;collider.center=new UnityEngine.Vector3(0,1,0);
                go.AddComponent<UnityEngine.Rigidbody>();var adapter=go.AddComponent<NpcBodyAdapter>();adapter.enabled=false;adapter.Initialize(r.Loop);result.Add(adapter);
            }
            return result.ToArray();
        }
        [UnityTest] public IEnumerator ActualWindDeflectsAFallingPot_AndOnlyActualWitnessesGainRescueTrust()
        {
            foreach(var visible in new[]{true,false})
            {
                var r=Create(definition:FallDefinition(visible));var hazard=Hazard(r);var body=hazard.GetComponent<UnityEngine.Rigidbody>();var npcs=Npcs(r);
                var floor=UnityEngine.GameObject.CreatePrimitive(UnityEngine.PrimitiveType.Cube);UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(floor,r.Scene);
                floor.transform.position=new UnityEngine.Vector3(0,-0.25f,0);floor.transform.localScale=new UnityEngine.Vector3(30,0.5f,30);
                r.Loop.Simulation.Tick(5);hazard.Step();r.Loop.Simulation.Tick(0);
                var direction=new WorldPosition(2/(float)Math.Sqrt(13),3/(float)Math.Sqrt(13),0);
                Activate(r,new WorldPosition(-2,2,0),direction);r.Applier.Step();r.Loop.Aerokinesis.PrepareSave();
                Assert.That(r.Loop.World.Health.InjuryCount,Is.Zero,"Force approval is not a damage/health decision.");
                for(var i=0;i<260;i++)
                {foreach(var npc in npcs)npc.Step();hazard.Step();UnityEngine.Physics.SyncTransforms();r.Physics.Simulate(0.02f);r.Loop.Simulation.Tick(0.02);}
                Assert.That(body.position.x,Is.GreaterThan(0.55f));Assert.That(r.Loop.World.Health.InjuryCount,Is.Zero);
                Assert.That(r.Loop.World.FallingHazards.GetAll().Single().Status,Is.EqualTo(FallingHazardStatus.Settled));
                var witnesses=r.Loop.World.Perception.Witnesses.Where(w=>r.Loop.World.Perception.TryGetStimulus(w.Stimulus,out var s)&&s.Kind==StimulusKind.AnomalousMotion).ToArray();
                Assert.That(witnesses.Any(w=>w.Witness==FallingPotTestContent.OtherNpc),Is.EqualTo(visible));
                var credited=r.Loop.World.Perception.Credits.Any(c=>c.Witness==FallingPotTestContent.OtherNpc);
                Assert.That(credited,Is.EqualTo(visible));
                Assert.That(WorldSnapshot.Validate(r.Loop.World),Is.Empty);
            }
            yield return null;
        }
    }
}
