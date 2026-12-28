using System;
using System.Collections.Generic;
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
    /// observation sink (ADR-575), players get the item service, telekinesis (ADR-583) and the loop controls (ADR-585).
    /// The services are always those of the root's active loop at the time the scene is initialized: after a loop
    /// transition the reloaded scene gets the new loop's (ADR-585). After a load the world is the saved one: an item the
    /// world has at rest elsewhere is moved there before physics reports anything (ADR-590; its rotation is not saved and
    /// stays as authored), held items are shown by the player. Debug save controls get the root's save requests; the start-room choice gets the loop's ability selection (ADR-601). NPC
    /// bodies and falling hazards follow the active loop (ADR-596); the development overlay reads it (ADR-598).
    /// Subscribe it after the entity binder so it runs second.
    /// </summary>
    internal sealed class ScenePresentationInitializer : IDisposable
    {
        private readonly CompositionRoot _root;
        private readonly List<PhysicsObservationReporter> _reporterBuffer = new List<PhysicsObservationReporter>();
        private readonly List<ItemView> _itemBuffer = new List<ItemView>();
        private readonly List<PlayerItemInteraction> _playerBuffer = new List<PlayerItemInteraction>();
        private readonly List<PlayerTelekinesis> _telekinesisBuffer = new List<PlayerTelekinesis>();
        private readonly List<PlayerLoopControls> _loopControlsBuffer = new List<PlayerLoopControls>();
        private readonly List<DebugSaveControls> _saveControlsBuffer = new List<DebugSaveControls>();
        private readonly List<PlayerAbilitySelection> _selectionBuffer = new List<PlayerAbilitySelection>();
        private bool _disposed;

        public ScenePresentationInitializer(CompositionRoot root,bool subscribe=true)
        {
            _root = root ?? throw new ArgumentNullException(nameof(root));
            if(!subscribe)return;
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
                        _root.Items.RegisterWorldItem(item.Entity.EntityId, ItemMass.FromKilograms(item.Mass));
                        ShowAtRestingPosition(item);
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
                    reporter.Initialize(_root.PhysicsObservations);
                    reporter.InitializeGameplayPause(_root.GameplayPause);
                }
            }

            foreach (var sceneRoot in scene.GetRootGameObjects())
            {
                foreach(var npc in sceneRoot.GetComponentsInChildren<NpcBodyAdapter>(true))
                    npc.Initialize(_root.Session.ActiveLoop);
                foreach(var hazard in sceneRoot.GetComponentsInChildren<FallingHazardAdapter>(true))
                    { hazard.Initialize(_root.Session.ActiveLoop.FallingHazards,_root.EntityPresentations); hazard.InitializeGameplayPause(_root.GameplayPause); }
            }

            // Restore the player before held items/cameras are used. The scene remains a view of the saved world.
            foreach(var sceneRoot in scene.GetRootGameObjects())
                foreach(var rig in sceneRoot.GetComponentsInChildren<FirstPersonPlayerRig>(true))
                {
                    rig.InitializeGameplayPause(_root.GameplayPause);
                    rig.GetComponent<PastFuture.UnityAdapters.Player.PlayerMotor>().InitializeGameplayPause(_root.GameplayPause);
                    var entity=rig.GetComponent<PastFuture.UnityAdapters.Entities.EntityView>();
                    var state=_root.Loop.PlayerPoses.Current;
                    if(state==null||entity==null||!entity.IsBound||entity.EntityId!=state.Actor)continue;
                    var reporter=rig.GetComponent<PlayerPoseReporter>();
                    if(reporter==null)reporter=rig.gameObject.AddComponent<PlayerPoseReporter>();
                    reporter.Initialize(_root.Loop.PlayerPoses,_root.EntityPresentations);
                    reporter.InitializeGameplayPause(_root.GameplayPause);
                }

            // Players last, so that held items found in the Domain can be shown on the new rig.
            foreach (var root in scene.GetRootGameObjects())
            {
                _playerBuffer.Clear();
                root.GetComponentsInChildren(true, _playerBuffer);
                foreach (var player in _playerBuffer)
                {
                    player.Initialize(_root.Items, _root.EntityPresentations);
                }

                _telekinesisBuffer.Clear();
                root.GetComponentsInChildren(true, _telekinesisBuffer);
                foreach (var player in _telekinesisBuffer)
                {
                    player.Initialize(_root.Telekinesis, _root.EntityPresentations);
                    player.InitializeGameplayPause(_root.GameplayPause);
                }

                // Start-room choice of the active loop (ADR-601).
                _selectionBuffer.Clear();
                root.GetComponentsInChildren(true, _selectionBuffer);
                foreach (var selection in _selectionBuffer)
                {
                    selection.Initialize(_root.Loop.Abilities);
                }

                _loopControlsBuffer.Clear();
                root.GetComponentsInChildren(true, _loopControlsBuffer);
                foreach (var controls in _loopControlsBuffer)
                {
                    controls.Initialize(_root.LoopTermination);
                }

                _saveControlsBuffer.Clear();
                root.GetComponentsInChildren(true, _saveControlsBuffer);
                foreach (var controls in _saveControlsBuffer)
                {
                    controls.Initialize(_root);
                }

                // Development overlay of the play scene (ADR-598): reads the active loop, never writes it.
                foreach (var overlay in root.GetComponentsInChildren<PastFuture.Presentation.Debugging.DebugWorldOverlay>(true))
                {
                    overlay.Initialize(_root.Loop);
                }
            }

            foreach (var sceneRoot in scene.GetRootGameObjects())
                foreach (var panel in sceneRoot.GetComponentsInChildren<PlayerNotebookPanel>(true))
                {
                    var entity = panel.GetComponent<PastFuture.UnityAdapters.Entities.EntityView>();
                    if (entity == null || !entity.IsBound || entity.EntityId != _root.Loop.Protagonist) continue;
                    // ADR-605: talking/reading of the loop's investigation, with the protagonist's own reader (inert without one).
                    var investigation = panel.GetComponent<PlayerInvestigation>() ?? panel.gameObject.AddComponent<PlayerInvestigation>();
                    investigation.Initialize(_root.Loop.Investigation, _root.Items, _root.Loop.Knowledge.ForActor(_root.Loop.Protagonist).Reader);
                    var commerce = panel.GetComponent<PlayerCommerce>() ?? panel.gameObject.AddComponent<PlayerCommerce>();
                    commerce.Initialize(_root.Loop.Commerce);
                    var precognition = panel.GetComponent<PlayerPrecognition>() ?? panel.gameObject.AddComponent<PlayerPrecognition>();
                    precognition.Initialize(_root.Loop.Precognition, _root.PrecognitionPreview, _root.GameplayPause);
                    var wind = panel.GetComponent<PlayerAerokinesis>() ?? panel.gameObject.AddComponent<PlayerAerokinesis>();
                    wind.Initialize(_root.Loop.Aerokinesis, _root.EntityPresentations, _root.GameplayPause);
                    var timeControl = panel.GetComponent<PlayerTimeControl>() ?? panel.gameObject.AddComponent<PlayerTimeControl>();
                    timeControl.Initialize(_root.Loop.TimeControl, _root.EntityPresentations, _root.GameplayPause);
                    var xray = panel.GetComponent<PlayerXRay>() ?? panel.gameObject.AddComponent<PlayerXRay>();
                    xray.Initialize(_root.Loop.XRay, _root.EntityPresentations, _root.GameplayPause);
                    var memory = panel.GetComponent<PlayerMemoryReading>() ?? panel.gameObject.AddComponent<PlayerMemoryReading>();
                    memory.Initialize(_root.Loop.MemoryReading, _root.GameplayPause);
                    var past = panel.GetComponent<PlayerRetrocognition>() ?? panel.gameObject.AddComponent<PlayerRetrocognition>();
                    past.Initialize(_root.Loop.Retrocognition, _root.GameplayPause);
                    var invisibility = panel.GetComponent<PlayerInvisibility>() ?? panel.gameObject.AddComponent<PlayerInvisibility>();
                    invisibility.Initialize(_root.Loop.Invisibility, _root.Loop.Investigation, _root.GameplayPause);
                    var devices = panel.GetComponent<PlayerDevices>() ?? panel.gameObject.AddComponent<PlayerDevices>();
                    devices.Initialize(_root.Loop.Devices, _root.GameplayPause);
                    var facilities = panel.GetComponent<PlayerFacilities>() ?? panel.gameObject.AddComponent<PlayerFacilities>();
                    facilities.Initialize(_root.Loop.Facilities, _root.GameplayPause);
                    var transit = panel.GetComponent<PlayerTransit>() ?? panel.gameObject.AddComponent<PlayerTransit>();
                    transit.Initialize(_root.Loop.Transit, _root.GameplayPause);
                    var traffic = panel.GetComponent<PlayerTraffic>() ?? panel.gameObject.AddComponent<PlayerTraffic>();
                    traffic.Initialize(_root.Loop.VehicleRun);
                    panel.Initialize(_root.Notebook, new PastFuture.Application.Knowledge.PlayerHudReader(_root.Loop, _root.Items, _root.Telekinesis));
                }

            _itemBuffer.Clear();
            _reporterBuffer.Clear();
            _playerBuffer.Clear();
            _telekinesisBuffer.Clear();
            _loopControlsBuffer.Clear();
            _saveControlsBuffer.Clear();
            _selectionBuffer.Clear();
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

        private void ShowAtRestingPosition(ItemView item)
        {
            var entity = item.Entity.EntityId;
            if(_root.World.Items.TryGetSpatial(entity,out _))return;
            if (_root.Items.TryGetPlacement(entity, out var placement) && placement.Equals(ItemPlacement.InWorld)
                && _root.Items.TryGetRestingPosition(entity, out var rest))
            {
                item.ShowInWorld(new UnityEngine.Vector3(rest.X, rest.Y, rest.Z), item.transform.rotation);
            }
        }

        private void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            InitializeScene(scene);
        }
    }
}
