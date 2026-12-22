using System;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Investigation;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Facilities
{
    /// <summary>
    /// Change-set operations and queries of the facilities (ADR-629). The hours move only the business, the keeper at the
    /// door moves only the lock (and opens or closes the door with it), and the protagonist moves only the door; from inside
    /// a locked door it also turns the lock to get out. Access is derived and changes nothing.
    /// </summary>
    public static class FacilityOperations
    {
        public static WorldOperation Initialize(FacilityDefinition facility) => new InitializeOperation(facility);

        /// <summary>The scheduled opening or closing (<see cref="FacilityTransition"/>).</summary>
        public static WorldOperation SetOperating(FacilityDefinition facility, bool open) => new OperatingOperation(facility, open);

        /// <summary>The keeper, really at the door in an unlock step, unlocks it and opens the door.</summary>
        public static WorldOperation KeeperUnlock(FacilityDefinition facility) => new KeeperOperation(facility, false);

        /// <summary>The keeper, really at the door in a lock step, closes the door and locks it.</summary>
        public static WorldOperation KeeperLock(FacilityDefinition facility) => new KeeperOperation(facility, true);

        /// <summary>
        /// The protagonist works the door by hand within <see cref="FacilityDefinition.HandReach"/>: an unlocked door opens or
        /// closes; a locked one refuses from outside and is unlocked and opened from inside <paramref name="inside"/>.
        /// </summary>
        public static WorldOperation WorkDoor(EntityId actor, FacilityDefinition facility, SiteDefinition inside) => new DoorOperation(actor, facility, inside);

        /// <summary>Who may be inside now: anyone while it is open, only the keeper while it is closed. The lock plays no part.</summary>
        public static FacilityAccess Access(RuntimeWorldState world, FacilityDefinition facility, EntityId actor) =>
            world.Facilities.TryGet(facility.Id, out var state) && (state.Operating == FacilityOperatingStatus.Open || actor == facility.Keeper)
                ? FacilityAccess.Allowed
                : FacilityAccess.NotAllowed;

        /// <summary>The protagonist's committed position is inside the site.</summary>
        public static bool IsInside(RuntimeWorldState world, EntityId actor, SiteDefinition site) =>
            site != null && InvestigationOperations.TryGetPlayerPosition(world, actor, out var position) && site.Contains(position);

        /// <summary>True when the actor's committed position is within hand reach of the door, horizontally.</summary>
        public static bool IsWithinReach(RuntimeWorldState world, EntityId actor, FacilityDefinition facility)
        {
            if (!InvestigationOperations.TryGetPlayerPosition(world, actor, out var feet))
            {
                return false;
            }

            var x = (double)feet.X - facility.Entrance.Centre.X;
            var z = (double)feet.Z - facility.Entrance.Centre.Z;
            return Math.Sqrt(x * x + z * z) <= FacilityDefinition.HandReach;
        }

        /// <summary>
        /// The keeper is alive and at the door now, doing an unlock step, the door is still locked, and nobody worked the lock
        /// since the keeper got there: a keeper works the lock once per visit to the door.
        /// </summary>
        public static bool ShouldUnlock(RuntimeWorldState world, FacilityDefinition facility) =>
            world.Facilities.TryGet(facility.Id, out var state) && state.IsLocked && IsKeeperAt(world, facility, true, state);

        /// <summary>The keeper is alive and at the door now, doing a lock step, it is not locked, and nobody worked the lock since the keeper got there.</summary>
        public static bool ShouldLock(RuntimeWorldState world, FacilityDefinition facility) =>
            world.Facilities.TryGet(facility.Id, out var state) && !state.IsLocked && IsKeeperAt(world, facility, false, state);

        private static bool IsKeeperAt(RuntimeWorldState world, FacilityDefinition facility, bool unlock, FacilityState state) =>
            world.Npcs.TryGet(facility.Keeper, out var keeper) && keeper.Status == NpcRoutineStatus.Acting && !world.Health.IsDead(facility.Keeper)
            && (unlock ? facility.IsUnlockStep(keeper.StepIndex) : facility.IsLockStep(keeper.StepIndex)) && state.LockChangedAt < keeper.StartedAt;

        private static void Set(RuntimeWorldState world, WorldOperationContext context, FacilityState before, FacilityState after)
        {
            world.Facilities.Set(after);
            context.RecordUndo(() => world.Facilities.Set(before));
        }

        private sealed class InitializeOperation : WorldOperation
        {
            private readonly FacilityDefinition _facility;

            public InitializeOperation(FacilityDefinition facility) => _facility = facility ?? throw new ArgumentNullException(nameof(facility));

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (world.Facilities.TryGet(_facility.Id, out _) || !world.Entities.TryGetKind(_facility.Id, out var kind) || kind != EntityKind.Facility)
                {
                    return WorldRuleViolation.InvalidFacility;
                }

                var start = LoopDefinition.StartTime;
                world.Facilities.Set(new FacilityState(_facility.Id, _facility.IsWithinHours(start) ? FacilityOperatingStatus.Open : FacilityOperatingStatus.Closed,
                    start, 0, _facility.InitiallyLocked, start, 0, false, start, 0));
                context.RecordUndo(() => world.Facilities.Remove(_facility.Id));
                return WorldRuleViolation.None;
            }
        }

        private sealed class OperatingOperation : WorldOperation
        {
            private readonly FacilityDefinition _facility;
            private readonly bool _open;

            public OperatingOperation(FacilityDefinition facility, bool open)
            {
                _facility = facility ?? throw new ArgumentNullException(nameof(facility));
                _open = open;
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (!world.Facilities.TryGet(_facility.Id, out var state))
                {
                    return WorldRuleViolation.InvalidFacility;
                }

                var status = _open ? FacilityOperatingStatus.Open : FacilityOperatingStatus.Closed;
                if (state.Operating == status)
                {
                    return WorldRuleViolation.FacilityUnchanged;
                }

                Set(world, context, state, state.WithOperating(status, context.Time));
                context.Emit(WorldEventType.FacilityOperatingChanged, _facility.Id);
                return WorldRuleViolation.None;
            }
        }

        private sealed class KeeperOperation : WorldOperation
        {
            private readonly FacilityDefinition _facility;
            private readonly bool _lock;

            public KeeperOperation(FacilityDefinition facility, bool @lock)
            {
                _facility = facility ?? throw new ArgumentNullException(nameof(facility));
                _lock = @lock;
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (!world.Facilities.TryGet(_facility.Id, out var state) || !IsKeeperAt(world, _facility, !_lock, state))
                {
                    return WorldRuleViolation.InvalidFacility;
                }

                var keeper = _facility.Keeper;
                if (_lock)
                {
                    if (state.IsLocked)
                    {
                        return WorldRuleViolation.FacilityUnchanged;
                    }

                    var after = state;
                    if (after.IsDoorOpen)
                    {
                        after = after.WithDoor(false, context.Time);
                        context.Emit(WorldEventType.FacilityDoorChanged, _facility.Id, keeper);
                    }

                    Set(world, context, state, after.WithLock(true, context.Time));
                    context.Emit(WorldEventType.FacilityLockChanged, _facility.Id, keeper);
                    return WorldRuleViolation.None;
                }

                if (!state.IsLocked)
                {
                    return WorldRuleViolation.FacilityUnchanged;
                }

                Set(world, context, state, state.WithLock(false, context.Time).WithDoor(true, context.Time));
                context.Emit(WorldEventType.FacilityLockChanged, _facility.Id, keeper);
                context.Emit(WorldEventType.FacilityDoorChanged, _facility.Id, keeper);
                return WorldRuleViolation.None;
            }
        }

        private sealed class DoorOperation : WorldOperation
        {
            private readonly EntityId _actor;
            private readonly FacilityDefinition _facility;
            private readonly SiteDefinition _inside;

            public DoorOperation(EntityId actor, FacilityDefinition facility, SiteDefinition inside)
            {
                _actor = actor;
                _facility = facility ?? throw new ArgumentNullException(nameof(facility));
                _inside = inside ?? throw new ArgumentNullException(nameof(inside));
                if (inside.Id != facility.Site)
                {
                    throw new ArgumentException("The inside must be the facility's site.", nameof(inside));
                }
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (_actor != world.LoopState.Protagonist)
                {
                    return WorldRuleViolation.InvalidActor;
                }

                if (world.Health.IsDead(_actor))
                {
                    return WorldRuleViolation.ActorDead;
                }

                if (!world.Facilities.TryGet(_facility.Id, out var state))
                {
                    return WorldRuleViolation.InvalidFacility;
                }

                if (!IsWithinReach(world, _actor, _facility))
                {
                    return WorldRuleViolation.FacilityOutOfReach;
                }

                if (state.IsLocked)
                {
                    // A locked door is found locked only by trying it; from inside, its lock turns by hand.
                    if (!IsInside(world, _actor, _inside))
                    {
                        return WorldRuleViolation.FacilityLocked;
                    }

                    Set(world, context, state, state.WithLock(false, context.Time).WithDoor(true, context.Time));
                    context.Emit(WorldEventType.FacilityLockChanged, _facility.Id, _actor);
                    context.Emit(WorldEventType.FacilityDoorChanged, _facility.Id, _actor);
                    return WorldRuleViolation.None;
                }

                Set(world, context, state, state.WithDoor(!state.IsDoorOpen, context.Time));
                context.Emit(WorldEventType.FacilityDoorChanged, _facility.Id, _actor);
                return WorldRuleViolation.None;
            }
        }
    }
}
