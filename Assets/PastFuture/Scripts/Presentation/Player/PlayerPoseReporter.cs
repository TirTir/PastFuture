using System;
using PastFuture.Application.Entities;
using PastFuture.Application.Player;
using PastFuture.Domain.Player;
using PastFuture.UnityAdapters.Entities;
namespace PastFuture.Presentation.Player
{
    /// <summary>
    /// Restores once on binding, then reports actual motor/rig state after movement and look have run. When the world moved
    /// the player (ADR-633: an arrest puts it in the cell) the rig is put at the world's pose before anything is reported.
    /// </summary>
    [UnityEngine.DisallowMultipleComponent]
    [UnityEngine.RequireComponent(typeof(FirstPersonPlayerRig),typeof(EntityView))]
    [UnityEngine.DefaultExecutionOrder(100)]
    public sealed class PlayerPoseReporter:UnityEngine.MonoBehaviour
    {
        private PastFuture.Application.Knowledge.IGameplayPauseState _pause;
        public void InitializeGameplayPause(PastFuture.Application.Knowledge.IGameplayPauseState pause) => _pause = pause;
        private PlayerPoseService _service;
        private IEntityPresentationRegistry _registry;
        private EntityBinding _binding;
        private EntityView _entity;
        private FirstPersonPlayerRig _rig;
        private PlayerPose _lastSubmitted;
        private long _relocations;
        public void Initialize(PlayerPoseService service,IEntityPresentationRegistry registry)
        {
            _entity=GetComponent<EntityView>();_rig=GetComponent<FirstPersonPlayerRig>();
            if(ReferenceEquals(service,_service)&&ReferenceEquals(registry,_registry)&&_entity.IsBound&&_binding.Equals(_entity.Binding))return;
            if(_service!=null)_service.UnregisterCheckpointSource(_binding,_registry);
            if(service==null||registry==null||!_entity.IsBound||service.Current==null||service.Current.Actor!=_entity.EntityId)
                throw new ArgumentException("A current player pose binding is required.");
            _service=service;_registry=registry;_binding=_entity.Binding;_lastSubmitted=null;
            _rig.RestoreWorldPose(service.Current.Pose);_relocations=service.Current.Relocations;
            service.RegisterCheckpointSource(_binding,registry,_rig.CaptureWorldPose);
        }
        private void LateUpdate()=>Report();
        public void Report()
        {
            if(_service!=null&&_service.Current!=null&&_service.Current.Relocations!=_relocations)
            {_relocations=_service.Current.Relocations;_rig.RestoreWorldPose(_service.Current.Pose);_lastSubmitted=_service.Current.Pose;}
            if(_pause?.IsPaused == true || _service==null||!_service.IsActive||!_entity.IsBound||!_binding.Equals(_entity.Binding))return;
            var pose=_rig.CaptureWorldPose();if(pose.Equals(_lastSubmitted))return;
            var result=_service.Observe(new PlayerPoseObservation(_service.Context,_binding,_service.IssueSequence(),pose),_registry);
            if(result.IsAccepted)_lastSubmitted=pose;
        }
        private void OnDestroy(){if(_service!=null)_service.UnregisterCheckpointSource(_binding,_registry);}
    }
}
