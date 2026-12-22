using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Facilities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Persistence
{
    /// <summary>World schema 25 (ADR-629). Always present; an empty array when the loop has no facilities.</summary>
    public sealed class FacilityStoreData
    {
        public FacilityData[] Facilities { get; set; }
    }

    public sealed class FacilityData
    {
        public long Id { get; set; }
        public int Operating { get; set; }
        public long OperatingChangedAt { get; set; }
        public long OperatingChanges { get; set; }
        public bool IsLocked { get; set; }
        public long LockChangedAt { get; set; }
        public long LockChanges { get; set; }
        public bool IsDoorOpen { get; set; }
        public long DoorChangedAt { get; set; }
        public long DoorChanges { get; set; }
    }

    /// <summary>Saves each facility's business, lock and door with when and how often each changed (ADR-629).</summary>
    public static class FacilitySnapshots
    {
        public static FacilityStoreData Capture(FacilityStore store)
        {
            var list = new List<FacilityData>();
            foreach (var f in store.Facilities)
            {
                list.Add(new FacilityData
                {
                    Id = f.Id.Value, Operating = (int)f.Operating, OperatingChangedAt = f.OperatingChangedAt.Milliseconds, OperatingChanges = f.OperatingChanges,
                    IsLocked = f.IsLocked, LockChangedAt = f.LockChangedAt.Milliseconds, LockChanges = f.LockChanges,
                    IsDoorOpen = f.IsDoorOpen, DoorChangedAt = f.DoorChangedAt.Milliseconds, DoorChanges = f.DoorChanges,
                });
            }

            return new FacilityStoreData { Facilities = list.ToArray() };
        }

        public static void Restore(FacilityStore store, FacilityStoreData data)
        {
            WorldSnapshot.Require(data, "facilities");
            try
            {
                foreach (var f in WorldSnapshot.Require(data.Facilities, "facility states"))
                {
                    WorldSnapshot.Require(f, "facility state");
                    var id = new EntityId(f.Id);
                    if (store.TryGet(id, out _))
                    {
                        throw new SnapshotException($"Facility {id} is listed twice.");
                    }

                    store.Set(new FacilityState(id, WorldSnapshot.Enum<FacilityOperatingStatus>(f.Operating), new GameTime(f.OperatingChangedAt), f.OperatingChanges,
                        f.IsLocked, new GameTime(f.LockChangedAt), f.LockChanges, f.IsDoorOpen, new GameTime(f.DoorChangedAt), f.DoorChanges));
                }
            }
            catch (ArgumentException e)
            {
                throw new SnapshotException("Invalid facility snapshot.", e);
            }
        }

        /// <summary>
        /// Every facility starts locked and shut (ADR-629), so the lock and the door must match how often they changed. Whether
        /// the business matches the executed openings and closings is checked against the definition by the loop.
        /// </summary>
        public static void Validate(RuntimeWorldState world, List<string> errors)
        {
            var start = LoopDefinition.StartTime;
            foreach (var f in world.Facilities.Facilities)
            {
                if (!world.Entities.TryGetKind(f.Id, out var kind) || kind != EntityKind.Facility)
                {
                    errors.Add($"Facility {f.Id} is not a facility entity.");
                }

                if (f.IsLocked != (f.LockChanges % 2 == 0) || f.IsDoorOpen != (f.DoorChanges % 2 == 1))
                {
                    errors.Add($"Facility {f.Id}'s lock or door does not match how often it changed.");
                }

                if (Invalid(world, f.OperatingChangedAt, f.OperatingChanges, start) || Invalid(world, f.LockChangedAt, f.LockChanges, start)
                    || Invalid(world, f.DoorChangedAt, f.DoorChanges, start))
                {
                    errors.Add($"Facility {f.Id} changed at an impossible time.");
                }
            }

            foreach (var entity in world.Entities.GetAllSorted())
            {
                if (entity.Value == EntityKind.Facility && !world.Facilities.TryGet(entity.Key, out _))
                {
                    errors.Add($"Facility {entity.Key} has no state.");
                }
            }
        }

        private static bool Invalid(RuntimeWorldState world, GameTime changedAt, long changes, GameTime start) =>
            changedAt > world.LastCommitTime || changedAt < start || (changes == 0 && changedAt != start);
    }
}
