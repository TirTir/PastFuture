using System;
using System.Collections.Generic;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Persistence
{
    public sealed class TimeStopStoreData
    {
        public long NextId { get; set; }

        /// <summary>Null when nothing is stopped.</summary>
        public TimeStopData Active { get; set; }
    }

    public sealed class TimeStopData
    {
        public long Id { get; set; }
        public long Actor { get; set; }
        public PositionData ActorPosition { get; set; }
        public long Item { get; set; }
        public bool IsInitial { get; set; }
        public long Activation { get; set; }
        public long StartedAt { get; set; }
        public long ExpiresAt { get; set; }

        /// <summary>Null until the physics adapter reported what it froze.</summary>
        public ItemSpatialPoseData Frozen { get; set; }
    }

    /// <summary>Saves the stopped object, its remaining time and the motion to give back (SAVE_T007 subset, ADR-613).</summary>
    public static class TimeStopSnapshots
    {
        /// <summary>A stopped body does not move; this only allows for float noise.</summary>
        private const float PositionTolerance = 0.01f;

        public static TimeStopStoreData Capture(TimeStopStore store)
        {
            var s = store.Active;
            return new TimeStopStoreData
            {
                NextId = store.NextId,
                Active = s == null ? null : new TimeStopData
                {
                    Id = s.Id,
                    Actor = s.Actor.Value,
                    ActorPosition = Data(s.ActorPosition),
                    Item = s.Item.Value,
                    IsInitial = s.IsInitial,
                    Activation = s.Activation,
                    StartedAt = s.StartedAt.Milliseconds,
                    ExpiresAt = s.ExpiresAt.Milliseconds,
                    Frozen = s.Frozen == null ? null : ItemSpatialSnapshots.Data(s.Frozen),
                },
            };
        }

        public static void Restore(TimeStopStore store, TimeStopStoreData data)
        {
            WorldSnapshot.Require(data, "time stops");
            var d = data.Active;
            if (d == null)
            {
                store.Set(data.NextId, null);
                return;
            }

            try
            {
                var frozen = d.Frozen == null ? null : ItemSpatialSnapshots.Pose(d.Frozen);
                var stop = new TimeStop(d.Id, new EntityId(d.Actor), Position(d.ActorPosition), new EntityId(d.Item), d.IsInitial, d.Activation,
                    new GameTime(d.StartedAt), frozen);
                if (stop.ExpiresAt.Milliseconds != d.ExpiresAt)
                {
                    throw new SnapshotException("Saved time stop duration differs from this content.");
                }

                store.Set(data.NextId, stop);
            }
            catch (Exception e) when (e is ArgumentException || e is OverflowException)
            {
                throw new SnapshotException("Invalid time stop snapshot.", e);
            }
        }

        public static void Validate(RuntimeWorldState world, List<string> errors)
        {
            var store = world.TimeStops;
            var selected = world.Abilities.Selected == TimeControlAbility.Id;
            var hasInitial = selected && world.Abilities.InitialEffectOutcome == InitialAbilityEffectOutcome.Applied;
            var uses = world.Activations.GetUseCount(world.Abilities.Selector, TimeControlAbility.Id);
            if (store.NextId != uses + (hasInitial ? 2 : 1))
            {
                errors.Add("Invalid time stop allocator or use count.");
            }

            var stop = store.Active;
            foreach (var activation in world.Activations.Active)
            {
                if (activation.Ability == TimeControlAbility.Id && (stop == null || stop.Activation != activation.Id))
                {
                    errors.Add($"Activation {activation.Id} has no matching time stop.");
                }
            }

            foreach (var activation in world.Activations.RecentlyEnded)
            {
                var elapsed = activation.EndReason == AbilityActivationEndReason.DurationElapsed;
                if (activation.Ability != TimeControlAbility.Id)
                {
                    if (elapsed && activation.Ability != XRayAbility.Id && activation.Ability != InvisibilityAbility.Id)
                    {
                        errors.Add($"Activation {activation.Id} uses the end reason of an ability with a duration.");
                    }

                    continue;
                }

                var expiry = activation.StartTime + TimeControlAbility.Duration;
                if (activation.EndTime < activation.StartTime || activation.EndTime > expiry || (elapsed && activation.EndTime != expiry)
                    || (!elapsed && activation.EndReason != AbilityActivationEndReason.Released
                        && activation.EndReason != AbilityActivationEndReason.TargetPickedUp))
                {
                    errors.Add($"Time stop activation {activation.Id} ended inconsistently.");
                }
            }

            if (stop == null)
            {
                return;
            }

            if (!selected || stop.Id != store.NextId - 1 || stop.Actor != world.Abilities.Selector
                || stop.StartedAt > world.LastCommitTime || stop.ExpiresAt <= world.LastCommitTime
                || (stop.IsInitial && (!hasInitial || stop.Item != world.Abilities.SelectedItem))
                || !world.Items.TryGetPlacement(stop.Item, out var placement) || placement.Kind != ItemPlacementKind.InWorld
                || world.Commerce.IsForSale(stop.Item))
            {
                errors.Add("Invalid time stop owner, order, time or item.");
            }

            if (!stop.IsInitial && (!world.Activations.TryGetActive(stop.Activation, out var use) || use.Ability != TimeControlAbility.Id
                || use.Actor != stop.Actor || use.Target != stop.Item || use.StartTime != stop.StartedAt))
            {
                errors.Add("The time stop differs from its activation.");
            }

            if (!stop.IsFrozen)
            {
                return;
            }

            if (!world.Causality.TryGetByOccurrence(TraceKey(stop.Id), out var trace) || trace.Subject != stop.Actor || trace.Rule != TraceRule)
            {
                errors.Add("The frozen time stop has no matching trace.");
            }

            if (world.Items.TryGetSpatial(stop.Item, out var spatial)
                && !IsHeldStill(stop, spatial.Pose.Position, spatial.Pose.Velocity, spatial.Pose.AngularVelocity))
            {
                errors.Add("The stopped item is not where it was frozen.");
            }

            if (world.FallingHazards.TryGet(stop.Item, out var hazard)
                && !IsHeldStill(stop, hazard.Body.Position, hazard.Body.Velocity, hazard.Body.AngularVelocity))
            {
                errors.Add("The stopped hazard is not where it was frozen.");
            }
        }

        public const string TraceRule = "TimeControl.Freeze";

        public static string TraceKey(long id) => TraceRule + "." + id.ToString(System.Globalization.CultureInfo.InvariantCulture);

        private static bool IsHeldStill(TimeStop stop, WorldPosition position, WorldPosition velocity, WorldPosition angular) =>
            position.DistanceTo(stop.Frozen.Position) <= PositionTolerance && velocity.Equals(default) && angular.Equals(default);

        private static PositionData Data(WorldPosition p) => new PositionData { X = p.X, Y = p.Y, Z = p.Z };

        private static WorldPosition Position(PositionData p)
        {
            WorldSnapshot.Require(p, "time stop vector");
            return new WorldPosition(p.X, p.Y, p.Z);
        }
    }
}
