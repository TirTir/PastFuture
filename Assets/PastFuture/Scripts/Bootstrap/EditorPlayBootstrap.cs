#if UNITY_EDITOR
namespace PastFuture.Bootstrap
{
    /// <summary>
    /// Editor only (ADR-574): when Play starts in a scene without a <see cref="GameBootstrapper"/>
    /// (e.g. the M1 test room opened directly), create one so the composition root and scene bindings
    /// exist. The open scene is kept. Player builds start from the Bootstrap scene and never run this.
    /// Skipped while the Unity Test Framework runs tests, because tests manage bootstrappers themselves.
    /// </summary>
    internal static class EditorPlayBootstrap
    {
        public const string AutoObjectName = "GameBootstrapper (Editor auto)";

        /// <summary>Scene name prefix the Unity Test Framework uses for its PlayMode init scene.</summary>
        private const string TestRunnerScenePrefix = "InitTestScene";

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void OnPlayStarted()
        {
            EnsureBootstrapper(IsTestRunActive());
        }

        /// <summary>Returns the bootstrapper that now exists, or null when skipped for a test run.</summary>
        internal static GameBootstrapper EnsureBootstrapper(bool testRunActive)
        {
            var existing = UnityEngine.Object.FindAnyObjectByType<GameBootstrapper>();
            if (existing != null || testRunActive)
            {
                return existing;
            }

            var bootstrapper = new UnityEngine.GameObject(AutoObjectName).AddComponent<GameBootstrapper>();
            UnityEngine.Debug.Log("[PastFuture.Bootstrap] No GameBootstrapper in the played scene; created one for Editor play (ADR-574).");
            return bootstrapper;
        }

        internal static bool IsTestRunActive()
        {
            for (var i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
            {
                if (UnityEngine.SceneManagement.SceneManager.GetSceneAt(i).name.StartsWith(TestRunnerScenePrefix, System.StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
#endif
