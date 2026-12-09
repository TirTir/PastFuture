using System;
using System.Collections.Generic;
using PastFuture.Application.Loops;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Time;

namespace PastFuture.Application.Knowledge
{
    public enum JournalEditOutcome { Applied = 1, Invalid = 2, Stale = 3, Busy = 4, Conflict = 5, Limit = 6, Duplicate = 7 }

    public sealed class NotebookInformation
    {
        internal NotebookInformation(JournalWorkspace workspace, JournalSource source) { Workspace = workspace; Source = source; }
        internal JournalWorkspace Workspace { get; }
        public JournalSource Source { get; }
    }

    /// <summary>Opaque, immutable operation. A workspace consumes each issued request at most once.</summary>
    public sealed class JournalEditRequest
    {
        internal JournalEditRequest(JournalWorkspace workspace, long sequence, long id, long revision,
            string title, string body, bool delete, NotebookInformation information)
        { Workspace = workspace; Sequence = sequence; Id = id; Revision = revision; Title = title; Body = body; Delete = delete; Information = information; }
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
        public IReadOnlyList<NotebookInformation> Past => Information(true);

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
        private JournalEditRequest Request(long id, long revision, string title, string body, bool delete, NotebookInformation information)
        {
            if (!IsActive) throw new InvalidOperationException("Journal workspace is no longer active.");
            return new JournalEditRequest(this, checked(++_issued), id, revision, title, body, delete, information);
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
            try
            {
                var entry = new JournalEntry(old?.Id ?? state.NextId, checked(state.Revision + 1), Owner, request.Title, request.Body,
                    old?.CreatedLoop ?? _loop.Id, old?.CreatedAt ?? _loop.Simulation.Now, _loop.Id, _loop.Simulation.Now,
                    old?.Source ?? request.Information?.Source);
                _session.ReplaceJournal(state.WithEntry(entry));
                return new JournalEditResult(JournalEditOutcome.Applied, entry);
            }
            catch (ArgumentException) { return Result(JournalEditOutcome.Invalid); }
            catch (OverflowException) { return Result(JournalEditOutcome.Limit); }
        }

        private bool Knows(JournalSource source)
        {
            foreach (var info in source.Loop == _loop.Id ? Current : Past) if (info.Source.Equals(source)) return true;
            return false;
        }
        private static JournalEditResult Result(JournalEditOutcome outcome) => new JournalEditResult(outcome);
        public void Dispose() { _disposed = true; _consumed.Clear(); }
    }
}
