using PastFuture.Application.Abilities;
using PastFuture.Application.Commands;
using PastFuture.Application.Entities;
using PastFuture.Application.Knowledge;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Spatial;
using PastFuture.UnityAdapters.Entities;

namespace PastFuture.Presentation.Player
{
    [UnityEngine.DisallowMultipleComponent]
    public sealed class PlayerAerokinesis : UnityEngine.MonoBehaviour
    {
        private AerokinesisService _wind;
        private IEntityPresentationRegistry _registry;
        private IGameplayPauseState _pause;
        private FirstPersonPlayerRig _rig;
        private PlayerLoopControls _loops;
        private EntityView _actor;
        private UnityEngine.Transform _eye;
        private CommandId _pending;
        public CommandReceipt LastReceipt { get; private set; }
        public string NoticeText
        {
            get
            {
                var burst=_wind?.Latest;
                if(burst==null)return null;
                var prefix=burst.IsInitial?"첫 바람 · ":"돌풍 · ";
                switch(burst.Status)
                {
                    case WindBurstStatus.Requested:return prefix+"바람 적용 대기 중";
                    case WindBurstStatus.Applied:return prefix+$"주변 물체 {burst.Targets.Count}개에 바람을 보냈습니다.";
                    case WindBurstStatus.NoTargets:return prefix+"바람을 받을 수 있는 물체가 없습니다.";
                    case WindBurstStatus.TargetLimit:return prefix+"범위 안의 대상이 너무 많아 적용하지 못했습니다.";
                    default:return prefix+"물체 상태가 바뀌어 처리를 중단했습니다. 다시 시도할 수 있습니다.";
                }
            }
        }
        public void Initialize(AerokinesisService wind,IEntityPresentationRegistry registry,IGameplayPauseState pause)
        {
            _wind=wind;_registry=registry;_pause=pause;_rig=GetComponent<FirstPersonPlayerRig>();
            _loops=GetComponent<PlayerLoopControls>();_actor=GetComponent<EntityView>();_eye=GetComponentInChildren<UnityEngine.Camera>(true).transform;
            _pending=CommandId.None;LastReceipt=null;
        }
        private void Update()
        {
            if(_wind==null)return;
            if(_pending.IsValid&&_wind.TryGetReceipt(_pending,out var receipt)) { LastReceipt=receipt;_pending=CommandId.None; }
            if(_pause?.IsPaused==true||_rig==null||_rig.IsStreamingInputBlocked||_rig.IsNotebookInputBlocked||_rig.IsInputResumePending
                ||(_loops!=null&&_loops.IsAskingToRestart)||!_rig.AbilityPressedThisFrame||!_wind.IsAvailable||_wind.Pending!=null||_pending.IsValid)return;
            var result=_wind.Activate(_actor.Binding,Position(_rig.transform.position),Position(_eye.position),Position(_eye.forward),_registry);
            if(result.IsAccepted)_pending=result.Id;
        }
        private static WorldPosition Position(UnityEngine.Vector3 p)=>new WorldPosition(p.x,p.y,p.z);
    }
}
