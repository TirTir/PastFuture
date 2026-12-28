using System;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Transit
{
    /// <summary>
    /// One car that stands, is driven once in a straight line at an even speed, and stands again (ADR-649). It sets out only when
    /// its departure event has happened; where it is follows from that and the game time, so nothing about it is saved and every
    /// load and prediction sees the same car. While it moves, it strikes who is in front of it. Immutable.
    /// </summary>
    public sealed class VehicleRunDefinition
    {
        /// <summary>How far a person's body reaches from its feet, metres: the radius of the player's body.</summary>
        public const float PersonRadius = 0.3f;

        /// <param name="bodySize">Width (X), height (Y) and length along the way (Z).</param>
        public VehicleRunDefinition(EntityId vehicle, EntityId driver, WorldPosition from, WorldPosition to, GameTime departs, GameDuration runTime,
            WorldPosition bodySize, string departureEvent)
        {
            if (!vehicle.IsValid || !driver.IsValid || vehicle == driver) throw new ArgumentException("A run needs a car and a driver.");
            if (from.Equals(to) || from.Y != to.Y || runTime.Milliseconds <= 0) throw new ArgumentException("A run needs a level way and time.");
            if (!(bodySize.X > 0) || !(bodySize.Y > 0) || !(bodySize.Z > 0)) throw new ArgumentException("A car needs a body.", nameof(bodySize));
            if (string.IsNullOrEmpty(departureEvent)) throw new ArgumentException("A run needs its departure event.", nameof(departureEvent));
            Vehicle = vehicle; Driver = driver; From = from; To = to; Departs = departs; RunTime = runTime; BodySize = bodySize; DepartureEvent = departureEvent;
        }

        public EntityId Vehicle { get; }
        public EntityId Driver { get; }

        /// <summary>The middle of the body at floor level before and after the run.</summary>
        public WorldPosition From { get; }
        public WorldPosition To { get; }
        public GameTime Departs { get; }
        public GameDuration RunTime { get; }
        public GameTime Arrives => Departs + RunTime;
        public WorldPosition BodySize { get; }

        /// <summary>The event, scheduled once by the initial world for <see cref="Departs"/>, that sets the car in motion.</summary>
        public string DepartureEvent { get; }

        public bool HasDeparted(RuntimeWorldState world) =>
            world.Schedule.TryGetByOccurrence(DepartureEvent, ScheduledEventDefinition.InitialOccurrence, out var departure)
            && departure.Outcome == ScheduledEventOutcome.Executed;

        public WorldPosition PositionAt(RuntimeWorldState world, GameTime time)
        {
            if (time <= Departs || !HasDeparted(world)) return From;
            if (time >= Arrives) return To;
            var t = (double)(time.Milliseconds - Departs.Milliseconds) / RunTime.Milliseconds;
            return new WorldPosition((float)(From.X + (((double)To.X - From.X) * t)), From.Y, (float)(From.Z + (((double)To.Z - From.Z) * t)));
        }

        /// <summary>The car has been moving up to <paramref name="time"/>.</summary>
        public bool IsMoving(RuntimeWorldState world, GameTime time) => time > Departs && time <= Arrives && HasDeparted(world);

        /// <summary>
        /// The moving car meets a person whose feet are here: within its width, from its middle to just before its front. Leaning on
        /// its side or standing behind it when it sets out is no collision.
        /// </summary>
        public bool Strikes(RuntimeWorldState world, GameTime time, WorldPosition feet)
        {
            if (!IsMoving(world, time)) return false;
            var car = PositionAt(world, time);
            double wayX = (double)To.X - From.X, wayZ = (double)To.Z - From.Z;
            var length = Math.Sqrt((wayX * wayX) + (wayZ * wayZ));
            wayX /= length;
            wayZ /= length;
            double x = (double)feet.X - car.X, z = (double)feet.Z - car.Z;
            var ahead = (x * wayX) + (z * wayZ);
            var aside = Math.Abs((x * wayZ) - (z * wayX));
            return ahead >= 0 && ahead <= (BodySize.Z / 2) + PersonRadius && aside <= BodySize.X / 2 && Math.Abs(feet.Y - car.Y) < BodySize.Y;
        }

        /// <summary>The one step of the driver's routine that is this run: it moves with the car, not at a walking pace.</summary>
        public bool IsRide(EntityId actor, WorldPosition from, NpcRoutineStep step) =>
            actor == Driver && from.Equals(From) && step.Destination.Equals(To) && step.NotBefore == Departs && step.TravelTime == RunTime;
    }
}
