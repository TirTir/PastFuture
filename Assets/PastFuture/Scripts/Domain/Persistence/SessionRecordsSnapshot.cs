using System;
using System.Collections.Generic;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Persistence
{
    public sealed class ArchiveRecordData
    {
        public long TransitionId { get; set; }

        public string Session { get; set; }

        public int Loop { get; set; }

        public ContentVersionData Content { get; set; }

        /// <summary>Null when the loop ended before a choice.</summary>
        public string SelectedAbility { get; set; }

        public long StartTime { get; set; }

        public long FinalTime { get; set; }

        public long FinalRevision { get; set; }

        public int Reason { get; set; }

        public DeathData Death { get; set; }

        public int KnowledgeAcquired { get; set; }
    }

    public sealed class TransitionData
    {
        public long TransitionId { get; set; }

        public string Session { get; set; }

        public int SourceLoop { get; set; }

        public int TargetLoop { get; set; }

        public int Reason { get; set; }

        public long SourceFinalRevision { get; set; }

        public int Phase { get; set; }

        public int Attempts { get; set; }

        public string LastError { get; set; }
    }

    public sealed class PersistentKnowledgeData
    {
        public string OriginSession { get; set; }

        public int OriginLoop { get; set; }

        public long AcquiredTime { get; set; }

        public string Key { get; set; }

        public int Channel { get; set; }

        public int Classification { get; set; }
        public PersistentClaimData[] Claims { get; set; }
    }

    /// <summary>
    /// The session's own records as save DTOs (Handover 16-16 SessionPersistentSnapshot, PendingTransitionRecord; ADR-588):
    /// the loop archive, the inherited knowledge and the transition records. Final archive records come back as they were
    /// written (16-15 "최종 기록 불변").
    /// </summary>
    public static class SessionRecordsSnapshot
    {
        public static string ToData(SessionId session) => session.Value.ToString("D");

        public static SessionId SessionFromData(string data)
        {
            if (data == null || !Guid.TryParseExact(data, "D", out var guid) || guid == Guid.Empty)
            {
                throw new SnapshotException($"'{data}' is not a session id.");
            }

            return new SessionId(guid);
        }

        public static ContentVersionData ToData(ContentVersion content) => new ContentVersionData { ScenarioId = content.ScenarioId, Version = content.Version };

        public static ContentVersion FromData(ContentVersionData data)
        {
            WorldSnapshot.Require(data, "content version");
            return data.ScenarioId == null ? ContentVersion.None : new ContentVersion(data.ScenarioId, data.Version);
        }

        public static ArchiveRecordData ToData(LoopArchiveRecord record) => new ArchiveRecordData
        {
            TransitionId = record.TransitionId,
            Session = ToData(record.Session),
            Loop = record.Loop.Sequence,
            Content = ToData(record.Content),
            SelectedAbility = record.SelectedAbility.IsValid ? record.SelectedAbility.Value : null,
            StartTime = record.StartTime.Milliseconds,
            FinalTime = record.FinalTime.Milliseconds,
            FinalRevision = record.FinalRevision,
            Reason = (int)record.Reason,
            Death = WorldSnapshot.ToData(record.Death),
            KnowledgeAcquired = record.KnowledgeAcquired,
        };

        public static LoopArchiveRecord FromData(ArchiveRecordData data)
        {
            return Guard(() =>
            {
                WorldSnapshot.Require(data, "archive record");
                return LoopArchiveRecord.Restore(
                    data.TransitionId,
                    SessionFromData(data.Session),
                    new LoopId(data.Loop),
                    FromData(data.Content),
                    data.SelectedAbility == null ? AbilityId.None : new AbilityId(data.SelectedAbility),
                    new GameTime(data.StartTime),
                    new GameTime(data.FinalTime),
                    data.FinalRevision,
                    WorldSnapshot.Enum<LoopTerminationReason>(data.Reason),
                    WorldSnapshot.FromData(data.Death),
                    data.KnowledgeAcquired);
            });
        }

        public static TransitionData ToData(LoopTransitionRecord record) =>
            record == null
                ? null
                : new TransitionData
                {
                    TransitionId = record.TransitionId,
                    Session = ToData(record.Session),
                    SourceLoop = record.SourceLoop.Sequence,
                    TargetLoop = record.TargetLoop.Sequence,
                    Reason = (int)record.Reason,
                    SourceFinalRevision = record.SourceFinalRevision,
                    Phase = (int)record.Phase,
                    Attempts = record.Attempts,
                    LastError = record.LastError,
                };

        public static LoopTransitionRecord FromData(TransitionData data)
        {
            if (data == null)
            {
                return null;
            }

            return Guard(() => new LoopTransitionRecord(
                data.TransitionId,
                SessionFromData(data.Session),
                new LoopId(data.SourceLoop),
                new LoopId(data.TargetLoop),
                WorldSnapshot.Enum<LoopTerminationReason>(data.Reason),
                data.SourceFinalRevision,
                WorldSnapshot.Enum<LoopTransitionPhase>(data.Phase),
                data.Attempts,
                data.LastError));
        }

        public static PersistentKnowledgeData[] ToData(PersistentKnowledgeStore store)
        {
            var records = new List<PersistentKnowledgeData>();
            foreach (var record in store.Records)
            {
                var claims = new List<PersistentClaimData>();
                foreach (var claim in record.Claims) claims.Add(KnowledgeSnapshots.ToData(claim));
                records.Add(new PersistentKnowledgeData
                {
                    OriginSession = ToData(record.OriginSession),
                    OriginLoop = record.OriginLoop.Sequence,
                    AcquiredTime = record.AcquiredTime.Milliseconds,
                    Key = record.Key.Value,
                    Channel = (int)record.Channel,
                    Classification = (int)record.Classification,
                    Claims = claims.ToArray(),
                });
            }

            return records.ToArray();
        }

        /// <summary>The store in its saved order; a repeated (origin loop, key) or an order the merge rule would change is refused.</summary>
        public static PersistentKnowledgeStore FromData(PersistentKnowledgeData[] data)
        {
            return Guard(() =>
            {
                var records = new List<PersistentKnowledgeRecord>();
                foreach (var record in WorldSnapshot.Require(data, "persistent knowledge"))
                {
                    WorldSnapshot.Require(record, "persistent knowledge record");
                    var claims = new List<PersistentClaimSnapshot>();
                    foreach (var claim in WorldSnapshot.Require(record.Claims, "inherited claims")) claims.Add(KnowledgeSnapshots.FromData(claim));
                    records.Add(new PersistentKnowledgeRecord(
                        SessionFromData(record.OriginSession),
                        new LoopId(record.OriginLoop),
                        new GameTime(record.AcquiredTime),
                        new KnowledgeKey(record.Key),
                        WorldSnapshot.Enum<KnowledgeChannel>(record.Channel),
                        WorldSnapshot.Enum<KnowledgeClassification>(record.Classification), claims));
                }

                var store = PersistentKnowledgeStore.Empty.Merged(records);
                if (store.Count != records.Count)
                {
                    throw new SnapshotException("Persistent knowledge has a repeated (origin loop, key).");
                }

                for (var i = 0; i < records.Count; i++)
                {
                    if (!ReferenceEquals(store.Records[i], records[i]))
                    {
                        throw new SnapshotException("Persistent knowledge has a repeated record or is out of order.");
                    }
                }

                return store;
            });
        }

        private static T Guard<T>(Func<T> read)
        {
            try
            {
                return read();
            }
            catch (SnapshotException)
            {
                throw;
            }
            catch (Exception e) when (e is ArgumentException || e is InvalidOperationException)
            {
                throw new SnapshotException("Session records are malformed: " + e.Message, e);
            }
        }
    }
}
