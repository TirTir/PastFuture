using NUnit.Framework;
using PastFuture.Application.Content;
using PastFuture.Bootstrap;
using PastFuture.Domain.Loops;
using PastFuture.Presentation.Player;
using PastFuture.UnityAdapters.Entities;

namespace PastFuture.Tests.EditMode.Player
{
    // Check authored scene transforms before any runtime restore can mask a content mismatch. ADR-602, Handover ID 없음.
    public sealed class PlayerSpawnDefinitionTests
    {
        [TestCase("Assets/PastFuture/Scenes/PersistentGameplay.unity",0)]
        [TestCase("Assets/PastFuture/Scenes/Test/M1_TestRoom.unity",1)]
        [TestCase("Assets/PastFuture/Scenes/Test/M3_CausalChain.unity",2)]
        public void AuthoredSceneSpawn_AgreesWithItsVersionedWorldDefinition(string path,int content)
        {
            SessionDefinition definition=content==0?MainScenarioContent.CreateSessionDefinition():content==1?DevelopmentContent.CreateTestRoomSession():CausalChainPlayContent.CreateSession();
            var scene=UnityEngine.SceneManagement.SceneManager.GetSceneByPath(path);var opened=!scene.IsValid()||!scene.isLoaded;
            if(opened)scene=UnityEditor.SceneManagement.EditorSceneManager.OpenScene(path,UnityEditor.SceneManagement.OpenSceneMode.Additive);
            try
            {
                FirstPersonPlayerRig rig=null;var count=0;
                foreach(var root in scene.GetRootGameObjects())
                    foreach(var candidate in root.GetComponentsInChildren<FirstPersonPlayerRig>(true)){rig=candidate;count++;}
                Assert.That(count,Is.EqualTo(1));Assert.That(rig.GetComponent<EntityView>().EntityId,Is.EqualTo(definition.Loop.Protagonist));
                var pose=definition.Loop.PlayerStart;Assert.That(pose,Is.Not.Null);
                Assert.That(rig.transform.position.x,Is.EqualTo(pose.Position.X).Within(0.0001));
                Assert.That(rig.transform.position.y,Is.EqualTo(pose.Position.Y).Within(0.0001));
                Assert.That(rig.transform.position.z,Is.EqualTo(pose.Position.Z).Within(0.0001));
                Assert.That(UnityEngine.Mathf.Abs(UnityEngine.Mathf.DeltaAngle(rig.transform.eulerAngles.y,pose.Yaw)),Is.LessThan(0.0001));
                var serialized=new UnityEditor.SerializedObject(rig);var pivot=(UnityEngine.Transform)serialized.FindProperty("cameraPivot").objectReferenceValue;
                Assert.That(UnityEngine.Mathf.Abs(UnityEngine.Mathf.DeltaAngle(pivot.localEulerAngles.x,pose.Pitch)),Is.LessThan(0.0001));
            }
            finally{if(opened)UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene,true);}
        }
    }
}
