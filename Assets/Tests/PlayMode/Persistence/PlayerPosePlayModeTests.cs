using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using PastFuture.Application.Entities;
using PastFuture.Application.Player;
using PastFuture.Bootstrap;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Presentation.Player;
using PastFuture.UnityAdapters.Entities;
using PastFuture.UnityAdapters.Player;
using UnityEngine.TestTools;

namespace PastFuture.Tests.PlayMode.Persistence
{
    [UnityEngine.DefaultExecutionOrder(200)]
    public sealed class SavedFramePoseProbe:UnityEngine.MonoBehaviour
    {
        public CompositionRoot Root;
        public FirstPersonPlayerRig Rig;
        public PlayerPose Pose;
        private PastFuture.Application.Persistence.SaveAttempt _seen;
        private void LateUpdate()
        {
            if(Root.LastSave!=null&&Root.LastSave.IsSaved&&!ReferenceEquals(Root.LastSave,_seen))
            {_seen=Root.LastSave;Pose=Rig.CaptureWorldPose();}
        }
    }
    // ADR-602. Real controller/input/save path; Handover ID 없음. Runs after Bootstrap fixtures.
    public sealed class PlayerPosePlayModeTests:UnityEngine.InputSystem.InputTestFixture
    {
        private const string Room="Assets/PastFuture/Scenes/Test/M1_TestRoom.unity";
        private UnityEngine.InputSystem.Keyboard _keyboard;
        private UnityEngine.InputSystem.Mouse _mouse;
        private CompositionRoot _root;
        private FirstPersonPlayerRig _rig;
        private PlayerMotor _motor;
        private string _saves,_previousSaves;
        private DevelopmentStartup _previousStartup;
        private PlayerPose _boundPose;
        [SetUp]public void SetUpPoseTest()
        {
            _previousSaves=GameBootstrapper.SavesRootOverride;_previousStartup=GameBootstrapper.BootstrapSceneStartupOverride;
            _saves=Path.Combine(Path.GetTempPath(),"PastFuturePosePlay",Guid.NewGuid().ToString("N"));GameBootstrapper.SavesRootOverride=_saves;
        }
        [UnityTearDown]public IEnumerator CleanUp()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded-=ObserveBoundPose;
            foreach(var b in UnityEngine.Object.FindObjectsByType<GameBootstrapper>(UnityEngine.FindObjectsSortMode.None))UnityEngine.Object.Destroy(b.gameObject);
            yield return null;
            var empty=UnityEngine.SceneManagement.SceneManager.CreateScene("PoseEmpty");UnityEngine.SceneManagement.SceneManager.SetActiveScene(empty);
            for(var i=UnityEngine.SceneManagement.SceneManager.sceneCount-1;i>=0;i--)
            {var scene=UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);if(scene!=empty&&scene.isLoaded)yield return UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(scene);}
            GameBootstrapper.SavesRootOverride=_previousSaves;GameBootstrapper.BootstrapSceneStartupOverride=_previousStartup;
            if(Directory.Exists(_saves))Directory.Delete(_saves,true);
        }
        private void ObserveBoundPose(UnityEngine.SceneManagement.Scene scene,UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            if(scene.name=="PersistentGameplay")
            {
                foreach(var b in UnityEngine.Object.FindObjectsByType<GameBootstrapper>(UnityEngine.FindObjectsSortMode.None))
                    if(b.Streaming!=null)b.Streaming.PlayerReady+=ObserveReadyPose;
            }
            foreach(var rig in UnityEngine.Object.FindObjectsByType<FirstPersonPlayerRig>(UnityEngine.FindObjectsSortMode.None))
                if(rig.gameObject.scene==scene)_boundPose=rig.CaptureWorldPose();
        }
        private void ObserveReadyPose(FirstPersonPlayerRig rig)=>_boundPose=rig.CaptureWorldPose();
        private static FirstPersonPlayerRig FindRig()
        {var rigs=UnityEngine.Object.FindObjectsByType<FirstPersonPlayerRig>(UnityEngine.FindObjectsSortMode.None);return rigs.Length==1?rigs[0]:null;}
        private void RefreshRig(){_rig=FindRig();Assert.That(_rig,Is.Not.Null);_motor=_rig.GetComponent<PlayerMotor>();}
        private static IEnumerator WaitUntil(Func<bool> done,float seconds=10)
        {var end=UnityEngine.Time.realtimeSinceStartup+seconds;while(!done()&&UnityEngine.Time.realtimeSinceStartup<end)yield return null;Assert.That(done(),Is.True,"Timed out waiting for scene/save.");}
        private IEnumerator Open(bool main=false)
        {
            _keyboard=UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
            _mouse=UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
            GameBootstrapper.BootstrapSceneStartupOverride=main?null:DevelopmentContent.TestRoomStartup();
            yield return UnityEngine.SceneManagement.SceneManager.LoadSceneAsync("Bootstrap",UnityEngine.SceneManagement.LoadSceneMode.Single);
            var bootstrappers=UnityEngine.Object.FindObjectsByType<GameBootstrapper>(UnityEngine.FindObjectsSortMode.None);Assert.That(bootstrappers.Length,Is.EqualTo(1));_root=bootstrappers[0].Root;
            if(main)yield return WaitUntil(()=>UnityEngine.SceneManagement.SceneManager.GetActiveScene().name=="StartRoom"&&FindRig()!=null);
            else
            {
#if UNITY_EDITOR
                yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(Room,new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
#else
                Assert.Ignore("Editor fixture scene.");yield break;
#endif
            }
            yield return null;RefreshRig();Assert.That(_rig.GetComponent<PlayerPoseReporter>(),Is.Not.Null);
            yield return new UnityEngine.WaitForSeconds(0.1f);
        }
        private static void AssertPose(PlayerPose actual,PlayerPose expected,float tolerance=0.001f)
        {
            Assert.That(actual.Position.DistanceTo(expected.Position),Is.LessThan(tolerance));
            Assert.That(UnityEngine.Mathf.Abs(UnityEngine.Mathf.DeltaAngle(actual.Yaw,expected.Yaw)),Is.LessThan(tolerance));
            Assert.That(actual.Pitch,Is.EqualTo(expected.Pitch).Within(tolerance));
            Assert.That(actual.Velocity.DistanceTo(expected.Velocity),Is.LessThan(tolerance));
        }
        [UnityTest]public IEnumerator ActualWalkingAndLooking_AreRecordedWithoutChangingTheMovementSpeed()
        {
            yield return Open();var start=_rig.transform.position;
            Set(_mouse.delta,new UnityEngine.Vector2(250,-100));yield return null;
            Press(_keyboard.wKey);yield return new UnityEngine.WaitForSeconds(0.3f);
            Assert.That(_motor.PlanarVelocity.magnitude,Is.EqualTo(_motor.Settings.walkSpeed).Within(0.2));
            Release(_keyboard.wKey);yield return new UnityEngine.WaitForSeconds(0.25f);
            _root.Loop.PlayerPoses.PrepareSave();AssertPose(_root.World.PlayerPose.Current.Pose,_rig.CaptureWorldPose());
            Assert.That(UnityEngine.Vector3.Distance(start,_rig.transform.position),Is.GreaterThan(0.4));
            Assert.That(_root.World.PlayerPose.Current.Pose.Yaw,Is.GreaterThan(5));
        }
        [UnityTest]public IEnumerator WalkingIntoAWall_RecordsTheCollisionResultInsteadOfRequestedTravel()
        {
            yield return Open();var start=_rig.transform.position;
            Press(_keyboard.dKey);yield return new UnityEngine.WaitForSeconds(2);
            Release(_keyboard.dKey);yield return new UnityEngine.WaitForSeconds(0.2f);
            _root.Loop.PlayerPoses.PrepareSave();AssertPose(_root.World.PlayerPose.Current.Pose,_rig.CaptureWorldPose());
            Assert.That(UnityEngine.Vector3.Distance(start,_rig.transform.position),Is.LessThan(_motor.Settings.walkSpeed*2*0.8f));
        }
        [UnityTest]public IEnumerator F5CapturesThatFramesMotionAndLook_AndF8RestoresTheCompletePoseAtBinding()
        {
            yield return Open();var start=_rig.transform.position;
            var probe=_rig.gameObject.AddComponent<SavedFramePoseProbe>();probe.Root=_root;probe.Rig=_rig;
            Press(_keyboard.wKey);Set(_mouse.delta,new UnityEngine.Vector2(400,100));
            yield return WaitUntil(()=>_motor.PlanarVelocity.magnitude>0.5f&&_rig.LookState.Yaw>5);
            PressAndRelease(_keyboard.f5Key);
            yield return WaitUntil(()=>_root.LastSave!=null&&_root.LastSave.IsSaved&&probe.Pose!=null);
            var data=SessionSaveStoreFactory.Create(_saves,_root.Session.Id).LoadCurrent().Snapshot.ActiveLoop.World.PlayerPose;
            var saved=new PlayerPose(new WorldPosition(data.Pose.Position.X,data.Pose.Position.Y,data.Pose.Position.Z),data.Pose.Yaw,data.Pose.Pitch,
                new WorldPosition(data.Pose.Velocity.X,data.Pose.Velocity.Y,data.Pose.Velocity.Z));
            AssertPose(saved,probe.Pose,0.000001f);
            Assert.That(saved.Position.Z,Is.GreaterThan(start.z));Assert.That(saved.Yaw,Is.GreaterThan(5));Assert.That(saved.Pitch,Is.Not.EqualTo(0));
            Release(_keyboard.wKey);yield return new UnityEngine.WaitForSeconds(0.2f);
            _rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(-1,0.05f,-0.5f),210,30));yield return null;
            _boundPose=null;UnityEngine.SceneManagement.SceneManager.sceneLoaded+=ObserveBoundPose;
            var old=_rig;var session=_root.Session;PressAndRelease(_keyboard.f8Key);
            yield return WaitUntil(()=>_root.Session!=session&&FindRig()!=null&&FindRig()!=old&&_boundPose!=null);
            Assert.That(_root.LastLoad.Succeeded,Is.True,_root.LastLoad.ToString());AssertPose(_boundPose,saved);
            RefreshRig();Assert.That(UnityEngine.Mathf.Abs(UnityEngine.Mathf.DeltaAngle(_rig.LookState.Yaw,saved.Yaw)),Is.LessThan(0.01));
        }
        [UnityTest]public IEnumerator PoseReload_KeepsAHeldItemAndActiveTelekinesisBoundToTheNewRig()
        {
            yield return Open();
            var player=_root.Loop.Protagonist;
            Assert.That(_root.EntityPresentations.TryGetPresentation(new PastFuture.Domain.Entities.EntityId(900201),out var cup),Is.True);
            var cupView=((EntityView)cup).GetComponent<PastFuture.UnityAdapters.Items.ItemView>();
            var pickup=_root.Items.PickUp(new PastFuture.Application.Items.PickUpItemRequest(player,cupView.Entity.Binding,1));
            _root.Simulation.Tick(0);Assert.That(_root.Items.Refresh(pickup).IsCompleted,Is.True);
            Assert.That(_root.EntityPresentations.TryGetPresentation(new PastFuture.Domain.Entities.EntityId(900202),out var box),Is.True);
            var boxView=(EntityView)box;
            var begin=_root.Telekinesis.Begin(player,boxView.Binding,3,_root.World.PlayerPose.Current.Pose.Position);
            _root.Simulation.Tick(0);Assert.That(_root.Telekinesis.TryGetReceipt(begin.Id,out var receipt)&&receipt.IsCompleted,Is.True);
            yield return null;
            _rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(-0.5f,0.05f,-1.2f),40,-15));yield return new UnityEngine.WaitForSeconds(0.1f);
            PressAndRelease(_keyboard.f5Key);yield return WaitUntil(()=>_root.LastSave!=null&&_root.LastSave.IsSaved);
            Assert.That(_root.Telekinesis.TryGetActive(player,out var activation),Is.True);
            var old=_rig;_boundPose=null;UnityEngine.SceneManagement.SceneManager.sceneLoaded+=ObserveBoundPose;
            PressAndRelease(_keyboard.f8Key);yield return WaitUntil(()=>_boundPose!=null&&FindRig()!=null&&FindRig()!=old);
            RefreshRig();yield return null;
            Assert.That(_root.Telekinesis.TryGetActive(player,out var restored)&&restored.Id==activation.Id,Is.True);
            Assert.That(_root.EntityPresentations.TryGetPresentation(new PastFuture.Domain.Entities.EntityId(900201),out var newCup),Is.True);
            Assert.That(((EntityView)newCup).GetComponent<PastFuture.UnityAdapters.Items.ItemView>().IsShownHeld,Is.True);
            Assert.That(_rig.GetComponent<PlayerTelekinesis>().Controlled,Is.Not.Null);
            Assert.That(_rig.LookState.Yaw,Is.EqualTo(40).Within(0.01));
        }
        [UnityTest]public IEnumerator SceneRebind_UsesCurrentWorldPoseAndRejectsTheOldBinding()
        {
            yield return Open();_rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(-1,0.05f,-1),65,-20));
            yield return new UnityEngine.WaitForSeconds(0.1f);_root.Loop.PlayerPoses.PrepareSave();var saved=_root.World.PlayerPose.Current.Pose;
            var service=_root.Loop.PlayerPoses;var binding=_rig.GetComponent<EntityView>().Binding;
            _boundPose=null;UnityEngine.SceneManagement.SceneManager.sceneLoaded+=ObserveBoundPose;
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(Room,new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
#endif
            Assert.That(_boundPose,Is.Not.Null);AssertPose(_boundPose,saved);
            // Made now, so only its binding is old: during the load the game clock may pass a second, which is refused first (ADR-640).
            var stale=new PlayerPoseObservation(service.Context,binding,service.IssueSequence(),PlayerPose.At(new WorldPosition(99,0,99)));
            Assert.That(service.Observe(stale,_root.EntityPresentations).Rejection,Is.EqualTo(PastFuture.Application.Commands.CommandRejection.StaleBinding));
            RefreshRig();
        }
        [UnityTest]public IEnumerator NewLoop_ReturnsToTheAuthoredStartWithoutCarryingPreviousMotion()
        {
            yield return Open();_rig.RestoreWorldPose(new PlayerPose(new WorldPosition(-1,0.1f,-1),150,35,new WorldPosition(2,-1,0)));
            yield return null;var oldLoop=_root.Loop;
            _boundPose=null;UnityEngine.SceneManagement.SceneManager.sceneLoaded+=ObserveBoundPose;
            PressAndRelease(_keyboard.f9Key);yield return WaitUntil(()=>_root.Loop!=oldLoop&&_boundPose!=null);
            AssertPose(_boundPose,_root.Loop.Definition.PlayerStart);Assert.That(_root.Loop.Id.Sequence,Is.EqualTo(2));
        }
        [UnityTest]public IEnumerator ChoiceHold_RecordsWalkingAndLookingWhileTheGameClockStaysAtSeven()
        {
            yield return Open(true);var start=_rig.transform.position;Set(_mouse.delta,new UnityEngine.Vector2(100,-100));
            Press(_keyboard.aKey);yield return new UnityEngine.WaitForSeconds(0.2f);Release(_keyboard.aKey);yield return new UnityEngine.WaitForSeconds(0.2f);
            _root.Loop.PlayerPoses.PrepareSave();AssertPose(_root.World.PlayerPose.Current.Pose,_rig.CaptureWorldPose());
            Assert.That(UnityEngine.Vector3.Distance(start,_rig.transform.position),Is.GreaterThan(0.2));
            Assert.That(_root.Simulation.Now,Is.EqualTo(PastFuture.Domain.Time.GameTime.Start));
            Assert.That(_rig.GetComponent<PlayerAbilitySelection>().IsChoosing,Is.True);
            PressAndRelease(_keyboard.f5Key);yield return WaitUntil(()=>_root.LastSave!=null&&_root.LastSave.IsSaved);
            Assert.That(_root.Simulation.Now,Is.EqualTo(PastFuture.Domain.Time.GameTime.Start));
            var saved=_root.World.PlayerPose.Current.Pose;var old=_rig;_boundPose=null;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded+=ObserveBoundPose;
            PressAndRelease(_keyboard.f8Key);yield return WaitUntil(()=>_boundPose!=null&&FindRig()!=null&&FindRig()!=old);
            RefreshRig();AssertPose(_boundPose,saved);
            Assert.That(_rig.GetComponent<PlayerAbilitySelection>().IsChoosing,Is.True);
            Assert.That(_root.Simulation.Now,Is.EqualTo(PastFuture.Domain.Time.GameTime.Start));
        }
#if UNITY_EDITOR // The M3 scene is not in the build scene list.
        [UnityTest]public IEnumerator CausalChainScene_UsesItsAuthoredSpawnAndFacing()
        {
            _keyboard=UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/PastFuture/Scenes/Test/M3_CausalChain.unity",new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
            PastFuture.Bootstrap.EditorPlayBootstrap.EnsureBootstrapper(testRunActive:false);
            var b=UnityEngine.Object.FindObjectsByType<GameBootstrapper>(UnityEngine.FindObjectsSortMode.None);Assert.That(b.Length,Is.EqualTo(1));_root=b[0].Root;
            RefreshRig();var start=_root.Loop.Definition.PlayerStart;
            Assert.That(start.Position,Is.EqualTo(new WorldPosition(-3,0.05f,-4)));
            Assert.That(_rig.transform.position.x,Is.EqualTo(start.Position.X).Within(0.01));
            Assert.That(UnityEngine.Mathf.Abs(UnityEngine.Mathf.DeltaAngle(_rig.LookState.Yaw,start.Yaw)),Is.LessThan(0.001));
        }
#endif
    }
}
