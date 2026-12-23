using System;
using PastFuture.Application.Commands;
using PastFuture.Application.Loops;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Facilities;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Application.Facilities
{
    /// <summary>
    /// The loop's facilities (M6 step 3, ADR-629): the scheduled openings and closings, the keeper locking and unlocking at
    /// the door, and the protagonist's door Command. Created by every <see cref="LoopRuntime"/>, so a prediction sandbox runs
    /// the same rules. A loop without facilities registers nothing.
    /// </summary>
    public sealed class FacilityService : ICommandHandler, IScheduledEventHandler, IStateReactionWork
    {
        private readonly LoopRuntime _loop;
        private CommandId _queued;

        public FacilityService(LoopRuntime loop)
        {
            _loop = loop ?? throw new ArgumentNullException(nameof(loop));
            CheckSavedFacilities();
            if (loop.Definition.Facilities.Count == 0)
            {
                return;
            }

            if (loop.Definition.City == null)
            {
                throw new ArgumentException("Facilities need the city that holds their sites.");
            }

            loop.Simulation.RegisterHandler(DoorCommand.TypeName, this);
            loop.Simulation.RegisterEventHandler(FacilityDefinition.OpenEventType, this);
            loop.Simulation.RegisterEventHandler(FacilityDefinition.CloseEventType, this);
            loop.Simulation.RegisterStateReactionWork(this);
        }

        public bool IsActive => _loop.IsActive && !_loop.IsTerminationRequested;

        public FacilityDefinition Find(EntityId facility) => _loop.Definition.FindFacility(facility);

        public System.Collections.Generic.IReadOnlyList<FacilityDefinition> Definitions => _loop.Definition.Facilities;

        public bool TryGetState(EntityId facility, out FacilityState state) => _loop.World.Facilities.TryGet(facility, out state);

        public bool IsOpen(EntityId facility) => TryGetState(facility, out var state) && state.Operating == FacilityOperatingStatus.Open;

        public bool IsLocked(EntityId facility) => TryGetState(facility, out var state) && state.IsLocked;

        public bool IsDoorOpen(EntityId facility) => TryGetState(facility, out var state) && state.IsDoorOpen;

        public FacilityAccess AccessFor(EntityId facility, EntityId actor)
        {
            var definition = Find(facility);
            return definition == null ? FacilityAccess.NotAllowed : FacilityOperations.Access(_loop.World, definition, actor);
        }

        /// <summary>The protagonist's committed position is inside the facility.</summary>
        public bool IsProtagonistInside(EntityId facility)
        {
            var definition = Find(facility);
            return definition != null && FacilityOperations.IsInside(_loop.World, _loop.Protagonist, Site(definition));
        }

        /// <summary>The facility the protagonist is inside without being allowed to be, or None. The crime it makes is recorded by the crime service (ADR-632).</summary>
        public EntityId UnauthorizedPresence
        {
            get
            {
                foreach (var facility in _loop.Definition.Facilities)
                {
                    if (FacilityOperations.IsInside(_loop.World, _loop.Protagonist, Site(facility))
                        && FacilityOperations.Access(_loop.World, facility, _loop.Protagonist) == FacilityAccess.NotAllowed)
                    {
                        return facility.Id;
                    }
                }

                return EntityId.None;
            }
        }

        public bool IsWithinHandReach(EntityId facility)
        {
            var definition = Find(facility);
            return definition != null && FacilityOperations.IsWithinReach(_loop.World, _loop.Protagonist, definition);
        }

        /// <summary>Works the door by hand: opens or closes it, or tries a locked one.</summary>
        public CommandSubmission WorkDoor(EntityId actor, EntityId facility)
        {
            if (actor == _loop.Protagonist && _queued.IsValid && _loop.Simulation.IsPending(_queued))
            {
                return new CommandSubmission(CommandSubmissionStatus.AlreadyQueued, _queued, CommandRejection.None);
            }

            var result = _loop.Simulation.Submit(CommandSource.Player, actor, new DoorCommand(facility));
            if (result.IsAccepted && actor == _loop.Protagonist)
            {
                _queued = result.Id;
            }

            return result;
        }

        public bool IsPending(CommandId command) => _loop.Simulation.IsPending(command);

        public bool TryGetReceipt(CommandId command, out CommandReceipt receipt) => _loop.Simulation.TryGetReceipt(command, out receipt);

        public CommandHandlerResult Handle(CommandContext context)
        {
            if (context.Command.Source != CommandSource.Player)
            {
                return CommandHandlerResult.Rejected(CommandRejection.SourceNotAllowed);
            }

            var facility = Find((context.Command.Payload as DoorCommand)?.Facility ?? EntityId.None);
            if (facility == null)
            {
                return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
            }

            // ADR-633: a held person works no door.
            if (_loop.Crime != null && _loop.World.Crime.HeldCustody(context.Command.Actor) != null)
            {
                return CommandHandlerResult.Rejected(CommandRejection.InCustody);
            }

            var change = context.BeginChange().Add(FacilityOperations.WorkDoor(context.Command.Actor, facility, Site(facility))).Build();
            return CommandHandlerResult.FromCommit(context.Commit(change));
        }

        public void Plan(ScheduledEventContext context)
        {
            foreach (var facility in _loop.Definition.Facilities)
            {
                foreach (var transition in facility.Transitions)
                {
                    if (transition.EventType == context.Event.EventType && transition.Occurrence == context.Event.OccurrenceIdentity)
                    {
                        context.Change.Add(FacilityOperations.SetOperating(facility, transition.Open));
                        return;
                    }
                }
            }

            throw new InvalidOperationException($"No facility transition for {context.Event}.");
        }

        string IStateReactionWork.Name => "Facilities.Keeper";

        bool IStateReactionWork.HasWork(RuntimeWorldState world, GameTime time)
        {
            foreach (var facility in _loop.Definition.Facilities)
            {
                if (FacilityOperations.ShouldUnlock(world, facility) || FacilityOperations.ShouldLock(world, facility))
                {
                    return true;
                }
            }

            return false;
        }

        void IStateReactionWork.React(StateReactionContext context)
        {
            var change = context.BeginChange();
            foreach (var facility in _loop.Definition.Facilities)
            {
                if (FacilityOperations.ShouldUnlock(context.World, facility))
                {
                    change.Add(FacilityOperations.KeeperUnlock(facility));
                }
                else if (FacilityOperations.ShouldLock(context.World, facility))
                {
                    change.Add(FacilityOperations.KeeperLock(facility));
                }
            }

            var result = context.Commit(change.Build());
            if (!result.IsCommitted)
            {
                throw new InvalidOperationException("The keeper could not work the lock: " + result);
            }
        }

        private SiteDefinition Site(FacilityDefinition facility) => _loop.Definition.City?.FindSite(facility.Site);

        /// <summary>A loaded world has the defined facilities, open exactly as the openings and closings that really ran say.</summary>
        private void CheckSavedFacilities()
        {
            var world = _loop.World;
            if (world.Facilities.Facilities.Count != _loop.Definition.Facilities.Count)
            {
                throw new ArgumentException("Saved facilities differ from the definition.");
            }

            foreach (var facility in _loop.Definition.Facilities)
            {
                if (!world.Facilities.TryGet(facility.Id, out var state))
                {
                    throw new ArgumentException($"Saved facility {facility.Id} is missing.");
                }

                var open = facility.IsWithinHours(Domain.Loops.LoopDefinition.StartTime);
                var changes = 0L;
                var changedAt = Domain.Loops.LoopDefinition.StartTime;
                foreach (var transition in facility.Transitions)
                {
                    if (!world.Schedule.TryGetByOccurrence(transition.EventType, transition.Occurrence, out var scheduled))
                    {
                        throw new ArgumentException($"Facility transition {transition.Occurrence} is not scheduled.");
                    }

                    if (scheduled.Status != ScheduledEventStatus.Scheduled && scheduled.Outcome == ScheduledEventOutcome.Executed)
                    {
                        open = transition.Open;
                        changes++;
                        changedAt = transition.Time;
                    }
                }

                if (state.Operating != (open ? FacilityOperatingStatus.Open : FacilityOperatingStatus.Closed) || state.OperatingChanges != changes
                    || state.OperatingChangedAt != changedAt)
                {
                    throw new ArgumentException($"Saved facility {facility.Id} differs from its executed hours.");
                }
            }
        }

        private sealed class DoorCommand : ICommandPayload
        {
            public const string TypeName = "Facility.Door";

            public DoorCommand(EntityId facility) => Facility = facility;

            public string CommandType => TypeName;
            public EntityId Facility { get; }
        }
    }
}
