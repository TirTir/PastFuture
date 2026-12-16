using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Perception;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Abilities
{
    /// <summary>
    /// AB_002: seeing objects and people behind thin obstacles for a while (ADR-614). It only widens what the protagonist
    /// can see: it opens nothing, reads no document and judges no truth (Handover 16-9). The numbers are provisional.
    /// </summary>
    public static class XRayAbility
    {
        public static readonly AbilityId Id = new AbilityId("AB_002");

        /// <summary>Metres from the eye to what is seen.</summary>
        public const float Range = 10f;

        /// <summary>Metres of solid matter the sight passes through in total along one line.</summary>
        public const float MaxThickness = 0.5f;

        /// <summary>Game time one use lasts: 6 real seconds at 20×.</summary>
        public static readonly GameDuration Duration = GameDuration.FromSeconds(120);

        /// <summary>The initial glimpse of the choice: 2 real seconds at 20×.</summary>
        public static readonly GameDuration InitialDuration = GameDuration.FromSeconds(40);

        /// <summary>
        /// Metres covered by the intervals along one line. Overlapping ones count once: two walls in the same place are as
        /// thick as one. Sorts <paramref name="intervals"/>.
        /// </summary>
        public static double Thickness(List<(double Enter, double Exit)> intervals)
        {
            intervals.Sort((a, b) => a.Enter.CompareTo(b.Enter));
            double total = 0, end = double.NegativeInfinity;
            foreach (var (enter, exit) in intervals)
            {
                var from = Math.Max(enter, end);
                if (exit > from)
                {
                    total += exit - from;
                    end = exit;
                }
            }

            return total;
        }

        /// <summary>True when the line is short enough and its occluders are thin enough together.</summary>
        public static bool SeesThrough(WorldPosition eye, WorldPosition target, IReadOnlyList<OccluderBox> occluders)
        {
            var length = (double)eye.DistanceTo(target);
            if (length > Range)
            {
                return false;
            }

            var intervals = new List<(double, double)>();
            foreach (var box in occluders)
            {
                if (box.TryIntersect(eye, target, out var enter, out var exit))
                {
                    intervals.Add((enter * length, exit * length));
                }
            }

            return Thickness(intervals) <= MaxThickness;
        }
    }

    /// <summary>One running x-ray sight. Immutable.</summary>
    public sealed class XRayVision
    {
        public XRayVision(long id, EntityId actor, bool isInitial, long activation, GameTime startedAt)
        {
            if (id < 1 || !actor.IsValid || (isInitial ? id != 1 || activation != 0 : activation < 1))
            {
                throw new ArgumentException("Invalid x-ray vision.");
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

        public GameTime ExpiresAt => StartedAt + (IsInitial ? XRayAbility.InitialDuration : XRayAbility.Duration);
    }

    /// <summary>The loop's current x-ray sight, at most one, and the next id. Ended uses are in the activation history.</summary>
    public sealed class XRayVisionStore
    {
        internal XRayVisionStore()
        {
        }

        public long NextId { get; private set; } = 1;

        public XRayVision Active { get; private set; }

        public bool IsActiveFor(EntityId actor, GameTime time) => Active != null && Active.Actor == actor && time < Active.ExpiresAt;

        internal void Set(long nextId, XRayVision active)
        {
            NextId = nextId;
            Active = active;
        }
    }
}
