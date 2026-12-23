using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Npcs
{
    public enum NpcRoutineStatus { Waiting = 1, Moving = 2, Acting = 3, Completed = 4, Interrupted = 5, Transporting = 6, Treating = 7, Responding = 8 }

    /// <summary>
    /// Immutable action state. Moving position is derived from its endpoints, the corners between them (<see cref="Via"/>,
    /// ADR-630) and game times, never accumulated per frame.
    /// </summary>
    public sealed class NpcState
    {
        public NpcState(EntityId actor, string routine, int stepCount, int stepIndex, NpcRoutineStatus status,
            WorldPosition origin, WorldPosition destination, GameTime startedAt, GameTime endsAt, IReadOnlyList<WorldPosition> via = null)
        {
            if (!actor.IsValid || string.IsNullOrEmpty(routine) || stepCount <= 0 || stepIndex < 0 || stepIndex > stepCount
                || !Enum.IsDefined(typeof(NpcRoutineStatus), status)) throw new ArgumentException("Invalid NPC state.");
            var medical = status == NpcRoutineStatus.Transporting || status == NpcRoutineStatus.Treating;
            var responding = status == NpcRoutineStatus.Responding;
            var active = status == NpcRoutineStatus.Moving || status == NpcRoutineStatus.Acting || medical || responding;
            if ((status == NpcRoutineStatus.Completed && stepIndex != stepCount)
                || (stepIndex == stepCount && status != NpcRoutineStatus.Completed && status != NpcRoutineStatus.Interrupted && !medical)
                || (active ? endsAt <= startedAt : endsAt != startedAt)
                || (responding && stepIndex == stepCount)
                || (status != NpcRoutineStatus.Moving && status != NpcRoutineStatus.Transporting && !responding && !origin.Equals(destination))) throw new ArgumentException("Inconsistent NPC action state.");
            var corners = via == null ? Array.Empty<WorldPosition>() : new List<WorldPosition>(via).ToArray();
            if (corners.Length > 0 && status != NpcRoutineStatus.Moving && !responding) throw new ArgumentException("Only a walk has corners.");
            Actor = actor;
            Routine = routine;
            StepCount = stepCount;
            StepIndex = stepIndex;
            Status = status;
            Origin = origin;
            Destination = destination;
            StartedAt = startedAt;
            EndsAt = endsAt;
            Via = Array.AsReadOnly(corners);
        }

        public EntityId Actor { get; }
        public string Routine { get; }
        public int StepCount { get; }
        public int StepIndex { get; }
        public NpcRoutineStatus Status { get; }
        public WorldPosition Origin { get; }
        public WorldPosition Destination { get; }
        public GameTime StartedAt { get; }
        public GameTime EndsAt { get; }

        /// <summary>The corners walked between <see cref="Origin"/> and <see cref="Destination"/> (the portals of the route); empty for a straight walk.</summary>
        public IReadOnlyList<WorldPosition> Via { get; }
        public bool HasRoutineAction => Status == NpcRoutineStatus.Moving || Status == NpcRoutineStatus.Acting;
        public bool HasActiveAction => HasRoutineAction || Status == NpcRoutineStatus.Transporting || Status == NpcRoutineStatus.Treating
            || Status == NpcRoutineStatus.Responding;

        /// <summary>An officer's dispatch leg (ADR-632): a walk to or from a scene, or looking around it (origin = destination).</summary>
        public bool IsResponding => Status == NpcRoutineStatus.Responding;

        public WorldPosition PositionAt(GameTime time)
        {
            if ((Status != NpcRoutineStatus.Moving && Status != NpcRoutineStatus.Transporting && Status != NpcRoutineStatus.Responding) || time <= StartedAt) return Origin;
            if (time >= EndsAt) return Destination;
            var t = (double)(time.Milliseconds - StartedAt.Milliseconds) / (EndsAt.Milliseconds - StartedAt.Milliseconds);
            if (Via.Count > 0) return AlongCorners(t);
            return new WorldPosition((float)(Origin.X + ((double)Destination.X - Origin.X) * t),
                (float)(Origin.Y + ((double)Destination.Y - Origin.Y) * t), (float)(Origin.Z + ((double)Destination.Z - Origin.Z) * t));
        }

        /// <summary>The walk keeps one pace over every leg: <paramref name="t"/> is the share of the whole floor length walked.</summary>
        private WorldPosition AlongCorners(double t)
        {
            var points = new List<WorldPosition>(Via.Count + 2) { Origin };
            points.AddRange(Via);
            points.Add(Destination);
            var total = 0.0;
            for (var i = 1; i < points.Count; i++) total += Floor(points[i - 1], points[i]);
            if (!(total > 0)) return Destination;
            var left = t * total;
            for (var i = 1; i < points.Count; i++)
            {
                var leg = Floor(points[i - 1], points[i]);
                if (left <= leg || i == points.Count - 1)
                {
                    var s = leg > 0 ? Math.Min(1.0, left / leg) : 1.0;
                    var a = points[i - 1];
                    var b = points[i];
                    return new WorldPosition((float)(a.X + ((double)b.X - a.X) * s), (float)(a.Y + ((double)b.Y - a.Y) * s), (float)(a.Z + ((double)b.Z - a.Z) * s));
                }

                left -= leg;
            }

            return Destination;
        }

        private static double Floor(WorldPosition a, WorldPosition b)
        {
            var dx = (double)a.X - b.X;
            var dz = (double)a.Z - b.Z;
            return Math.Sqrt((dx * dx) + (dz * dz));
        }
    }

    public sealed class NpcStore
    {
        private readonly SortedDictionary<EntityId, NpcState> _states = new SortedDictionary<EntityId, NpcState>();
        internal NpcStore() { }
        public int Count => _states.Count;
        public bool TryGet(EntityId actor, out NpcState state) => _states.TryGetValue(actor, out state);
        public IReadOnlyList<NpcState> GetAll() => new List<NpcState>(_states.Values).AsReadOnly();
        internal void Set(NpcState state) => _states[state.Actor] = state;
        internal void Remove(EntityId actor) => _states.Remove(actor);
    }
}
