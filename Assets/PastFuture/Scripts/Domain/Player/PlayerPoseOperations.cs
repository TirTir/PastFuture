using PastFuture.Domain.Entities;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
namespace PastFuture.Domain.Player
{
    public static class PlayerPoseOperations
    {
        public static WorldOperation Initialize(EntityId actor,PlayerPose pose)=>new InitializeOperation(actor,pose);
        public static WorldOperation Record(EntityId actor,PlayerPose pose,long sequence,GameTime observedAt)=>new RecordOperation(actor,pose,sequence,observedAt);
        /// <summary>
        /// The world puts the player at <paramref name="pose"/> (ADR-633, an arrest). Observations made at or before this moment
        /// no longer change the pose: they saw the body before it was moved.
        /// </summary>
        public static WorldOperation Relocate(EntityId actor,PlayerPose pose)=>new RelocateOperation(actor,pose);
        private static void Replace(RuntimeWorldState w,WorldOperationContext c,PlayerPoseState state)
        {
            var before=w.PlayerPose.Current;w.PlayerPose.Set(state);c.RecordUndo(()=>w.PlayerPose.Set(before));
            c.Emit(WorldEventType.PlayerPoseRecorded,state.Actor);
        }
        private sealed class InitializeOperation:WorldOperation
        {
            private readonly EntityId _actor;private readonly PlayerPose _pose;
            public InitializeOperation(EntityId actor,PlayerPose pose){_actor=actor;_pose=pose;}
            internal override WorldRuleViolation Apply(RuntimeWorldState w,WorldOperationContext c)
            {
                if(w.PlayerPose.Current!=null||_pose==null||w.LoopState.Protagonist!=_actor
                    ||!w.Entities.TryGetKind(_actor,out var kind)||kind!=EntityKind.Actor)return WorldRuleViolation.InvalidPlayerPose;
                Replace(w,c,new PlayerPoseState(_actor,_pose,_pose,0,c.Time));return WorldRuleViolation.None;
            }
        }
        private sealed class RecordOperation:WorldOperation
        {
            private readonly EntityId _actor;private readonly PlayerPose _pose;private readonly long _sequence;private readonly GameTime _observedAt;
            public RecordOperation(EntityId actor,PlayerPose pose,long sequence,GameTime observedAt){_actor=actor;_pose=pose;_sequence=sequence;_observedAt=observedAt;}
            internal override WorldRuleViolation Apply(RuntimeWorldState w,WorldOperationContext c)
            {
                var state=w.PlayerPose.Current;
                if(state==null||state.Actor!=_actor||w.LoopState.Protagonist!=_actor||_pose==null||_sequence<=state.Sequence||_sequence==long.MaxValue
                    ||_observedAt<state.ObservedAt||_observedAt>c.Time)return WorldRuleViolation.InvalidPlayerPose;
                if(w.Health.IsDead(_actor))return WorldRuleViolation.ActorDead;
                if(w.LoopState.IsTerminationRequested)return WorldRuleViolation.LoopAlreadyTerminating;
                if(state.Relocations>0&&_observedAt<=state.RelocatedAt)return WorldRuleViolation.None;
                // An identical idle pose is not a world change. Reception sequence still advances in the scoped service.
                if(state.Pose.Equals(_pose))return WorldRuleViolation.None;
                Replace(w,c,new PlayerPoseState(_actor,state.InitialPose,_pose,_sequence,_observedAt,state.Relocations,state.RelocatedAt));return WorldRuleViolation.None;
            }
        }
        private sealed class RelocateOperation:WorldOperation
        {
            private readonly EntityId _actor;private readonly PlayerPose _pose;
            public RelocateOperation(EntityId actor,PlayerPose pose){_actor=actor;_pose=pose;}
            internal override WorldRuleViolation Apply(RuntimeWorldState w,WorldOperationContext c)
            {
                var state=w.PlayerPose.Current;
                if(state==null||state.Actor!=_actor||w.LoopState.Protagonist!=_actor||_pose==null||c.Time<state.ObservedAt)return WorldRuleViolation.InvalidPlayerPose;
                if(w.Health.IsDead(_actor))return WorldRuleViolation.ActorDead;
                Replace(w,c,new PlayerPoseState(_actor,state.InitialPose,_pose,state.Sequence,c.Time,checked(state.Relocations+1),c.Time));return WorldRuleViolation.None;
            }
        }
    }
}
