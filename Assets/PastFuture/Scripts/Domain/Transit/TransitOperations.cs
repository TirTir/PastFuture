using System;
using System.Globalization;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Commerce;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Transit
{
    /// <summary>
    /// Boarding, riding and getting off (ADR-634). Boarding pays the fare, records the ride and seats the passenger in one
    /// change. While riding the world itself moves the passenger with the bus; at the arrival it puts the passenger on the stop.
    /// </summary>
    public static class TransitOperations
    {
        /// <param name="holding">The ability that holds an object at a distance (telekinesis): boarding waits until it lets go.</param>
        public static WorldOperation Board(EntityId actor, TransitDefinition line, AbilityId holding) => new BoardOperation(actor, line, holding);

        /// <summary>Moves the passenger to its seat's place now.</summary>
        public static WorldOperation Carry(long ride, TransitDefinition line) => new CarryOperation(ride, line);

        /// <summary>The bus has arrived: the passenger stands on the stop.</summary>
        public static WorldOperation Alight(long ride, TransitDefinition line) => new AlightOperation(ride, line);

        /// <summary>The ledger key of a ride's fare: a ride pays once.</summary>
        public static string FareKey(long ride) => "Fare:Ride" + ride.ToString(CultureInfo.InvariantCulture);
        public static string FareCause(long ride) => "Transit.Board:Ride" + ride.ToString(CultureInfo.InvariantCulture);

        public static bool IsWithinReach(RuntimeWorldState world, EntityId actor, TransitDefinition line, TransitStop stop)
        {
            var pose = world.PlayerPose.Current;
            if (pose == null || pose.Actor != actor) return false;
            var dx = (double)pose.Pose.Position.X - stop.Door.X;
            var dz = (double)pose.Pose.Position.Z - stop.Door.Z;
            return Math.Sqrt((dx * dx) + (dz * dz)) <= line.BoardDistance;
        }

        private static bool TryGetRide(RuntimeWorldState world, long id, TransitDefinition line, out RideRecord ride, out TransitTrip trip)
        {
            ride = null; trip = null;
            if (line == null || id <= 0 || id > world.Transit.Rides.Count) return false;
            ride = world.Transit.Rides[(int)id - 1];
            trip = line.FindTrip(ride.From, ride.Departs);
            return ride.IsRiding && ride.Bus == line.Bus && trip != null;
        }

        private sealed class BoardOperation : WorldOperation
        {
            private readonly EntityId _actor;
            private readonly TransitDefinition _line;
            private readonly AbilityId _holding;
            public BoardOperation(EntityId actor, TransitDefinition line, AbilityId holding) { _actor = actor; _holding = holding; _line = line ?? throw new ArgumentNullException(nameof(line)); }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (_actor != world.LoopState.Protagonist || !world.Entities.TryGetKind(_line.Bus, out var kind) || kind != EntityKind.Vehicle)
                    return WorldRuleViolation.InvalidTransit;
                if (world.Health.IsDead(_actor)) return WorldRuleViolation.ActorDead;
                if (world.Transit.RideOf(_actor) != null) return WorldRuleViolation.ActorRiding;
                if (world.Crime.HeldCustody(_actor) != null) return WorldRuleViolation.InvalidTransit;
                var trip = _line.TripAt(context.Time);
                if (trip == null || !trip.IsBoarding(context.Time)) return WorldRuleViolation.BusNotAtStop;
                if (!IsWithinReach(world, _actor, _line, trip.From)) return WorldRuleViolation.BusOutOfReach;
                // An object held by telekinesis cannot come along (ADR-634); a held item stays in the hand.
                foreach (var activation in world.Activations.GetActiveBy(_actor))
                    if (activation.Ability == _holding) return WorldRuleViolation.ActorControlling;

                var id = world.Transit.Rides.Count + 1;
                if (!world.Commerce.TryGetAccount(CommerceDefinition.PlayerAccount, out var wallet) || wallet.Owner != _actor) return WorldRuleViolation.InsufficientFunds;
                var paid = CommerceOperations.Transfer(FareKey(id), FareCause(id), LedgerKind.Fare, CommerceDefinition.PlayerAccount, _line.FareAccount, _line.Fare,
                    default, "Ride" + id.ToString(CultureInfo.InvariantCulture)).Apply(world, context);
                if (paid != WorldRuleViolation.None) return paid;
                world.Transit.Append(new RideRecord(id, _actor, _line.Bus, trip.From.Id, trip.To.Id, context.Time, trip.Departs, trip.Arrives, _line.Fare, RideStatus.Riding));
                context.RecordUndo(() => world.Transit.RemoveLast());
                context.Emit(WorldEventType.RideChanged, _actor, _line.Bus);
                return PlayerPoseOperations.Relocate(_actor, PlayerPose.At(_line.SeatAt(trip, context.Time), Yaw(trip))).Apply(world, context);
            }

            /// <summary>Facing the way the bus will go (0 is +Z, 90 is +X).</summary>
            private static float Yaw(TransitTrip trip)
            {
                var degrees = Math.Atan2((double)trip.To.Bus.X - trip.From.Bus.X, (double)trip.To.Bus.Z - trip.From.Bus.Z) * 180.0 / Math.PI;
                var yaw = (float)(degrees < 0 ? degrees + 360 : degrees);
                return yaw >= 360 ? 0 : yaw;
            }
        }

        private sealed class CarryOperation : WorldOperation
        {
            private readonly long _ride;
            private readonly TransitDefinition _line;
            public CarryOperation(long ride, TransitDefinition line) { _ride = ride; _line = line; }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (!TryGetRide(world, _ride, _line, out var ride, out var trip) || context.Time >= ride.Arrives) return WorldRuleViolation.InvalidTransit;
                return PlayerPoseOperations.Carry(ride.Actor, _line.SeatAt(trip, context.Time)).Apply(world, context);
            }
        }

        private sealed class AlightOperation : WorldOperation
        {
            private readonly long _ride;
            private readonly TransitDefinition _line;
            public AlightOperation(long ride, TransitDefinition line) { _ride = ride; _line = line; }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (!TryGetRide(world, _ride, _line, out var ride, out var trip) || context.Time < ride.Arrives) return WorldRuleViolation.InvalidTransit;
                if (world.Health.IsDead(ride.Actor)) return WorldRuleViolation.ActorDead;
                world.Transit.Replace(ride.Arrived());
                context.RecordUndo(() => world.Transit.Replace(ride));
                context.Emit(WorldEventType.RideChanged, ride.Actor, ride.Bus);
                return PlayerPoseOperations.Relocate(ride.Actor, trip.To.Alight).Apply(world, context);
            }
        }
    }
}
