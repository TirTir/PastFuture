using PastFuture.Domain.Entities;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Health
{
    /// <summary>One disabling, nonfatal contact injury per hazard/actor in this loop. Separate from contact episodes.</summary>
    public sealed class InjuryRecord
    {
        internal InjuryRecord(EntityId actor, EntityId hazard, long observation, long releaseEvent,
            GameTime observedAt, GameTime time, float impactSpeed, WorldPosition position)
        { Actor=actor; Hazard=hazard; Observation=observation; ReleaseEvent=releaseEvent; ObservedAt=observedAt;
            Time=time; ImpactSpeed=impactSpeed; Position=position; }
        public EntityId Actor { get; }
        public EntityId Hazard { get; }
        public long Observation { get; }
        public long ReleaseEvent { get; }
        public GameTime ObservedAt { get; }
        public GameTime Time { get; }
        public float ImpactSpeed { get; }
        public WorldPosition Position { get; }
    }
}
