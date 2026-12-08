using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using PastFuture.Application.Abilities;
using PastFuture.Application.Content;
using PastFuture.Application.Entities;
using PastFuture.Application.Loops;
using PastFuture.Application.Persistence;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Physics;
using PastFuture.Bootstrap;
using PastFuture.UnityAdapters.Entities;
using PastFuture.UnityAdapters.Items;
using PastFuture.UnityAdapters.Physics;
using UnityEngine.TestTools;

namespace PastFuture.Tests.PlayMode.Physics
{
    // Actual local physics scenes. No global timeScale or physics mode changes, no default Bootstrap/content changes.
    public sealed class FallingPotPlayModeTests
    {
        private sealed class Rig
        {
            public SessionRuntime Session;
            public UnityEngine.SceneManagement.Scene Scene;
            public UnityEngine.PhysicsScene Physics;
            public EntityPresentationRegistry Registry;
            public FallingHazardAdapter Hazard;
            public ItemView Item;
            public UnityEngine.Rigidbody Body;
            public NpcBodyAdapter[] Npcs;
            public TelekinesisService Telekinesis;
        }
        private readonly List<Rig> _rigs=new List<Rig>();
        private string _folder;
        private readonly ScheduledEventPayloadCodecs _codec=ScheduledEventPayloadCodecs.CreateDefault();
        private Rig Create(SessionRuntime session=null)
        {
            var rig=new Rig{Session=session??SessionRuntime.CreateNew(FallingPotTestContent.CreateSession()),Registry=new EntityPresentationRegistry()};
            if(rig.Session.ActiveLoop==null)rig.Session.StartFirstLoop();
            rig.Session.ActiveLoop.Simulation.SetTimeScale(1);
            rig.Scene=UnityEngine.SceneManagement.SceneManager.CreateScene("PotPhysics-"+Guid.NewGuid().ToString("N"),
                new UnityEngine.SceneManagement.CreateSceneParameters(UnityEngine.SceneManagement.LocalPhysicsMode.Physics3D));
            rig.Physics=UnityEngine.PhysicsSceneExtensions.GetPhysicsScene(rig.Scene);_rigs.Add(rig);
            var floor=UnityEngine.GameObject.CreatePrimitive(UnityEngine.PrimitiveType.Cube);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(floor,rig.Scene);
            floor.transform.position=new UnityEngine.Vector3(0,-0.25f,0);floor.transform.localScale=new UnityEngine.Vector3(20,0.5f,20);
            rig.Npcs=new[]{CreateNpc(rig,FallingPotTestContent.Npc),CreateNpc(rig,FallingPotTestContent.OtherNpc)};
            var pot=UnityEngine.GameObject.CreatePrimitive(UnityEngine.PrimitiveType.Cube);
            pot.name="Fixture Pot";UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(pot,rig.Scene);
            pot.transform.localScale=UnityEngine.Vector3.one*0.4f;
            var entity=Bind(rig,pot,FallingPotTestContent.Pot);
            rig.Body=pot.AddComponent<UnityEngine.Rigidbody>();
            rig.Item=pot.AddComponent<ItemView>();rig.Hazard=pot.AddComponent<FallingHazardAdapter>();
            rig.Hazard.enabled=false;rig.Hazard.Initialize(rig.Session.ActiveLoop.FallingHazards,rig.Registry);
            rig.Telekinesis=new TelekinesisService(rig.Session.ActiveLoop.Simulation,rig.Registry);
            UnityEngine.Physics.SyncTransforms();return rig;
        }
        private static EntityView Bind(Rig rig,UnityEngine.GameObject go,EntityId id)
        {
            var view=go.AddComponent<EntityView>();typeof(EntityView).GetField("entityId",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(view,id.Value);
            Assert.That(view.BindTo(rig.Registry),Is.EqualTo(BindResult.Bound));return view;
        }
        private static NpcBodyAdapter CreateNpc(Rig rig,EntityId id)
        {
            var go=new UnityEngine.GameObject("NPC "+id.Value);UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go,rig.Scene);
            Bind(rig,go,id);var collider=go.AddComponent<UnityEngine.CapsuleCollider>();collider.height=2;collider.radius=0.35f;collider.center=new UnityEngine.Vector3(0,1,0);
            go.AddComponent<UnityEngine.Rigidbody>();var adapter=go.AddComponent<NpcBodyAdapter>();adapter.enabled=false;adapter.Initialize(rig.Session.ActiveLoop);return adapter;
        }
        private static void Step(Rig rig,int count,Action control=null)
        {
            for(var i=0;i<count;i++)
            {
                foreach(var npc in rig.Npcs)npc.Step();
                rig.Hazard.Step();control?.Invoke();UnityEngine.Physics.SyncTransforms();rig.Physics.Simulate(0.02f);
                rig.Session.ActiveLoop.Simulation.Tick(0.02);
            }
        }
        private static void Release(Rig rig)=>rig.Session.ActiveLoop.Simulation.Tick(5);
        private static void AssertInjured(Rig rig)
        {
            var loop=rig.Session.ActiveLoop;
            Assert.That(loop.World.Health.InjuryCount,Is.EqualTo(1));Assert.That(loop.World.Health.IsIncapacitated(FallingPotTestContent.Npc),Is.True);
            Assert.That(loop.World.Health.IsDead(FallingPotTestContent.Npc),Is.False);Assert.That(loop.IsTerminationRequested,Is.False);
            var npc=loop.World.Npcs.GetAll().Single(n=>n.Actor==FallingPotTestContent.Npc);
            Assert.That(npc.Status,Is.EqualTo(NpcRoutineStatus.Interrupted));
            rig.Npcs[0].Step();var p=rig.Npcs[0].transform.position;
            Assert.That(p.x,Is.EqualTo(npc.Origin.X).Within(0.0001));Assert.That(p.y,Is.EqualTo(npc.Origin.Y).Within(0.0001));
        }
        [UnityTearDown] public IEnumerator TearDown()
        {
            foreach(var rig in _rigs)
            {
                rig.Session.Dispose();
                yield return UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(rig.Scene);
            }
            _rigs.Clear();if(_folder!=null&&Directory.Exists(_folder))Directory.Delete(_folder,true);
        }
        [UnityTest] public IEnumerator ActualFall_ContactInjuresAndStopsOnlyTheNpcThatWasHit()
        {
            var rig=Create();Release(rig);Step(rig,130);AssertInjured(rig);
            Assert.That(rig.Session.ActiveLoop.World.Health.IsIncapacitated(FallingPotTestContent.OtherNpc),Is.False);
            Assert.That(rig.Session.ActiveLoop.World.Knowledge.Count,Is.Zero,"Actual contact is not automatically a witness report.");
            yield return null;
        }
        [UnityTest] public IEnumerator PotMovedBeforeRelease_FallsElsewhereWithoutInjuringTheNpc()
        {
            var rig=Create();rig.Body.position=new UnityEngine.Vector3(3,5,0);rig.Hazard.CaptureCheckpoint();rig.Session.ActiveLoop.Simulation.Tick(0);
            Release(rig);Step(rig,150);
            Assert.That(rig.Session.ActiveLoop.World.Health.InjuryCount,Is.Zero);
            Assert.That(rig.Body.position.x,Is.GreaterThan(2));Assert.That(rig.Body.position.y,Is.LessThan(0.3f));
            yield return null;
        }
        [UnityTest] public IEnumerator ActualTelekinesis_DeflectsTheFallAndPreventsContactDamage()
        {
            var rig=Create();Release(rig);
            var begin=rig.Telekinesis.Begin(FallingPotTestContent.Player,rig.Item.Entity.Binding,5);
            rig.Session.ActiveLoop.Simulation.Tick(0);
            Assert.That(rig.Telekinesis.TryGetReceipt(begin.Id,out var receipt)&&receipt.IsCompleted,Is.True);
            Step(rig,80,()=>rig.Item.DriveTowards(new UnityEngine.Vector3(3,5,0)));
            Assert.That(rig.Body.position.x,Is.GreaterThan(2));
            Assert.That(rig.Telekinesis.TryGetActive(FallingPotTestContent.Player,out var activation),Is.True);
            rig.Telekinesis.End(FallingPotTestContent.Player,activation.Id,AbilityActivationEndReason.Released);rig.Session.ActiveLoop.Simulation.Tick(0);
            Step(rig,160);Assert.That(rig.Session.ActiveLoop.World.Health.InjuryCount,Is.Zero);
            Assert.That(rig.Body.position.y,Is.LessThan(0.3f));yield return null;
        }
        [UnityTest] public IEnumerator FileSaveLoad_DuringActualFall_RestoresPoseVelocityAndTheSameInjuryOutcome()
        {
            var original=Create();Release(original);Step(original,12);
            Assert.That(original.Body.linearVelocity.y,Is.LessThan(-1));
            _folder=Path.Combine(Path.GetTempPath(),"PastFuturePotPlay",Guid.NewGuid().ToString("N"));
            var store=SessionSaveStoreFactory.Create(_folder,original.Session.Id);var saves=new SessionSaveService(store,_codec);
            Assert.That(saves.Save(original.Session,SaveReasons.Manual).IsSaved,Is.True);
            var savedPosition=original.Body.position;var savedVelocity=original.Body.linearVelocity;var savedRotation=original.Body.rotation;
            var load=SessionSaveService.Load(store,original.Session.Definition,_codec);Assert.That(load.Succeeded,Is.True,load.Error);
            var loaded=Create(load.Session);
            Assert.That(UnityEngine.Vector3.Distance(loaded.Body.position,savedPosition),Is.LessThan(0.00001));
            Assert.That(UnityEngine.Vector3.Distance(loaded.Body.linearVelocity,savedVelocity),Is.LessThan(0.00001));
            Assert.That(UnityEngine.Quaternion.Angle(loaded.Body.rotation,savedRotation),Is.LessThan(0.001));
            Step(original,130);Step(loaded,130);AssertInjured(original);AssertInjured(loaded);
            var first=original.Session.ActiveLoop.World.Health.GetInjuries().Single();var second=loaded.Session.ActiveLoop.World.Health.GetInjuries().Single();
            Assert.That((second.Hazard,second.Actor,second.Time),(Is.EqualTo((first.Hazard,first.Actor,first.Time))));
            Assert.That(second.ImpactSpeed,Is.EqualTo(first.ImpactSpeed).Within(0.01));yield return null;
        }
        [UnityTest] public IEnumerator FileSaveLoad_WhileTelekinesisIsActive_RestoresControlAndMotionWithoutDroppingThePot()
        {
            var original=Create();
            var begin=original.Telekinesis.Begin(FallingPotTestContent.Player,original.Item.Entity.Binding,5);
            original.Session.ActiveLoop.Simulation.Tick(0);
            Assert.That(original.Telekinesis.TryGetReceipt(begin.Id,out var receipt)&&receipt.IsCompleted,Is.True);
            Step(original,20,()=>original.Item.DriveTowards(new UnityEngine.Vector3(3,6,0)));
            _folder=Path.Combine(Path.GetTempPath(),"PastFuturePotControl",Guid.NewGuid().ToString("N"));
            var store=SessionSaveStoreFactory.Create(_folder,original.Session.Id);var saves=new SessionSaveService(store,_codec);
            Assert.That(saves.Save(original.Session,SaveReasons.Manual).IsSaved,Is.True);
            var load=SessionSaveService.Load(store,original.Session.Definition,_codec);Assert.That(load.Succeeded,Is.True,load.Error);
            var loaded=Create(load.Session);
            Assert.That(loaded.Item.IsUnderTelekinesis,Is.True);Assert.That(loaded.Body.useGravity,Is.False);Assert.That(loaded.Body.isKinematic,Is.False);
            Assert.That(UnityEngine.Vector3.Distance(loaded.Body.position,original.Body.position),Is.LessThan(0.00001));
            Assert.That(UnityEngine.Vector3.Distance(loaded.Body.linearVelocity,original.Body.linearVelocity),Is.LessThan(0.00001));
            Step(original,20,()=>original.Item.DriveTowards(new UnityEngine.Vector3(3,6,0)));
            Step(loaded,20,()=>loaded.Item.DriveTowards(new UnityEngine.Vector3(3,6,0)));
            Assert.That(UnityEngine.Vector3.Distance(loaded.Body.position,original.Body.position),Is.LessThan(0.001));
            Assert.That(loaded.Session.ActiveLoop.World.Health.InjuryCount,Is.Zero);yield return null;
        }
        [UnityTest] public IEnumerator ReboundScene_AfterInjury_RestoresTheBodyWithoutRepeatingDamage()
        {
            var first=Create();Release(first);Step(first,140);AssertInjured(first);
            var data=SessionSnapshots.Capture(first.Session,_codec);
            var loaded=Create(SessionSnapshots.Restore(data,first.Session.Definition,_codec));
            Step(loaded,120);AssertInjured(loaded);
            Assert.That(loaded.Session.ActiveLoop.World.Health.GetInjuries().Single().Observation,
                Is.EqualTo(first.Session.ActiveLoop.World.Health.GetInjuries().Single().Observation));yield return null;
        }
        [UnityTest] public IEnumerator TwentyTimesGameClock_DoesNotMultiplyActualGravityOrFallingSpeed()
        {
            var normal=Create();var fast=Create();Release(normal);Release(fast);fast.Session.ActiveLoop.Simulation.SetTimeScale(20);
            Step(normal,12);Step(fast,12);
            Assert.That(UnityEngine.Vector3.Distance(normal.Body.position,fast.Body.position),Is.LessThan(0.001));
            Assert.That(UnityEngine.Vector3.Distance(normal.Body.linearVelocity,fast.Body.linearVelocity),Is.LessThan(0.001));
            Assert.That(fast.Session.ActiveLoop.Simulation.Now.Milliseconds-normal.Session.ActiveLoop.Simulation.Now.Milliseconds,Is.EqualTo(4000));
            yield return null;
        }
        [UnityTest] public IEnumerator FastFixtureFall_ContinuousCollisionStillReportsNpcContact()
        {
            var rig=Create();Release(rig);rig.Hazard.Step();rig.Session.ActiveLoop.Simulation.Tick(0);
            rig.Body.linearVelocity=new UnityEngine.Vector3(0,-60,0);Step(rig,15);AssertInjured(rig);yield return null;
        }

        // ADR-597: the actual physical outcome feeds the care/appointment chain; game time then runs logically.
        private static void RunLogically(Rig rig,long until)
        {
            var simulation=rig.Session.ActiveLoop.Simulation;
            while(simulation.Now.Milliseconds<until){simulation.Tick(Math.Min(30,(until-simulation.Now.Milliseconds)/1000.0));foreach(var npc in rig.Npcs)npc.Step();}
        }
        [UnityTest] public IEnumerator ActualFall_InjuryDelaysCare_AndTheAppointmentIsMissedWithoutHandoff()
        {
            var rig=Create(SessionRuntime.CreateNew(CausalChainTestContent.CreateSession()));Release(rig);Step(rig,150);AssertInjured(rig);
            RunLogically(rig,300000);
            var world=rig.Session.ActiveLoop.World;
            Assert.That(world.Care.GetCases().Single().Status,Is.EqualTo(PastFuture.Domain.Medical.CareStatus.Completed));
            Assert.That(world.Appointments.TryGet(CausalChainTestContent.AppointmentId,out var meeting),Is.True);
            Assert.That(meeting.Status,Is.EqualTo(PastFuture.Domain.Appointments.AppointmentStatus.Missed));
            Assert.That(meeting.MessageId,Is.Zero);
            var p=rig.Npcs[0].GetComponent<UnityEngine.Rigidbody>().position;var npc=world.Npcs.GetAll().Single(n=>n.Actor==CausalChainTestContent.Sender);
            Assert.That(p.x,Is.EqualTo(npc.PositionAt(rig.Session.ActiveLoop.Simulation.Now).X).Within(0.0001),"The view follows the logical return route.");
            yield return null;
        }
        [UnityTest] public IEnumerator PotMovedBeforeRelease_SenderKeepsTheRoutine_AndHandsOverAtTheAppointment()
        {
            var rig=Create(SessionRuntime.CreateNew(CausalChainTestContent.CreateSession()));
            rig.Body.position=new UnityEngine.Vector3(3,5,0);rig.Hazard.CaptureCheckpoint();rig.Session.ActiveLoop.Simulation.Tick(0);
            Release(rig);Step(rig,150);Assert.That(rig.Session.ActiveLoop.World.Health.InjuryCount,Is.Zero);
            RunLogically(rig,120000);
            Assert.That(rig.Session.ActiveLoop.World.Appointments.TryGet(CausalChainTestContent.AppointmentId,out var meeting),Is.True);
            Assert.That(meeting.Status,Is.EqualTo(PastFuture.Domain.Appointments.AppointmentStatus.Held));
            Assert.That(meeting.ReadClaimId,Is.GreaterThan(0));
            Assert.That(rig.Session.ActiveLoop.World.Care.GetCases(),Is.Empty);
            yield return null;
        }
    }
}
