using System;
using System.Collections.Generic;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Persistence
{
    public sealed class XRayStoreData
    {
        public long NextId { get; set; }

        /// <summary>Null when no sight is running.</summary>
        public XRayVisionData Active { get; set; }
    }

    public sealed class XRayVisionData
    {
        public long Id { get; set; }
        public long Actor { get; set; }
        public bool IsInitial { get; set; }
        public long Activation { get; set; }
        public long StartedAt { get; set; }
        public long ExpiresAt { get; set; }
    }

    /// <summary>Saves the running x-ray sight and its remaining time (ADR-614).</summary>
    public static class XRaySnapshots
    {
        public static XRayStoreData Capture(XRayVisionStore store)
        {
            var v = store.Active;
            return new XRayStoreData
            {
                NextId = store.NextId,
                Active = v == null ? null : new XRayVisionData
                {
                    Id = v.Id,
                    Actor = v.Actor.Value,
                    IsInitial = v.IsInitial,
                    Activation = v.Activation,
                    StartedAt = v.StartedAt.Milliseconds,
                    ExpiresAt = v.ExpiresAt.Milliseconds,
                },
            };
        }

        public static void Restore(XRayVisionStore store, XRayStoreData data)
        {
            WorldSnapshot.Require(data, "x-ray vision");
            var d = data.Active;
            if (d == null)
            {
                store.Set(data.NextId, null);
                return;
            }

            try
            {
                var vision = new XRayVision(d.Id, new EntityId(d.Actor), d.IsInitial, d.Activation, new GameTime(d.StartedAt));
                if (vision.ExpiresAt.Milliseconds != d.ExpiresAt)
                {
                    throw new SnapshotException("Saved x-ray duration differs from this content.");
                }

                store.Set(data.NextId, vision);
            }
            catch (Exception e) when (e is ArgumentException || e is OverflowException)
            {
                throw new SnapshotException("Invalid x-ray snapshot.", e);
            }
        }

        public static void Validate(RuntimeWorldState world, List<string> errors)
        {
            var store = world.XRay;
            var selected = world.Abilities.Selected == XRayAbility.Id;
            var hasInitial = selected && world.Abilities.InitialEffectOutcome == InitialAbilityEffectOutcome.Applied;
            if (store.NextId != world.Activations.GetUseCount(world.Abilities.Selector, XRayAbility.Id) + (hasInitial ? 2 : 1))
            {
                errors.Add("Invalid x-ray allocator or use count.");
            }

            var vision = store.Active;
            foreach (var use in world.Activations.Active)
            {
                if (use.Ability == XRayAbility.Id && (vision == null || vision.Activation != use.Id))
                {
                    errors.Add($"Activation {use.Id} has no matching x-ray vision.");
                }
            }

            foreach (var use in world.Activations.RecentlyEnded)
            {
                if (use.Ability != XRayAbility.Id)
                {
                    continue;
                }

                var expiry = use.StartTime + XRayAbility.Duration;
                var elapsed = use.EndReason == AbilityActivationEndReason.DurationElapsed;
                if (use.Target != use.Actor || use.EndTime < use.StartTime || use.EndTime > expiry || (elapsed && use.EndTime != expiry)
                    || (!elapsed && use.EndReason != AbilityActivationEndReason.Released))
                {
                    errors.Add($"X-ray activation {use.Id} ended inconsistently.");
                }
            }

            if (vision == null)
            {
                return;
            }

            if (!selected || vision.Id != store.NextId - 1 || vision.Actor != world.Abilities.Selector || (vision.IsInitial && !hasInitial)
                || vision.StartedAt > world.LastCommitTime || vision.ExpiresAt <= world.LastCommitTime)
            {
                errors.Add("Invalid x-ray owner, order or time.");
            }

            if (!vision.IsInitial && (!world.Activations.TryGetActive(vision.Activation, out var active) || active.Ability != XRayAbility.Id
                || active.Actor != vision.Actor || active.Target != vision.Actor || active.StartTime != vision.StartedAt))
            {
                errors.Add("The x-ray vision differs from its activation.");
            }
        }
    }
}
