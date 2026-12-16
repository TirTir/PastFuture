using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Knowledge
{
    public enum PredictionNoteStatus { Completed = 2, LoopEnded = 3, BudgetExceeded = 5, PhysicsUnavailable = 7 }
    public enum PredictionFragmentKind { OwnDeath = 1, DirectExperience = 2 }

    /// <summary>A copy of an allowed sandbox fragment. Never an actual-world claim or live entity reference.</summary>
    public sealed class PredictionNoteFragment
    {
        public PredictionNoteFragment(PredictionFragmentKind kind, GameTime time, KnowledgeKey key, string value)
        {
            if (!Enum.IsDefined(typeof(PredictionFragmentKind), kind)
                || (kind == PredictionFragmentKind.OwnDeath ? key.IsValid || value != null
                    : !key.IsValid || string.IsNullOrEmpty(value) || value.Length > PredictionNoteState.MaxValueLength))
                throw new ArgumentException("Invalid prediction note fragment.");
            Kind = kind; Time = time; Key = key; Value = value;
        }
        public PredictionFragmentKind Kind { get; }
        public GameTime Time { get; }
        public KnowledgeKey Key { get; }
        public string Value { get; }
    }

    /// <summary>Immutable record of one actual ability calculation, including its original assumptions (ADR-611).</summary>
    public sealed class PredictionNote
    {
        public PredictionNote(long id, SessionId session, LoopId loop, EntityId owner, long generation, long worldRevision,
            GameTime sourceTime, GameTime recordedAt, GameDuration horizon, GameTime reachedTime, bool initial,
            PredictionNoteStatus status, IEnumerable<string> assumptions, IEnumerable<PredictionNoteFragment> fragments)
        {
            if (id < 1 || !session.IsValid || !loop.IsValid || !owner.IsValid || generation < 1 || worldRevision < 0
                || sourceTime > recordedAt || horizon.Milliseconds < 1000 || horizon.Milliseconds > 600000
                || horizon.Milliseconds % 1000 != 0 || reachedTime < sourceTime || reachedTime > sourceTime + horizon
                || !Enum.IsDefined(typeof(PredictionNoteStatus), status))
                throw new ArgumentException("Invalid prediction note context.");
            var flags = new List<string>(assumptions ?? throw new ArgumentNullException(nameof(assumptions)));
            var expected = new HashSet<string> { "NoPlayerCommands", "NoPhysics", "NoRandomStreams" };
            if (flags.Count != 3 || !expected.SetEquals(flags)) throw new ArgumentException("Unknown or missing prediction assumptions.");
            var copy = new List<PredictionNoteFragment>(fragments ?? throw new ArgumentNullException(nameof(fragments)));
            if (copy.Count == 0 || copy.Count > PredictionNoteState.MaxFragments) throw new ArgumentException("Invalid prediction fragment count.");
            var ownDeath = false;
            foreach (var fragment in copy)
            {
                // An exact final event can occur after the last committed one-second heartbeat (ADR-580).
                var through = status == PredictionNoteStatus.LoopEnded ? reachedTime + GameDuration.FromSeconds(1) : reachedTime;
                if (fragment == null || fragment.Time < sourceTime || fragment.Time > sourceTime + horizon || fragment.Time > through)
                    throw new ArgumentException("Prediction fragment lies outside its calculation.");
                if (fragment.Kind == PredictionFragmentKind.OwnDeath)
                {
                    if (ownDeath || status != PredictionNoteStatus.LoopEnded) throw new ArgumentException("Invalid predicted own death.");
                    ownDeath = true;
                }
            }
            if ((status == PredictionNoteStatus.Completed || status == PredictionNoteStatus.PhysicsUnavailable) && reachedTime != sourceTime + horizon)
                throw new ArgumentException("A completed prediction must reach its horizon.");
            Id = id; Session = session; Loop = loop; Owner = owner; Generation = generation; WorldRevision = worldRevision;
            SourceTime = sourceTime; RecordedAt = recordedAt; Horizon = horizon; ReachedTime = reachedTime; IsInitial = initial;
            Status = status; Assumptions = flags.AsReadOnly(); Fragments = copy.AsReadOnly();
        }
        public long Id { get; }
        public SessionId Session { get; }
        public LoopId Loop { get; }
        public EntityId Owner { get; }
        public long Generation { get; }
        public long WorldRevision { get; }
        public GameTime SourceTime { get; }
        public GameTime RecordedAt { get; }
        public GameDuration Horizon { get; }
        public GameTime ReachedTime { get; }
        public bool IsInitial { get; }
        public PredictionNoteStatus Status { get; }
        public IReadOnlyList<string> Assumptions { get; }
        public IReadOnlyList<PredictionNoteFragment> Fragments { get; }
        public bool SameSource(PredictionNote other) => other != null && Session == other.Session && Loop == other.Loop
            && Generation == other.Generation && WorldRevision == other.WorldRevision && SourceTime == other.SourceTime;
    }

    public sealed class PredictionNoteState
    {
        public const int MaxNotes = 200, MaxFragments = 64, MaxValueLength = 2000;
        public static PredictionNoteState Empty => new PredictionNoteState(1, 0, Array.Empty<PredictionNote>());
        public PredictionNoteState(long nextId, long revision, IEnumerable<PredictionNote> notes)
        {
            var copy = new List<PredictionNote>(notes ?? throw new ArgumentNullException(nameof(notes)));
            if (nextId < 1 || revision < nextId - 1 || revision < copy.Count || copy.Count > MaxNotes)
                throw new ArgumentException("Invalid prediction note counters.");
            var ids = new HashSet<long>();
            for (var i = 0; i < copy.Count; i++)
            {
                if (copy[i] == null || copy[i].Id >= nextId || !ids.Add(copy[i].Id)) throw new ArgumentException("Invalid prediction note ID.");
                for (var j = 0; j < i; j++) if (copy[i].SameSource(copy[j])) throw new ArgumentException("Duplicate prediction source.");
            }
            copy.Sort((a, b) => a.Id.CompareTo(b.Id)); Notes = copy.AsReadOnly(); NextId = nextId; Revision = revision;
        }
        public long NextId { get; }
        public long Revision { get; }
        public IReadOnlyList<PredictionNote> Notes { get; }
        public PredictionNote Find(long id) { foreach (var note in Notes) if (note.Id == id) return note; return null; }
        public PredictionNoteState With(PredictionNote note)
        {
            if (note == null || note.Id != NextId) throw new ArgumentException("Prediction ID does not follow the allocator.");
            var copy = new List<PredictionNote>(Notes) { note };
            return new PredictionNoteState(checked(NextId + 1), checked(Revision + 1), copy);
        }
        public PredictionNoteState Without(long id)
        {
            var old = Find(id) ?? throw new ArgumentException("Prediction note does not exist.");
            var copy = new List<PredictionNote>(Notes); copy.Remove(old);
            return new PredictionNoteState(NextId, checked(Revision + 1), copy);
        }
    }
}
