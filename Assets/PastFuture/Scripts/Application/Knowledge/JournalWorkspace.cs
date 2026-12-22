using System;
using System.Collections.Generic;
using PastFuture.Application.Loops;
using PastFuture.Application.Prediction;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Time;

namespace PastFuture.Application.Knowledge
{
    public enum JournalEditOutcome { Applied = 1, Invalid = 2, Stale = 3, Busy = 4, Conflict = 5, Limit = 6, Duplicate = 7, Referenced = 8 }

    public sealed class NotebookInformation
    {
        internal NotebookInformation(JournalWorkspace workspace, JournalSource source) { Workspace = workspace; Source = source; }
        internal JournalWorkspace Workspace { get; }
        public JournalSource Source { get; }
    }

    public enum NotebookEvidenceStatus { HeldNow = 1, ReadNotHeld = 2, RememberedOnly = 3, Submitted = 4 }

    /// <summary>What the assessor received from the protagonist in this loop, and its judgement (ADR-619). Not the truth.</summary>
    public sealed class NotebookCase
    {
        internal NotebookCase(string assessor, int documents, PastFuture.Domain.Investigation.CaseAssessment assessment)
        { Assessor = assessor; Documents = documents; Assessment = assessment; }
        public string Assessor { get; }
        public int Documents { get; }
        public PastFuture.Domain.Investigation.CaseAssessment Assessment { get; }
    }

    /// <summary>A document as its reader knows it: its name and whether the actual item is held now (ADR-605).</summary>
    public sealed class NotebookEvidence
    {
        internal NotebookEvidence(string name, NotebookEvidenceStatus status) { Name = name; Status = status; }
        public string Name { get; }
        public NotebookEvidenceStatus Status { get; }
    }

    /// <summary>Opaque, immutable operation. A workspace consumes each issued request at most once.</summary>
    public sealed class JournalEditRequest
    {
        internal JournalEditRequest(JournalWorkspace workspace, long sequence, long id, long revision,
            string title, string body, bool delete, NotebookInformation information,
            JournalEntryKind kind = JournalEntryKind.Memo, HypothesisStatus status = HypothesisStatus.None, IReadOnlyList<NotebookInformation> links = null)
        { Workspace = workspace; Sequence = sequence; Id = id; Revision = revision; Title = title; Body = body; Delete = delete; Information = information;
          Kind = kind; Status = status; Links = links; }
        internal JournalEntryKind Kind { get; }
        internal HypothesisStatus Status { get; }
        internal IReadOnlyList<NotebookInformation> Links { get; }
        internal JournalWorkspace Workspace { get; }
        internal long Sequence { get; }
        internal long Id { get; }
        internal long Revision { get; }
        internal string Title { get; }
        internal string Body { get; }
        internal bool Delete { get; }
        internal NotebookInformation Information { get; }
    }

    public sealed class JournalEditResult
    {
        internal JournalEditResult(JournalEditOutcome outcome, JournalEntry entry = null) { Outcome = outcome; Entry = entry; }
        public JournalEditOutcome Outcome { get; }
        public JournalEntry Entry { get; }
        public bool Succeeded => Outcome == JournalEditOutcome.Applied;
    }

    /// <summary>Session journal's only writer. Main thread, stable boundary, owner and UI/loop lifetime checked.</summary>
    public sealed class JournalWorkspace : IDisposable
    {
        private readonly SessionRuntime _session;
        private readonly LoopRuntime _loop;
        private readonly KnowledgeAgent _knowledge;
        private readonly int _thread;
        private readonly HashSet<long> _consumed = new HashSet<long>();
        private long _issued;
        private bool _disposed;

        internal JournalWorkspace(SessionRuntime session, EntityId owner)
        {
            _session = session; _loop = session.ActiveLoop;
            if (_loop == null || owner != _loop.Protagonist || !session.IsOnOwnerThread)
                throw new ArgumentException("Only the current Session protagonist may open its journal on its owner thread.");
            Owner = owner; _thread = Environment.CurrentManagedThreadId;
            _knowledge = _loop.Knowledge.ForActor(owner);
        }

        public EntityId Owner { get; }
        public bool IsActive => !_disposed && Environment.CurrentManagedThreadId == _thread && !_session.IsDisposed
            && ReferenceEquals(_session.ActiveLoop, _loop) && _loop.IsActive && !_loop.IsTerminationRequested;
        public IReadOnlyList<JournalEntry> Entries => IsActive ? _session.Journal.Entries : Array.Empty<JournalEntry>();
        public IReadOnlyList<NotebookInformation> Current => Information(false);

        public IReadOnlyList<NotebookPrediction> Predictions
        {
            get
            {
                var result = new List<NotebookPrediction>();
                if (!IsActive) return result.AsReadOnly();
                foreach (var note in _session.PredictionNotes.Notes)
                {
                    var source = new PredictionSource(note.Session, note.Loop, note.Generation, note.WorldRevision, note.SourceTime);
                    result.Add(new NotebookPrediction(this, note, source.CheckFreshness(_loop)));
                }
                return result.AsReadOnly();
            }
        }

        public JournalEditOutcome RecordPrediction(PrecognitionPreviewService preview)
        {
            if (!IsActive || preview == null || !preview.BelongsTo(_session, _loop)) return JournalEditOutcome.Stale;
            if (!_session.IsAtSafePoint) return JournalEditOutcome.Busy;
            var result = preview.Result;
            if (result == null || result.Fragments.Count == 0) return JournalEditOutcome.Invalid;
            var source = result.Source;
            foreach (var old in _session.PredictionNotes.Notes)
                if (old.Session == source.Session && old.Loop == source.Loop && old.Generation == source.ExecutionGeneration
                    && old.WorldRevision == source.WorldRevision && old.SourceTime == source.Time) return JournalEditOutcome.Duplicate;
            if (preview.NoteOutcome == JournalEditOutcome.Applied || preview.NoteOutcome == JournalEditOutcome.Duplicate)
                return JournalEditOutcome.Stale; // A deleted record cannot be resurrected by the same preview callback.
            if (result.CheckFreshness(_loop) != PredictionFreshness.Current) return JournalEditOutcome.Stale;
            if (_session.PredictionNotes.Notes.Count >= PredictionNoteState.MaxNotes || result.Fragments.Count > PredictionNoteState.MaxFragments)
                return JournalEditOutcome.Limit;
            var fragments = new List<PredictionNoteFragment>();
            foreach (var f in result.Fragments)
            {
                if (f.Value?.Length > PredictionNoteState.MaxValueLength) return JournalEditOutcome.Limit;
                PredictionFragmentKind kind;
                switch (f.Kind)
                {
                    case PredictedKnowledgeFragmentKind.OwnDeath: kind = PredictionFragmentKind.OwnDeath; break;
                    case PredictedKnowledgeFragmentKind.DirectExperience: kind = PredictionFragmentKind.DirectExperience; break;
                    default: return JournalEditOutcome.Invalid;
                }
                fragments.Add(new PredictionNoteFragment(kind, f.Time, f.Key, f.Value));
            }
            if (result.Status != PredictionStatus.Completed && result.Status != PredictionStatus.LoopEnded
                && result.Status != PredictionStatus.BudgetExceeded && result.Status != PredictionStatus.PhysicsUnavailable) return JournalEditOutcome.Invalid;
            try
            {
                var state = _session.PredictionNotes;
                var note = new PredictionNote(state.NextId, source.Session, source.Loop, Owner, source.ExecutionGeneration,
                    source.WorldRevision, source.Time, _loop.Simulation.Now, result.Horizon, result.ReachedTime, preview.IsInitial,
                    (PredictionNoteStatus)result.Status, result.Assumptions, fragments);
                _session.ReplacePredictionNotes(state.With(note));
                return JournalEditOutcome.Applied;
            }
            catch (ArgumentException) { return JournalEditOutcome.Invalid; }
            catch (OverflowException) { return JournalEditOutcome.Limit; }
        }

        public JournalEditOutcome DeletePrediction(NotebookPrediction prediction)
        {
            if (!IsActive || prediction == null || !ReferenceEquals(prediction.Workspace, this)
                || !ReferenceEquals(_session.PredictionNotes.Find(prediction.Note.Id), prediction.Note)) return JournalEditOutcome.Stale;
            if (!_session.IsAtSafePoint) return JournalEditOutcome.Busy;
            foreach (var entry in Entries)
            {
                if (entry.Source?.PredictionNoteId == prediction.Note.Id) return JournalEditOutcome.Referenced;
                foreach (var link in entry.Links) if (link.PredictionNoteId == prediction.Note.Id) return JournalEditOutcome.Referenced;
            }
            _session.ReplacePredictionNotes(_session.PredictionNotes.Without(prediction.Note.Id));
            return JournalEditOutcome.Applied;
        }

        /// <summary>
        /// Documents this owner has read, now or in an earlier loop (ADR-605): whether it holds the actual item now, has read
        /// it this loop without holding it, or only remembers it from an earlier loop. Unread documents are never listed.
        /// </summary>
        public IReadOnlyList<NotebookEvidence> Evidence
        {
            get
            {
                var result = new List<NotebookEvidence>();
                var definition = _loop.Definition.Investigation;
                if (!IsActive || definition == null) return result.AsReadOnly();
                foreach (var document in definition.Documents)
                {
                    var current = false;
                    foreach (var view in _knowledge.Reader.GetAll()) if (view.Key == document.Key) current = true;
                    var remembered = false;
                    foreach (var view in _knowledge.Past.GetAll()) if (view.Key == document.Key) remembered = true;
                    var placed = _loop.World.Items.TryGetPlacement(document.Item, out var placement);
                    if (placed && placement.Kind == PastFuture.Domain.Items.ItemPlacementKind.SubmittedTo)
                    {
                        result.Add(new NotebookEvidence(document.Name, NotebookEvidenceStatus.Submitted));
                        continue;
                    }

                    if (!current && !remembered) continue;
                    var held = current && placed
                        && placement.Kind == PastFuture.Domain.Items.ItemPlacementKind.HeldBy && placement.Holder == Owner;
                    result.Add(new NotebookEvidence(document.Name, held ? NotebookEvidenceStatus.HeldNow
                        : current ? NotebookEvidenceStatus.ReadNotHeld : NotebookEvidenceStatus.RememberedOnly));
                }
                AddCard(result);
                return result.AsReadOnly();
            }
        }
        /// <summary>The record card once its content was read, now or in an earlier loop, or once it was handed over (ADR-623).</summary>
        private void AddCard(List<NotebookEvidence> result)
        {
            var card = _loop.Investigation.Card;
            if (card == null || !_loop.World.Items.TryGetPlacement(card.Item, out var placement)) return;
            if (placement.Kind == PastFuture.Domain.Items.ItemPlacementKind.SubmittedTo)
            {
                result.Add(new NotebookEvidence(card.Name, NotebookEvidenceStatus.Submitted));
                return;
            }

            // Only the card's content has the camera as its source: a recording read with AB_005 is the reader's own.
            bool current = false, remembered = false;
            foreach (var view in _knowledge.Reader.GetAll()) current |= view.Speaker == card.Camera;
            foreach (var view in _knowledge.Past.GetAll()) remembered |= view.Speaker == card.Camera;
            if (!current && !remembered) return;
            result.Add(new NotebookEvidence(card.Name, !current ? NotebookEvidenceStatus.RememberedOnly
                : placement.Equals(PastFuture.Domain.Items.ItemPlacement.HeldBy(Owner)) ? NotebookEvidenceStatus.HeldNow : NotebookEvidenceStatus.ReadNotHeld));
        }

        /// <summary>This loop's case once something was submitted or told, else null: an untouched case is not announced.</summary>
        public NotebookCase Case
        {
            get
            {
                var definition = _loop.Definition.Investigation?.Case;
                var submissions = _loop.World.Investigation.Submissions;
                if (!IsActive || definition == null || submissions.Count == 0) return null;
                var documents = 0;
                foreach (var submission in submissions) if (!submission.IsStatement) documents++;
                return new NotebookCase(definition.AssessorName, documents, _loop.Investigation.Assessment);
            }
        }
        public IReadOnlyList<NotebookInformation> Past => Information(true);

        /// <summary>
        /// The session's ending records, oldest first (ADR-607): those of finished loops and of this one. Only outcomes the
        /// protagonist actually had; nothing about endings not reached.
        /// </summary>
        public IReadOnlyList<PastFuture.Domain.Endings.EndingRecord> Endings =>
            IsActive ? _session.AllEndings : Array.Empty<PastFuture.Domain.Endings.EndingRecord>();

        private IReadOnlyList<NotebookInformation> Information(bool past)
        {
            var result = new List<NotebookInformation>();
            if (!IsActive) return result.AsReadOnly();
            if (past)
                foreach (var view in _knowledge.Past.GetAll())
                    result.Add(new NotebookInformation(this, new JournalSource(view.OriginSession, view.OriginLoop, Owner,
                        view.Key, view.Value, view.Speaker, view.AcquiredAt, view.Verification,
                        view.HasClaim ? view.Scope : (KnowledgeTemporalScope?)null, view.OccurrenceTime)));
            else
                foreach (var view in _knowledge.Reader.GetAll())
                    result.Add(new NotebookInformation(this, new JournalSource(_session.Id, _loop.Id, Owner,
                        view.Key, view.Value, view.Speaker, view.AcquiredAt, view.Verification,
                        view.HasClaim ? view.Scope : (KnowledgeTemporalScope?)null, view.OccurrenceTime)));
            return result.AsReadOnly();
        }

        public JournalEditRequest Create(string title, string body, NotebookInformation information = null) =>
            Request(0, 0, title, body, false, information);
        public JournalEditRequest Update(long id, long expectedRevision, string title, string body) =>
            Request(id, expectedRevision, title, body, false, null);
        public JournalEditRequest Delete(long id, long expectedRevision) => Request(id, expectedRevision, null, null, true, null);

        /// <summary>A hypothesis connecting 2~4 pieces of information this owner knows (ADR-605). Its status is the player's own.</summary>
        public JournalEditRequest CreateHypothesis(string title, string body, IEnumerable<NotebookInformation> links, HypothesisStatus status) =>
            Request(0, 0, title, body, false, null, JournalEntryKind.Hypothesis, status,
                new List<NotebookInformation>(links ?? Array.Empty<NotebookInformation>()).AsReadOnly());

        /// <summary>Changes a hypothesis's text and status; its links stay as created.</summary>
        public JournalEditRequest UpdateHypothesis(long id, long expectedRevision, string title, string body, HypothesisStatus status) =>
            Request(id, expectedRevision, title, body, false, null, JournalEntryKind.Hypothesis, status);

        private JournalEditRequest Request(long id, long revision, string title, string body, bool delete, NotebookInformation information,
            JournalEntryKind kind = JournalEntryKind.Memo, HypothesisStatus status = HypothesisStatus.None, IReadOnlyList<NotebookInformation> links = null)
        {
            if (!IsActive) throw new InvalidOperationException("Journal workspace is no longer active.");
            return new JournalEditRequest(this, checked(++_issued), id, revision, title, body, delete, information, kind, status, links);
        }

        public JournalEditResult Apply(JournalEditRequest request)
        {
            if (!IsActive || request == null || !ReferenceEquals(request.Workspace, this)) return Result(JournalEditOutcome.Stale);
            if (!_session.IsAtSafePoint) return Result(JournalEditOutcome.Busy);
            if (!_consumed.Add(request.Sequence)) return Result(JournalEditOutcome.Duplicate);
            var state = _session.Journal;
            var old = state.Find(request.Id);
            if (request.Id != 0 && (old == null || old.Owner != Owner || old.Revision != request.Revision))
                return Result(JournalEditOutcome.Conflict);
            if (request.Delete)
            {
                if (old == null) return Result(JournalEditOutcome.Invalid);
                _session.ReplaceJournal(state.Without(old.Id));
                return Result(JournalEditOutcome.Applied);
            }
            if (old == null && request.Id != 0) return Result(JournalEditOutcome.Conflict);
            if (old == null && state.Entries.Count >= JournalState.MaxEntries) return Result(JournalEditOutcome.Limit);
            if (request.Information != null && (!ReferenceEquals(request.Information.Workspace, this)
                || !Knows(request.Information.Source))) return Result(JournalEditOutcome.Stale);
            if (old != null && old.Kind != request.Kind) return Result(JournalEditOutcome.Invalid);
            var links = new List<JournalSource>();
            if (old == null && request.Links != null)
                foreach (var link in request.Links)
                {
                    if (link == null) return Result(JournalEditOutcome.Invalid);
                    if (!ReferenceEquals(link.Workspace, this) || !Knows(link.Source)) return Result(JournalEditOutcome.Stale);
                    links.Add(link.Source);
                }
            try
            {
                var entry = new JournalEntry(old?.Id ?? state.NextId, checked(state.Revision + 1), Owner, request.Title, request.Body,
                    old?.CreatedLoop ?? _loop.Id, old?.CreatedAt ?? _loop.Simulation.Now, _loop.Id, _loop.Simulation.Now,
                    old?.Source ?? request.Information?.Source, request.Kind, request.Status,
                    old != null ? old.Links : links);
                _session.ReplaceJournal(state.WithEntry(entry));
                return new JournalEditResult(JournalEditOutcome.Applied, entry);
            }
            catch (ArgumentException) { return Result(JournalEditOutcome.Invalid); }
            catch (OverflowException) { return Result(JournalEditOutcome.Limit); }
        }

        /// <summary>
        /// Lays out 1~4 different pieces of information of this workspace side by side (ADR-621). False when the request is
        /// not such a set or is no longer known. Reads only; the player's own hypothesis stays a separate edit.
        /// </summary>
        public bool TryCompare(IReadOnlyList<NotebookInformation> information, out InvestigationBoard board)
        {
            board = null;
            if (!IsActive || information == null || information.Count == 0 || information.Count > InvestigationBoard.MaxCards) return false;
            var cards = new List<BoardCard>();
            foreach (var info in information)
            {
                if (info == null || !ReferenceEquals(info.Workspace, this) || !Knows(info.Source)) return false;
                foreach (var card in cards) if (card.Source.Equals(info.Source)) return false;
                var content = _loop.Definition.Investigation;
                var testimony = content?.FindTestimony(info.Source.Key);
                cards.Add(new BoardCard(info.Source, _loop.Id, content?.FindPersonName(info.Source.Speaker),
                    testimony != null && testimony.IsHearsay ? content.FindTestimony(testimony.HeardFrom).Key : default));
            }
            board = new InvestigationBoard(cards.AsReadOnly());
            return true;
        }

        private bool Knows(JournalSource source)
        {
            if (source.PredictionNoteId > 0)
            {
                foreach (var prediction in Predictions) foreach (var fragment in prediction.Fragments)
                    if (fragment.Source.Equals(source)) return true;
                return false;
            }
            foreach (var info in source.Loop == _loop.Id ? Current : Past) if (info.Source.Equals(source)) return true;
            return false;
        }
        private static JournalEditResult Result(JournalEditOutcome outcome) => new JournalEditResult(outcome);
        public void Dispose() { _disposed = true; _consumed.Clear(); }
    }
}
