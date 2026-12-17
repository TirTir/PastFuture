using System;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Player;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Abilities
{
    /// <summary>
    /// AB_006: nobody sees the protagonist for a while (ADR-617). Only sight is affected: the body still collides, steps are
    /// still heard, and what it carries or moves stays as it is (Handover 16-9). The numbers are provisional.
    /// </summary>
    public static class InvisibilityAbility
    {
        public static readonly AbilityId Id = new AbilityId("AB_006");

        /// <summary>Game time one use lasts: 6 real seconds at 20×.</summary>
        public static readonly GameDuration Duration = GameDuration.FromSeconds(120);

        /// <summary>The initial moment of the choice: 2 real seconds at 20×.</summary>
        public static readonly GameDuration InitialDuration = GameDuration.FromSeconds(40);
    }

    /// <summary>Steps are heard within a short horizontal distance, also through walls, invisible or not (ADR-617).</summary>
    public static class Footsteps
    {
        /// <summary>Metres.</summary>
        public const float Radius = 3f;

        /// <summary>Metres per second below which nobody is walking.</summary>
        public const float MinSpeed = 0.1f;

        public static bool AreMade(PlayerPose pose)
        {
            var x = (double)pose.Velocity.X;
            var z = (double)pose.Velocity.Z;
            return Math.Sqrt(x * x + z * z) >= MinSpeed;
        }
    }

    /// <summary>One running invisibility. Immutable.</summary>
    public sealed class InvisibilityState
    {
        public InvisibilityState(long id, EntityId actor, bool isInitial, long activation, GameTime startedAt)
        {
            if (id < 1 || !actor.IsValid || (isInitial ? id != 1 || activation != 0 : activation < 1))
            {
                throw new ArgumentException("Invalid invisibility.");
            }

            Id = id;
            Actor = actor;
            IsInitial = isInitial;
            Activation = activation;
            StartedAt = startedAt;
        }

        /// <summary>Increasing per loop, from 1.</summary>
        public long Id { get; }

        public EntityId Actor { get; }

        /// <summary>The effect of the choice itself: not a use, and the player cannot end it.</summary>
        public bool IsInitial { get; }

        /// <summary>The use in <see cref="AbilityActivationStore"/>; 0 for the initial effect.</summary>
        public long Activation { get; }

        public GameTime StartedAt { get; }

        public GameTime ExpiresAt => StartedAt + (IsInitial ? InvisibilityAbility.InitialDuration : InvisibilityAbility.Duration);
    }

    /// <summary>The loop's current invisibility, at most one, and the next id. Ended uses are in the activation history.</summary>
    public sealed class InvisibilityStore
    {
        internal InvisibilityStore()
        {
        }

        public long NextId { get; private set; } = 1;

        public InvisibilityState Active { get; private set; }

        public bool IsActiveFor(EntityId actor, GameTime time) => Active != null && Active.Actor == actor && time < Active.ExpiresAt;

        internal void Set(long nextId, InvisibilityState active)
        {
            NextId = nextId;
            Active = active;
        }
    }
}
