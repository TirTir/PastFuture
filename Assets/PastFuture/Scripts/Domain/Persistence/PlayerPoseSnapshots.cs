using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
namespace PastFuture.Domain.Persistence
{
    public sealed class PlayerPoseValuesData
    {
        public PositionData Position { get; set; }
        public float Yaw { get; set; }
        public float Pitch { get; set; }
        public PositionData Velocity { get; set; }
    }
    public sealed class PlayerPoseData
    {
        public long Actor { get; set; }
        public PlayerPoseValuesData Initial { get; set; }
        public PlayerPoseValuesData Pose { get; set; }
        public long Sequence { get; set; }
        public long ObservedAt { get; set; }
        /// <summary>World schema 29 (ADR-633).</summary>
        public long Relocations { get; set; }
        public long RelocatedAt { get; set; }
    }
    internal static class PlayerPoseSnapshots
    {
        private static PlayerPoseValuesData Pose(PlayerPose p)=>new PlayerPoseValuesData{Position=new PositionData{X=p.Position.X,Y=p.Position.Y,Z=p.Position.Z},Yaw=p.Yaw,Pitch=p.Pitch,
                Velocity=new PositionData{X=p.Velocity.X,Y=p.Velocity.Y,Z=p.Velocity.Z}};
        private static PlayerPose Pose(PlayerPoseValuesData d)
        {
            WorldSnapshot.Require(d,"player pose values");
            var p=WorldSnapshot.Require(d.Position,"player position");var v=WorldSnapshot.Require(d.Velocity,"player velocity");
            return new PlayerPose(new WorldPosition(p.X,p.Y,p.Z),d.Yaw,d.Pitch,new WorldPosition(v.X,v.Y,v.Z));
        }
        internal static PlayerPoseData Capture(PlayerPoseStore store)
        {
            var s=store.Current;if(s==null)return null;
            return new PlayerPoseData{Actor=s.Actor.Value,Initial=Pose(s.InitialPose),Pose=Pose(s.Pose),Sequence=s.Sequence,ObservedAt=s.ObservedAt.Milliseconds,
                Relocations=s.Relocations,RelocatedAt=s.RelocatedAt.Milliseconds};
        }
        internal static void Restore(PlayerPoseStore store,PlayerPoseData d)
        {
            if(d==null)return;
            try{store.Set(new PlayerPoseState(new EntityId(d.Actor),Pose(d.Initial),Pose(d.Pose),d.Sequence,new GameTime(d.ObservedAt),d.Relocations,new GameTime(d.RelocatedAt)));}
            catch(System.ArgumentException e){throw new SnapshotException("Invalid player pose snapshot.",e);}
        }
        internal static void Validate(RuntimeWorldState w,List<string> errors)
        {
            var s=w.PlayerPose.Current;if(s==null)return;
            if(s.Actor!=w.LoopState.Protagonist||!w.Entities.TryGetKind(s.Actor,out var kind)||kind!=EntityKind.Actor||s.Sequence<0||s.Sequence==long.MaxValue||s.ObservedAt>w.LastCommitTime
                ||(s.Sequence==0&&s.Relocations==0&&(s.ObservedAt!=GameTime.Start||!s.Pose.Equals(s.InitialPose)))||(w.Health.TryGetDeath(s.Actor,out var death)&&s.ObservedAt>death.Time))
                errors.Add("Invalid player pose owner/sequence/time.");
        }
    }
}
