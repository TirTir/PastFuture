using System;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Player
{
    /// <summary>Actual feet position, body/gaze angles and motor velocity in real metres/seconds. No input or camera settings.</summary>
    public sealed class PlayerPose : IEquatable<PlayerPose>
    {
        public PlayerPose(WorldPosition position,float yaw,float pitch,WorldPosition velocity)
        {
            if(float.IsNaN(yaw)||float.IsInfinity(yaw)||yaw<0||yaw>=360||float.IsNaN(pitch)||float.IsInfinity(pitch)||pitch < -90||pitch > 90)
                throw new ArgumentException("Invalid player orientation.");
            Position=position;Yaw=yaw;Pitch=pitch;Velocity=velocity;
        }
        public WorldPosition Position { get; }
        public float Yaw { get; }
        public float Pitch { get; }
        public WorldPosition Velocity { get; }
        public bool Equals(PlayerPose other)=>other!=null&&Position.Equals(other.Position)&&Yaw==other.Yaw&&Pitch==other.Pitch&&Velocity.Equals(other.Velocity);
        public override bool Equals(object obj)=>Equals(obj as PlayerPose);
        public override int GetHashCode()=>HashCode.Combine(Position,Yaw,Pitch,Velocity);
        public static PlayerPose At(WorldPosition position,float yaw=0,float pitch=0)=>new PlayerPose(position,yaw,pitch,new WorldPosition(0,0,0));
    }
    public sealed class PlayerPoseState
    {
        internal PlayerPoseState(EntityId actor,PlayerPose initialPose,PlayerPose pose,long sequence,GameTime observedAt,long relocations=0,GameTime relocatedAt=default)
        {
            if(relocations<0||(relocations==0&&relocatedAt!=default(GameTime))||relocatedAt>observedAt)throw new ArgumentException("Invalid player relocation.");
            Actor=actor;InitialPose=initialPose??throw new ArgumentNullException(nameof(initialPose));Pose=pose??throw new ArgumentNullException(nameof(pose));Sequence=sequence;ObservedAt=observedAt;
            Relocations=relocations;RelocatedAt=relocatedAt;
        }
        public EntityId Actor { get; }
        public PlayerPose InitialPose { get; }
        public PlayerPose Pose { get; }
        public long Sequence { get; }
        public GameTime ObservedAt { get; }
        /// <summary>How often the world put the player somewhere (ADR-633: an arrest), and when it last did. The rig follows a change.</summary>
        public long Relocations { get; }
        public GameTime RelocatedAt { get; }
    }
    public sealed class PlayerPoseStore
    {
        internal PlayerPoseStore() { }
        public PlayerPoseState Current { get; private set; }
        internal void Set(PlayerPoseState state)=>Current=state;
    }
}
