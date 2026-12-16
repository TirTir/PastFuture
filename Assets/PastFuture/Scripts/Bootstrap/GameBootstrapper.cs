using System;
using UnityEngine;

namespace PastFuture.Bootstrap
{
    /// <summary>
    /// Unity entry point placed in the Bootstrap scene (Handover 16-17, ADR-569).
    /// Creates the <see cref="CompositionRoot"/> once, keeps it across scene loads and
    /// disposes it when destroyed (including application quit). It owns no game rules
    /// and never writes WorldState (ADR-484).
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-10000)]
    public sealed class GameBootstrapper : MonoBehaviour
    {
        private const string LogPrefix = "[PastFuture.Bootstrap]";

        // Only static state in the bootstrap. Reset explicitly so repeated Editor Play
        // sessions never see a stale instance even if domain reload is disabled (UNITY_T008).
        private static GameBootstrapper s_active;

        /// <summary>The save folder for tests; null uses the profile folder below persistentDataPath. Test access only.</summary>
        internal static string SavesRootOverride;

        /// <summary>
        /// The startup used when Play starts in the Bootstrap scene, for tests that open Bootstrap but need another
        /// definition (ADR-601: Bootstrap now starts the main scenario). Other scenes are not affected; null chooses by the
        /// active scene as always. Test access only.
        /// </summary>
        internal static DevelopmentStartup BootstrapSceneStartupOverride;

        private CompositionRoot _root;
        private PastFuture.Application.Persistence.SessionLoad _reportedLoad;

        /// <summary>The composition root this bootstrapper owns; null on a destroyed duplicate. Test access only.</summary>
        internal CompositionRoot Root => _root;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_active = null;
            SavesRootOverride = null;
            BootstrapSceneStartupOverride = null;
        }

        /// <summary>
        /// The profile's save folder (ADR-590, provisional: one "default" profile until profiles exist). Below it each
        /// session has its own folder, Sessions/&lt;SessionId&gt;.
        /// </summary>
        internal static string SavesRoot() =>
            SavesRootOverride ?? System.IO.Path.Combine(UnityEngine.Application.persistentDataPath, "Profiles", "default");

        private void Awake()
        {
            if (s_active != null && s_active != this)
            {
                // A second Bootstrap scene/object was loaded: keep the first one (UNITY_T003).
                Debug.LogWarning($"{LogPrefix} Duplicate GameBootstrapper destroyed; composition root already exists.", this);
                Destroy(gameObject);
                return;
            }

            s_active = this;
            DontDestroyOnLoad(gameObject);
            // The scene Play started in picks the definition (ADR-598): Bootstrap and the start room the main scenario
            // (ADR-601), M3 its play fixture, the other test scenes the M1 test room.
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            var startup = scene == DevelopmentContent.BootstrapSceneName && BootstrapSceneStartupOverride != null
                ? BootstrapSceneStartupOverride
                : DevelopmentContent.StartupFor(scene);
            _root = new CompositionRoot(startup);
            _root.UseSaveDirectory(SavesRoot());
            _root.StartSceneBindings();
            Debug.Log($"{LogPrefix} Composition root created ({_root.ApplicationScope.Kind} scope, startup {_root.Startup.Name}).", this);

            if(_root.Startup.Name=="Main")
            {
                _streaming=_root.StartRegionStreaming();
                gameObject.AddComponent<PastFuture.Presentation.Player.StreamingStatusPanel>().Initialize(()=>_streaming?.Error,()=>_streaming?.Retry());
            }
            else if (_root.Startup.FirstScene != null)
            {
                // From Bootstrap the game goes to the start room (Build 1, ADR-601); its views bind as it loads.
                Debug.Log($"{LogPrefix} Loading {_root.Startup.FirstScene}.", this);
                UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(_root.Startup.FirstScene, UnityEngine.SceneManagement.LoadSceneMode.Single);
            }
        }

        private bool _lateFrameWork;
        private SliceStreamingHost _streaming;
        internal SliceStreamingHost Streaming=>_streaming;

        private void Update()
        {
            _lateFrameWork=false;
            // Game time follows unscaled real time × the clock scale; Time.timeScale is never used for it (16-3, ADR-578).
            if (_root == null)
            {
                return;
            }

            // A requested load replaces the session before anything runs in it; the scene follows (ADR-590).
            if (LoadIfRequested())
            {
                return;
            }

            _lateFrameWork=true;
            var fastForwarding = _root.FastForward.IsActive;
            _root.FastForward.BeforeTick(_root.Loop, UnityEngine.Time.unscaledDeltaTime);
            if (fastForwarding && !_root.FastForward.IsActive)
            {
                Debug.Log($"{LogPrefix} Fast-forward stopped ({_root.FastForward.LastStopReason}) at {_root.Simulation.Now}.", this);
            }

            _root.Simulation.Tick(UnityEngine.Time.unscaledDeltaTime);
        }

        private void LateUpdate()
        {
            if(!_lateFrameWork||_root==null)return;
            _lateFrameWork=false;
            // Every Update (including CharacterController movement and mouse input) has finished. The pose provider
            // reads the rig's look state directly, so even its later LateUpdate cannot change what this save captures.
            try{if(_streaming==null||_streaming.Ready){_root.ProcessPrecognitionRequest();SaveIfRequested();}}
            finally{AdvanceLoopIfEnded();_streaming?.Step();_root.Notebook.ProcessOpenRequest();}
        }

        private bool LoadIfRequested()
        {
            if (!_root.ProcessLoadRequest())
            {
                if (_root.LastLoad != null && _root.LastLoad != _reportedLoad)
                {
                    _reportedLoad = _root.LastLoad;
                    Debug.LogWarning($"{LogPrefix} Load failed: {_root.LastLoad}", this);
                }

                return false;
            }

            _reportedLoad = _root.LastLoad;
            Debug.Log($"{LogPrefix} {_root.LastLoad}; reloading the scene.", this);
            ReloadActiveScene();
            return true;
        }

        private void SaveIfRequested()
        {
            var attempt = _root.ProcessSaveRequest();
            if (attempt == null)
            {
                return;
            }

            if (attempt.IsSaved)
            {
                Debug.Log($"{LogPrefix} {attempt} in {_root.SavesRoot}", this);
            }
            else
            {
                Debug.LogWarning($"{LogPrefix} {attempt}", this);
            }
        }

        private void AdvanceLoopIfEnded()
        {
            if (!_root.Session.IsLoopEnding)
            {
                return;
            }

            var ended = _root.Loop;
            if (!_root.TryAdvanceLoop())
            {
                Debug.LogError($"{LogPrefix} Could not start the next loop after {ended.Id}: {_root.LastTransition}", this);
                return;
            }

            Debug.Log($"{LogPrefix} {ended.Id} ended ({ended.World.LoopState.Termination}); {_root.Loop.Id} started.", this);
            foreach (var ending in ended.World.Endings.Records)
            {
                Debug.Log($"{LogPrefix} Ending of {ended.Id}: {ending}", this);
            }

            if (_root.IsSavingAvailable)
            {
                Debug.Log($"{LogPrefix} Transition saves: {_root.LastEndedSave?.ToString() ?? "A not repeated"}; {_root.LastStartedSave}", this);
            }
            ReloadActiveScene();
        }

        /// <summary>
        /// Reloads the active gameplay scene so that its views bind to the new loop (ADR-585). The logical world is
        /// already new; the scene only follows it (16-15 "Scene 로딩 실패는 논리 세계 기준 재시도").
        /// </summary>
        private void ReloadActiveScene()
        {
            if(_streaming!=null){_streaming.Rebuild();return;}
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (scene.buildIndex >= 0)
            {
                UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(scene.buildIndex, UnityEngine.SceneManagement.LoadSceneMode.Single);
                return;
            }
#if UNITY_EDITOR
            // Test scenes such as M1_TestRoom are not in the build list; in the Editor they load by path.
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                scene.path,
                new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
#else
            Debug.LogError($"{LogPrefix} The active scene {scene.name} is not in the build list and cannot be reloaded.");
#endif
        }

        private void FixedUpdate()
        {
            // One-time physical effects the Domain approved are applied in the physics step (ADR-584).
            if(_streaming==null||_streaming.Ready) { _root?.PhysicalEffectApplier.Step(); _root?.WindApplier.Step(); _root?.TimeStopApplier.Step(); }
        }

        private void OnDestroy()
        {
            if (s_active != this)
            {
                return;
            }

            s_active = null;
            if(_streaming!=null)
            {
                _streaming.Close();
                var cleanup=new UnityEngine.GameObject("StreamingCleanup").AddComponent<StreamingCleanup>();
                cleanup.Initialize(_streaming);_streaming=null;
            }
            try
            {
                _root?.Dispose();
                Debug.Log($"{LogPrefix} Application scope disposed.");
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
            finally
            {
                _root = null;
            }
        }
    }
}
