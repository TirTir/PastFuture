using System;
using PastFuture.Application.Abilities;
using PastFuture.Application.Entities;
using PastFuture.Application.Items;
using PastFuture.Application.Lifecycle;
using PastFuture.Application.Loops;
using PastFuture.Application.Persistence;
using PastFuture.Application.Physics;
using PastFuture.Application.Simulation;
using PastFuture.Application.Knowledge;
using PastFuture.Domain.World;
using PastFuture.Infrastructure.Persistence;
using PastFuture.UnityAdapters.Entities;
using PastFuture.UnityAdapters.Physics;

namespace PastFuture.Bootstrap
{
    /// <summary>
    /// Manual constructor DI composition root (Handover 16-1, 16-17; ADR-481, ADR-482, ADR-569).
    /// The only place that constructs services. Planned order (16-17):
    /// App registry/save/profile → menu → Session → Loop → Scene → bindings → simulation.
    /// So far it creates the Application scope, the entity presentation registry (ADR-573), a new
    /// <see cref="SessionRuntime"/> and its Loop 001 (ADR-581), and the services of the active loop: the item handler
    /// (ADR-574), the physics observation processor (ADR-575), the telekinesis requests (ADR-583) and the one-time
    /// physical effects with their Unity applier (ADR-584). The loop builds its world, clock, coordinator, ability choice
    /// and termination service itself.
    /// <para>
    /// Loops (ADR-585): when the active loop has ended, <see cref="TryAdvanceLoop"/> asks the session for the next loop,
    /// drops every presentation binding and builds the loop services again for the new loop. Services of the old loop
    /// stay with its closed coordinator and refuse everything (LoopNotActive). The caller reloads the scene, whose views
    /// then bind and initialize against the new loop.
    /// </para>
    /// <para>
    /// Saves (ADR-590): with a save folder (<see cref="UseSaveDirectory"/>) a loop transition is saved twice through
    /// <see cref="SessionSaveService"/> (A after the end, C after the new loop started), and manual save and load requests
    /// (<see cref="ISaveLoadRequests"/>) are carried out by the GameBootstrapper at a stable boundary. A load replaces
    /// the session with the one restored from the current generation of the session's folder; the old one is quiesced,
    /// every binding is dropped and the caller reloads the scene, as after a transition. Nothing is loaded by itself.
    /// </para>
    /// The session's definition is chosen by the scene Play started in (<see cref="DevelopmentContent.StartupFor"/>,
    /// ADR-598, ADR-601): the main scenario from Bootstrap and the start room, the M3 causal chain fixture at clock scale 1
    /// in its play scene, the M1 test room (AB_009 preselected) otherwise and for the parameterless constructor. Scene work
    /// starts only when <see cref="StartSceneBindings"/> is called from the running game.
    /// </summary>
    public sealed class CompositionRoot : IDisposable, ISaveLoadRequests, IDebugTimeRequests
    {
        private readonly EntityPresentationRegistry _presentations;
        private readonly ScheduledEventPayloadCodecs _payloads = ScheduledEventPayloadCodecs.CreateDefault();
        private SceneEntityBinder _sceneEntityBinder;
        private LoopServices _current;
        private string _savesRoot;
        private SessionSaveService _saves;
        private bool _saveRequested;
        private bool _loadRequested;
        private SliceStreamingHost _streaming;
        public GameplayPauseAdapter GameplayPause { get; }
        public NotebookService Notebook { get; private set; }
        public PastFuture.Application.Prediction.PrecognitionPreviewService PrecognitionPreview { get; private set; }
        private void BindNotebook()
        {
            Notebook?.Dispose();
            PrecognitionPreview?.Dispose();
            Notebook = new NotebookService(Session, GameplayPause, () => _streaming == null || (_streaming.Ready && _streaming.Error == null));
            PrecognitionPreview = new PastFuture.Application.Prediction.PrecognitionPreviewService(Session, _payloads);
        }

        public bool ProcessPrecognitionRequest()
        {
            if (_streaming != null && (!_streaming.Ready || _streaming.Error != null)) return false;
            return PrecognitionPreview.Process(() =>
            {
                Loop.Aerokinesis.PrepareSave();
                Loop.TimeControl.PrepareSave();
                Loop.PlayerPoses.PrepareSave();
                Loop.ItemSpatial.PrepareSave();
                Loop.FallingHazards.PrepareSave();
            });
        }
        internal SliceStreamingHost StartRegionStreaming()
        {
            if(_streaming==null)_streaming=ApplicationScope.Register(new SliceStreamingHost(this,()=>new UnityRegionSceneBackend()));
            return _streaming;
        }

        public CompositionRoot()
            : this(DevelopmentContent.StartupFor(null))
        {
        }

        /// <summary>Starts with <paramref name="startup"/>'s definition and loop clock scale (ADR-598).</summary>
        internal CompositionRoot(DevelopmentStartup startup)
        {
            Startup = startup ?? throw new ArgumentNullException(nameof(startup));
            ApplicationScope = new LifetimeScope(ScopeKind.Application);
            GameplayPause = ApplicationScope.Register(new GameplayPauseAdapter());
            _presentations = new EntityPresentationRegistry();
            // Not registered in the scope: a load replaces it, and the root disposes the current one itself.
            Session = SessionRuntime.CreateNew(startup.Definition);
            _current = new LoopServices(StartClock(Session.StartFirstLoop()), _presentations, GameplayPause);
            BindNotebook();
        }

        /// <summary>The startup the session was created with (ADR-598).</summary>
        internal DevelopmentStartup Startup { get; }

        public LifetimeScope ApplicationScope { get; }

        /// <summary>Entity ↔ presentation bindings. Not WorldState.</summary>
        public IEntityPresentationRegistry EntityPresentations => _presentations;

        /// <summary>The play-through: session id, active loop, archive and inherited knowledge (ADR-581, ADR-585).</summary>
        public SessionRuntime Session { get; private set; }

        /// <summary>The active loop.</summary>
        public LoopRuntime Loop => _current.Loop;

        /// <summary>The active loop's actual world. Read it; change it only through the services (ADR-577).</summary>
        public RuntimeWorldState World => _current.Loop.World;

        /// <summary>Game clock and single writer of <see cref="World"/>; ticked by the GameBootstrapper (ADR-578).</summary>
        public SimulationCoordinator Simulation => _current.Loop.Simulation;

        /// <summary>Item placement requests from the player (ADR-574).</summary>
        public ItemInteractionService Items => _current.Items;

        /// <summary>Where physics adapters submit observations (ADR-575).</summary>
        public PhysicsObservationProcessor PhysicsObservations => _current.PhysicsObservations;

        /// <summary>Telekinesis (AB_009) requests from the player (ADR-583).</summary>
        public TelekinesisService Telekinesis => _current.Telekinesis;

        /// <summary>One-time physical effects approved by the Domain (ADR-584).</summary>
        public PhysicalEffectService PhysicalEffects => _current.PhysicalEffects;

        /// <summary>Applies <see cref="PhysicalEffects"/> to bound item views; stepped by the GameBootstrapper's FixedUpdate.</summary>
        public PhysicalEffectApplier PhysicalEffectApplier => _current.PhysicalEffectApplier;
        public WindBurstApplier WindApplier => _current.WindApplier;
        public TimeStopApplier TimeStopApplier => _current.TimeStopApplier;

        /// <summary>Restart and debug death of the active loop (ADR-585).</summary>
        public LoopTerminationService LoopTermination => _current.Loop.Termination;

        /// <summary>The result of the last loop transition attempt, or null.</summary>
        public LoopTransitionResult LastTransition { get; private set; }

        /// <summary>The profile's save folder, or null if the game does not save.</summary>
        public string SavesRoot => _savesRoot;

        public bool IsSavingAvailable => _saves != null;

        /// <summary>The last save attempt of any kind (manual, A or C), or null.</summary>
        public SaveAttempt LastSave => _saves?.LastAttempt;

        /// <summary>The A save (loop ended) of the last transition, or null.</summary>
        public SaveAttempt LastEndedSave => _saves?.LastEndedSave;

        /// <summary>The C save (loop started) of the last transition, or null.</summary>
        public SaveAttempt LastStartedSave => _saves?.LastStartedSave;

        /// <summary>The result of the last load, or null.</summary>
        public SessionLoad LastLoad { get; private set; }

        /// <summary>
        /// Saves the session into Sessions/&lt;id&gt; below <paramref name="savesRoot"/> from now on (ADR-590). Called once by
        /// the GameBootstrapper; not called, the game does not save.
        /// </summary>
        public void UseSaveDirectory(string savesRoot)
        {
            if (string.IsNullOrEmpty(savesRoot))
            {
                throw new ArgumentException("A save folder is required.", nameof(savesRoot));
            }

            if (_saves != null)
            {
                throw new InvalidOperationException($"The save folder is already {_savesRoot}.");
            }

            _savesRoot = savesRoot;
            _saves = new SessionSaveService(Store(), _payloads);
        }

        /// <summary>The development fast-forward (F4, ADR-607). Ticked by the bootstrapper before each simulation Tick.</summary>
        public DebugFastForward FastForward { get; } = new DebugFastForward();

        public bool IsFastForwarding => FastForward.IsActive;

        public bool ToggleFastForward()
        {
            if (FastForward.IsActive)
            {
                FastForward.Stop("stopped by the player");
                return false;
            }

            return FastForward.Start(Loop);
        }

        public bool RequestSave()
        {
            if (_saves == null)
            {
                return false;
            }

            // A save keeps the normal clock scale (ADR-607).
            FastForward.Stop("save requested");

            _saveRequested = true;
            return true;
        }

        public bool RequestLoad()
        {
            if (_saves == null)
            {
                return false;
            }

            _loadRequested = true;
            return true;
        }

        /// <summary>
        /// Carries out a requested save after movement has completed (LateUpdate, ADR-602). Not at a stable boundary yet, the request is kept
        /// for the next call. Returns the attempt, or null if nothing was requested or it waits.
        /// </summary>
        public SaveAttempt ProcessSaveRequest()
        {
            if (!_saveRequested || _saves == null)
            {
                return null;
            }

            if (!Session.IsAtSafePoint)
            {
                return null;
            }

            _saveRequested = false;
            return _saves.Save(Session, SaveReasons.Manual);
        }

        /// <summary>
        /// Carries out a requested load; call it before the Tick. Returns true when the session was replaced: the caller
        /// must then reload the scene. A failed load changes nothing (<see cref="LastLoad"/> has the error).
        /// </summary>
        public bool ProcessLoadRequest()
        {
            if (!_loadRequested || _saves == null)
            {
                return false;
            }

            _loadRequested = false;
            _saveRequested = false;
            var store = Store();
            LastLoad = SessionSaveService.Load(store, Session.Definition, _payloads);
            if (!LastLoad.Succeeded)
            {
                return false;
            }

            // The old session's runtime is closed: its services and callbacks are refused (SAVE_T018).
            Notebook.Dispose();
            Session.Dispose();
            _presentations.UnbindAll();
            Session = LastLoad.Session;
            _saves = SessionSaveService.Continue(store, _payloads, LastLoad);
            _current = new LoopServices(Session.ActiveLoop, _presentations, GameplayPause);
            BindNotebook();
            return true;
        }

        /// <summary>
        /// Binds the views of every loaded scene and of each scene loaded later, then initializes
        /// scene views with services. Separate from the constructor so that creating a root in
        /// EditMode tests does not touch the open scenes. Calling it again does nothing.
        /// </summary>
        public void StartSceneBindings()
        {
            if (_sceneEntityBinder != null)
            {
                return;
            }

            // Order matters: both subscribe to sceneLoaded and the initializer needs bound views.
            _sceneEntityBinder = ApplicationScope.Register(new SceneEntityBinder(_presentations));
            ApplicationScope.Register(new ScenePresentationInitializer(this));
        }

        /// <summary>
        /// If the active loop has ended, moves the session to the next loop (ADR-585). Returns true when a new loop was
        /// activated; the caller must then reload the scene. A failed transition returns false and is retried on the next
        /// call (<see cref="LastTransition"/> has the error). Call it outside the simulation's Tick.
        /// </summary>
        public bool TryAdvanceLoop()
        {
            if (!Session.IsLoopEnding)
            {
                return false;
            }

            Notebook.Dispose();

            LastTransition = _saves != null ? _saves.AdvanceToNextLoop(Session) : Session.AdvanceToNextLoop();
            if (!LastTransition.Succeeded)
            {
                return false;
            }

            // Views of the old scene are the old loop's; tokens from before stay stale (UNITY_T023, LOOP_T040).
            _presentations.UnbindAll();
            _current = new LoopServices(StartClock(LastTransition.Activated), _presentations, GameplayPause);
            BindNotebook();
            return true;
        }

        public void Dispose()
        {
            Notebook?.Dispose();
            PrecognitionPreview?.Dispose();
            try
            {
                ApplicationScope.Dispose();
            }
            finally
            {
                Session.Dispose();
            }
        }

        /// <summary>
        /// A new loop starts at the startup's clock scale (ADR-598). A loaded loop is not passed here: it keeps its saved
        /// scale. The scale is changed before anything is ticked in the loop.
        /// </summary>
        private LoopRuntime StartClock(LoopRuntime loop)
        {
            if (Startup.ClockScale.HasValue)
            {
                loop.Simulation.SetTimeScale(Startup.ClockScale.Value);
            }

            return loop;
        }

        private ISessionSaveStore Store() => SessionSaveStoreFactory.Create(_savesRoot, Session.Id);

        /// <summary>The services of one loop, built against its coordinator.</summary>
        private sealed class LoopServices
        {
            public LoopServices(LoopRuntime loop, IEntityPresentationRegistry presentations, IGameplayPauseState pause)
            {
                Loop = loop;
                Items = new ItemInteractionService(loop.Simulation, presentations);
                PhysicsObservations = new PhysicsObservationProcessor(loop.Simulation, presentations);
                Telekinesis = new TelekinesisService(loop.Simulation, presentations);
                PhysicalEffects = new PhysicalEffectService(loop.Simulation, presentations);
                PhysicalEffectApplier = new PhysicalEffectApplier(PhysicalEffects, presentations, pause);
                WindApplier = new WindBurstApplier(loop,presentations,pause);
                TimeStopApplier = new TimeStopApplier(loop.TimeControl, presentations, pause);
            }

            public LoopRuntime Loop { get; }

            public ItemInteractionService Items { get; }

            public PhysicsObservationProcessor PhysicsObservations { get; }

            public TelekinesisService Telekinesis { get; }

            public PhysicalEffectService PhysicalEffects { get; }

            public PhysicalEffectApplier PhysicalEffectApplier { get; }
            public WindBurstApplier WindApplier { get; }
            public TimeStopApplier TimeStopApplier { get; }
        }
    }
}
