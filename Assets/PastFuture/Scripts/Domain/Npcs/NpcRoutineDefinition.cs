using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Npcs
{
    /// <summary>One finite, authored routine. No random choices, navigation or hidden knowledge (ADR-593).</summary>
    public sealed class NpcRoutineDefinition
    {
        public NpcRoutineDefinition(string id, EntityId actor, WorldPosition initialPosition, IEnumerable<NpcRoutineStep> steps, NpcSocialProfile social = null)
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("A routine needs an id.", nameof(id));
            if (!actor.IsValid) throw new ArgumentException("A routine needs an actor.", nameof(actor));
            var copy = new List<NpcRoutineStep>(steps ?? throw new ArgumentNullException(nameof(steps)));
            if (copy.Count == 0 || copy.Contains(null)) throw new ArgumentException("A routine needs non-null steps.", nameof(steps));
            for (var i = 1; i < copy.Count; i++)
            {
                if (copy[i].NotBefore < copy[i - 1].NotBefore) throw new ArgumentException("Steps must be in schedule order.", nameof(steps));
            }

            Id = id;
            Actor = actor;
            InitialPosition = initialPosition;
            Steps = copy.AsReadOnly();
            Social = social;
            if (social != null)
            {
                foreach (var goal in social.Goals) if (goal.Peer == actor) throw new ArgumentException("A goal needs another actor.");
                foreach (var rule in social.Disclosures) if (rule.Peer == actor) throw new ArgumentException("A disclosure needs another actor.");
                foreach (var seed in social.InitialTrust) if (seed.Key == actor) throw new ArgumentException("Relationships are between actors.");
            }
        }

        public string Id { get; }
        public EntityId Actor { get; }
        public WorldPosition InitialPosition { get; }
        public IReadOnlyList<NpcRoutineStep> Steps { get; }
        public NpcSocialProfile Social { get; }
    }

    public sealed class NpcRoutineStep
    {
        public NpcRoutineStep(string activity, GameTime notBefore, WorldPosition destination, GameDuration travelTime, GameDuration activityTime)
        {
            if (string.IsNullOrEmpty(activity)) throw new ArgumentException("An activity needs a name.", nameof(activity));
            if (travelTime == GameDuration.Zero || activityTime == GameDuration.Zero) throw new ArgumentException("Travel and activity must take positive time.");
            Activity = activity;
            NotBefore = notBefore;
            Destination = destination;
            TravelTime = travelTime;
            ActivityTime = activityTime;
        }

        public string Activity { get; }
        public GameTime NotBefore { get; }
        public WorldPosition Destination { get; }
        public GameDuration TravelTime { get; }
        public GameDuration ActivityTime { get; }
    }
}
