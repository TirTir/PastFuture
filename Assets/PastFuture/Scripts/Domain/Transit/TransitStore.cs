using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Transit
{
    public enum RideStatus
    {
        Riding = 1,
        Arrived = 2,
    }

    /// <summary>
    /// One actual ride (ADR-634): who boarded which departure, the fare paid at that moment, and the arrival. A ride that ends
    /// with the loop (death, restart) stays Riding.
    /// </summary>
    public sealed class RideRecord
    {
        public RideRecord(long id, EntityId actor, EntityId bus, string from, string to, GameTime boardedAt, GameTime departs, GameTime arrives, long fare, RideStatus status)
        {
            if (id <= 0 || !actor.IsValid || !bus.IsValid || string.IsNullOrEmpty(from) || string.IsNullOrEmpty(to) || from == to)
                throw new ArgumentException("A ride needs an id, a passenger, a bus and two stops.");
            if (boardedAt >= departs || departs >= arrives || fare <= 0 || !Enum.IsDefined(typeof(RideStatus), status))
                throw new ArgumentException("A ride is boarded before it leaves, arrives after that and costs a fare.");
            Id = id; Actor = actor; Bus = bus; From = from; To = to; BoardedAt = boardedAt; Departs = departs; Arrives = arrives; Fare = fare; Status = status;
        }

        public long Id { get; }
        public EntityId Actor { get; }
        public EntityId Bus { get; }
        public string From { get; }
        public string To { get; }
        public GameTime BoardedAt { get; }
        public GameTime Departs { get; }
        public GameTime Arrives { get; }
        public long Fare { get; }
        public RideStatus Status { get; }
        public bool IsRiding => Status == RideStatus.Riding;
        internal RideRecord Arrived() => new RideRecord(Id, Actor, Bus, From, To, BoardedAt, Departs, Arrives, Fare, RideStatus.Arrived);
    }

    /// <summary>Loop-scoped rides in the order they were boarded. Changes only through <see cref="TransitOperations"/>.</summary>
    public sealed class TransitStore
    {
        private readonly List<RideRecord> _rides = new List<RideRecord>();
        internal TransitStore() { }

        /// <summary>Ids are 1, 2, 3, ...</summary>
        public IReadOnlyList<RideRecord> Rides => _rides.AsReadOnly();

        /// <summary>The ride <paramref name="actor"/> is on now, or null.</summary>
        public RideRecord RideOf(EntityId actor)
        {
            for (var i = _rides.Count - 1; i >= 0; i--)
                if (_rides[i].Actor == actor) return _rides[i].IsRiding ? _rides[i] : null;
            return null;
        }

        /// <summary>How often rides put a passenger somewhere: into the seat, and out again at the arrival.</summary>
        public long Moves
        {
            get
            {
                long moves = 0;
                foreach (var ride in _rides) moves += ride.IsRiding ? 1 : 2;
                return moves;
            }
        }

        internal void Append(RideRecord ride) => _rides.Add(ride);
        internal void RemoveLast() => _rides.RemoveAt(_rides.Count - 1);
        internal void Replace(RideRecord ride) => _rides[(int)ride.Id - 1] = ride;
    }
}
