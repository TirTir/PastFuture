using System;
using System.Collections.Generic;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Persistence
{
    public sealed class AfterimageStoreData
    {
        /// <summary>Null without the initial effect.</summary>
        public long? InitialSeenAt { get; set; }
        public AfterimageData[] Seen { get; set; }
    }

    public sealed class AfterimageData
    {
        public long Npc { get; set; }
        public int Step { get; set; }
        public long Observation { get; set; }
        public long Claim { get; set; }
    }

    /// <summary>Saves which afterimages were seen and the real event behind each (ADR-616).</summary>
    public static class RetrocognitionSnapshots
    {
        public static AfterimageStoreData Capture(AfterimageStore store)
        {
            var seen = new List<AfterimageData>();
            foreach (var record in store.Seen)
            {
                seen.Add(new AfterimageData { Npc = record.Npc.Value, Step = record.Step, Observation = record.Observation, Claim = record.Claim });
            }

            return new AfterimageStoreData { InitialSeenAt = store.InitialSeenAt?.Milliseconds, Seen = seen.ToArray() };
        }

        /// <summary>The knowledge sources must be restored first: a record without them is refused.</summary>
        public static void Restore(RuntimeWorldState world, AfterimageStoreData data)
        {
            var store = world.Afterimages;
            WorldSnapshot.Require(data, "afterimages");
            try
            {
                store.SetInitial(data.InitialSeenAt.HasValue ? new GameTime(data.InitialSeenAt.Value) : (GameTime?)null);
                foreach (var record in WorldSnapshot.Require(data.Seen, "afterimage records"))
                {
                    WorldSnapshot.Require(record, "afterimage");
                    if (!world.KnowledgeSources.TryGetObservation(record.Observation, out var past) || !world.KnowledgeSources.TryGetClaim(record.Claim, out var claim))
                    {
                        throw new SnapshotException("An afterimage has no source.");
                    }

                    store.Add(new AfterimageRecord(new EntityId(record.Npc), record.Step, past, claim));
                }
            }
            catch (ArgumentException e)
            {
                throw new SnapshotException("Invalid afterimage snapshot.", e);
            }
        }

        public static void Validate(RuntimeWorldState world, List<string> errors)
        {
            var store = world.Afterimages;
            var selected = world.Abilities.Selected == RetrocognitionAbility.Id;
            if (store.InitialSeenAt.HasValue != (selected && world.Abilities.InitialEffectOutcome == InitialAbilityEffectOutcome.Applied)
                || store.InitialSeenAt > world.LastCommitTime)
            {
                errors.Add("The own afterimage does not match the initial effect.");
            }

            if (store.Seen.Count != world.Activations.GetUseCount(world.Abilities.Selector, RetrocognitionAbility.Id) || (store.Seen.Count > 0 && !selected))
            {
                errors.Add("The seen afterimages do not match the uses.");
            }

            var claims = new HashSet<long>();
            var steps = new HashSet<(EntityId, int)>();
            foreach (var record in store.Seen)
            {
                if (!claims.Add(record.Claim) || !steps.Add((record.Npc, record.Step)) || !world.Npcs.TryGet(record.Npc, out _)
                    || !world.KnowledgeSources.TryGetObservation(record.Observation, out var past) || past.Observer != record.Npc
                    || past.Key != ClaimOperations.ArrivalKey(record.Npc, record.Step)
                    || !TryGetSeen(world, record.Claim, out var claim) || claim.Scope != KnowledgeTemporalScope.CurrentLoop
                    || claim.AssertedAt < past.Time || claim.OccurrenceTime != MemoryReadingAbility.HazyTime(past.Time))
                {
                    errors.Add($"The afterimage of {record.Npc} step {record.Step} has no matching past.");
                }
            }

            foreach (var use in world.Activations.RecentlyEnded)
            {
                if (use.Ability == RetrocognitionAbility.Id && !HasSeenAt(world, use.StartTime))
                {
                    errors.Add($"Activation {use.Id} has no matching afterimage.");
                }
            }
        }

        /// <summary>True when the claim is one this store recorded, so knowing it is an afterimage.</summary>
        internal static bool IsSource(RuntimeWorldState world, long claim)
        {
            foreach (var record in world.Afterimages.Seen)
            {
                if (record.Claim == claim)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasSeenAt(RuntimeWorldState world, GameTime time)
        {
            foreach (var record in world.Afterimages.Seen)
            {
                if (record.SeenAt == time)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool TryGetSeen(RuntimeWorldState world, long id, out ClaimRecord claim)
        {
            if (!world.KnowledgeSources.TryGetClaim(id, out claim))
            {
                return false;
            }

            foreach (var known in world.Knowledge.GetKnowledgeOf(world.LoopState.Protagonist))
            {
                if (known.ClaimId == id)
                {
                    return known.Verification == KnowledgeVerification.Afterimage && known.AcquiredTime == claim.AssertedAt;
                }
            }

            return false;
        }
    }
}
