using System;
using PastFuture.Application.Entities;
using PastFuture.Application.Items;
using PastFuture.Application.Lifecycle;
using PastFuture.Application.Loops;
using PastFuture.Application.Physics;
using PastFuture.Application.Simulation;
using PastFuture.Domain.World;
using PastFuture.UnityAdapters.Entities;

namespace PastFuture.Bootstrap
{
    /// <summary>
    /// Manual constructor DI composition root (Handover 16-1, 16-17; ADR-481, ADR-482, ADR-569).
    /// The only place that constructs services. Planned order (16-17):
    /// App registry/save/profile → menu → Session → Loop → Scene → bindings → simulation.
    /// So far it creates the Application scope, the entity presentation registry (ADR-573), a new
    /// <see cref="SessionRuntime"/> and its Loop 001 (ADR-581; the loop builds its <see cref="RuntimeWorldState"/>, clock,
    /// <see cref="SimulationCoordinator"/> and ability choice), the item handler (ADR-574) and the physics observation
    /// processor (ADR-575), which both commit through the coordinator. Until a start-room scene exists the session uses the
    /// test-fixture definition of the M1 test room (<see cref="DevelopmentContent"/>, no ability choice). Scene work starts
    /// only when
    /// <see cref="StartSceneBindings"/> is called from the running game.
    /// </summary>
    public sealed class CompositionRoot : IDisposable
    {
        private SceneEntityBinder _sceneEntityBinder;

        public CompositionRoot()
        {
            ApplicationScope = new LifetimeScope(ScopeKind.Application);
            EntityPresentations = new EntityPresentationRegistry();
            Session = ApplicationScope.Register(SessionRuntime.CreateNew(DevelopmentContent.CreateTestRoomSession()));
            Loop = Session.StartFirstLoop();
            World = Loop.World;
            Simulation = Loop.Simulation;
            Items = new ItemInteractionService(Simulation, EntityPresentations);
            PhysicsObservations = new PhysicsObservationProcessor(Simulation, EntityPresentations);
        }

        public LifetimeScope ApplicationScope { get; }

        /// <summary>Entity ↔ presentation bindings. Not WorldState.</summary>
        public IEntityPresentationRegistry EntityPresentations { get; }

        /// <summary>The play-through: session id and the active loop (ADR-581).</summary>
        public SessionRuntime Session { get; }

        /// <summary>The active loop (Loop 001 until restarts exist, step 6).</summary>
        public LoopRuntime Loop { get; }

        /// <summary>The current loop's actual world. Read it; change it only through the services (ADR-577).</summary>
        public RuntimeWorldState World { get; }

        /// <summary>Game clock and single writer of <see cref="World"/>; ticked by the GameBootstrapper (ADR-578).</summary>
        public SimulationCoordinator Simulation { get; }

        /// <summary>Item placement requests from the player (ADR-574).</summary>
        public ItemInteractionService Items { get; }

        /// <summary>Where physics adapters submit observations (ADR-575).</summary>
        public PhysicsObservationProcessor PhysicsObservations { get; }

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
            _sceneEntityBinder = ApplicationScope.Register(new SceneEntityBinder(EntityPresentations));
            ApplicationScope.Register(new ScenePresentationInitializer(Items, EntityPresentations, PhysicsObservations));
        }

        public void Dispose()
        {
            ApplicationScope.Dispose();
        }
    }
}
