using System;
using System.Collections.Generic;
using PastFuture.Application.Abilities;
using PastFuture.Application.Entities;
using PastFuture.Application.Items;
using PastFuture.Application.Physics;
using PastFuture.Domain.Items;
using PastFuture.Presentation.Player;
using PastFuture.UnityAdapters.Items;
using PastFuture.UnityAdapters.Physics;

namespace PastFuture.Bootstrap
{
    /// <summary>
    /// Scene step of the composition (Handover 16-17 "Scene → bindings"; ADR-574). For each loaded scene,
    /// after <see cref="UnityAdapters.Entities.SceneEntityBinder"/> has bound its views:
    /// declares the scene's items, with their rigidbody mass, to the item service (M1 only; ADR-583) and hands
    /// services to the views that need them through <c>Initialize</c> (Manual DI, ADR-569): physics reporters get the
    /// observation sink (ADR-575), players get the item service and telekinesis (ADR-583).
    /// Subscribe it after the entity binder so it runs second.
    /// </summary>
    internal sealed class ScenePresentationInitializer : IDisposable
    {
        private readonly ItemInteractionService _items;
        private readonly IEntityPresentationRegistry _presentations;
        private readonly IPhysicsObservationSink _physics;
        private readonly TelekinesisService _telekinesis;
        private readonly List<PhysicsObservationReporter> _reporterBuffer = new List<PhysicsObservationReporter>();
        private readonly List<ItemView> _itemBuffer = new List<ItemView>();
        private readonly List<PlayerItemInteraction> _playerBuffer = new List<PlayerItemInteraction>();
        private readonly List<PlayerTelekinesis> _telekinesisBuffer = new List<PlayerTelekinesis>();
        private bool _disposed;

        public ScenePresentationInitializer(
            ItemInteractionService items,
            IEntityPresentationRegistry presentations,
            IPhysicsObservationSink physics,
            TelekinesisService telekinesis)
        {
            _telekinesis = telekinesis ?? throw new ArgumentNullException(nameof(telekinesis));
            _physics = physics ?? throw new ArgumentNullException(nameof(physics));
            _items = items ?? throw new ArgumentNullException(nameof(items));
            _presentations = presentations ?? throw new ArgumentNullException(nameof(presentations));
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;

            for (var i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
            {
                var scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
                if (scene.isLoaded)
                {
                    InitializeScene(scene);
                }
            }
        }

        public void InitializeScene(UnityEngine.SceneManagement.Scene scene)
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(ScenePresentationInitializer));
            }

            foreach (var root in scene.GetRootGameObjects())
            {
                _itemBuffer.Clear();
                root.GetComponentsInChildren(true, _itemBuffer);
                foreach (var item in _itemBuffer)
                {
                    if (item.Entity.IsBound)
                    {
                        _items.RegisterWorldItem(item.Entity.EntityId, ItemMass.FromKilograms(item.Mass));
                    }
                }
            }

            // Physics reporters after the items exist in the Domain, so their first rest can be recorded.
            foreach (var root in scene.GetRootGameObjects())
            {
                _reporterBuffer.Clear();
                root.GetComponentsInChildren(true, _reporterBuffer);
                foreach (var reporter in _reporterBuffer)
                {
                    reporter.Initialize(_physics);
                }
            }

            // Players last, so that held items found in the Domain can be shown on the new rig.
            foreach (var root in scene.GetRootGameObjects())
            {
                _playerBuffer.Clear();
                root.GetComponentsInChildren(true, _playerBuffer);
                foreach (var player in _playerBuffer)
                {
                    player.Initialize(_items, _presentations);
                }

                _telekinesisBuffer.Clear();
                root.GetComponentsInChildren(true, _telekinesisBuffer);
                foreach (var player in _telekinesisBuffer)
                {
                    player.Initialize(_telekinesis, _presentations);
                }
            }

            _itemBuffer.Clear();
            _reporterBuffer.Clear();
            _playerBuffer.Clear();
            _telekinesisBuffer.Clear();
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        private void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            InitializeScene(scene);
        }
    }
}
