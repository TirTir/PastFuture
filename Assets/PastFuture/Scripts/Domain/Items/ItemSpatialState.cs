using System;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Items
{
    public readonly struct WorldRotation : IEquatable<WorldRotation>
    {
        public WorldRotation(float x, float y, float z, float w)
        {
            var norm = (double)x*x + (double)y*y + (double)z*z + (double)w*w;
            if (double.IsNaN(norm) || double.IsInfinity(norm) || Math.Abs(norm-1) > 0.001)
                throw new ArgumentException("Rotation must be a finite unit quaternion.");
            X=x; Y=y; Z=z; W=w;
        }
        public float X { get; }
        public float Y { get; }
        public float Z { get; }
        public float W { get; }
        public static WorldRotation Identity => new WorldRotation(0,0,0,1);
        public bool Equals(WorldRotation r) => X==r.X && Y==r.Y && Z==r.Z && W==r.W;
        public override bool Equals(object obj) => obj is WorldRotation r && Equals(r);
        public override int GetHashCode() => HashCode.Combine(X,Y,Z,W);
    }

    public sealed class ItemSpatialPose : IEquatable<ItemSpatialPose>
    {
        public ItemSpatialPose(WorldPosition position, WorldRotation rotation, WorldPosition velocity, WorldPosition angularVelocity, bool sleeping)
        {
            // default(WorldRotation) must not bypass validation.
            Rotation=new WorldRotation(rotation.X,rotation.Y,rotation.Z,rotation.W);
            if(sleeping && (!velocity.Equals(default(WorldPosition)) || !angularVelocity.Equals(default(WorldPosition))))
                throw new ArgumentException("A sleeping body cannot have velocity.");
            Position=position; Velocity=velocity; AngularVelocity=angularVelocity; Sleeping=sleeping;
        }
        public WorldPosition Position { get; }
        public WorldRotation Rotation { get; }
        public WorldPosition Velocity { get; }
        public WorldPosition AngularVelocity { get; }
        public bool Sleeping { get; }
        public static ItemSpatialPose At(WorldPosition position) => new ItemSpatialPose(position,WorldRotation.Identity,default,default,false);
        public bool Equals(ItemSpatialPose p) => p!=null && Position.Equals(p.Position) && Rotation.Equals(p.Rotation)
            && Velocity.Equals(p.Velocity) && AngularVelocity.Equals(p.AngularVelocity) && Sleeping==p.Sleeping;
        public override bool Equals(object obj) => Equals(obj as ItemSpatialPose);
        public override int GetHashCode() => HashCode.Combine(Position,Rotation,Velocity,AngularVelocity,Sleeping);
    }

    public sealed class ItemSpatialDefinition
    {
        public ItemSpatialDefinition(EntityId item, ItemSpatialPose initial, WorldPosition size)
        {
            if(!item.IsValid || size.X<=0 || size.Y<=0 || size.Z<=0)throw new ArgumentException("Invalid spatial item definition.");
            Item=item; Initial=initial??throw new ArgumentNullException(nameof(initial)); Size=size;
        }
        public EntityId Item { get; }
        public ItemSpatialPose Initial { get; }
        public WorldPosition Size { get; }
    }

    public sealed class ItemSpatialState
    {
        internal ItemSpatialState(ItemSpatialPose initial, ItemSpatialPose pose, long sequence, GameTime observedAt)
        { Initial=initial; Pose=pose; Sequence=sequence; ObservedAt=observedAt; }
        public ItemSpatialPose Initial { get; }
        public ItemSpatialPose Pose { get; }
        public long Sequence { get; }
        public GameTime ObservedAt { get; }
    }
}
