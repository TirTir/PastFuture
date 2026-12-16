using System;
using System.Collections.Generic;
using PastFuture.Domain.Items;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Persistence
{
    public sealed class RotationData
    { public float X { get; set; } public float Y { get; set; } public float Z { get; set; } public float W { get; set; } }
    public sealed class ItemSpatialPoseData
    {
        public PositionData Position { get; set; }
        public RotationData Rotation { get; set; }
        public PositionData Velocity { get; set; }
        public PositionData AngularVelocity { get; set; }
        public bool Sleeping { get; set; }
    }
    public sealed class ItemSpatialData
    {
        public ItemSpatialPoseData Initial { get; set; }
        public ItemSpatialPoseData Pose { get; set; }
        public long Sequence { get; set; }
        public long ObservedAt { get; set; }
    }
    internal static class ItemSpatialSnapshots
    {
        private static PositionData Data(WorldPosition p)=>new PositionData{X=p.X,Y=p.Y,Z=p.Z};
        private static WorldPosition Position(PositionData p)
        {WorldSnapshot.Require(p,"spatial vector");return new WorldPosition(p.X,p.Y,p.Z);}
        internal static ItemSpatialPoseData Data(ItemSpatialPose p)=>new ItemSpatialPoseData
        {Position=Data(p.Position),Rotation=new RotationData{X=p.Rotation.X,Y=p.Rotation.Y,Z=p.Rotation.Z,W=p.Rotation.W},Velocity=Data(p.Velocity),AngularVelocity=Data(p.AngularVelocity),Sleeping=p.Sleeping};
        internal static ItemSpatialPose Pose(ItemSpatialPoseData p)
        {WorldSnapshot.Require(p,"item spatial pose");var r=WorldSnapshot.Require(p.Rotation,"spatial rotation");return new ItemSpatialPose(Position(p.Position),new WorldRotation(r.X,r.Y,r.Z,r.W),Position(p.Velocity),Position(p.AngularVelocity),p.Sleeping);}
        internal static ItemSpatialData Capture(ItemSpatialState s)=>s==null?null:new ItemSpatialData{Initial=Data(s.Initial),Pose=Data(s.Pose),Sequence=s.Sequence,ObservedAt=s.ObservedAt.Milliseconds};
        internal static ItemSpatialState Restore(ItemSpatialData d)=>d==null?null:new ItemSpatialState(Pose(d.Initial),Pose(d.Pose),d.Sequence,new GameTime(d.ObservedAt));
        internal static void Validate(RuntimeWorldState w,List<string> errors)
        {
            foreach(var item in w.Items.GetItemsSorted())
            {
                if(!w.Items.TryGetSpatial(item,out var s))continue;
                w.Items.TryGetPlacement(item,out var placement);
                if(s.Sequence<0 || s.Sequence==long.MaxValue || s.ObservedAt>w.LastCommitTime || w.FallingHazards.TryGet(item,out _)
                    || (s.Sequence==0 && (s.ObservedAt!=GameTime.Start || !s.Pose.Equals(s.Initial))))errors.Add("Invalid item spatial sequence/time/owner.");
                // Placement changes can precede the next physics observation. Rest queries also check placement/control.
            }
        }
    }
}
