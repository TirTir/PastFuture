using System;
using System.Collections.Generic;
using PastFuture.Application.Abilities;
using PastFuture.Application.Loops;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Time;

namespace PastFuture.Application.Persistence
{
    public sealed class PredictionNotesData
    {
        public long NextId { get; set; }
        public long Revision { get; set; }
        public PredictionNoteData[] Notes { get; set; }
    }
    public sealed class PredictionNoteData
    {
        public long Id { get; set; }
        public string Session { get; set; }
        public int Loop { get; set; }
        public long Owner { get; set; }
        public long Generation { get; set; }
        public long WorldRevision { get; set; }
        public long SourceTime { get; set; }
        public long RecordedAt { get; set; }
        public long Horizon { get; set; }
        public long ReachedTime { get; set; }
        public bool IsInitial { get; set; }
        public int Status { get; set; }
        public string[] Assumptions { get; set; }
        public PredictionFragmentData[] Fragments { get; set; }
    }
    public sealed class PredictionFragmentData
    {
        public int Kind { get; set; }
        public long Time { get; set; }
        public string Key { get; set; }
        public string Value { get; set; }
    }

    public static class PredictionNoteSnapshots
    {
        public static PredictionNotesData Capture(PredictionNoteState state)
        {
            var notes = new List<PredictionNoteData>();
            foreach (var note in state.Notes)
            {
                var fragments = new List<PredictionFragmentData>();
                foreach (var f in note.Fragments) fragments.Add(new PredictionFragmentData
                    { Kind = (int)f.Kind, Time = f.Time.Milliseconds, Key = f.Key.Value, Value = f.Value });
                notes.Add(new PredictionNoteData
                {
                    Id = note.Id, Session = SessionRecordsSnapshot.ToData(note.Session), Loop = note.Loop.Sequence,
                    Owner = note.Owner.Value, Generation = note.Generation, WorldRevision = note.WorldRevision,
                    SourceTime = note.SourceTime.Milliseconds, RecordedAt = note.RecordedAt.Milliseconds,
                    Horizon = note.Horizon.Milliseconds, ReachedTime = note.ReachedTime.Milliseconds,
                    IsInitial = note.IsInitial, Status = (int)note.Status,
                    Assumptions = new List<string>(note.Assumptions).ToArray(), Fragments = fragments.ToArray(),
                });
            }
            return new PredictionNotesData { NextId = state.NextId, Revision = state.Revision, Notes = notes.ToArray() };
        }

        public static PredictionNoteState Restore(PredictionNotesData data, SessionRuntime session, long savedGeneration)
        {
            WorldSnapshot.Require(data, "prediction notes");
            try
            {
                var notes = new List<PredictionNote>();
                foreach (var d in WorldSnapshot.Require(data.Notes, "prediction note entries"))
                {
                    WorldSnapshot.Require(d, "prediction note");
                    var fragments = new List<PredictionNoteFragment>();
                    foreach (var f in WorldSnapshot.Require(d.Fragments, "prediction fragments"))
                    {
                        WorldSnapshot.Require(f, "prediction fragment");
                        fragments.Add(new PredictionNoteFragment((PredictionFragmentKind)f.Kind, new GameTime(f.Time),
                            f.Key == null ? default : new KnowledgeKey(f.Key), f.Value));
                    }
                    var note = new PredictionNote(d.Id, SessionRecordsSnapshot.SessionFromData(d.Session), new LoopId(d.Loop),
                        new EntityId(d.Owner), d.Generation, d.WorldRevision, new GameTime(d.SourceTime), new GameTime(d.RecordedAt),
                        new GameDuration(d.Horizon), new GameTime(d.ReachedTime), d.IsInitial, (PredictionNoteStatus)d.Status,
                        WorldSnapshot.Require(d.Assumptions, "prediction assumptions"), fragments);
                    ValidateContext(note, session, savedGeneration);
                    notes.Add(note);
                }
                return new PredictionNoteState(data.NextId, data.Revision, notes);
            }
            catch (Exception e) when (e is ArgumentException || e is OverflowException)
            { throw new SnapshotException("Invalid prediction note snapshot: " + e.Message, e); }
        }

        private static void ValidateContext(PredictionNote note, SessionRuntime session, long savedGeneration)
        {
            var current = session.ActiveLoop;
            if (note.Session != session.Id || note.Owner != current.Protagonist) throw new SnapshotException("Prediction note has another owner or session.");
            if (note.Loop == current.Id)
            {
                if (note.Generation > savedGeneration || note.WorldRevision > current.World.Revision
                    || note.RecordedAt > current.Simulation.Now || current.World.Abilities.Selected != PrecognitionService.Id)
                    throw new SnapshotException("Prediction source is outside the saved loop.");
                return;
            }
            foreach (var archive in session.Archive)
                if (archive.Loop == note.Loop)
                {
                    if (note.RecordedAt > archive.FinalTime || note.WorldRevision > archive.FinalRevision || archive.SelectedAbility != PrecognitionService.Id)
                        throw new SnapshotException("Prediction source is outside its finished loop.");
                    return;
                }
            throw new SnapshotException("Prediction note references an unknown loop.");
        }
    }
}
