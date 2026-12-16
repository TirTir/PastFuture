using System;
using System.Collections.Generic;
using PastFuture.Application.Loops;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Time;

namespace PastFuture.Application.Persistence
{
    public sealed class JournalData
    {
        public long NextId { get; set; }
        public long Revision { get; set; }
        public JournalEntryData[] Entries { get; set; }
    }
    public sealed class JournalEntryData
    {
        public long Id { get; set; }
        public long Revision { get; set; }
        public long Owner { get; set; }
        public string Title { get; set; }
        public string Body { get; set; }
        public int CreatedLoop { get; set; }
        public long CreatedAt { get; set; }
        public int UpdatedLoop { get; set; }
        public long UpdatedAt { get; set; }
        public JournalSourceData Source { get; set; }
        public int Kind { get; set; }
        public int Status { get; set; }
        public JournalSourceData[] Links { get; set; }
    }
    public sealed class JournalSourceData
    {
        public string Session { get; set; }
        public int Loop { get; set; }
        public long Owner { get; set; }
        public string Key { get; set; }
        public string Value { get; set; }
        public long Speaker { get; set; }
        public long AcquiredAt { get; set; }
        public int Verification { get; set; }
        public int? Scope { get; set; }
        public long OccurrenceTime { get; set; }
        public long PredictionNoteId { get; set; }
        public int PredictionFragmentIndex { get; set; } = -1;
    }

    public static class JournalSnapshots
    {
        public static JournalData Capture(JournalState state)
        {
            var entries = new List<JournalEntryData>();
            foreach (var entry in state.Entries)
                entries.Add(new JournalEntryData
                {
                    Id = entry.Id, Revision = entry.Revision, Owner = entry.Owner.Value, Title = entry.Title, Body = entry.Body,
                    CreatedLoop = entry.CreatedLoop.Sequence, CreatedAt = entry.CreatedAt.Milliseconds,
                    UpdatedLoop = entry.UpdatedLoop.Sequence, UpdatedAt = entry.UpdatedAt.Milliseconds,
                    Source = entry.Source == null ? null : Source(entry.Source),
                    Kind = (int)entry.Kind, Status = (int)entry.Status, Links = Links(entry.Links),
                });
            return new JournalData { NextId = state.NextId, Revision = state.Revision, Entries = entries.ToArray() };
        }
        private static JournalSourceData[] Links(IReadOnlyList<JournalSource> links)
        {
            var result = new JournalSourceData[links.Count];
            for (var i = 0; i < links.Count; i++) result[i] = Source(links[i]);
            return result;
        }
        private static JournalSource Source(JournalSourceData s, List<JournalSource> acquired)
        {
            WorldSnapshot.Require(s, "journal source");
            var source = new JournalSource(SessionRecordsSnapshot.SessionFromData(s.Session), new LoopId(s.Loop),
                new EntityId(s.Owner), new KnowledgeKey(s.Key), s.Value,
                s.Speaker == 0 ? EntityId.None : new EntityId(s.Speaker), new GameTime(s.AcquiredAt),
                (KnowledgeVerification)s.Verification, s.Scope.HasValue ? (KnowledgeTemporalScope?)s.Scope.Value : null, s.OccurrenceTime,
                s.PredictionNoteId, s.PredictionFragmentIndex);
            foreach (var info in acquired) if (info.Equals(source)) return source;
            throw new SnapshotException("Journal source was not acquired by the protagonist.");
        }
        private static JournalSourceData Source(JournalSource s) => new JournalSourceData
        {
            Session = SessionRecordsSnapshot.ToData(s.Session), Loop = s.Loop.Sequence, Owner = s.Owner.Value,
            Key = s.Key.Value, Value = s.Value, Speaker = s.Speaker.Value, AcquiredAt = s.AcquiredAt.Milliseconds,
            Verification = (int)s.Verification, Scope = s.Scope.HasValue ? (int?)s.Scope.Value : null, OccurrenceTime = s.OccurrenceTime,
            PredictionNoteId = s.PredictionNoteId, PredictionFragmentIndex = s.PredictionFragmentIndex,
        };

        public static JournalState Restore(JournalData data, SessionRuntime session)
        {
            WorldSnapshot.Require(data, "journal");
            var entries = new List<JournalEntry>();
            try
            {
                var acquired = new List<JournalSource>();
                foreach (var note in session.PredictionNotes.Notes)
                    for (var i = 0; i < note.Fragments.Count; i++) acquired.Add(Knowledge.PredictionNotebookSources.Source(note, i));
                var agent = session.ActiveLoop.Knowledge.ForActor(session.ActiveLoop.Protagonist);
                foreach (var v in agent.Reader.GetAll())
                    acquired.Add(new JournalSource(session.Id, session.ActiveLoop.Id, agent.Actor, v.Key, v.Value, v.Speaker,
                        v.AcquiredAt, v.Verification, v.HasClaim ? v.Scope : (KnowledgeTemporalScope?)null, v.OccurrenceTime));
                foreach (var v in agent.Past.GetAll())
                    acquired.Add(new JournalSource(v.OriginSession, v.OriginLoop, agent.Actor, v.Key, v.Value, v.Speaker,
                        v.AcquiredAt, v.Verification, v.HasClaim ? v.Scope : (KnowledgeTemporalScope?)null, v.OccurrenceTime));
                {
                    foreach (var d in WorldSnapshot.Require(data.Entries, "journal entries"))
                    {
                        WorldSnapshot.Require(d, "journal entry");
                        var source = d.Source == null ? null : Source(d.Source, acquired);
                        var links = new List<JournalSource>();
                        foreach (var link in WorldSnapshot.Require(d.Links, "journal links")) links.Add(Source(link, acquired));
                        if (!Enum.IsDefined(typeof(JournalEntryKind), d.Kind) || !Enum.IsDefined(typeof(HypothesisStatus), d.Status))
                            throw new SnapshotException("Unknown journal entry kind or status.");
                        var entry = new JournalEntry(d.Id, d.Revision, new EntityId(d.Owner), d.Title, d.Body,
                            new LoopId(d.CreatedLoop), new GameTime(d.CreatedAt), new LoopId(d.UpdatedLoop), new GameTime(d.UpdatedAt), source,
                            (JournalEntryKind)d.Kind, (HypothesisStatus)d.Status, links);
                        if (entry.Owner != session.ActiveLoop.Protagonist || !WithinSession(session, entry.CreatedLoop, entry.CreatedAt)
                            || !WithinSession(session, entry.UpdatedLoop, entry.UpdatedAt))
                            throw new SnapshotException("Journal owner or timestamp does not belong to this Session.");
                        entries.Add(entry);
                    }
                }
                return new JournalState(data.NextId, data.Revision, entries);
            }
            catch (Exception e) when (e is ArgumentException || e is OverflowException)
            { throw new SnapshotException("Invalid journal snapshot: " + e.Message, e); }
        }
        private static bool WithinSession(SessionRuntime session, LoopId loop, GameTime time)
        {
            if (loop == session.ActiveLoop.Id) return time <= session.ActiveLoop.Simulation.Now;
            foreach (var record in session.Archive) if (record.Loop == loop) return time <= record.FinalTime;
            return false;
        }
    }
}
