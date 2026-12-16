using System;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Abilities
{
    /// <summary>
    /// AB_001: stops one object's own time (ADR-613). World time, NPCs and every other object go on. No slowing down
    /// (ADR-592) and no rewinding (GDD 15-3). The numbers are provisional, not GDD values.
    /// </summary>
    public static class TimeControlAbility
    {
        public static readonly AbilityId Id = new AbilityId("AB_001");

        /// <summary>Metres from the actor's eye to the target.</summary>
        public const float Range = 8f;

        /// <summary>Game time a stop lasts: 3 real seconds at 20×. The world clock measures it, since it never stops.</summary>
        public static readonly GameDuration Duration = GameDuration.FromSeconds(60);

        /// <summary>The initial stop of the chosen clock: 1 real second at 20×.</summary>
        public static readonly GameDuration InitialDuration = GameDuration.FromSeconds(20);
    }

    /// <summary>
    /// One object's stopped time (ADR-613). Requested until the physics adapter reports the pose and motion it actually
    /// froze; that motion is given back unchanged when the stop ends. Immutable.
    /// </summary>
    public sealed class TimeStop
    {
        /// <summary>Speed (m/s or rad/s) above which a frozen body counts as having been in motion.</summary>
        public const float MovingSpeed = 0.05f;

        public TimeStop(long id, EntityId actor, WorldPosition actorPosition, EntityId item, bool isInitial, long activation,
            GameTime startedAt, ItemSpatialPose frozen)
        {
            if (id < 1 || !actor.IsValid || !item.IsValid || (isInitial ? id != 1 || activation != 0 : activation < 1)
                || (frozen != null && frozen.Sleeping))
            {
                throw new ArgumentException("Invalid time stop.");
            }

            Id = id;
            Actor = actor;
            ActorPosition = actorPosition;
            Item = item;
            IsInitial = isInitial;
            Activation = activation;
            StartedAt = startedAt;
            Frozen = frozen;
        }

        public long Id { get; }

        public EntityId Actor { get; }

        public WorldPosition ActorPosition { get; }

        public EntityId Item { get; }

        /// <summary>The effect of choosing the clock; not a use of the ability.</summary>
        public bool IsInitial { get; }

        /// <summary>The ability activation of a use, or 0 for the initial stop.</summary>
        public long Activation { get; }

        public GameTime StartedAt { get; }

        public GameTime ExpiresAt => StartedAt + (IsInitial ? TimeControlAbility.InitialDuration : TimeControlAbility.Duration);

        /// <summary>Where the body was frozen and the motion it had then; null until the physics adapter reports it.</summary>
        public ItemSpatialPose Frozen { get; }

        public bool IsFrozen => Frozen != null;

        /// <summary>True when ending the stop sets the body in motion again.</summary>
        public bool WasMoving => Frozen != null
            && (Frozen.Velocity.DistanceTo(default) > MovingSpeed || Frozen.AngularVelocity.DistanceTo(default) > MovingSpeed);

        internal TimeStop FrozenAs(ItemSpatialPose pose) =>
            new TimeStop(Id, Actor, ActorPosition, Item, IsInitial, Activation, StartedAt, pose);
    }

    /// <summary>The loop's current time stop, at most one, and the next id. Ended uses are in the activation history.</summary>
    public sealed class TimeStopStore
    {
        internal TimeStopStore()
        {
        }

        public long NextId { get; private set; } = 1;

        public TimeStop Active { get; private set; }

        public bool IsStopped(EntityId item) => Active != null && Active.Item == item;

        internal void Set(long nextId, TimeStop active)
        {
            NextId = nextId;
            Active = active;
        }
    }
}
