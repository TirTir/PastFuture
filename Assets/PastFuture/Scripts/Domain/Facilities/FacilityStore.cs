using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Facilities
{
    /// <summary>
    /// The actual state of one facility (Handover 16-11 FacilityRuntimeState, a subset: OperatingStatus and the lock and
    /// door of its one entrance). Immutable; a change makes a new one. Each part keeps when it changed last and how often.
    /// </summary>
    public sealed class FacilityState
    {
        internal FacilityState(EntityId id, FacilityOperatingStatus operating, GameTime operatingChangedAt, long operatingChanges,
            bool isLocked, GameTime lockChangedAt, long lockChanges, bool isDoorOpen, GameTime doorChangedAt, long doorChanges)
        {
            if (!id.IsValid || !Enum.IsDefined(typeof(FacilityOperatingStatus), operating) || operatingChanges < 0 || lockChanges < 0 || doorChanges < 0
                || (isLocked && isDoorOpen))
            {
                throw new ArgumentException("Invalid facility state: a locked door is closed.");
            }

            Id = id;
            Operating = operating;
            OperatingChangedAt = operatingChangedAt;
            OperatingChanges = operatingChanges;
            IsLocked = isLocked;
            LockChangedAt = lockChangedAt;
            LockChanges = lockChanges;
            IsDoorOpen = isDoorOpen;
            DoorChangedAt = doorChangedAt;
            DoorChanges = doorChanges;
        }

        public EntityId Id { get; }
        public FacilityOperatingStatus Operating { get; }
        public GameTime OperatingChangedAt { get; }
        public long OperatingChanges { get; }
        public bool IsLocked { get; }
        public GameTime LockChangedAt { get; }
        public long LockChanges { get; }
        public bool IsDoorOpen { get; }
        public GameTime DoorChangedAt { get; }
        public long DoorChanges { get; }

        internal FacilityState WithOperating(FacilityOperatingStatus status, GameTime time) =>
            new FacilityState(Id, status, time, checked(OperatingChanges + 1), IsLocked, LockChangedAt, LockChanges, IsDoorOpen, DoorChangedAt, DoorChanges);

        internal FacilityState WithLock(bool locked, GameTime time) =>
            new FacilityState(Id, Operating, OperatingChangedAt, OperatingChanges, locked, time, checked(LockChanges + 1), IsDoorOpen, DoorChangedAt, DoorChanges);

        internal FacilityState WithDoor(bool open, GameTime time) =>
            new FacilityState(Id, Operating, OperatingChangedAt, OperatingChanges, IsLocked, LockChangedAt, LockChanges, open, time, checked(DoorChanges + 1));
    }

    /// <summary>The loop's facilities (ADR-629). Changes only through <see cref="FacilityOperations"/>.</summary>
    public sealed class FacilityStore
    {
        private readonly SortedDictionary<EntityId, FacilityState> _facilities = new SortedDictionary<EntityId, FacilityState>();

        internal FacilityStore()
        {
        }

        public IReadOnlyList<FacilityState> Facilities => new List<FacilityState>(_facilities.Values).AsReadOnly();

        public bool TryGet(EntityId facility, out FacilityState state) => _facilities.TryGetValue(facility, out state);

        internal void Set(FacilityState state) => _facilities[state.Id] = state;

        internal void Remove(EntityId facility) => _facilities.Remove(facility);
    }
}
