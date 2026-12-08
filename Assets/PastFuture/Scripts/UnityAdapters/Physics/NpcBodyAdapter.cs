using System;
using PastFuture.Application.Loops;
using PastFuture.UnityAdapters.Entities;

namespace PastFuture.UnityAdapters.Physics
{
    /// <summary>Fixture collider follows the one logical NPC position. No NavMesh or second movement authority.</summary>
    [UnityEngine.DisallowMultipleComponent]
    [UnityEngine.RequireComponent(typeof(EntityView),typeof(UnityEngine.Rigidbody))]
    public sealed class NpcBodyAdapter : UnityEngine.MonoBehaviour
    {
        private LoopRuntime _loop;
        private EntityView _entity;
        private UnityEngine.Rigidbody _body;
        public void Initialize(LoopRuntime loop)
        {
            _loop=loop??throw new ArgumentNullException(nameof(loop));
            _entity=GetComponent<EntityView>(); _body=GetComponent<UnityEngine.Rigidbody>();
            if(!_entity.IsBound||!loop.World.Npcs.TryGet(_entity.EntityId,out _))throw new ArgumentException("A bound NPC is required.");
            _body.isKinematic=true; _body.useGravity=false; Step();
        }
        private void FixedUpdate()=>Step();
        public void Step()
        {
            if(_loop==null||!_loop.IsActive||!_entity.IsBound||!_loop.World.Npcs.TryGet(_entity.EntityId,out var state))return;
            var p=state.PositionAt(_loop.Simulation.Now);
            _body.position=new UnityEngine.Vector3(p.X,p.Y,p.Z);
        }
    }
}
