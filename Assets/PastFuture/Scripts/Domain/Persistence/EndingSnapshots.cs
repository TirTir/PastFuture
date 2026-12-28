using System.Collections.Generic;
using PastFuture.Domain.Endings;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Persistence
{
    /// <summary>One ending record (ADR-607). Used by the world (this loop) and by the session (earlier loops).</summary>
    public sealed class EndingData
    {
        public string Id { get; set; }
        public int Loop { get; set; }
        public long Time { get; set; }
        public long Actor { get; set; }
        public CauseData Cause { get; set; }
    }

    public static class EndingSnapshots
    {
        public static EndingData ToData(EndingRecord record) => new EndingData
        {
            Id = record.Id, Loop = record.Loop.Sequence, Time = record.Time.Milliseconds, Actor = record.Actor.Value,
            Cause = WorldSnapshot.ToData(record.Cause),
        };

        public static EndingRecord FromData(EndingData data)
        {
            WorldSnapshot.Require(data, "ending");
            try
            {
                return new EndingRecord(data.Id, new LoopId(data.Loop), new GameTime(data.Time), new EntityId(data.Actor), WorldSnapshot.FromData(data.Cause));
            }
            catch (System.ArgumentException e)
            {
                throw new SnapshotException("Invalid ending record.", e);
            }
        }

        internal static EndingData[] Capture(EndingStore store)
        {
            var list = new List<EndingData>();
            foreach (var record in store.Records) list.Add(ToData(record));
            return list.ToArray();
        }

        internal static void Restore(EndingStore store, EndingData[] data)
        {
            foreach (var entry in WorldSnapshot.Require(data, "endings")) store.Add(FromData(entry));
        }

        /// <summary>
        /// Every record belongs to this loop and protagonist, was committed, is unique, and matches the world it explains:
        /// an accident death is the protagonist's actual death by the same scheduled event; a survival is that event
        /// expired or cancelled while the protagonist was not killed by it.
        /// </summary>
        internal static void Validate(RuntimeWorldState world, List<string> errors)
        {
            var seen = new HashSet<string>();
            GameTime previous = default;
            foreach (var record in world.Endings.Records)
            {
                if (record.Loop != world.Loop || record.Actor != world.LoopState.Protagonist || record.Time > world.LastCommitTime
                    || record.Time < previous || !seen.Add(record.Id))
                {
                    errors.Add($"Ending {record} does not belong to this loop.");
                    continue;
                }

                previous = record.Time;
                if (record.Cause.Kind != Commands.CauseKind.ScheduledEvent || record.Cause.Id <= 0
                    || !world.Schedule.TryGet(new ScheduledEventId(record.Cause.Id), out var cause) || !cause.IsTerminal
                    || cause.FinishedTime != record.Time)
                {
                    errors.Add($"Ending {record} has no finished cause.");
                    continue;
                }

                if (EndingCatalog.IsAccidentDeath(record.Id))
                {
                    if ((record.Id == FormalEndings.PredestinedDeath) != (cause.EventType == FormalEndings.AccidentEvent) || cause.Outcome != ScheduledEventOutcome.Executed || !world.Health.TryGetDeath(record.Actor, out var death)
                        || !death.Cause.Equals(record.Cause) || death.Time != record.Time)
                        errors.Add($"Ending {record} does not match the protagonist's death.");
                }
                else if (record.Id == TestEndings.SurvivedAccident)
                {
                    if ((cause.Outcome != ScheduledEventOutcome.WindowExpired && cause.Outcome != ScheduledEventOutcome.ConditionCancelled)
                        || (world.Health.TryGetDeath(record.Actor, out var death) && death.Time <= record.Time))
                        errors.Add($"Ending {record} does not match a survived accident.");
                }
            }

            if (seen.Contains(TestEndings.AccidentDeath) && seen.Contains(TestEndings.SurvivedAccident))
                errors.Add("A loop cannot both die in and survive the test accident.");
        }
    }
}
