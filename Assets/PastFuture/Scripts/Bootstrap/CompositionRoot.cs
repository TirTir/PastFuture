using System;
using PastFuture.Application.Abilities;
using PastFuture.Application.Entities;
using PastFuture.Application.Items;
using PastFuture.Application.Lifecycle;
using PastFuture.Application.Loops;
using PastFuture.Application.Physics;
using PastFuture.Application.Simulation;
using PastFuture.Domain.World;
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
    /// Until a start-room scene exists the session uses the test-fixture definition of the M1 test room
    /// (<see cref="DevelopmentContent"/>: AB_009 preselected). Scene work starts only when <see cref="StartSceneBindings"/>
    /// is called from the running game.
    /// </summary>
    public sealed class CompositionRoot : IDisposable
    {
        private readonly EntityPresentationRegistry _presentations;
        private SceneEntityBinder _sceneEntityBinder;
        private LoopServices _current;

        public CompositionRoot()
        {
            ApplicationScope = new LifetimeScope(ScopeKind.Application);
            _presentations = new EntityPresentationRegistry();
            Session = ApplicationScope.Register(SessionRuntime.CreateNew(DevelopmentContent.CreateTestRoomSession()));
            _current = new LoopServices(Session.StartFirstLoop(), _presentations);
        }

        public LifetimeScope ApplicationScope { get; }

        /// <summary>Entity ↔ presentation bindings. Not WorldState.</summary>
        public IEntityPresentationRegistry EntityPresentations => _presentations;

        /// <summary>The play-through: session id, active loop, archive and inherited knowledge (ADR-581, ADR-585).</summary>
        public SessionRuntime Session { get; }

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

        /// <summary>Restart and debug death of the active loop (ADR-585).</summary>
        public LoopTerminationService LoopTermination => _current.Loop.Termination;

        /// <summary>The result of the last loop transition attempt, or null.</summary>
        public LoopTransitionResult LastTransition { get; private set; }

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

            LastTransition = Session.AdvanceToNextLoop();
            if (!LastTransition.Succeeded)
            {
                return false;
            }

            // Views of the old scene are the old loop's; tokens from before stay stale (UNITY_T023, LOOP_T040).
            _presentations.UnbindAll();
            _current = new LoopServices(LastTransition.Activated, _presentations);
            return true;
        }

        public void Dispose()
        {
            ApplicationScope.Dispose();
        }

        /// <summary>The services of one loop, built against its coordinator.</summary>
        private sealed class LoopServices
        {
            public LoopServices(LoopRuntime loop, IEntityPresentationRegistry presentations)
            {
                Loop = loop;
                Items = new ItemInteractionService(loop.Simulation, presentations);
                PhysicsObservations = new PhysicsObservationProcessor(loop.Simulation, presentations);
                Telekinesis = new TelekinesisService(loop.Simulation, presentations);
                PhysicalEffects = new PhysicalEffectService(loop.Simulation, presentations);
                PhysicalEffectApplier = new PhysicalEffectApplier(PhysicalEffects, presentations);
            }

            public LoopRuntime Loop { get; }

            public ItemInteractionService Items { get; }

            public PhysicsObservationProcessor PhysicsObservations { get; }

            public TelekinesisService Telekinesis { get; }

            public PhysicalEffectService PhysicalEffects { get; }

            public PhysicalEffectApplier PhysicalEffectApplier { get; }
        }
    }
}
