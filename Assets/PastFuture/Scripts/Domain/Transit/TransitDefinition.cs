using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Transit
{
    /// <summary>One stop of a bus line (ADR-634): where the bus stands, and where a passenger gets on and off.</summary>
    public sealed class TransitStop
    {
        public TransitStop(string id, string name, string site, WorldPosition bus, WorldPosition door, PlayerPose alight)
        {
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(name) || string.IsNullOrEmpty(site)) throw new ArgumentException("A stop needs an id, a name and a site.");
            Id = id; Name = name; Site = site; Bus = bus; Door = door; Alight = alight ?? throw new ArgumentNullException(nameof(alight));
        }

        public string Id { get; }
        public string Name { get; }
        public string Site { get; }

        /// <summary>The bus's origin (floor level, middle of the body) while it stands here.</summary>
        public WorldPosition Bus { get; }

        /// <summary>The bus door while it stands here; boarding is judged by the distance to it.</summary>
        public WorldPosition Door { get; }
        public PlayerPose Alight { get; }
    }

    /// <summary>One run of the bus between its two stops. It can be boarded from <see cref="StandsFrom"/> until just before <see cref="Departs"/>.</summary>
    public sealed class TransitTrip
    {
        internal TransitTrip(TransitStop from, TransitStop to, GameTime standsFrom, GameTime departs, GameTime arrives)
        { From = from; To = to; StandsFrom = standsFrom; Departs = departs; Arrives = arrives; }

        public TransitStop From { get; }
        public TransitStop To { get; }
        public GameTime StandsFrom { get; }
        public GameTime Departs { get; }
        public GameTime Arrives { get; }
        public bool IsBoarding(GameTime time) => time >= StandsFrom && time < Departs;
    }

    /// <summary>
    /// One bus shuttling between two stops by a fixed daily timetable (M6 step 8, ADR-634, Handover 16-11 "실제 운행과 탑승, ETA").
    /// Where the bus is follows from the game time alone, so nothing about it is saved and every ability, load and prediction
    /// sees the same bus. It stands <see cref="Dwell"/> at a stop, then runs <see cref="RunTime"/> in a straight line at an
    /// even speed. Each day has <see cref="RoundTrips"/> there and back from the first stop; outside service it stands shut at
    /// the first stop. No delays, traffic or accidents exist yet.
    /// </summary>
    public sealed class TransitDefinition
    {
        private const long DayMs = GameTime.MillisecondsPerDay;

        public TransitDefinition(EntityId bus, string name, TransitStop first, TransitStop second, WorldPosition bodySize, WorldPosition seat,
            int firstDay, int lastDay, int serviceStartMinute, int roundTrips, GameDuration dwell, GameDuration runTime,
            long fare, string fareAccount, float boardDistance)
        {
            if (!bus.IsValid || string.IsNullOrEmpty(name)) throw new ArgumentException("A bus needs an entity and a name.");
            First = first ?? throw new ArgumentNullException(nameof(first));
            Second = second ?? throw new ArgumentNullException(nameof(second));
            if (first.Id == second.Id || first.Bus.Equals(second.Bus)) throw new ArgumentException("A line joins two different stops.");
            if (bodySize.X <= 0 || bodySize.Y <= 0 || bodySize.Z <= 0) throw new ArgumentException("A bus needs a body.", nameof(bodySize));
            if (firstDay < 1 || lastDay < firstDay) throw new ArgumentException("Service days must be ordered from Day 1.");
            if (dwell == GameDuration.Zero || runTime == GameDuration.Zero || roundTrips < 1 || serviceStartMinute < 0)
                throw new ArgumentException("A timetable needs a start, trips, a dwell and a run time.");
            if (fare <= 0 || string.IsNullOrEmpty(fareAccount)) throw new ArgumentException("A bus charges a fare into an account.");
            if (!(boardDistance > 0) || float.IsInfinity(boardDistance)) throw new ArgumentOutOfRangeException(nameof(boardDistance));
            Bus = bus; Name = name; BodySize = bodySize; Seat = seat; FirstDay = firstDay; LastDay = lastDay; ServiceStartMinute = serviceStartMinute;
            RoundTrips = roundTrips; Dwell = dwell; RunTime = runTime; Fare = fare; FareAccount = fareAccount; BoardDistance = boardDistance;
            if (checked((serviceStartMinute * GameTime.MillisecondsPerMinute) + (LegMs * 2 * roundTrips)) >= DayMs)
                throw new ArgumentException("A day's service must end on the same day.");
            if (firstDay == 1 && serviceStartMinute * GameTime.MillisecondsPerMinute < GameTime.StartTimeOfDayMilliseconds)
                throw new ArgumentException("Day 1 begins at 07:00; its service cannot start earlier.");
        }

        public EntityId Bus { get; }
        public string Name { get; }
        public TransitStop First { get; }
        public TransitStop Second { get; }
        public IReadOnlyList<TransitStop> Stops => new[] { First, Second };

        /// <summary>The body's outer size, standing on the floor at the bus's origin.</summary>
        public WorldPosition BodySize { get; }

        /// <summary>The passenger's feet relative to the bus's origin.</summary>
        public WorldPosition Seat { get; }
        public int FirstDay { get; }
        public int LastDay { get; }
        public int ServiceStartMinute { get; }
        public int RoundTrips { get; }
        public GameDuration Dwell { get; }
        public GameDuration RunTime { get; }
        public long Fare { get; }
        public string FareAccount { get; }
        public float BoardDistance { get; }

        private long LegMs => Dwell.Milliseconds + RunTime.Milliseconds;

        /// <summary>The trip whose stand or run contains <paramref name="time"/>, or null outside service.</summary>
        public TransitTrip TripAt(GameTime time)
        {
            if (time.Day < FirstDay || time.Day > LastDay) return null;
            var since = time.TimeOfDayMilliseconds - (ServiceStartMinute * GameTime.MillisecondsPerMinute);
            if (since < 0 || since >= LegMs * 2 * RoundTrips) return null;
            return Trip(time.Milliseconds - since, since / LegMs);
        }

        /// <summary>The next trip from <paramref name="stop"/> that has not left yet at <paramref name="time"/>, or null when none is left.</summary>
        public TransitTrip NextFrom(TransitStop stop, GameTime time)
        {
            if (stop != First && stop != Second) throw new ArgumentException("The stop is not on this line.", nameof(stop));
            for (var day = Math.Max(FirstDay, time.Day); day <= LastDay; day++)
            {
                // Day 1 begins at 07:00 (GameTime 0): its midnight lies before the loop, so count from the day's own offset.
                var start = ((day - 1) * DayMs) - GameTime.StartTimeOfDayMilliseconds + (ServiceStartMinute * GameTime.MillisecondsPerMinute);
                for (var leg = stop == First ? 0L : 1L; leg < 2L * RoundTrips; leg += 2)
                    if (start + (leg * LegMs) + Dwell.Milliseconds > time.Milliseconds) return Trip(start, leg);
            }

            return null;
        }

        /// <summary>The trip leaving <paramref name="stopId"/> exactly at <paramref name="departs"/>, or null.</summary>
        public TransitTrip FindTrip(string stopId, GameTime departs)
        {
            var stop = stopId == First.Id ? First : stopId == Second.Id ? Second : null;
            if (stop == null || departs.Milliseconds < 1) return null;
            var trip = TripAt(new GameTime(departs.Milliseconds - 1));
            return trip != null && trip.From == stop && trip.Departs == departs ? trip : null;
        }

        public WorldPosition BusAt(GameTime time)
        {
            var trip = TripAt(time);
            if (trip == null) return First.Bus;
            return time < trip.Departs ? trip.From.Bus : Between(trip, time);
        }

        /// <summary>The passenger's place in the bus on <paramref name="trip"/>; at or after its arrival, the place at the last stop.</summary>
        public WorldPosition SeatAt(TransitTrip trip, GameTime time)
        {
            var bus = time < trip.Departs ? trip.From.Bus : time >= trip.Arrives ? trip.To.Bus : Between(trip, time);
            return new WorldPosition(bus.X + Seat.X, bus.Y + Seat.Y, bus.Z + Seat.Z);
        }

        private WorldPosition Between(TransitTrip trip, GameTime time)
        {
            var part = (time - trip.Departs).Milliseconds / (double)RunTime.Milliseconds;
            var a = trip.From.Bus;
            var b = trip.To.Bus;
            return new WorldPosition((float)(a.X + ((b.X - (double)a.X) * part)), (float)(a.Y + ((b.Y - (double)a.Y) * part)), (float)(a.Z + ((b.Z - (double)a.Z) * part)));
        }

        private TransitTrip Trip(long serviceStart, long leg)
        {
            var stands = new GameTime(serviceStart + (leg * LegMs));
            var departs = stands + Dwell;
            return leg % 2 == 0 ? new TransitTrip(First, Second, stands, departs, departs + RunTime) : new TransitTrip(Second, First, stands, departs, departs + RunTime);
        }
    }
}
