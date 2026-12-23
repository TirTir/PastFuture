using System;
using System.Collections.Generic;
using PastFuture.Domain.Commerce;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Time;
using PastFuture.Domain.Transit;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Persistence
{
    public sealed class RideData
    {
        public long Id { get; set; }
        public long Actor { get; set; }
        public long Bus { get; set; }
        public string From { get; set; }
        public string To { get; set; }
        public long BoardedAt { get; set; }
        public long Departs { get; set; }
        public long Arrives { get; set; }
        public long Fare { get; set; }
        public int Status { get; set; }
    }

    /// <summary>World schema 30 (ADR-634). Always present; empty in a loop without a bus. The bus itself is not saved.</summary>
    public sealed class TransitStoreData
    {
        public RideData[] Rides { get; set; }
    }

    internal static class TransitSnapshots
    {
        internal static TransitStoreData Capture(TransitStore store)
        {
            var rides = new List<RideData>();
            foreach (var r in store.Rides)
                rides.Add(new RideData { Id = r.Id, Actor = r.Actor.Value, Bus = r.Bus.Value, From = r.From, To = r.To, BoardedAt = r.BoardedAt.Milliseconds,
                    Departs = r.Departs.Milliseconds, Arrives = r.Arrives.Milliseconds, Fare = r.Fare, Status = (int)r.Status });
            return new TransitStoreData { Rides = rides.ToArray() };
        }

        internal static void Restore(TransitStore store, TransitStoreData data)
        {
            WorldSnapshot.Require(data, "transit");
            try
            {
                foreach (var r in WorldSnapshot.Require(data.Rides, "rides"))
                {
                    WorldSnapshot.Require(r, "ride");
                    store.Append(new RideRecord(r.Id, new EntityId(r.Actor), new EntityId(r.Bus), r.From, r.To, new GameTime(r.BoardedAt), new GameTime(r.Departs),
                        new GameTime(r.Arrives), r.Fare, WorldSnapshot.Enum<RideStatus>(r.Status)));
                }
            }
            catch (ArgumentException e) { throw new SnapshotException("Invalid ride record.", e); }
        }

        /// <summary>
        /// Rides follow one another, only the last can still be going on, each is paid by exactly one fare transaction, and the
        /// player was moved by the world exactly as often as arrests and rides say. The timetable is checked by the service.
        /// </summary>
        internal static void Validate(RuntimeWorldState world, List<string> errors)
        {
            var rides = world.Transit.Rides;
            var now = world.LastCommitTime;
            var fares = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < rides.Count; i++)
            {
                var r = rides[i];
                if (r.Id != i + 1 || r.Actor != world.LoopState.Protagonist || !world.Entities.TryGetKind(r.Bus, out var kind) || kind != EntityKind.Vehicle
                    || r.BoardedAt > now || (i > 0 && (rides[i - 1].IsRiding || r.BoardedAt < rides[i - 1].Arrives)) || (!r.IsRiding && r.Arrives > now)
                    || (r.IsRiding && (world.Crime.HeldCustody(r.Actor) != null || (r.Arrives < now && !world.Health.IsDead(r.Actor)))))
                    errors.Add($"Invalid ride {r.Id}.");
                var key = TransitOperations.FareKey(r.Id);
                if (!world.Commerce.TryGetTransaction(key, out var fare) || fare.Kind != LedgerKind.Fare || fare.Amount != r.Fare || fare.Time != r.BoardedAt
                    || fare.AmountOn(CommerceDefinition.PlayerAccount) != -r.Fare)
                    errors.Add($"Ride {r.Id}'s fare differs from the ledger.");
                fares.Add(key);
            }

            foreach (var t in world.Commerce.Transactions)
                if (t.Kind == LedgerKind.Fare && !fares.Contains(t.Key)) errors.Add($"Fare {t.Key} has no ride.");
            if ((world.PlayerPose.Current?.Relocations ?? 0) != world.Crime.Custodies.Count + world.Transit.Moves)
                errors.Add("The player was moved by something else than an arrest or a ride.");
        }
    }
}
