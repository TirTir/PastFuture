using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using PastFuture.Application.Abilities;
using PastFuture.Application.Content;
using PastFuture.Application.Streaming;
using PastFuture.Bootstrap;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Presentation.Player;
using PastFuture.UnityAdapters.Entities;
using PastFuture.UnityAdapters.Items;
using UnityEngine.TestTools;
using UnityEngine.SceneManagement;

namespace PastFuture.Tests.PlayMode.Scenes
{
    public sealed class StreamingPlayModeTests : UnityEngine.InputSystem.InputTestFixture
    {
        private DevelopmentStartup _override;
        private UnityEngine.InputSystem.Keyboard _keyboard;
        private CompositionRoot _root;private GameBootstrapper _bootstrap;
        private SliceStreamingHost _manualHost;private string _folder;
        private FirstPersonPlayerRig Rig=>UnityEngine.Object.FindFirstObjectByType<FirstPersonPlayerRig>();
        private SliceStreamingHost Host=>_bootstrap!=null?_bootstrap.Streaming:_manualHost;
        private static readonly EntityId Book=new EntityId(104);
        [SetUp]public void SetUpStreaming()
        {_manualHost=null;_bootstrap=null;_root=null;_folder=null;_override=GameBootstrapper.BootstrapSceneStartupOverride;GameBootstrapper.BootstrapSceneStartupOverride=null;_keyboard=UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();}
        [UnityTearDown]public IEnumerator Cleanup()
        {
            GameBootstrapper.BootstrapSceneStartupOverride=_override;
            if(_manualHost!=null){_manualHost.Close();yield return Wait(()=>_manualHost.PollClose(),10,false);_root.Dispose();}
            foreach(var b in UnityEngine.Object.FindObjectsByType<GameBootstrapper>(UnityEngine.FindObjectsSortMode.None))UnityEngine.Object.Destroy(b.gameObject);
            yield return null;
            yield return Wait(()=>UnityEngine.Object.FindObjectsByType<StreamingCleanup>(UnityEngine.FindObjectsSortMode.None).Length==0,10,false);
            var empty=SceneManager.GetSceneByName("StreamingTestsEmpty");if(!empty.isLoaded)empty=SceneManager.CreateScene("StreamingTestsEmpty");SceneManager.SetActiveScene(empty);
            for(var i=SceneManager.sceneCount-1;i>=0;i--){var s=SceneManager.GetSceneAt(i);if(s!=empty&&s.isLoaded)yield return SceneManager.UnloadSceneAsync(s);}
            if(_folder!=null&&Directory.Exists(_folder))Directory.Delete(_folder,true);
        }
        private IEnumerator Wait(Func<bool> done,float seconds=10,bool pump=true)
        {
            var until=UnityEngine.Time.realtimeSinceStartup+seconds;
            while(!done()&&UnityEngine.Time.realtimeSinceStartup<until)
            {if(pump&&_manualHost!=null){_root.Simulation.Tick(UnityEngine.Time.unscaledDeltaTime);_manualHost.Step();}yield return null;}
            Assert.That(done(),Is.True,"Timed out waiting for streaming state. "+Host?.Error+" player="+(Rig!=null?Rig.transform.position.ToString():"inactive")
                +" room="+Host?.Policy?.Get(SliceRegions.Room).Status+" book="+(_root!=null&&_root.World.Items.TryGetSpatial(Book,out var b)?b.Pose.Position.ToString():"none"));
        }
        private IEnumerator Open()
        {
            yield return SceneManager.LoadSceneAsync("Bootstrap",LoadSceneMode.Single);
            _bootstrap=UnityEngine.Object.FindFirstObjectByType<GameBootstrapper>();_root=_bootstrap.Root;
            yield return Wait(()=>Host.Ready&&Rig!=null);
        }
        private IEnumerator Choose()
        {
            _root.Loop.Abilities.Select(_root.Loop.Protagonist,new EntityId(109));
            yield return Wait(()=>_root.Loop.Lifecycle==LoopLifecycleState.Running);
            yield return new UnityEngine.WaitForSeconds(2);
        }
        private void Face(float yaw)
        {var p=Rig.transform.position;Rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(p.x,p.y,p.z),yaw));}
        private void Place(float x,float z,float yaw=0)
        {Rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(x,0.05f,z),yaw));}
        private ItemView View(EntityId id)
        {Assert.That(_root.EntityPresentations.TryGetPresentation(id,out var p),Is.True,"Missing view "+id);return ((EntityView)p).GetComponent<ItemView>();}
        private ItemSpatialState State(EntityId id)
        {Assert.That(_root.World.Items.TryGetSpatial(id,out var state),Is.True);return state;}
        private IEnumerator WalkOut(float target=-24)
        {
            Place(0.5f,-0.8f,180);Press(_keyboard.wKey);
            yield return Wait(()=>Rig.transform.position.z<target,15);Release(_keyboard.wKey);yield return null;
        }
        [UnityTest]public IEnumerator UNITY_T017_WalkingBetweenRegions_LoadsAndUnloadsWithoutReplacingThePlayerOrLoop()
        {
            yield return Open();var rig=Rig;var session=_root.Session;var loop=_root.Loop;
            Place(0.5f,-0.8f,180);Press(_keyboard.wKey);yield return new UnityEngine.WaitForSeconds(0.7f);Release(_keyboard.wKey);
            Assert.That(Rig.transform.position.z,Is.GreaterThan(-2.1f),"Choice gate must block exit.");Assert.That(_root.Simulation.Now,Is.EqualTo(GameTime.Start));
            yield return Choose();var old=View(Book).Entity.Binding;yield return WalkOut();
            yield return Wait(()=>Host.Policy.Get(SliceRegions.Room).Status==RegionStatus.Unloaded);
            Assert.That(SceneManager.GetSceneByName("StartRoom").isLoaded,Is.False);
            Assert.That(_root.Session,Is.SameAs(session));Assert.That(_root.Loop,Is.SameAs(loop));Assert.That(Rig,Is.SameAs(rig));
            Assert.That(_root.EntityPresentations.IsCurrent(old),Is.False);Assert.That(_root.World.Entities.Count,Is.EqualTo(66),"ADR-654: four records. ADR-653: four records. ADR-652: five records. ADR-651: two records. ADR-650: two records. ADR-649: one person and a car. ADR-648: one person. ADR-647: two people. ADR-646: two people. ADR-645: two people. ADR-644: three shops and their keepers. ADR-643: the four people of 02 and 01. ADR-642: the phone and the travel notebook. ADR-605/606/629/632/634: plus the test-mystery, test-shop, test-device, test-shed, test-police and test-bus fixtures.");
            Face(0);Press(_keyboard.wKey);yield return Wait(()=>Rig.transform.position.z> -1.6f,15);Release(_keyboard.wKey);
            Assert.That(Host.Policy.Get(SliceRegions.Room).Status,Is.EqualTo(RegionStatus.Active));Assert.That(View(Book).Entity.Binding,Is.Not.EqualTo(old));
            Assert.That(UnityEngine.Object.FindObjectsByType<FirstPersonPlayerRig>(UnityEngine.FindObjectsSortMode.None).Length,Is.EqualTo(1));
            Assert.That(_root.PhysicalEffectApplier.AppliedCount,Is.EqualTo(1));
        }
        [UnityTest]public IEnumerator UNITY_T018_CarriedBookStaysUniqueWhenItsOriginUnloads_AndDroppingItOutsideDoesNotRespawnItAtHome()
        {
            yield return Open();yield return Choose();
            Place(0.65f,0.7f);yield return null;
            var eye=Rig.GetComponentInChildren<UnityEngine.Camera>().transform.position;var point=View(Book).transform.position;
            var pitch=UnityEngine.Mathf.Atan2(eye.y-point.y,point.z-eye.z)*UnityEngine.Mathf.Rad2Deg;
            Rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(0.65f,0.05f,0.7f),0,pitch));
            PressAndRelease(_keyboard.eKey);yield return Wait(()=>View(Book).IsShownHeld);
            var book=View(Book);yield return WalkOut();yield return Wait(()=>Host.Policy.Get(SliceRegions.Room).Status==RegionStatus.Unloaded);
            Assert.That(View(Book),Is.SameAs(book));Assert.That(_root.World.Items.GetHeldItems(_root.Loop.Protagonist).Count,Is.EqualTo(1));
            var session=_root.Session;var rig=Rig;
            PressAndRelease(_keyboard.f5Key);yield return Wait(()=>_root.LastSave!=null&&_root.LastSave.IsSaved);
            PressAndRelease(_keyboard.f8Key);yield return Wait(()=>_root.Session!=session&&Host.Ready&&Rig!=null&&Rig!=rig);
            book=View(Book);Assert.That(book.IsShownHeld,Is.True);Assert.That(_root.EntityPresentations.Count,Is.EqualTo(17),"Player, book and the lane's note, log, memo, record card, resident, investigator, product, keeper, passerby, four devices, the shed keeper and the test officer, who live in the lane (ADR-630, ADR-632).");
            PressAndRelease(_keyboard.eKey);yield return Wait(()=>!book.IsShownHeld&&State(Book).Pose.Sleeping);
            var outside=State(Book).Pose.Position;Assert.That(outside.Z,Is.LessThan(-20));
            Face(0);Press(_keyboard.wKey);yield return Wait(()=>Rig.transform.position.z> -1.6f,15);Release(_keyboard.wKey);
            var count=0;foreach(var item in UnityEngine.Object.FindObjectsByType<ItemView>(UnityEngine.FindObjectsSortMode.None))if(item.Entity.EntityId==Book)count++;
            Assert.That(count,Is.EqualTo(1));Assert.That(State(Book).Pose.Position,Is.EqualTo(outside));
            Assert.That(View(Book).transform.position.z,Is.LessThan(-20));Assert.That(_root.PhysicalEffectApplier.AppliedCount,Is.Zero,"The saved lift is not executed after F8.");
            Assert.That(_root.World.PhysicalEffects.TryGetByOccurrence(TelekinesisAbility.InitialEffectOccurrence,out var lift)
                &&lift.Status==PastFuture.Domain.Physics.PhysicalEffectStatus.Applied,Is.True);
        }
        [UnityTest]public IEnumerator OutsideF5F8_RestoresTheWorldBeforeRegions_AndPreservesItemRotationAndVelocities()
        {
            yield return Open();yield return Choose();
            // A real moving body in the loaded lane; the save provider must read its current physics state.
            var book=View(Book);book.transform.SetPositionAndRotation(new UnityEngine.Vector3(0,1,-24),UnityEngine.Quaternion.Euler(15,70,20));
            var body=book.GetComponent<UnityEngine.Rigidbody>();body.position=book.transform.position;body.rotation=book.transform.rotation;
            body.linearVelocity=new UnityEngine.Vector3(0.3f,1,0.4f);body.angularVelocity=new UnityEngine.Vector3(0.5f,1,0.2f);
            Place(0.5f,-24,20);PressAndRelease(_keyboard.f5Key);yield return Wait(()=>_root.LastSave!=null&&_root.LastSave.IsSaved);
            var saved=State(Book).Pose;var player=_root.World.PlayerPose.Current.Pose;var session=_root.Session;var oldRig=Rig;
            Place(0.5f,-12,180);PressAndRelease(_keyboard.f8Key);yield return Wait(()=>_root.Session!=session);
            Assert.That(State(Book).Pose,Is.EqualTo(saved),"World restores before any presentation provider runs.");
            Assert.That(_root.World.PlayerPose.Current.Pose,Is.EqualTo(player));
            yield return Wait(()=>Host.Ready&&Rig!=null&&Rig!=oldRig);
            var restored=View(Book).GetComponent<UnityEngine.Rigidbody>();
            Assert.That(UnityEngine.Vector3.Distance(restored.position,new UnityEngine.Vector3(saved.Position.X,saved.Position.Y,saved.Position.Z)),Is.LessThan(0.2f));
            Assert.That(restored.angularVelocity.magnitude,Is.EqualTo(new UnityEngine.Vector3(saved.AngularVelocity.X,saved.AngularVelocity.Y,saved.AngularVelocity.Z).magnitude).Within(0.2f));
            Assert.That(SceneManager.GetActiveScene().name,Is.EqualTo("ResidentialLane"));Assert.That(_root.World.Abilities.Selected,Is.EqualTo(TelekinesisAbility.Id));
            Assert.That(_root.PhysicalEffectApplier.AppliedCount,Is.Zero,"A saved lift must not run again.");
        }
        [UnityTest]public IEnumerator DeathInTheLane_RebuildsTheStartRoomAndInitialItemsForTheNextLoop()
        {
            yield return Open();yield return Choose();yield return WalkOut();var old=_root.Loop;var rig=Rig;
            PressAndRelease(_keyboard.f9Key);yield return Wait(()=>_root.Loop!=old&&Host.Ready&&Rig!=null&&Rig!=rig);
            Assert.That(SceneManager.GetActiveScene().name,Is.EqualTo("StartRoom"));Assert.That(_root.Loop.Id,Is.EqualTo(new LoopId(2)));
            Assert.That(_root.Loop.Lifecycle,Is.EqualTo(LoopLifecycleState.AwaitingAbilitySelection));
            Assert.That(UnityEngine.Vector3.Distance(Rig.transform.position,new UnityEngine.Vector3(0,0.05f,-0.6f)),Is.LessThan(0.15f));
            Assert.That(State(Book).Pose.Position.Z,Is.GreaterThan(0));Assert.That(_root.World.Items.GetHeldItems(_root.Loop.Protagonist),Is.Empty);
        }
        [UnityTest]public IEnumerator ActiveTelekinesis_CarriesItsPhysicalRegionAndControlAcrossAnOutsideSaveLoad()
        {
            yield return Open();yield return Choose();Place(0.5f,-0.8f,180);yield return null;
            var book=View(Book);var body=book.GetComponent<UnityEngine.Rigidbody>();body.position=new UnityEngine.Vector3(0.5f,1.5f,-4.2f);body.linearVelocity=UnityEngine.Vector3.zero;
            _root.Loop.PlayerPoses.PrepareSave();
            var command=_root.Telekinesis.Begin(_root.Loop.Protagonist,book.Entity.Binding,3.4f,_root.World.PlayerPose.Current.Pose.Position);
            _root.Simulation.Tick(0);Assert.That(_root.Telekinesis.TryGetReceipt(command.Id,out var receipt)&&receipt.IsCompleted,Is.True);
            yield return Wait(()=>Rig.GetComponent<PlayerTelekinesis>().Controlled==book);
            Press(_keyboard.wKey);yield return Wait(()=>Rig.transform.position.z < -24,15);Release(_keyboard.wKey);
            Assert.That(book.IsUnderTelekinesis,Is.True);Assert.That(_root.Telekinesis.TryGetActive(_root.Loop.Protagonist,out var active),Is.True);
            Assert.That(Host.Policy.Get(SliceRegions.Lane).Status,Is.EqualTo(RegionStatus.Active));
            var session=_root.Session;var rig=Rig;PressAndRelease(_keyboard.f5Key);yield return Wait(()=>_root.LastSave!=null&&_root.LastSave.IsSaved);
            PressAndRelease(_keyboard.f8Key);yield return Wait(()=>_root.Session!=session&&Host.Ready&&Rig!=null&&Rig!=rig);
            Assert.That(_root.Telekinesis.TryGetActive(_root.Loop.Protagonist,out var restored)&&restored.Id==active.Id,Is.True);
            Assert.That(Rig.GetComponent<PlayerTelekinesis>().Controlled,Is.SameAs(View(Book)));Assert.That(View(Book).IsUnderTelekinesis,Is.True);
            Assert.That(State(Book).Pose.Sleeping,Is.False);Assert.That(_root.PhysicalEffectApplier.AppliedCount,Is.Zero);
        }

        private sealed class FaultBackend:IRegionSceneBackend
        {
            public readonly UnityRegionSceneBackend Inner=new UnityRegionSceneBackend();
            public bool FailRoom,GateRoom,Closed;public int RoomAttempts;
            private sealed class Result:IRegionSceneOperation
            {public bool IsDone=>true;public string Error=>"Injected local scene failure";}
            private sealed class Gate:IRegionSceneOperation
            {private readonly IRegionSceneOperation _op;private readonly FaultBackend _owner;public Gate(IRegionSceneOperation op,FaultBackend owner){_op=op;_owner=owner;}public bool IsDone=>!_owner.GateRoom&&_op.IsDone;public string Error=>_op.Error;}
            public IRegionSceneOperation Load(string scene)
            {
                if(scene=="StartRoom")
                {RoomAttempts++;if(FailRoom){FailRoom=false;return new Result();}var op=Inner.Load(scene);return GateRoom?new Gate(op,this):op;}
                return Inner.Load(scene);
            }
            public IRegionSceneOperation Unload(string scene)=>Inner.Unload(scene);
            public bool Activate(string scene)=>!Closed&&Inner.Activate(scene);
            public void Close(){Closed=true;Inner.Close();}
            public bool PollClose()=>Inner.PollClose();
        }
        private void Manual(Func<IRegionSceneBackend> backend)
        {
            _root=new CompositionRoot(DevelopmentContent.StartupFor("StartRoom"));
            _folder=Path.Combine(Path.GetTempPath(),"PastFutureStreaming",Guid.NewGuid().ToString("N"));_root.UseSaveDirectory(_folder);_root.StartSceneBindings();
            _manualHost=new SliceStreamingHost(_root,backend);
        }
        [UnityTest]public IEnumerator UNITY_T022_RequiredRegionFailure_KeepsThePlayerInactiveUntilExplicitRetrySucceeds()
        {
            var backend=new FaultBackend{FailRoom=true};Manual(()=>backend);
            yield return Wait(()=>Host.Error!=null);
            Assert.That(Host.Ready,Is.False);Assert.That(Rig,Is.Null);Assert.That(_root.Simulation.Now,Is.EqualTo(GameTime.Start));
            for(var i=0;i<20;i++){_manualHost.Step();yield return null;}
            Assert.That(backend.RoomAttempts,Is.EqualTo(1),"No automatic retry loop.");
            Host.Retry();yield return Wait(()=>Host.Ready&&Rig!=null);
            Assert.That(backend.RoomAttempts,Is.EqualTo(2));Assert.That(_root.Loop.Lifecycle,Is.EqualTo(LoopLifecycleState.AwaitingAbilitySelection));
        }
        [UnityTest]public IEnumerator UNITY_T023_LoadWhileOldRegionIsPending_ReclaimsItsLeaseAndNeverActivatesTheOldRig()
        {
            var backends=new List<FaultBackend>();
            Manual(()=>{var b=new FaultBackend{GateRoom=backends.Count==0};backends.Add(b);return b;});
            _root.RequestSave();Assert.That(_root.ProcessSaveRequest().IsSaved,Is.True);
            yield return Wait(()=>backends.Count>0&&backends[0].RoomAttempts==1);var loop=_root.Loop;
            _root.RequestLoad();Assert.That(_root.ProcessLoadRequest(),Is.True);Host.Rebuild();
            yield return Wait(()=>Host.Ready&&Rig!=null);
            Assert.That(backends[0].Closed,Is.True);Assert.That(_root.Loop.ExecutionGeneration,Is.EqualTo(loop.ExecutionGeneration+1));
            yield return Wait(()=>Host.Policy.Get(SliceRegions.WestRoad).Status==RegionStatus.Active);
            Assert.That(_root.EntityPresentations.Count,Is.EqualTo(33),"ADR-647: one more lives on the residential road. ADR-643: four people live on the residential road, which loads with the lane. ADR-642: the phone and the travel notebook are in the room. ADR-630/632: the shed keeper and the test officer live in the lane.");
            Assert.That(UnityEngine.Object.FindObjectsByType<FirstPersonPlayerRig>(UnityEngine.FindObjectsSortMode.None).Length,Is.EqualTo(1));
        }
        [UnityTest]public IEnumerator UNITY_T026_Reduced_ThreeRegionRoundTrips_KeepOneRigAndNoDuplicateSceneOrItemBindings()
        {
            yield return Open();yield return Choose();
            for(var i=0;i<3;i++)
            {
                Place(0,-30);yield return Wait(()=>Host.Policy.Get(SliceRegions.Room).Status==RegionStatus.Unloaded&&Host.Policy.Get(SliceRegions.WestRoad).Status==RegionStatus.Unloaded);
                Assert.That(_root.EntityPresentations.Count,Is.EqualTo(17),"Player and the lane's note, log, memo, record card, resident, investigator, product, keeper, passerby and four devices; z -30 also preloads the harbor and its shed door (ADR-629); the shed keeper and the test officer live in the lane (ADR-630, ADR-632).");
                Place(0,-0.6f);yield return Wait(()=>Host.Policy.Get(SliceRegions.Room).Status==RegionStatus.Active);
                // The harbor preloaded at z -30 unloads after the room is back (ADR-629 gave it bindings).
                yield return Wait(()=>Host.Policy.Get(SliceRegions.Harbor).Status==RegionStatus.Unloaded&&Host.Policy.Get(SliceRegions.WestRoad).Status==RegionStatus.Active);
                Assert.That(_root.EntityPresentations.Count,Is.EqualTo(33),"ADR-647: one more lives on the residential road. ADR-643: four people on the residential road. ADR-642: the phone and the travel notebook are in the room. ADR-632: the test officer also lives in the lane.");
                Assert.That(UnityEngine.Object.FindObjectsByType<FirstPersonPlayerRig>(UnityEngine.FindObjectsSortMode.None).Length,Is.EqualTo(1));
                var count=0;for(var n=0;n<SceneManager.sceneCount;n++)if(SceneManager.GetSceneAt(n).name=="StartRoom")count++;
                Assert.That(count,Is.EqualTo(1));yield return new UnityEngine.WaitForSeconds(2.1f);
            }
        }
    }
}
