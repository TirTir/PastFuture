using System;
using PastFuture.Application.Abilities;
using PastFuture.Application.Commands;
using PastFuture.Application.Loops;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Commerce;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.Transit;
using PastFuture.Domain.World;

namespace PastFuture.Application.Transit
{
    /// <summary>
    /// The loop's bus line (M6 step 8, ADR-634): the boarding Command, a phase 3 reaction that takes the passenger along with
    /// the bus, and the arrival at its exact time. Created by every <see cref="LoopRuntime"/>, so a prediction sandbox runs the
    /// same rules. A loop without a bus registers nothing.
    /// </summary>
    public sealed class TransitService : ICommandHandler, IStateReactionWork, INpcSimulationWork
    {
        private readonly LoopRuntime _loop;
        private CommandId _queued;

        public TransitService(LoopRuntime loop)
        {
            _loop = loop ?? throw new ArgumentNullException(nameof(loop));
            Definition = loop.Definition.Transit;
            CheckSaved();
            if (Definition == null) return;
            loop.Simulation.RegisterHandler(BoardCommand.TypeName, this);
            loop.Simulation.RegisterStateReactionWork(this);
            loop.Simulation.RegisterNpcWork(this);
        }

        /// <summary>The loop's bus line, or null.</summary>
        public TransitDefinition Definition { get; }

        private RuntimeWorldState World => _loop.World;

        /// <summary>The protagonist's ride going on now, or null.</summary>
        public RideRecord Ride => World.Transit.RideOf(_loop.Protagonist);

        public WorldPosition BusPosition => Definition.BusAt(_loop.Simulation.Now);

        /// <summary>
        /// Where to draw the bus in this frame: the timetable at the committed time plus the part of the next heartbeat that has
        /// already passed (ADR-638). For views only; rules use <see cref="BusPosition"/>. Never more than one heartbeat ahead.
        /// </summary>
        public WorldPosition ShownBusPosition
        {
            get
            {
                var clock = _loop.Simulation.Clock;
                return Definition.BusAt(new GameTime(clock.CommittedTime.Milliseconds + Math.Min(clock.PendingTimeBudget, GameClock.HeartbeatMilliseconds)));
            }
        }

        /// <summary>The trip whose bus stands open at a stop now, or null.</summary>
        public TransitTrip BoardingTrip
        {
            get
            {
                var trip = Definition?.TripAt(_loop.Simulation.Now);
                return trip != null && trip.IsBoarding(_loop.Simulation.Now) ? trip : null;
            }
        }

        public TransitTrip NextFrom(TransitStop stop) => Definition.NextFrom(stop, _loop.Simulation.Now);

        /// <summary>The protagonist's committed position is within reach of the open bus door.</summary>
        public bool CanReachDoor
        {
            get
            {
                var trip = BoardingTrip;
                return trip != null && TransitOperations.IsWithinReach(World, _loop.Protagonist, Definition, trip.From);
            }
        }

        /// <summary>How near a stop its timetable can be read, metres (provisional).</summary>
        public const double ReadDistance = 6;

        /// <summary>The stop whose timetable the protagonist can read from where it stands, or null.</summary>
        public TransitStop StopNearby
        {
            get
            {
                var pose = World.PlayerPose.Current;
                if (Definition == null || pose == null) return null;
                foreach (var stop in Definition.Stops)
                {
                    var dx = (double)pose.Pose.Position.X - stop.Door.X;
                    var dz = (double)pose.Pose.Position.Z - stop.Door.Z;
                    if (Math.Sqrt((dx * dx) + (dz * dz)) <= ReadDistance && _loop.Definition.City.FindSite(stop.Site).Contains(pose.Pose.Position)) return stop;
                }

                return null;
            }
        }

        public CommandSubmission Board()
        {
            if (_queued.IsValid && _loop.Simulation.IsPending(_queued))
                return new CommandSubmission(CommandSubmissionStatus.AlreadyQueued, _queued, CommandRejection.None);
            var result = _loop.Simulation.Submit(CommandSource.Player, _loop.Protagonist, new BoardCommand());
            if (result.IsAccepted) _queued = result.Id;
            return result;
        }

        public bool IsPending(CommandId command) => _loop.Simulation.IsPending(command);

        public bool TryGetReceipt(CommandId command, out CommandReceipt receipt) => _loop.Simulation.TryGetReceipt(command, out receipt);

        public CommandHandlerResult Handle(CommandContext context)
        {
            if (context.Command.Source != CommandSource.Player) return CommandHandlerResult.Rejected(CommandRejection.SourceNotAllowed);
            if (context.Command.Actor != _loop.Protagonist || !(context.Command.Payload is BoardCommand)) return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
            if (World.Crime.HeldCustody(context.Command.Actor) != null) return CommandHandlerResult.Rejected(CommandRejection.InCustody);
            return CommandHandlerResult.FromCommit(context.Commit(context.BeginChange().Add(TransitOperations.Board(context.Command.Actor, Definition, TelekinesisAbility.Id)).Build()));
        }

        string IStateReactionWork.Name => "Transit.Ride";

        bool IStateReactionWork.HasWork(RuntimeWorldState world, GameTime time)
        {
            var ride = world.Transit.RideOf(_loop.Protagonist);
            if (ride == null || world.Health.IsDead(ride.Actor)) return false;
            return time >= ride.Arrives || !world.PlayerPose.Current.Pose.Position.Equals(Definition.SeatAt(Definition.FindTrip(ride.From, ride.Departs), time));
        }

        void IStateReactionWork.React(StateReactionContext context)
        {
            var ride = Ride;
            var operation = context.Now >= ride.Arrives ? TransitOperations.Alight(ride.Id, Definition) : TransitOperations.Carry(ride.Id, Definition);
            var result = context.Commit(context.BeginChange().Add(operation).Build());
            if (!result.IsCommitted) throw new InvalidOperationException($"The ride failed: {result}.");
        }

        /// <summary>The arrival happens at its exact time, not at the next heartbeat.</summary>
        public GameTime? NextBoundaryAfter(GameTime time)
        {
            var ride = Ride;
            return ride != null && ride.Arrives > time ? ride.Arrives : (GameTime?)null;
        }

        public bool HasActionCompletions(GameTime time) => false;
        public void CompleteActions(NpcActionContext context) { }
        public bool HasDecisions(GameTime time) => false;
        public void Decide(GameTime time) { }

        /// <summary>A loaded world holds only rides of this line's timetable at its fare, and its passenger sits in the bus.</summary>
        private void CheckSaved()
        {
            var rides = World.Transit.Rides;
            if (Definition == null)
            {
                if (rides.Count != 0) throw new ArgumentException("Saved rides exist in a loop without a bus.");
                return;
            }

            foreach (var ride in rides)
            {
                var trip = Definition.FindTrip(ride.From, ride.Departs);
                if (trip == null || ride.Bus != Definition.Bus || ride.To != trip.To.Id || ride.Arrives != trip.Arrives || !trip.IsBoarding(ride.BoardedAt)
                    || ride.Fare != Definition.Fare || !World.Commerce.TryGetTransaction(TransitOperations.FareKey(ride.Id), out var fare)
                    || fare.AmountOn(Definition.FareAccount) != Definition.Fare)
                    throw new ArgumentException($"Ride {ride.Id} is not on the timetable.");
                var pose = World.PlayerPose.Current;
                if (ride.IsRiding && !pose.Pose.Position.Equals(Definition.SeatAt(trip, pose.ObservedAt)))
                    throw new ArgumentException($"The passenger of ride {ride.Id} is not in the bus.");
            }
        }

        private sealed class BoardCommand : ICommandPayload
        {
            public const string TypeName = "Transit.Board";
            public string CommandType => TypeName;
        }
    }
}
