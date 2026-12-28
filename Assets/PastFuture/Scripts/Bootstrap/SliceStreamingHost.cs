using System;
using System.Collections.Generic;
using PastFuture.Application.Streaming;
using PastFuture.Application.Loops;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Presentation.Player;
using PastFuture.UnityAdapters.Entities;
using PastFuture.UnityAdapters.Items;
using PastFuture.UnityAdapters.Player;
using UnityEngine.SceneManagement;

namespace PastFuture.Bootstrap
{
    /// <summary>One owner serializes teardown and replacement, including loads Unity cannot cancel. ADR-603.</summary>
    internal sealed class SliceStreamingHost : IDisposable
    {
        private readonly CompositionRoot _root;
        private readonly Func<IRegionSceneBackend> _backend;
        private SliceRuntime _current;
        private GameClock.HoldToken _pendingHold;
        private bool _replace, _closing;
        private readonly Scene _transitionScene;
        private UnityEngine.AsyncOperation _transitionUnload;
        public SliceStreamingHost(CompositionRoot root,Func<IRegionSceneBackend> backend)
        {
            _root=root;_backend=backend??throw new ArgumentNullException(nameof(backend));
            _transitionScene=SceneManager.CreateScene("StreamingTransition_"+Guid.NewGuid().ToString("N"));
            Rebuild();
        }
        public bool Ready=>!_replace&&_current!=null&&_current.Ready;
        public RegionStreamingPolicy Policy=>_current?.Policy;
        public string Error=>_current?.Error;
        public event Action<FirstPersonPlayerRig> PlayerReady;
        public void Retry()=>_current?.Retry();
        public void Rebuild()
        {
            if(_closing)return;
            _pendingHold?.Dispose();_pendingHold=_root.Simulation.HoldTime("Streaming.Restore");
            _replace=true;
            if(_transitionScene.isLoaded)SceneManager.SetActiveScene(_transitionScene);
            _current?.Close();
        }
        public void Step()
        {
            if(_closing){_current?.PollClose();return;}
            if(_replace)
            {
                if(_current!=null&&!_current.PollClose())return;
                _current=new SliceRuntime(_root,_backend(),_pendingHold,rig=>PlayerReady?.Invoke(rig));_pendingHold=null;_replace=false;
            }
            _current.Step();
        }
        public void Close()
        {_closing=true;_pendingHold?.Dispose();_pendingHold=null;_current?.Close();}
        public void Dispose()=>Close();
        public bool PollClose()
        {
            if(_current!=null&&!_current.PollClose())return false;
            if(_transitionUnload!=null)return _transitionUnload.isDone;
            if(_transitionScene.isLoaded&&SceneManager.sceneCount>1)
            {_transitionUnload=SceneManager.UnloadSceneAsync(_transitionScene);return false;}
            return true; // Unity requires one ordinary scene; an empty fallback may be the last one during shutdown.
        }

        private sealed class SliceRuntime
        {
            private readonly CompositionRoot _root;private readonly LoopRuntime _loop;private readonly IRegionSceneBackend _backend;
            private readonly Dictionary<EntityId,ItemView> _views=new Dictionary<EntityId,ItemView>();
            private readonly Dictionary<EntityId,UnityEngine.GameObject> _npcViews=new Dictionary<EntityId,UnityEngine.GameObject>();
            private readonly Dictionary<EntityId,UnityEngine.GameObject> _deviceViews=new Dictionary<EntityId,UnityEngine.GameObject>();
            private readonly Dictionary<EntityId,UnityEngine.GameObject> _facilityViews=new Dictionary<EntityId,UnityEngine.GameObject>();
            private UnityEngine.GameObject _cellDoor;
            private IRegionSceneOperation _operation;private RegionRequest _request;
            private bool _persistentLoaded,_closing;private GameClock.HoldToken _hold;
            private FirstPersonPlayerRig _rig;private readonly List<(RegionThreshold Threshold,UnityEngine.GameObject Guard)> _barriers=new List<(RegionThreshold,UnityEngine.GameObject)>();
            private UnityEngine.SceneManagement.Scene _persistent;
            private readonly Action<FirstPersonPlayerRig> _onReady;
            public SliceRuntime(CompositionRoot root,IRegionSceneBackend backend,GameClock.HoldToken hold,Action<FirstPersonPlayerRig> onReady)
            {_root=root;_loop=root.Loop;_backend=backend;_hold=hold;_onReady=onReady;Policy=new RegionStreamingPolicy(SliceRegions.Create());_operation=_backend.Load(SliceRegions.PersistentScene);}
            public RegionStreamingPolicy Policy { get; }
            public bool Ready { get; private set; }
            public string Error { get; private set; }
            public void Step()
            {
                if(_closing||_root.Loop!=_loop)return;
                if (_root.GameplayPause.IsPaused) return;
                if(_rig!=null)_rig.SetStreamingInputBlocked(Error!=null);
                if(!_persistentLoaded)
                {
                    if(!_operation.IsDone)return;
                    if(_operation.Error!=null){if(Error==null)ReportError(_operation.Error);return;}
                    _persistent=SceneManager.GetSceneByName(SliceRegions.PersistentScene);
                    foreach(var root in _persistent.GetRootGameObjects())
                        foreach(var rig in root.GetComponentsInChildren<FirstPersonPlayerRig>(true))_rig=rig;
                    if(_rig==null){Error="Player presentation is missing.";return;}
                    CreateBarrier();_persistentLoaded=true;_operation=null;
                }
                var pose=Ready?_rig.CaptureWorldPose():_loop.World.PlayerPose.Current.Pose;
                var pins=new HashSet<string>(StringComparer.Ordinal);
                foreach(var d in _loop.Definition.SpatialItems)
                {
                    if(HasNoBody(d.Item))continue;
                    var p=Ready&&_views.TryGetValue(d.Item,out var v)&&v!=null?v.GetComponent<ItemSpatialReporter>().Capture():State(d.Item).Pose;
                    var held=_loop.ItemSpatial.Placement(d.Item).Kind==ItemPlacementKind.HeldBy;
                    if(held||!p.Sleeping||_loop.World.Activations.TryGetActiveOnTarget(d.Item,out _))
                    {
                        pins.Add(SliceRegions.At(held?pose.Position:p.Position));
                        foreach(var region in Policy.Regions)if(region.Definition.Distance(p.Position)<=RegionStreamingPolicy.PreloadDistance)pins.Add(region.Definition.Id);
                    }
                }
                // ADR-634: the stop the bus goes to is loaded from the boarding on, not in the last second before the arrival.
                var ride=_loop.Transit.Ride;
                if(ride!=null)pins.Add(SliceRegions.At(_loop.Transit.Definition.FindTrip(ride.From,ride.Departs).To.Alight.Position));
                Policy.Update(pose.Position,SliceRegions.At(pose.Position),pins,UnityEngine.Time.realtimeSinceStartupAsDouble);
                if(_operation!=null)
                {
                    if(!_operation.IsDone){Barrier();return;}
                    if(_operation.Error!=null){Policy.Fail(_request,_operation.Error);ReportError(_operation.Error);_operation=null;_request=null;Barrier();return;}
                    if(_request.Load)
                    {
                        if(!Policy.Loaded(_request)||!Policy.Binding(_request))return;
                        if(!_backend.Activate(_request.Region.Scene)){Policy.Fail(_request,"Region activation failed.");Error="Region activation failed.";_request=null;_operation=null;return;}
                    }
                    Policy.Complete(_request);_request=null;_operation=null;
                }
                SyncItems(pose.Position);
                SyncNpcs();
                SyncDevices();
                SyncFacilities();
                SyncCellDoor();
                var critical=Policy.Get(SliceRegions.At(pose.Position));
                _rig.SetGroundMissing(Ready&&critical.Status!=RegionStatus.Active);
                var allMovingReady=true;
                foreach(var region in Policy.Regions)if(pins.Contains(region.Definition.Id)&&region.Status!=RegionStatus.Active)allMovingReady=false;
                if(!Ready&&critical.Status==RegionStatus.Active&&allMovingReady)
                {
                    _backend.Activate(SliceRegions.PersistentScene);
                    foreach(var pair in _views)
                    {
                        ApplySpatial(pair.Value,State(pair.Key).Pose);
                        pair.Value.GetComponent<ItemSpatialReporter>().enabled=true;
                    }
                    // Items already exist and have current bindings when the player restores held/control views.
                    using(var initializer=new ScenePresentationInitializer(_root,false))initializer.InitializeScene(_persistent);
                    Ready=true;_onReady?.Invoke(_rig);_hold?.Dispose();_hold=null;
                }
                if(Ready&&critical.Status==RegionStatus.Active)
                    SceneManager.SetActiveScene(SceneManager.GetSceneByName(critical.Definition.Scene));
                _request=Policy.Next();
                if(_request!=null)
                {
                    if(!_request.Load)
                    {
                        _loop.ItemSpatial.PrepareSave();
                        foreach(var pair in new List<KeyValuePair<EntityId,ItemView>>(_views))
                            if(SliceRegions.At(State(pair.Key).Pose.Position)==_request.Region.Id)Remove(pair.Key);
                        foreach(var npc in new List<EntityId>(_npcViews.Keys))
                            if(SliceRegions.At(NpcPosition(npc))==_request.Region.Id)RemoveNpc(npc);
                        foreach(var device in new List<EntityId>(_deviceViews.Keys))
                            if(SliceRegions.At(_loop.Definition.Devices.Find(device).Position)==_request.Region.Id)RemoveDevice(device);
                        foreach(var facility in new List<EntityId>(_facilityViews.Keys))
                            if(SliceRegions.At(_loop.Definition.FindFacility(facility).Entrance.Centre)==_request.Region.Id)RemoveFacility(facility);
                        var cell=_loop.Definition.Crime?.Custody;
                        if(cell!=null&&SliceRegions.At(cell.DoorCentre)==_request.Region.Id)RemoveCellDoor();
                    }
                    Policy.Begin(_request);
                    _operation=_request.Load?_backend.Load(_request.Region.Scene):_backend.Unload(_request.Region.Scene);
                }
                Barrier();
            }
            private ItemSpatialState State(EntityId id)
            {if(!_loop.ItemSpatial.TryGet(id,out var state))throw new InvalidOperationException("Missing spatial item.");return state;}
            /// <summary>A handed-over item is in someone's keeping (ADR-619) and a destroyed one is gone (ADR-650), and one that somebody keeps is out of sight (ADR-651): none has a body in the world or pins a region.</summary>
            private bool HasNoBody(EntityId id)=>_loop.ItemSpatial.Placement(id).Kind is ItemPlacementKind.SubmittedTo or ItemPlacementKind.Destroyed or ItemPlacementKind.KeptBy;
            private void ReportError(string error)
            {Error=error;if(_rig!=null)_rig.SetStreamingInputBlocked(true);UnityEngine.Debug.LogWarning("[PastFuture.Streaming] "+error);}
            private void SyncItems(WorldPosition player)
            {
                foreach(var d in _loop.Definition.SpatialItems)
                {
                    if(HasNoBody(d.Item)){Remove(d.Item);continue;}
                    if(_views.TryGetValue(d.Item,out var existing)&&existing!=null)continue;
                    var placement=_loop.ItemSpatial.Placement(d.Item);var pose=State(d.Item).Pose;
                    var region=SliceRegions.At(placement.Kind==ItemPlacementKind.HeldBy?player:pose.Position);
                    if(Policy.Get(region).Status!=RegionStatus.Active)continue;
                    var item=UnityEngine.GameObject.CreatePrimitive(UnityEngine.PrimitiveType.Cube);
                    item.name=(_loop.Definition.Investigation?.FindDocument(d.Item)!=null?"Document_":_loop.Definition.Commerce?.FindProduct(d.Item)!=null?"Product_":_loop.Definition.Devices?.Card?.Item==d.Item?"Record_":"Choice_")+d.Item.Value;item.SetActive(false);SceneManager.MoveGameObjectToScene(item,_persistent);
                    item.transform.localScale=Vector(d.Size);
                    var body=item.AddComponent<UnityEngine.Rigidbody>();
                    _loop.World.Items.TryGetMass(d.Item,out var mass);body.mass=(float)mass.Kilograms;
                    body.interpolation=UnityEngine.RigidbodyInterpolation.Interpolate;body.collisionDetectionMode=UnityEngine.CollisionDetectionMode.ContinuousDynamic;
                    var entity=item.AddComponent<EntityView>();entity.SetUnboundEntityId(d.Item);
                    var view=item.AddComponent<ItemView>();item.SetActive(true);entity.BindTo(_root.EntityPresentations);
                    ApplySpatial(view,pose);
                    var reporter=item.AddComponent<ItemSpatialReporter>();reporter.enabled=Ready;
                    reporter.InitializeGameplayPause(_root.GameplayPause);
                    reporter.Initialize(_loop.ItemSpatial,_root.EntityPresentations);_views.Add(d.Item,view);
                    if(!Ready)body.isKinematic=true;
                }
            }
            /// <summary>
            /// NPC views follow the one logical position (ADR-605, NpcBodyAdapter): created in an active region from the
            /// current world state, removed before their region unloads. A view is presentation, never an NPC's state.
            /// ADR-630: the body exists exactly while the NPC is at SLOD0 (<see cref="NpcSimulationLod"/>). An NPC that walks
            /// out of the active regions loses its body and one that walks into them gets it at its place on the route;
            /// neither changes the NPC.
            /// </summary>
            private void SyncNpcs()
            {
                foreach(var state in _loop.World.Npcs.GetAll())
                {
                    var p=state.PositionAt(_loop.Simulation.Now);
                    var detailed=NpcSimulationLod.For(_loop,Policy,state.Actor)==NpcSimulationLevel.Detailed;
                    if(_npcViews.TryGetValue(state.Actor,out var existing))
                    {
                        if(existing!=null&&detailed)continue;
                        if(existing!=null){RemoveNpc(state.Actor);continue;}
                        _npcViews.Remove(state.Actor);
                    }
                    if(!detailed)continue;
                    var npc=new UnityEngine.GameObject("NPC_"+state.Actor.Value);npc.SetActive(false);
                    SceneManager.MoveGameObjectToScene(npc,_persistent);npc.transform.position=Vector(p);
                    var collider=npc.AddComponent<UnityEngine.CapsuleCollider>();collider.height=2f;collider.radius=0.35f;collider.center=new UnityEngine.Vector3(0,1,0);
                    var body=npc.AddComponent<UnityEngine.Rigidbody>();body.isKinematic=true;body.useGravity=false;
                    var visual=UnityEngine.GameObject.CreatePrimitive(UnityEngine.PrimitiveType.Capsule);visual.name="Body";
                    UnityEngine.Object.Destroy(visual.GetComponent<UnityEngine.Collider>());
                    visual.transform.SetParent(npc.transform,false);visual.transform.localPosition=new UnityEngine.Vector3(0,1,0);visual.transform.localScale=new UnityEngine.Vector3(0.7f,1,0.7f);
                    var entity=npc.AddComponent<EntityView>();entity.SetUnboundEntityId(state.Actor);
                    var adapter=npc.AddComponent<PastFuture.UnityAdapters.Physics.NpcBodyAdapter>();
                    npc.SetActive(true);entity.BindTo(_root.EntityPresentations);adapter.Initialize(_loop);
                    _npcViews.Add(state.Actor,npc);
                }
            }
            /// <summary>Device views (ADR-618): fixed bodies created and removed with their region, like the NPC views.</summary>
            private void SyncDevices()
            {
                if(_loop.Definition.Devices==null)return;
                foreach(var device in _loop.Definition.Devices.Devices)
                {
                    if(_deviceViews.TryGetValue(device.Id,out var existing)&&existing!=null)continue;
                    _deviceViews.Remove(device.Id);
                    if(Policy.Get(SliceRegions.At(device.Position)).Status!=RegionStatus.Active)continue;
                    var body=UnityEngine.GameObject.CreatePrimitive(UnityEngine.PrimitiveType.Cube);
                    body.name="Device_"+device.Id.Value;body.SetActive(false);SceneManager.MoveGameObjectToScene(body,_persistent);
                    body.transform.position=Vector(device.Position);body.transform.localScale=Vector(device.Size);
                    var entity=body.AddComponent<EntityView>();entity.SetUnboundEntityId(device.Id);
                    var view=body.AddComponent<PastFuture.UnityAdapters.Devices.DeviceView>();
                    body.SetActive(true);entity.BindTo(_root.EntityPresentations);view.Initialize(_loop.Devices,device);
                    _deviceViews.Add(device.Id,body);
                }
            }
            /// <summary>Facility doors (ADR-629): fixed bodies created and removed with their region, like the device views.</summary>
            private void SyncFacilities()
            {
                foreach(var facility in _loop.Definition.Facilities)
                {
                    if(_facilityViews.TryGetValue(facility.Id,out var existing)&&existing!=null)continue;
                    _facilityViews.Remove(facility.Id);
                    if(Policy.Get(SliceRegions.At(facility.Entrance.Centre)).Status!=RegionStatus.Active)continue;
                    var door=new UnityEngine.GameObject("FacilityDoor_"+facility.Id.Value);door.SetActive(false);SceneManager.MoveGameObjectToScene(door,_persistent);
                    door.transform.position=PastFuture.UnityAdapters.Facilities.FacilityDoorView.Hinge(facility);
                    var entity=door.AddComponent<EntityView>();entity.SetUnboundEntityId(facility.Id);
                    var view=door.AddComponent<PastFuture.UnityAdapters.Facilities.FacilityDoorView>();
                    door.SetActive(true);entity.BindTo(_root.EntityPresentations);view.Initialize(_loop.Facilities,facility);
                    _facilityViews.Add(facility.Id,door);
                }
            }
            /// <summary>The holding cell's door (ADR-633): a fixed body with its region, like the facility doors, but no entity.</summary>
            private void SyncCellDoor()
            {
                var cell=_loop.Definition.Crime?.Custody;
                if(cell==null||_cellDoor!=null||Policy.Get(SliceRegions.At(cell.DoorCentre)).Status!=RegionStatus.Active)return;
                var door=new UnityEngine.GameObject("CellDoor");door.SetActive(false);SceneManager.MoveGameObjectToScene(door,_persistent);
                door.transform.position=PastFuture.UnityAdapters.Facilities.CellDoorView.Hinge(cell);
                var view=door.AddComponent<PastFuture.UnityAdapters.Facilities.CellDoorView>();
                door.SetActive(true);view.Initialize(_loop.Crime);
                _cellDoor=door;
            }
            private void RemoveCellDoor()
            {
                if(_cellDoor==null)return;
                _cellDoor.SetActive(false);UnityEngine.Object.Destroy(_cellDoor);_cellDoor=null;
            }
            private void RemoveFacility(EntityId id)
            {
                if(!_facilityViews.TryGetValue(id,out var view))return;
                if(view!=null){var entity=view.GetComponent<EntityView>();if(entity!=null&&entity.IsBound)_root.EntityPresentations.Unbind(entity.Binding);view.SetActive(false);UnityEngine.Object.Destroy(view);}
                _facilityViews.Remove(id);
            }
            private void RemoveDevice(EntityId id)
            {
                if(!_deviceViews.TryGetValue(id,out var view))return;
                if(view!=null){var entity=view.GetComponent<EntityView>();if(entity!=null&&entity.IsBound)_root.EntityPresentations.Unbind(entity.Binding);view.SetActive(false);UnityEngine.Object.Destroy(view);}
                _deviceViews.Remove(id);
            }
            private WorldPosition NpcPosition(EntityId npc)
            {_loop.World.Npcs.TryGet(npc,out var state);return state==null?default:state.PositionAt(_loop.Simulation.Now);}
            private void RemoveNpc(EntityId id)
            {
                if(!_npcViews.TryGetValue(id,out var view))return;
                if(view!=null){var entity=view.GetComponent<EntityView>();if(entity!=null&&entity.IsBound)_root.EntityPresentations.Unbind(entity.Binding);view.SetActive(false);UnityEngine.Object.Destroy(view);}
                _npcViews.Remove(id);
            }
            private void Remove(EntityId id)
            {
                if(!_views.TryGetValue(id,out var view))return;
                if(view!=null){_root.EntityPresentations.Unbind(view.Entity.Binding);view.gameObject.SetActive(false);UnityEngine.Object.Destroy(view.gameObject);}
                _views.Remove(id);
            }
            private static UnityEngine.Vector3 Vector(WorldPosition p)=>new UnityEngine.Vector3(p.X,p.Y,p.Z);
            private static void ApplySpatial(ItemView view,ItemSpatialPose pose)
            {
                var q=new UnityEngine.Quaternion(pose.Rotation.X,pose.Rotation.Y,pose.Rotation.Z,pose.Rotation.W);
                view.ShowInWorld(Vector(pose.Position),q);var body=view.GetComponent<UnityEngine.Rigidbody>();
                body.position=Vector(pose.Position);body.rotation=q;body.linearVelocity=Vector(pose.Velocity);body.angularVelocity=Vector(pose.AngularVelocity);
                if(pose.Sleeping)body.Sleep();
            }
            private void CreateBarrier()
            {
                // One guard per doorway (ADR-603 room door, ADR-628 lane south door). The first keeps its original name.
                foreach(var threshold in SliceRegions.Thresholds())
                {
                    var guard=UnityEngine.GameObject.CreatePrimitive(UnityEngine.PrimitiveType.Cube);
                    guard.name=_barriers.Count==0?"RegionBoundaryGuard":"RegionBoundaryGuard_"+threshold.RegionA+"_"+threshold.RegionB;
                    SceneManager.MoveGameObjectToScene(guard,_persistent);guard.transform.position=Vector(threshold.Centre);
                    guard.transform.localScale=Vector(threshold.Size);_barriers.Add((threshold,guard));
                }
            }
            private void Barrier()
            {
                foreach(var (threshold,guard) in _barriers)
                {
                    if(guard==null)continue;
                    guard.SetActive(!Ready||_loop.World.Abilities.Status!=AbilitySelectionStatus.Completed
                        ||Policy.Get(threshold.RegionA).Status!=RegionStatus.Active||Policy.Get(threshold.RegionB).Status!=RegionStatus.Active);
                }
            }
            public void Retry()
            {
                Error=null;
                if(!_persistentLoaded){_operation=_backend.Load(SliceRegions.PersistentScene);return;}
                foreach(var region in Policy.Regions)if(region.Status==RegionStatus.Faulted)Policy.Retry(region.Definition.Id);
            }
            public void Close()
            {
                if(_closing)return;_closing=true;Ready=false;Policy.Dispose();_hold?.Dispose();_hold=null;
                foreach(var id in new List<EntityId>(_views.Keys))Remove(id);
                foreach(var id in new List<EntityId>(_npcViews.Keys))RemoveNpc(id);
                foreach(var id in new List<EntityId>(_deviceViews.Keys))RemoveDevice(id);
                foreach(var id in new List<EntityId>(_facilityViews.Keys))RemoveFacility(id);
                RemoveCellDoor();
                _backend.Close();
            }
            public bool PollClose()=>_backend.PollClose();
        }
    }
}
