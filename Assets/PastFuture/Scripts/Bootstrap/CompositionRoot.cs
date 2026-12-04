using System;
using PastFuture.Application.Entities;
using PastFuture.Application.Items;
using PastFuture.Application.Lifecycle;
using PastFuture.Application.Physics;
using PastFuture.Domain.Items;
using PastFuture.UnityAdapters.Entities;

namespace PastFuture.Bootstrap
{
    /// <summary>
    /// Manual constructor DI composition root (Handover 16-1, 16-17; ADR-481, ADR-482, ADR-569).
    /// The only place that constructs services. Planned order (16-17):
    /// App registry/save/profile → menu → Session → Loop → Scene → bindings → simulation.
    /// M1 creates the Application scope, the entity presentation registry (ADR-573), the item
    /// placement store with its handler (ADR-574) and the physics observation processor (ADR-575),
    /// which share that store. Scene work starts only when
    /// <see cref="StartSceneBindings"/> is called from the running game.
    /// </summary>
    public sealed class CompositionRoot : IDisposable
    {
        private SceneEntityBinder _sceneEntityBinder;

        public CompositionRoot()
        {
            ApplicationScope = new LifetimeScope(ScopeKind.Application);
            EntityPresentations = new EntityPresentationRegistry();
            var itemPlacements = new ItemPlacementStore();
            Items = new ItemInteractionService(itemPlacements, EntityPresentations);
            PhysicsObservations = new PhysicsObservationProcessor(itemPlacements, EntityPresentations);
        }

        public LifetimeScope ApplicationScope { get; }

        /// <summary>Entity ↔ presentation bindings. Not WorldState.</summary>
        public IEntityPresentationRegistry EntityPresentations { get; }

        /// <summary>The only way to change item placement in M1 (ADR-574).</summary>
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
