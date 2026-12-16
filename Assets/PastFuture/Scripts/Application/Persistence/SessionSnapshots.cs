using System;
using System.Collections.Generic;
using PastFuture.Application.Loops;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.World;

namespace PastFuture.Application.Persistence
{
    /// <summary>
    /// Full snapshot of a session and its active loop (Handover 16-16, ADR-588). <see cref="Capture"/> needs a stable
    /// boundary (<see cref="SessionRuntime.IsAtSafePoint"/>) and only reads. <see cref="Restore"/> builds a new session
    /// whose active loop is a new runtime in the next execution generation; the running session, if any, is not touched
    /// (16-16 "현 활성 세계 덮어쓰기 전 후보 검증"). Waiting Commands, receipts, subscriptions, holds and pauses are not
    /// part of a snapshot: holds follow the world again, the rest belongs to the old runtime (16-16 transient 구분).
    /// </summary>
    public static class SessionSnapshots
    {
        /// <summary>Schema of <see cref="SessionSnapshotData"/> and <see cref="LoopSnapshotData"/> apart from the world.</summary>
        public const int SchemaVersion = 6;
        public const int SimulationSchemaVersion = 2;

        public static SessionSnapshotData Capture(SessionRuntime session, IScheduledEventPayloadCodec payloads)
        {
            if (session == null)
            {
                throw new ArgumentNullException(nameof(session));
            }

            if (!session.IsAtSafePoint)
            {
                throw new SnapshotException($"{session} is not at a safe point (processing, undelivered events or waiting Commands).");
            }

            var loop = session.ActiveLoop;
            var archive = new List<ArchiveRecordData>();
            foreach (var record in session.Archive)
            {
                archive.Add(SessionRecordsSnapshot.ToData(record));
            }

            return new SessionSnapshotData
            {
                Session = SessionRecordsSnapshot.ToData(session.Id),
                Content = SessionRecordsSnapshot.ToData(session.Definition.Content),
                NextLoopSequence = session.NextLoopSequence,
                NextTransitionId = session.NextTransitionId,
                Archive = archive.ToArray(),
                PersistentKnowledge = SessionRecordsSnapshot.ToData(session.PersistentKnowledge),
                Journal = JournalSnapshots.Capture(session.Journal),
                PredictionNotes = PredictionNoteSnapshots.Capture(session.PredictionNotes),
                Endings = Endings(session),
                PendingTransition = SessionRecordsSnapshot.ToData(session.PendingTransition),
                LastTransition = SessionRecordsSnapshot.ToData(session.LastTransition),
                ActiveLoop = new LoopSnapshotData
                {
                    Loop = loop.Id.Sequence,
                    ExecutionGeneration = loop.ExecutionGeneration,
                    Clock = WorldSnapshot.CaptureClock(loop.Simulation.Clock),
                    ExecutionSequence = loop.Simulation.ExecutionSequence,
                    BoundaryCount = loop.Simulation.BoundaryCount,
                    LastIssuedCommandId = loop.Simulation.LastIssuedCommandId,
                    LastCommandSequence = loop.Simulation.LastCommandSequence,
                    World = WorldSnapshot.Capture(loop.World, payloads),
                },
            };
        }

        private static EndingData[] Endings(SessionRuntime session)
        {
            var list = new List<EndingData>();
            foreach (var record in session.ExperiencedEndings) list.Add(EndingSnapshots.ToData(record));
            return list.ToArray();
        }

        /// <summary>
        /// A session from <paramref name="data"/> played with <paramref name="definition"/>. Refused (<see cref="SnapshotException"/>)
        /// if the data is malformed or inconsistent, or was saved with other content (16-16 "Session의 시나리오/초기 세계
        /// 버전 고정", SAVE_T048).
        /// </summary>
        public static SessionRuntime Restore(
            SessionSnapshotData data,
            SessionDefinition definition,
            IScheduledEventPayloadCodec payloads,
            ILoopWorldFactory worlds = null)
        {
            if (definition == null)
            {
                throw new ArgumentNullException(nameof(definition));
            }

            WorldSnapshot.Require(data, "session");
            var id = SessionRecordsSnapshot.SessionFromData(data.Session);
            var content = SessionRecordsSnapshot.FromData(data.Content);
            if (content != definition.Content)
            {
                throw new SnapshotException($"The save is of {content}; this game has {definition.Content}.");
            }

            var archive = new List<LoopArchiveRecord>();
            foreach (var record in WorldSnapshot.Require(data.Archive, "archive"))
            {
                archive.Add(SessionRecordsSnapshot.FromData(record));
            }

            var knowledge = SessionRecordsSnapshot.FromData(data.PersistentKnowledge);
            var endings = new List<Domain.Endings.EndingRecord>();
            foreach (var ending in WorldSnapshot.Require(data.Endings, "endings")) endings.Add(EndingSnapshots.FromData(ending));
            var loopData = WorldSnapshot.Require(data.ActiveLoop, "active loop");
            foreach (var record in knowledge.Records)
                foreach (var claim in record.Claims)
                    if (claim.Owner != definition.Loop.Protagonist || record.OriginSession != id || record.OriginLoop.Sequence >= loopData.Loop)
                        throw new SnapshotException("Inherited claim has another owner or is not from an earlier loop of this session.");
            var pending = SessionRecordsSnapshot.FromData(data.PendingTransition);
            var last = SessionRecordsSnapshot.FromData(data.LastTransition);
            var world = WorldSnapshot.Restore(loopData.World, payloads);
            if (world.Session != id || world.Loop.Sequence != loopData.Loop || world.Content != content)
            {
                throw new SnapshotException($"{world} does not belong to {id}/Loop#{loopData.Loop} ({content}).");
            }

            if (world.LoopState.Protagonist != definition.Loop.Protagonist)
            {
                throw new SnapshotException($"The saved protagonist {world.LoopState.Protagonist} is not the definition's.");
            }

            var clock = WorldSnapshot.RestoreClock(loopData.Clock, world);
            if (loopData.ExecutionGeneration < LoopRuntime.FirstExecutionGeneration)
            {
                throw new SnapshotException("A saved loop has a generation of at least 1.");
            }

            try
            {
                var restored = SessionRuntime.Restore(
                    id,
                    definition,
                    worlds,
                    data.NextLoopSequence,
                    data.NextTransitionId,
                    archive,
                    knowledge,
                    endings,
                    pending,
                    last,
                    session =>
                    {
                        // A trace fact cannot be later than the work this loop has processed (ADR-597).
                        foreach (var node in world.Causality.Nodes)
                            if (node.ExecutionSequence > loopData.ExecutionSequence)
                                throw new SnapshotException("Causal trace is later than the loop's execution sequence.");
                        var loop = new LoopRuntime(id, world.Loop, definition, world, knowledge, clock, checked(loopData.ExecutionGeneration + 1));
                        loop.Simulation.RestoreCounters(loopData.ExecutionSequence, loopData.BoundaryCount, loopData.LastIssuedCommandId, loopData.LastCommandSequence);
                        return loop;
                    });
                try
                {
                    restored.ReplacePredictionNotes(PredictionNoteSnapshots.Restore(data.PredictionNotes, restored, loopData.ExecutionGeneration));
                    restored.ReplaceJournal(JournalSnapshots.Restore(data.Journal, restored));
                    return restored;
                }
                catch { restored.Dispose(); throw; }
            }
            catch (Exception e) when (e is InvalidOperationException || e is ArgumentException || e is OverflowException)
            {
                throw new SnapshotException("Session snapshot is inconsistent: " + e.Message, e);
            }
        }
    }
}
