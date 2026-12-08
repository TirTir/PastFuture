using System;
using System.Collections.Generic;
using PastFuture.Domain.Causality;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Perception;
using PastFuture.Domain.Physics;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Persistence
{
    public sealed class OccluderData
    {
        public PositionData Min { get; set; }
        public PositionData Max { get; set; }
    }

    public sealed class PerceptionProfileData
    {
        public float Radius { get; set; }
        public float EyeHeight { get; set; }
        public float BodyHeight { get; set; }
        public OccluderData[] Occluders { get; set; }
        public int RescueTrustReward { get; set; }
    }

    public sealed class StimulusData
    {
        public long Id { get; set; }
        public int Kind { get; set; }
        public long Source { get; set; }
        public long Subject { get; set; }
        public PositionData Location { get; set; }
        public PositionData ActorPosition { get; set; }
        public long Time { get; set; }
        public bool DuringFall { get; set; }
        public long Trace { get; set; }
    }

    public sealed class WitnessData
    {
        public long Stimulus { get; set; }
        public long Witness { get; set; }
        public PositionData Position { get; set; }
        public long Observation { get; set; }
        public long ActorObservation { get; set; }
        public long Trace { get; set; }
    }

    public sealed class RescueCreditData
    {
        public long Hazard { get; set; }
        public long Witness { get; set; }
        public long Rescuer { get; set; }
        public long Stimulus { get; set; }
        public long Memory { get; set; }
        public long Trace { get; set; }
        public long Time { get; set; }
    }

    /// <summary>World schema 8 (ADR-600). Profile is null when the loop defines no perception.</summary>
    public sealed class PerceptionData
    {
        public PerceptionProfileData Profile { get; set; }
        public long NextStimulusId { get; set; }
        public StimulusData[] Stimuli { get; set; }
        public WitnessData[] Witnesses { get; set; }
        public RescueCreditData[] Credits { get; set; }
    }

    internal static class PerceptionSnapshots
    {
        private static PositionData Position(WorldPosition p) => new PositionData { X = p.X, Y = p.Y, Z = p.Z };
        private static WorldPosition Position(PositionData p, string what) { WorldSnapshot.Require(p, what); return new WorldPosition(p.X, p.Y, p.Z); }

        internal static PerceptionData Capture(PerceptionStore store)
        {
            PerceptionProfileData profile = null;
            if (store.Profile != null)
            {
                var occluders = new List<OccluderData>();
                foreach (var o in store.Profile.Occluders) occluders.Add(new OccluderData { Min = Position(o.Min), Max = Position(o.Max) });
                profile = new PerceptionProfileData { Radius = store.Profile.Radius, EyeHeight = store.Profile.EyeHeight, BodyHeight = store.Profile.BodyHeight,
                    Occluders = occluders.ToArray(), RescueTrustReward = store.Profile.RescueTrustReward };
            }
            var stimuli = new List<StimulusData>();
            foreach (var s in store.Stimuli)
                stimuli.Add(new StimulusData { Id = s.Id, Kind = (int)s.Kind, Source = s.Source.Value, Subject = s.Subject.IsValid ? s.Subject.Value : 0,
                    Location = Position(s.Location), ActorPosition = s.ActorPosition.HasValue ? Position(s.ActorPosition.Value) : null,
                    Time = s.Time.Milliseconds, DuringFall = s.DuringFall, Trace = s.Trace });
            var witnesses = new List<WitnessData>();
            foreach (var w in store.Witnesses)
                witnesses.Add(new WitnessData { Stimulus = w.Stimulus, Witness = w.Witness.Value, Position = Position(w.Position), Observation = w.Observation,
                    ActorObservation = w.ActorObservation, Trace = w.Trace });
            var credits = new List<RescueCreditData>();
            foreach (var c in store.Credits)
                credits.Add(new RescueCreditData { Hazard = c.Hazard.Value, Witness = c.Witness.Value, Rescuer = c.Rescuer.Value, Stimulus = c.Stimulus,
                    Memory = c.Memory, Trace = c.Trace, Time = c.Time.Milliseconds });
            return new PerceptionData { Profile = profile, NextStimulusId = store.NextStimulusId, Stimuli = stimuli.ToArray(),
                Witnesses = witnesses.ToArray(), Credits = credits.ToArray() };
        }

        internal static void Restore(PerceptionStore store, PerceptionData data)
        {
            WorldSnapshot.Require(data, "perception");
            if (data.Profile != null)
            {
                var occluders = new List<OccluderBox>();
                foreach (var o in WorldSnapshot.Require(data.Profile.Occluders, "occluders"))
                {
                    WorldSnapshot.Require(o, "occluder");
                    occluders.Add(new OccluderBox(Position(o.Min, "occluder min"), Position(o.Max, "occluder max")));
                }
                store.SetProfile(new PerceptionProfile(data.Profile.Radius, data.Profile.EyeHeight, data.Profile.BodyHeight, occluders, data.Profile.RescueTrustReward));
            }
            foreach (var s in WorldSnapshot.Require(data.Stimuli, "stimuli"))
            {
                WorldSnapshot.Require(s, "stimulus");
                if (s.Subject < 0 || store.TryGetStimulus(s.Id, out _)) throw new SnapshotException("Invalid or duplicate stimulus.");
                store.Set(new StimulusRecord(s.Id, WorldSnapshot.Enum<StimulusKind>(s.Kind), new EntityId(s.Source), s.Subject == 0 ? EntityId.None : new EntityId(s.Subject),
                    Position(s.Location, "stimulus location"), s.ActorPosition == null ? (WorldPosition?)null : Position(s.ActorPosition, "actor position"),
                    new GameTime(s.Time), s.DuringFall, s.Trace));
            }
            foreach (var w in WorldSnapshot.Require(data.Witnesses, "witnesses"))
            {
                WorldSnapshot.Require(w, "witness");
                var record = new WitnessRecord(w.Stimulus, new EntityId(w.Witness), Position(w.Position, "witness position"), w.Observation, w.ActorObservation, w.Trace);
                if (store.TryGetWitness(record.Stimulus, record.Witness, out _)) throw new SnapshotException("Duplicate witness.");
                store.Add(record);
            }
            foreach (var c in WorldSnapshot.Require(data.Credits, "rescue credits"))
            {
                WorldSnapshot.Require(c, "rescue credit");
                var credit = new RescueCredit(new EntityId(c.Hazard), new EntityId(c.Witness), new EntityId(c.Rescuer), c.Stimulus, c.Memory, c.Trace, new GameTime(c.Time));
                if (store.TryGetCredit(credit.Hazard, credit.Witness, out _)) throw new SnapshotException("Duplicate rescue credit.");
                store.Add(credit);
            }
            store.RestoreNextStimulusId(data.NextStimulusId);
        }

        internal static void Validate(RuntimeWorldState world, List<string> errors)
        {
            var store = world.Perception;
            var profile = store.Profile;
            if (profile == null)
            {
                if (store.Stimuli.Count != 0 || store.Witnesses.Count != 0 || store.Credits.Count != 0 || store.NextStimulusId != 1)
                    errors.Add("Perception records without a perception profile.");
                foreach (var memory in world.NpcSocial.Memories)
                    if (memory.Kind == NpcMemoryKind.RescueWitnessed) errors.Add("Rescue memory without perception.");
                return;
            }

            bool Node(long id, string occurrence, string rule, string kind, EntityId subject, out CausalTraceNode node) =>
                world.Causality.TryGet(id, out node) && node.Occurrence == occurrence && node.Rule == rule && node.Kind == kind && node.Subject == subject;

            var expected = 1L;
            var falls = new HashSet<EntityId>();
            var injuries = new HashSet<(EntityId, EntityId)>();
            foreach (var s in store.Stimuli)
            {
                if (s.Id != expected++ || s.Time > world.LastCommitTime || !world.FallingHazards.TryGet(s.Source, out var hazard) || s.Time < hazard.Definition.ReleaseAt && s.Kind != StimulusKind.AnomalousMotion)
                { errors.Add($"Invalid stimulus {s.Id} source/order/time."); continue; }
                switch (s.Kind)
                {
                    case StimulusKind.HazardFalling:
                        if (!falls.Add(s.Source) || hazard.ReleaseEvent == 0 || (hazard.Status != FallingHazardStatus.Falling && hazard.Status != FallingHazardStatus.Settled))
                            errors.Add($"Stimulus {s.Id} has no actual flight.");
                        break;
                    case StimulusKind.ActorInjured:
                        if (!injuries.Add((s.Subject, s.Source)) || !world.Health.TryGetInjury(s.Subject, s.Source, out var injury)
                            || injury.ObservedAt != s.Time || !profile.Body(injury.Position).Equals(s.Location))
                            errors.Add($"Stimulus {s.Id} has no matching injury.");
                        break;
                    default:
                        if (!world.Entities.TryGetKind(s.Subject, out var kind) || kind != EntityKind.Actor)
                            errors.Add($"Stimulus {s.Id} has no actor.");
                        break;
                }
                if (s.IsResolved && (!Node(s.Trace, s.Occurrence, PerceptionOperations.Rule, s.Kind.ToString(), s.Subject.IsValid ? s.Subject : s.Source, out var n)
                    || n.Time < s.Time || n.ParentIds.Count != 0))
                    errors.Add($"Stimulus {s.Id} has no matching trace.");
            }
            if (store.NextStimulusId != expected) errors.Add("Stimulus allocator does not follow its history.");
            foreach (var injury in world.Health.GetInjuries())
                if (!injuries.Contains((injury.Actor, injury.Hazard))) errors.Add("Injury has no perceivable stimulus.");

            foreach (var w in store.Witnesses)
            {
                if (!store.TryGetStimulus(w.Stimulus, out var s) || !s.IsResolved || !world.Npcs.TryGet(w.Witness, out _) || w.Witness == s.Subject)
                { errors.Add("Invalid witness source."); continue; }
                if (!world.KnowledgeSources.TryGetObservation(w.Observation, out var o) || o.Observer != w.Witness || o.Occurrence != s.Occurrence
                    || o.Key != PerceptionOperations.PhenomenonKey(s.Kind, s.Source) || !o.Position.Equals(w.Position))
                    errors.Add("Witness has no own observation.");
                if (w.SawActor && (s.Kind != StimulusKind.AnomalousMotion || !s.ActorPosition.HasValue
                    || !world.KnowledgeSources.TryGetObservation(w.ActorObservation, out var a) || a.Observer != w.Witness
                    || a.Occurrence != s.Occurrence + ".Actor" || a.Key != PerceptionOperations.ActorKey(s.Source)))
                    errors.Add("Witness saw an actor without an observation.");
                if (!Node(w.Trace, "Perception.Witness." + w.Stimulus + "." + w.Witness.Value, PerceptionOperations.Rule, "Witnessed", w.Witness, out var node)
                    || node.ParentIds.Count != 1 || node.ParentIds[0] != s.Trace)
                    errors.Add("Witness has no matching trace.");
            }

            var memories = new HashSet<long>();
            foreach (var c in store.Credits)
            {
                if (!store.TryGetStimulus(c.Stimulus, out var s) || s.Kind != StimulusKind.AnomalousMotion || !s.DuringFall || s.Source != c.Hazard
                    || s.Subject != c.Rescuer || !store.TryGetWitness(c.Stimulus, c.Witness, out var w) || !w.SawActor
                    || !PerceptionOperations.IsRescued(world, c.Hazard) || c.Time > world.LastCommitTime)
                { errors.Add("Rescue credit has no perceived actual rescue."); continue; }
                NpcMemoryRecord memory = null;
                foreach (var m in world.NpcSocial.Memories) if (m.Id == c.Memory) memory = m;
                long claim = 0;
                foreach (var k in world.KnowledgeSources.Claims) if (k.ObservationId == w.ActorObservation) claim = k.Id;
                if (memory == null || memory.Kind != NpcMemoryKind.RescueWitnessed || memory.Owner != c.Witness || memory.Counterpart != c.Rescuer
                    || memory.Claim != claim || memory.Time != c.Time || !memories.Add(memory.Id))
                    errors.Add("Rescue credit has no matching memory.");
                if (!Node(c.Trace, "Perception.Rescue." + c.Hazard.Value + "." + c.Witness.Value, PerceptionOperations.RescueRule, "RescuePerceived", c.Witness, out var node)
                    || node.Related != c.Rescuer || node.ParentIds.Count != 1 || node.ParentIds[0] != w.Trace)
                    errors.Add("Rescue credit has no matching trace.");
            }
            foreach (var memory in world.NpcSocial.Memories)
                if (memory.Kind == NpcMemoryKind.RescueWitnessed && !memories.Contains(memory.Id)) errors.Add("Rescue memory has no credit.");
        }
    }
}
