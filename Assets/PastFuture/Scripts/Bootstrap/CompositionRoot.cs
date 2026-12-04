using System;
using PastFuture.Application.Entities;
using PastFuture.Application.Items;
using PastFuture.Application.Lifecycle;
using PastFuture.Application.Physics;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
using PastFuture.UnityAdapters.Entities;

namespace PastFuture.Bootstrap
{
    /// <summary>
    /// Manual constructor DI composition root (Handover 16-1, 16-17; ADR-481, ADR-482, ADR-569).
    /// The only place that constructs services. Planned order (16-17):
    /// App registry/save/profile → menu → Session → Loop → Scene → bindings → simulation.
    /// So far it creates the Application scope, the entity presentation registry (ADR-573), the loop's
    /// <see cref="RuntimeWorldState"/> (ADR-577) with its <see cref="GameClock"/> and <see cref="SimulationCoordinator"/>
    /// (ADR-578), the item handler (ADR-574) and the physics observation processor (ADR-575), which both commit through
    /// the coordinator. Scene work starts only when
    /// <see cref="StartSceneBindings"/> is called from the running game.
    /// </summary>
    public sealed class CompositionRoot : IDisposable
    {
        private SceneEntityBinder _sceneEntityBinder;

        public CompositionRoot()
        {
            ApplicationScope = new LifetimeScope(ScopeKind.Application);
            EntityPresentations = new EntityPresentationRegistry();
            // Interim until the Session/Loop lifecycle (M2 step 4): one new session, Loop 001.
            World = new RuntimeWorldState(new SessionId(Guid.NewGuid()), LoopId.First);
            Simulation = new SimulationCoordinator(World, new GameClock());
            Items = new ItemInteractionService(Simulation, EntityPresentations);
            PhysicsObservations = new PhysicsObservationProcessor(Simulation, EntityPresentations);
        }

        public LifetimeScope ApplicationScope { get; }

        /// <summary>Entity ↔ presentation bindings. Not WorldState.</summary>
        public IEntityPresentationRegistry EntityPresentations { get; }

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
