using System;
using System.Collections.Generic;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Persistence
{
    public sealed class InvisibilityStoreData
    {
        public long NextId { get; set; }

        /// <summary>Null when it is not running.</summary>
        public InvisibilityStateData Active { get; set; }
    }

    public sealed class InvisibilityStateData
    {
        public long Id { get; set; }
        public long Actor { get; set; }
        public bool IsInitial { get; set; }
        public long Activation { get; set; }
        public long StartedAt { get; set; }
        public long ExpiresAt { get; set; }
    }

    /// <summary>Saves the running invisibility and its remaining time (ADR-617).</summary>
    public static class InvisibilitySnapshots
    {
        public static InvisibilityStoreData Capture(InvisibilityStore store)
        {
            var v = store.Active;
            return new InvisibilityStoreData
            {
                NextId = store.NextId,
                Active = v == null ? null : new InvisibilityStateData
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

        public static void Restore(InvisibilityStore store, InvisibilityStoreData data)
        {
            WorldSnapshot.Require(data, "invisibility");
            var d = data.Active;
            if (d == null)
            {
                store.Set(data.NextId, null);
                return;
            }

            try
            {
                var state = new InvisibilityState(d.Id, new EntityId(d.Actor), d.IsInitial, d.Activation, new GameTime(d.StartedAt));
                if (state.ExpiresAt.Milliseconds != d.ExpiresAt)
                {
                    throw new SnapshotException("Saved invisibility duration differs from this content.");
                }

                store.Set(data.NextId, state);
            }
            catch (Exception e) when (e is ArgumentException || e is OverflowException)
            {
                throw new SnapshotException("Invalid invisibility snapshot.", e);
            }
        }

        public static void Validate(RuntimeWorldState world, List<string> errors)
        {
            var store = world.Invisibility;
            var selected = world.Abilities.Selected == InvisibilityAbility.Id;
            var hasInitial = selected && world.Abilities.InitialEffectOutcome == InitialAbilityEffectOutcome.Applied;
            if (store.NextId != world.Activations.GetUseCount(world.Abilities.Selector, InvisibilityAbility.Id) + (hasInitial ? 2 : 1))
            {
                errors.Add("Invalid invisibility allocator or use count.");
            }

            var state = store.Active;
            foreach (var use in world.Activations.Active)
            {
                if (use.Ability == InvisibilityAbility.Id && (state == null || state.Activation != use.Id))
                {
                    errors.Add($"Activation {use.Id} has no matching invisibility.");
                }
            }

            foreach (var use in world.Activations.RecentlyEnded)
            {
                if (use.Ability != InvisibilityAbility.Id)
                {
                    continue;
                }

                var expiry = use.StartTime + InvisibilityAbility.Duration;
                var elapsed = use.EndReason == AbilityActivationEndReason.DurationElapsed;
                if (use.Target != use.Actor || use.EndTime < use.StartTime || use.EndTime > expiry || (elapsed && use.EndTime != expiry)
                    || (!elapsed && use.EndReason != AbilityActivationEndReason.Released))
                {
                    errors.Add($"Invisibility activation {use.Id} ended inconsistently.");
                }
            }

            if (state == null)
            {
                return;
            }

            if (!selected || state.Id != store.NextId - 1 || state.Actor != world.Abilities.Selector || (state.IsInitial && !hasInitial)
                || state.StartedAt > world.LastCommitTime || state.ExpiresAt <= world.LastCommitTime)
            {
                errors.Add("Invalid invisibility owner, order or time.");
            }

            if (!state.IsInitial && (!world.Activations.TryGetActive(state.Activation, out var active) || active.Ability != InvisibilityAbility.Id
                || active.Actor != state.Actor || active.Target != state.Actor || active.StartTime != state.StartedAt))
            {
                errors.Add("The invisibility differs from its activation.");
            }
        }
    }
}
