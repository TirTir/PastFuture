using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Abilities
{
    /// <summary>
    /// AB_004: recalling a hazy fragment of what an NPC actually lived through (ADR-615). It reads the NPC's own recorded
    /// experiences, never a hidden truth, and the NPC neither notices nor changes its trust. Numbers are provisional.
    /// </summary>
    public static class MemoryReadingAbility
    {
        public static readonly AbilityId Id = new AbilityId("AB_004");

        /// <summary>Horizontal metres between the reader and the NPC ("접촉").</summary>
        public const float Reach = 2f;

        private const long HourMilliseconds = 60L * 60 * 1000;

        /// <summary>A memory keeps only the hour of what happened, so the exact time is not given away.</summary>
        public static long HazyTime(GameTime time) => time.Milliseconds / HourMilliseconds * HourMilliseconds;
    }

    /// <summary>One experience of an NPC that was read: which one, the NPC's own observation behind it and the fragment's claim.</summary>
    public sealed class MemoryReadRecord
    {
        public MemoryReadRecord(EntityId npc, int step, long observation, long claim)
        {
            if (!npc.IsValid || step < 0 || observation <= 0 || claim <= 0)
            {
                throw new ArgumentException("Invalid memory read.");
            }

            Npc = npc;
            Step = step;
            Observation = observation;
            Claim = claim;
        }

        public EntityId Npc { get; }
        public int Step { get; }
        public long Observation { get; }
        public long Claim { get; }
    }

    /// <summary>The loop's read memories in reading order. Changes only through <see cref="MemoryReadingOperations"/>.</summary>
    public sealed class MemoryReadStore
    {
        private readonly List<MemoryReadRecord> _reads = new List<MemoryReadRecord>();

        internal MemoryReadStore()
        {
        }

        /// <summary>The claim of the old memory the chosen book gave; 0 without it. Not a use.</summary>
        public long InitialClaim { get; private set; }

        public IReadOnlyList<MemoryReadRecord> Reads => _reads.AsReadOnly();

        public bool Contains(EntityId npc, int step)
        {
            foreach (var read in _reads)
            {
                if (read.Npc == npc && read.Step == step)
                {
                    return true;
                }
            }

            return false;
        }

        internal void Add(MemoryReadRecord record) => _reads.Add(record);

        internal void Remove(MemoryReadRecord record) => _reads.Remove(record);

        internal void SetInitial(long claim) => InitialClaim = claim;
    }
}
