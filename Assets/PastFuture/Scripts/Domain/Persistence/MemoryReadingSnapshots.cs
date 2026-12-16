using System;
using System.Collections.Generic;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Persistence
{
    public sealed class MemoryReadStoreData
    {
        public long InitialClaim { get; set; }
        public MemoryReadData[] Reads { get; set; }
    }

    public sealed class MemoryReadData
    {
        public long Npc { get; set; }
        public int Step { get; set; }
        public long Observation { get; set; }
        public long Claim { get; set; }
    }

    /// <summary>Saves which memories were read and the NPC observation behind each (ADR-615).</summary>
    public static class MemoryReadingSnapshots
    {
        public static MemoryReadStoreData Capture(MemoryReadStore store)
        {
            var reads = new List<MemoryReadData>();
            foreach (var read in store.Reads)
            {
                reads.Add(new MemoryReadData { Npc = read.Npc.Value, Step = read.Step, Observation = read.Observation, Claim = read.Claim });
            }

            return new MemoryReadStoreData { InitialClaim = store.InitialClaim, Reads = reads.ToArray() };
        }

        public static void Restore(MemoryReadStore store, MemoryReadStoreData data)
        {
            WorldSnapshot.Require(data, "memory reads");
            store.SetInitial(data.InitialClaim);
            try
            {
                foreach (var read in WorldSnapshot.Require(data.Reads, "memory read records"))
                {
                    WorldSnapshot.Require(read, "memory read");
                    store.Add(new MemoryReadRecord(new EntityId(read.Npc), read.Step, read.Observation, read.Claim));
                }
            }
            catch (ArgumentException e)
            {
                throw new SnapshotException("Invalid memory read snapshot.", e);
            }
        }

        public static void Validate(RuntimeWorldState world, List<string> errors)
        {
            var store = world.MemoryReads;
            var selected = world.Abilities.Selected == MemoryReadingAbility.Id;
            if ((store.InitialClaim != 0) != (selected && world.Abilities.InitialEffectOutcome == InitialAbilityEffectOutcome.Applied))
            {
                errors.Add("The old memory does not match the initial effect.");
            }
            else if (store.InitialClaim != 0 && (!IsRecollection(world, store.InitialClaim, out var old) || old.Scope != KnowledgeTemporalScope.Historical))
            {
                errors.Add("The old memory has no matching claim.");
            }

            if (store.Reads.Count != world.Activations.GetUseCount(world.Abilities.Selector, MemoryReadingAbility.Id) || (store.Reads.Count > 0 && !selected))
            {
                errors.Add("The read memories do not match the uses.");
            }

            var claims = new HashSet<long> { store.InitialClaim };
            var steps = new HashSet<(EntityId, int)>();
            foreach (var read in store.Reads)
            {
                if (!claims.Add(read.Claim) || !steps.Add((read.Npc, read.Step)) || !world.Npcs.TryGet(read.Npc, out _)
                    || !world.KnowledgeSources.TryGetObservation(read.Observation, out var experience) || experience.Observer != read.Npc
                    || experience.Key != ClaimOperations.ArrivalKey(read.Npc, read.Step)
                    || !IsRecollection(world, read.Claim, out var claim) || claim.Speaker != read.Npc || claim.Scope != KnowledgeTemporalScope.CurrentLoop
                    || claim.AssertedAt < experience.Time || claim.OccurrenceTime != MemoryReadingAbility.HazyTime(experience.Time))
                {
                    errors.Add($"The read memory of {read.Npc} step {read.Step} has no matching experience.");
                }
            }

            foreach (var use in world.Activations.RecentlyEnded)
            {
                if (use.Ability == MemoryReadingAbility.Id && !HasRead(world, use))
                {
                    errors.Add($"Activation {use.Id} has no matching read memory.");
                }
            }
        }

        /// <summary>True when the claim is one this store recorded, so knowing it is a recollection.</summary>
        internal static bool IsSource(RuntimeWorldState world, long claim)
        {
            if (claim == world.MemoryReads.InitialClaim)
            {
                return true;
            }

            foreach (var read in world.MemoryReads.Reads)
            {
                if (read.Claim == claim)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasRead(RuntimeWorldState world, AbilityActivation use)
        {
            foreach (var read in world.MemoryReads.Reads)
            {
                if (read.Npc == use.Target && world.KnowledgeSources.TryGetClaim(read.Claim, out var claim) && claim.AssertedAt == use.StartTime)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsRecollection(RuntimeWorldState world, long id, out ClaimRecord claim)
        {
            if (!world.KnowledgeSources.TryGetClaim(id, out claim))
            {
                return false;
            }

            foreach (var known in world.Knowledge.GetKnowledgeOf(world.LoopState.Protagonist))
            {
                if (known.ClaimId == id)
                {
                    return known.Verification == KnowledgeVerification.Recalled && known.AcquiredTime == claim.AssertedAt;
                }
            }

            return false;
        }
    }
}
