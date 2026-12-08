using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Npcs
{
    public enum NpcRoutineStatus { Waiting = 1, Moving = 2, Acting = 3, Completed = 4, Interrupted = 5, Transporting = 6, Treating = 7 }

    /// <summary>Immutable action state. Moving position is derived from its endpoints and game times, never accumulated per frame.</summary>
    public sealed class NpcState
    {
        public NpcState(EntityId actor, string routine, int stepCount, int stepIndex, NpcRoutineStatus status,
            WorldPosition origin, WorldPosition destination, GameTime startedAt, GameTime endsAt)
        {
            if (!actor.IsValid || string.IsNullOrEmpty(routine) || stepCount <= 0 || stepIndex < 0 || stepIndex > stepCount
                || !Enum.IsDefined(typeof(NpcRoutineStatus), status)) throw new ArgumentException("Invalid NPC state.");
            var medical = status == NpcRoutineStatus.Transporting || status == NpcRoutineStatus.Treating;
            var active = status == NpcRoutineStatus.Moving || status == NpcRoutineStatus.Acting || medical;
            if ((status == NpcRoutineStatus.Completed && stepIndex != stepCount)
                || (stepIndex == stepCount && status != NpcRoutineStatus.Completed && status != NpcRoutineStatus.Interrupted && !medical)
                || (active ? endsAt <= startedAt : endsAt != startedAt)
                || (status != NpcRoutineStatus.Moving && status != NpcRoutineStatus.Transporting && !origin.Equals(destination))) throw new ArgumentException("Inconsistent NPC action state.");
            Actor = actor;
            Routine = routine;
            StepCount = stepCount;
            StepIndex = stepIndex;
            Status = status;
            Origin = origin;
            Destination = destination;
            StartedAt = startedAt;
            EndsAt = endsAt;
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
        public bool HasRoutineAction => Status == NpcRoutineStatus.Moving || Status == NpcRoutineStatus.Acting;
        public bool HasActiveAction => HasRoutineAction || Status == NpcRoutineStatus.Transporting || Status == NpcRoutineStatus.Treating;

        public WorldPosition PositionAt(GameTime time)
        {
            if ((Status != NpcRoutineStatus.Moving && Status != NpcRoutineStatus.Transporting) || time <= StartedAt) return Origin;
            if (time >= EndsAt) return Destination;
            var t = (double)(time.Milliseconds - StartedAt.Milliseconds) / (EndsAt.Milliseconds - StartedAt.Milliseconds);
            return new WorldPosition((float)(Origin.X + ((double)Destination.X - Origin.X) * t),
                (float)(Origin.Y + ((double)Destination.Y - Origin.Y) * t), (float)(Origin.Z + ((double)Destination.Z - Origin.Z) * t));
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
