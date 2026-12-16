using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Abilities
{
    /// <summary>
    /// AB_003: seeing the afterimage of something that really happened at this place earlier in the loop (ADR-616). It shows
    /// who was where, never why, and changes nothing about the past. Numbers are provisional.
    /// </summary>
    public static class RetrocognitionAbility
    {
        public static readonly AbilityId Id = new AbilityId("AB_003");

        /// <summary>Horizontal metres between the viewer and the place.</summary>
        public const float Reach = 3f;

        /// <summary>Someone this close to the place is still there, so it has no afterimage of them yet.</summary>
        public const float StillThere = 0.5f;

        /// <summary>Game time an afterimage stays visible.</summary>
        public const long VisibleMilliseconds = 120_000;

        public static bool IsVisible(GameTime seenAt, GameTime now) =>
            now >= seenAt && now.Milliseconds - seenAt.Milliseconds < VisibleMilliseconds;
    }

    /// <summary>
    /// One past event that was seen: the observation it really left and the viewer's claim about it. Where it was and when it
    /// was seen come from those two, so a save stores only their ids.
    /// </summary>
    public sealed class AfterimageRecord
    {
        internal AfterimageRecord(EntityId npc, int step, ObservationRecord past, ClaimRecord claim)
        {
            if (!npc.IsValid || step < 0 || past == null || claim == null)
            {
                throw new ArgumentException("Invalid afterimage.");
            }

            Npc = npc;
            Step = step;
            Observation = past.Id;
            Claim = claim.Id;
            Place = past.Position;
            SeenAt = claim.AssertedAt;
        }

        public EntityId Npc { get; }
        public int Step { get; }
        public long Observation { get; }
        public long Claim { get; }
        public WorldPosition Place { get; }
        public GameTime SeenAt { get; }
    }

    /// <summary>The afterimages seen in this loop, in order. Changes only through <see cref="RetrocognitionOperations"/>.</summary>
    public sealed class AfterimageStore
    {
        private readonly List<AfterimageRecord> _seen = new List<AfterimageRecord>();

        internal AfterimageStore()
        {
        }

        /// <summary>When the chosen mirror showed the protagonist's own afterimage; null without it. Not a use.</summary>
        public GameTime? InitialSeenAt { get; private set; }

        public IReadOnlyList<AfterimageRecord> Seen => _seen.AsReadOnly();

        public bool Contains(EntityId npc, int step)
        {
            foreach (var record in _seen)
            {
                if (record.Npc == npc && record.Step == step)
                {
                    return true;
                }
            }

            return false;
        }

        internal void Add(AfterimageRecord record) => _seen.Add(record);

        internal void Remove(AfterimageRecord record) => _seen.Remove(record);

        internal void SetInitial(GameTime? time) => InitialSeenAt = time;
    }
}
