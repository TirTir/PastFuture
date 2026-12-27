using System;
using System.IO;

namespace PastFuture.Editor.Build
{
    /// <summary>
    /// Sets the Build Profiles scene list so the Bootstrap scene is scene 0 (ADR-569) and the start room scene 1 (ADR-601).
    /// Only the list changes: scene files that drop out of it (e.g. the template
    /// SampleScene) stay on disk.
    /// <para>Batchmode (Editor closed):
    /// <c>Unity -batchmode -nographics -projectPath . -executeMethod PastFuture.Editor.Build.BuildSceneList.Apply -quit -logFile -</c></para>
    /// <para>Editor: menu PastFuture/Build/Apply Build Scene List.</para>
    /// </summary>
    public static class BuildSceneList
    {
        public const string BootstrapScenePath = "Assets/PastFuture/Scenes/Bootstrap.unity";

        /// <summary>The start room (ADR-601), loaded by the GameBootstrapper after Bootstrap.</summary>
        public const string StartRoomScenePath = "Assets/PastFuture/Scenes/StartRoom.unity";

        private const string LogPrefix = "[PastFuture.Editor.Build]";

        /// <summary>Build scene order. Index 0 is loaded first in a player build; it loads the start room.</summary>
        private static readonly string[] ScenePaths = { BootstrapScenePath, StartRoomScenePath,
            "Assets/PastFuture/Scenes/PersistentGameplay.unity", "Assets/PastFuture/Scenes/ResidentialLane.unity",
            "Assets/PastFuture/Scenes/HarborTest.unity", "Assets/PastFuture/Scenes/BusRoad.unity",
            "Assets/PastFuture/Scenes/CentralTest.unity", "Assets/PastFuture/Scenes/WestRoad.unity",
            "Assets/PastFuture/Scenes/CentralAvenue.unity", "Assets/PastFuture/Scenes/NorthAlley.unity",
            "Assets/PastFuture/Scenes/OldTownRoad.unity", "Assets/PastFuture/Scenes/OldTown.unity", "Assets/PastFuture/Scenes/Coast.unity",
            "Assets/PastFuture/Scenes/EstateRoad.unity", "Assets/PastFuture/Scenes/Medical.unity", "Assets/PastFuture/Scenes/Estate.unity",
            "Assets/PastFuture/Scenes/HarborEast.unity", "Assets/PastFuture/Scenes/MountainRoad.unity", "Assets/PastFuture/Scenes/Mountain.unity",
            "Assets/PastFuture/Scenes/OutskirtsRoad.unity", "Assets/PastFuture/Scenes/Outskirts.unity" };

        [UnityEditor.MenuItem("PastFuture/Build/Apply Build Scene List")]
        public static void Apply()
        {
            var scenes = new UnityEditor.EditorBuildSettingsScene[ScenePaths.Length];
            for (var i = 0; i < ScenePaths.Length; i++)
            {
                var path = ScenePaths[i];
                var guid = UnityEditor.AssetDatabase.AssetPathToGUID(path);
                if (string.IsNullOrEmpty(guid) || !File.Exists(path))
                {
                    // Throwing makes a batchmode -executeMethod run exit with code 1.
                    throw new InvalidOperationException($"{LogPrefix} Scene not found: {path}");
                }

                scenes[i] = new UnityEditor.EditorBuildSettingsScene(new UnityEditor.GUID(guid), enabled: true);
            }

            var previous = UnityEditor.EditorBuildSettings.scenes;
            UnityEditor.EditorBuildSettings.scenes = scenes;
            UnityEditor.AssetDatabase.SaveAssets();

            UnityEngine.Debug.Log(
                $"{LogPrefix} Build scene list: [{Describe(previous)}] -> [{Describe(UnityEditor.EditorBuildSettings.scenes)}]");
        }

        private static string Describe(UnityEditor.EditorBuildSettingsScene[] scenes)
        {
            var parts = new string[scenes.Length];
            for (var i = 0; i < scenes.Length; i++)
            {
                parts[i] = $"{i}:{scenes[i].path}{(scenes[i].enabled ? string.Empty : " (disabled)")}";
            }

            return string.Join(", ", parts);
        }
    }
}
