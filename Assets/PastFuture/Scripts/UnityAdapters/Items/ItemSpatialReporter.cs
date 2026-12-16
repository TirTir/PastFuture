using PastFuture.Application.Entities;
using PastFuture.Application.Items;
using PastFuture.Domain.Items;
using PastFuture.Domain.Spatial;
using PastFuture.UnityAdapters.Entities;

namespace PastFuture.UnityAdapters.Items
{
    [UnityEngine.DefaultExecutionOrder(90)]
    [UnityEngine.RequireComponent(typeof(ItemView))]
    public sealed class ItemSpatialReporter : UnityEngine.MonoBehaviour
    {
        private PastFuture.Application.Knowledge.IGameplayPauseState _pause;
        public void InitializeGameplayPause(PastFuture.Application.Knowledge.IGameplayPauseState pause) => _pause = pause;
        private ItemSpatialService _service; private IEntityPresentationRegistry _registry;
        private EntityBinding _binding;private ItemView _view;private UnityEngine.Rigidbody _body;
        private ItemSpatialPose _last;
        public void Initialize(ItemSpatialService service,IEntityPresentationRegistry registry)
        {
            _view=GetComponent<ItemView>();_body=GetComponent<UnityEngine.Rigidbody>();
            if(_service==service&&_binding.Equals(_view.Entity.Binding))return;
            Release();_service=service;_registry=registry;_binding=_view.Entity.Binding;
            service.Register(_binding,registry,Capture);
        }
        private static WorldPosition Vector(UnityEngine.Vector3 v)=>new WorldPosition(v.x,v.y,v.z);
        public ItemSpatialPose Capture()
        {
            var sleeping=_body.IsSleeping()&&!_view.IsShownHeld&&!_view.IsUnderTelekinesis&&!_view.IsTimeStopped;
            var q=_view.IsShownHeld?transform.rotation:_body.rotation;
            var position=_view.IsShownHeld?transform.position:_body.position;
            var velocity=_body.isKinematic||sleeping?UnityEngine.Vector3.zero:_body.linearVelocity;
            var angular=_body.isKinematic||sleeping?UnityEngine.Vector3.zero:_body.angularVelocity;
            return new ItemSpatialPose(Vector(position),new WorldRotation(q.x,q.y,q.z,q.w),Vector(velocity),Vector(angular),sleeping);
        }
        private void LateUpdate()
        {
            if(_pause?.IsPaused == true || _service==null||!_service.IsActive||!_registry.IsCurrent(_binding))return;
            var pose=Capture();
            if(pose.Equals(_last)&&_service.TryGet(_binding.EntityId,out var current)&&current.Pose.Equals(pose))return;
            var result=_service.Observe(new ItemSpatialObservation(_service.Context,_binding,_service.IssueSequence(_binding.EntityId),_service.Placement(_binding.EntityId),pose),_registry);
            if(result.IsAccepted)_last=pose;
        }
        private void Release(){if(_service!=null)_service.Unregister(_binding,_registry);_service=null;}
        private void OnDestroy()=>Release();
    }
}
