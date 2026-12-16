using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Perception
{
    /// <summary>
    /// An actual, perceivable phenomenon of the falling-pot fixture (ADR-600). Values are stable (saved). It names what
    /// could be seen, never who caused it by which ability (GDD: 목격자는 현상만 인식).
    /// </summary>
    public enum StimulusKind
    {
        /// <summary>A falling hazard's first observed flight checkpoint after its release.</summary>
        HazardFalling = 1,

        /// <summary>A contact injury of an NPC by a falling hazard.</summary>
        ActorInjured = 2,

        /// <summary>An object moves under telekinesis or wind: a visible physical phenomenon (ADR-600·612).</summary>
        AnomalousMotion = 3,
    }

    /// <summary>An axis-aligned box that blocks a line of sight (fixture geometry, not a scene query).</summary>
    public readonly struct OccluderBox : IEquatable<OccluderBox>
    {
        public OccluderBox(WorldPosition min, WorldPosition max)
        {
            if (min.X > max.X || min.Y > max.Y || min.Z > max.Z) throw new ArgumentException("An occluder needs min <= max on every axis.");
            Min = min;
            Max = max;
        }

        public WorldPosition Min { get; }
        public WorldPosition Max { get; }

        /// <summary>True when the closed segment from <paramref name="a"/> to <paramref name="b"/> touches the box (slab test).</summary>
        public bool Blocks(WorldPosition a, WorldPosition b) => TryIntersect(a, b, out _, out _);

        /// <summary>The part of the segment inside the box, as fractions of its length (0 at <paramref name="a"/>).</summary>
        public bool TryIntersect(WorldPosition a, WorldPosition b, out double t0, out double t1)
        {
            t0 = 0;
            t1 = 1;
            return Slab(a.X, b.X, Min.X, Max.X, ref t0, ref t1) && Slab(a.Y, b.Y, Min.Y, Max.Y, ref t0, ref t1)
                && Slab(a.Z, b.Z, Min.Z, Max.Z, ref t0, ref t1);
        }

        private static bool Slab(double from, double to, double min, double max, ref double t0, ref double t1)
        {
            var d = to - from;
            if (d == 0) return from >= min && from <= max;
            var near = (min - from) / d;
            var far = (max - from) / d;
            if (near > far) { var swap = near; near = far; far = swap; }
            if (near > t0) t0 = near;
            if (far < t1) t1 = far;
            return t0 <= t1;
        }

        public bool Equals(OccluderBox other) => Min.Equals(other.Min) && Max.Equals(other.Max);
        public override bool Equals(object obj) => obj is OccluderBox other && Equals(other);
        public override int GetHashCode() => (Min.GetHashCode() * 397) ^ Max.GetHashCode();
    }

    /// <summary>
    /// The loop's provisional perception rule (ADR-600): an NPC sees a point when it is within <see cref="Radius"/> of the
    /// NPC's eye and no occluder crosses the line. No facing, attention, sound or belief. <see cref="RescueTrustReward"/> is
    /// the one-time trust gain of a witness that saw the actor of a rescue.
    /// </summary>
    public sealed class PerceptionProfile : IEquatable<PerceptionProfile>
    {
        private readonly OccluderBox[] _occluders;

        public PerceptionProfile(float radius, float eyeHeight, float bodyHeight, IEnumerable<OccluderBox> occluders, int rescueTrustReward)
        {
            if (!Finite(radius) || radius <= 0 || !Finite(eyeHeight) || eyeHeight < 0 || !Finite(bodyHeight) || bodyHeight < 0
                || rescueTrustReward < 0 || rescueTrustReward > 100)
                throw new ArgumentException("Invalid perception profile.");
            _occluders = new List<OccluderBox>(occluders ?? Array.Empty<OccluderBox>()).ToArray();
            Radius = radius;
            EyeHeight = eyeHeight;
            BodyHeight = bodyHeight;
            RescueTrustReward = rescueTrustReward;
        }

        public float Radius { get; }
        public float EyeHeight { get; }
        public float BodyHeight { get; }
        public IReadOnlyList<OccluderBox> Occluders => _occluders;
        public int RescueTrustReward { get; }

        /// <summary>The eye of an actor standing at <paramref name="feet"/>.</summary>
        public WorldPosition Eye(WorldPosition feet) => new WorldPosition(feet.X, feet.Y + EyeHeight, feet.Z);

        /// <summary>The visible body point of an actor standing at <paramref name="feet"/>.</summary>
        public WorldPosition Body(WorldPosition feet) => new WorldPosition(feet.X, feet.Y + BodyHeight, feet.Z);

        public bool CanSee(WorldPosition eye, WorldPosition target)
        {
            if (eye.DistanceTo(target) > Radius) return false;
            foreach (var occluder in _occluders) if (occluder.Blocks(eye, target)) return false;
            return true;
        }

        public bool Equals(PerceptionProfile other)
        {
            if (other == null || Radius != other.Radius || EyeHeight != other.EyeHeight || BodyHeight != other.BodyHeight
                || RescueTrustReward != other.RescueTrustReward || _occluders.Length != other._occluders.Length) return false;
            for (var i = 0; i < _occluders.Length; i++) if (!_occluders[i].Equals(other._occluders[i])) return false;
            return true;
        }

        public override bool Equals(object obj) => Equals(obj as PerceptionProfile);
        public override int GetHashCode() => (Radius.GetHashCode() * 397) ^ _occluders.Length;
        private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    }

    /// <summary>
    /// A committed perceivable phenomenon (ADR-600). <see cref="Subject"/> is the injured NPC or the telekinesis actor;
    /// <see cref="ActorPosition"/> is where the adapter observed that actor (feet) when known. Resolved once, in phase 3.
    /// </summary>
    public sealed class StimulusRecord
    {
        public StimulusRecord(long id, StimulusKind kind, EntityId source, EntityId subject, WorldPosition location,
            WorldPosition? actorPosition, GameTime time, bool duringFall, long trace)
        {
            if (id <= 0 || !Enum.IsDefined(typeof(StimulusKind), kind) || !source.IsValid || trace < 0
                || (kind == StimulusKind.HazardFalling) == subject.IsValid
                || (actorPosition.HasValue && kind != StimulusKind.AnomalousMotion)
                || (duringFall && kind != StimulusKind.AnomalousMotion))
                throw new ArgumentException("Invalid stimulus.");
            Id = id; Kind = kind; Source = source; Subject = subject; Location = location; ActorPosition = actorPosition;
            Time = time; DuringFall = duringFall; Trace = trace;
        }

        public long Id { get; }
        public StimulusKind Kind { get; }
        public EntityId Source { get; }
        public EntityId Subject { get; }
        public WorldPosition Location { get; }
        public WorldPosition? ActorPosition { get; }
        public GameTime Time { get; }

        /// <summary>Anomalous motion that began while the hazard was released or in flight (a possible rescue).</summary>
        public bool DuringFall { get; }

        /// <summary>The stimulus trace node once resolved; 0 before.</summary>
        public long Trace { get; }

        public bool IsResolved => Trace > 0;
        public string Occurrence => "Perception.Stimulus." + Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        internal StimulusRecord Resolved(long trace) => new StimulusRecord(Id, Kind, Source, Subject, Location, ActorPosition, Time, DuringFall, trace);
    }

    /// <summary>An NPC that actually saw a stimulus. Its knowledge is the observation/claim it owns, not this record.</summary>
    public sealed class WitnessRecord
    {
        public WitnessRecord(long stimulus, EntityId witness, WorldPosition position, long observation, long actorObservation, long trace)
        {
            if (stimulus <= 0 || !witness.IsValid || observation <= 0 || actorObservation < 0 || trace <= 0) throw new ArgumentException("Invalid witness.");
            Stimulus = stimulus; Witness = witness; Position = position; Observation = observation; ActorObservation = actorObservation; Trace = trace;
        }

        public long Stimulus { get; }
        public EntityId Witness { get; }

        /// <summary>The witness's logical (feet) position at the stimulus time.</summary>
        public WorldPosition Position { get; }

        public long Observation { get; }

        /// <summary>The witness's observation of the stimulus actor, 0 when that actor was not seen.</summary>
        public long ActorObservation { get; }

        public bool SawActor => ActorObservation > 0;
        public long Trace { get; }
    }

    /// <summary>A witness credited the actor it saw with a rescue that actually ended without injury (ADR-600).</summary>
    public sealed class RescueCredit
    {
        public RescueCredit(EntityId hazard, EntityId witness, EntityId rescuer, long stimulus, long memory, long trace, GameTime time)
        {
            if (!hazard.IsValid || !witness.IsValid || !rescuer.IsValid || witness == rescuer || stimulus <= 0 || memory <= 0 || trace <= 0)
                throw new ArgumentException("Invalid rescue credit.");
            Hazard = hazard; Witness = witness; Rescuer = rescuer; Stimulus = stimulus; Memory = memory; Trace = trace; Time = time;
        }

        public EntityId Hazard { get; }
        public EntityId Witness { get; }
        public EntityId Rescuer { get; }
        public long Stimulus { get; }
        public long Memory { get; }
        public long Trace { get; }
        public GameTime Time { get; }
    }

    /// <summary>Actual perception records of one world (ADR-600). Only <see cref="PerceptionOperations"/> change it.</summary>
    public sealed class PerceptionStore
    {
        private readonly SortedDictionary<long, StimulusRecord> _stimuli = new SortedDictionary<long, StimulusRecord>();
        private readonly SortedDictionary<(long, long), WitnessRecord> _witnesses = new SortedDictionary<(long, long), WitnessRecord>();
        private readonly SortedDictionary<(long, long), RescueCredit> _credits = new SortedDictionary<(long, long), RescueCredit>();

        internal PerceptionStore() { }

        /// <summary>Null when the loop defines no perception: then nothing is recorded.</summary>
        public PerceptionProfile Profile { get; private set; }

        public long NextStimulusId { get; private set; } = 1;
        public IReadOnlyList<StimulusRecord> Stimuli => new List<StimulusRecord>(_stimuli.Values).AsReadOnly();
        public IReadOnlyList<WitnessRecord> Witnesses => new List<WitnessRecord>(_witnesses.Values).AsReadOnly();
        public IReadOnlyList<RescueCredit> Credits => new List<RescueCredit>(_credits.Values).AsReadOnly();
        public bool TryGetStimulus(long id, out StimulusRecord stimulus) => _stimuli.TryGetValue(id, out stimulus);
        public bool TryGetWitness(long stimulus, EntityId witness, out WitnessRecord record) => _witnesses.TryGetValue((stimulus, witness.Value), out record);
        public bool TryGetCredit(EntityId hazard, EntityId witness, out RescueCredit credit) => _credits.TryGetValue((hazard.Value, witness.Value), out credit);

        public IReadOnlyList<WitnessRecord> WitnessesOf(EntityId witness)
        {
            var result = new List<WitnessRecord>();
            foreach (var record in _witnesses.Values) if (record.Witness == witness) result.Add(record);
            return result.AsReadOnly();
        }

        internal void SetProfile(PerceptionProfile profile) => Profile = profile;
        internal void Set(StimulusRecord stimulus) { _stimuli[stimulus.Id] = stimulus; if (stimulus.Id >= NextStimulusId) NextStimulusId = stimulus.Id + 1; }
        internal void RemoveStimulus(long id, long previousNext) { _stimuli.Remove(id); NextStimulusId = previousNext; }
        internal void Add(WitnessRecord record) => _witnesses.Add((record.Stimulus, record.Witness.Value), record);
        internal void Remove(WitnessRecord record) => _witnesses.Remove((record.Stimulus, record.Witness.Value));
        internal void Add(RescueCredit credit) => _credits.Add((credit.Hazard.Value, credit.Witness.Value), credit);
        internal void Remove(RescueCredit credit) => _credits.Remove((credit.Hazard.Value, credit.Witness.Value));
        internal void RestoreNextStimulusId(long next) => NextStimulusId = next;
    }
}
