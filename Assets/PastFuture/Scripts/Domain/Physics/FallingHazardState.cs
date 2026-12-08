using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Physics
{
    public readonly struct BodyRotation : IEquatable<BodyRotation>
    {
        public BodyRotation(float x, float y, float z, float w)
        {
            var length = (double)x*x + (double)y*y + (double)z*z + (double)w*w;
            if (double.IsNaN(length) || double.IsInfinity(length) || Math.Abs(length - 1) > 0.001)
                throw new ArgumentException("A body rotation must be a finite unit quaternion.");
            X=x; Y=y; Z=z; W=w;
        }
        public float X { get; }
        public float Y { get; }
        public float Z { get; }
        public float W { get; }
        public static BodyRotation Identity => new BodyRotation(0,0,0,1);
        public bool Equals(BodyRotation other) => X==other.X && Y==other.Y && Z==other.Z && W==other.W;
        public override bool Equals(object obj) => obj is BodyRotation other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(X,Y,Z,W);
    }

    /// <summary>Committed physics checkpoint, in metres and real seconds; never multiplied by game clock scale.</summary>
    public sealed class HazardBodyState
    {
        public HazardBodyState(WorldPosition position, BodyRotation rotation, WorldPosition velocity, WorldPosition angularVelocity)
        {
            // Also rejects a default (zero) quaternion.
            Rotation = new BodyRotation(rotation.X,rotation.Y,rotation.Z,rotation.W);
            Position=position; Velocity=velocity; AngularVelocity=angularVelocity;
        }
        public WorldPosition Position { get; }
        public BodyRotation Rotation { get; }
        public WorldPosition Velocity { get; }
        public WorldPosition AngularVelocity { get; }
    }

    public sealed class FallingHazardDefinition
    {
        public const string EventType = "Test.FallingHazard.Release";
        public FallingHazardDefinition(EntityId item, GameTime releaseAt, HazardBodyState initialBody, ItemMass mass, float minimumImpactSpeed)
        {
            if (!item.IsValid || releaseAt <= GameTime.Start || mass.Grams<=0 || float.IsNaN(minimumImpactSpeed)
                || float.IsInfinity(minimumImpactSpeed) || minimumImpactSpeed<=0) throw new ArgumentException("Invalid falling hazard.");
            Item=item; ReleaseAt=releaseAt; InitialBody=initialBody??throw new ArgumentNullException(nameof(initialBody));
            Mass=mass; MinimumImpactSpeed=minimumImpactSpeed;
        }
        public EntityId Item { get; }
        public GameTime ReleaseAt { get; }
        public HazardBodyState InitialBody { get; }
        public ItemMass Mass { get; }
        public float MinimumImpactSpeed { get; }
        public string Occurrence => Item.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    public enum FallingHazardStatus { Armed=1, ReleaseRequested=2, Falling=3, Settled=4, Unavailable=5 }

    public sealed class FallingHazardState
    {
        internal FallingHazardState(FallingHazardDefinition definition, FallingHazardStatus status, HazardBodyState body,
            long sequence, GameTime observedAt, long releaseEvent)
        { Definition=definition; Status=status; Body=body; Sequence=sequence; ObservedAt=observedAt; ReleaseEvent=releaseEvent; }
        public FallingHazardDefinition Definition { get; }
        public EntityId Item => Definition.Item;
        public FallingHazardStatus Status { get; }
        public HazardBodyState Body { get; }
        public long Sequence { get; }
        public GameTime ObservedAt { get; }
        public long ReleaseEvent { get; }
    }

    public sealed class FallingHazardStore
    {
        private readonly SortedDictionary<EntityId,FallingHazardState> _states = new SortedDictionary<EntityId,FallingHazardState>();
        internal FallingHazardStore() { }
        public int Count => _states.Count;
        public bool TryGet(EntityId item,out FallingHazardState state) => _states.TryGetValue(item,out state);
        public IReadOnlyList<FallingHazardState> GetAll() => new List<FallingHazardState>(_states.Values).AsReadOnly();
        internal void Set(FallingHazardState state) => _states[state.Item]=state;
        internal void Remove(EntityId item) => _states.Remove(item);
    }
}
