using System;
using System.Collections.Generic;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Loops;
using PastFuture.Domain.World;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Endings;

namespace PastFuture.Application.Loops
{
    /// <summary>
    /// One play-through (Handover 16-15 SessionRuntimeState; ADR-581, ADR-585, ADR-586 subset): SessionId, definition,
    /// NextLoopSequence, the active loop, the archive of finished loops, the inherited knowledge and the pending loop
    /// transition and the Session journal (ADR-604). Profile, map discovery and prologue come later. Main thread only.
    /// <para>
    /// A loop whose termination was requested is replaced with <see cref="AdvanceToNextLoop"/> (16-15 Quiesce → Finalize →
    /// Project → Prepare candidate → Validate → Commit → Activate): the old loop is stopped, its final record and the
    /// protagonist's knowledge are prepared, a fresh candidate world is built and validated, and only then are the record,
    /// the merged knowledge, the next sequence and the active loop switched together. If preparing or validating fails,
    /// nothing of the session changes and the same transition (same TransitionId and TargetLoopId) can be retried.
    /// </para>
    /// </summary>
    public sealed class SessionRuntime : IDisposable
    {
        private readonly ILoopWorldFactory _worlds;
        private readonly List<LoopArchiveRecord> _archive = new List<LoopArchiveRecord>();
        private readonly List<EndingRecord> _endings = new List<EndingRecord>();
        private long _nextTransitionId = 1;
        private readonly int _ownerThread = Environment.CurrentManagedThreadId;
        public bool IsDisposed { get; private set; }
        internal bool IsOnOwnerThread => Environment.CurrentManagedThreadId == _ownerThread;
        public JournalState Journal { get; private set; } = JournalState.Empty;
        public PredictionNoteState PredictionNotes { get; private set; } = PredictionNoteState.Empty;
        internal void ReplacePredictionNotes(PredictionNoteState notes)
        {
            if (IsDisposed || !IsOnOwnerThread || !IsAtSafePoint) throw new InvalidOperationException("Prediction notes require a live owner-thread safe point.");
            PredictionNotes = notes ?? throw new ArgumentNullException(nameof(notes));
        }
        public Knowledge.JournalWorkspace OpenJournal(EntityId owner) => new Knowledge.JournalWorkspace(this, owner);
        internal void ReplaceJournal(JournalState journal)
        {
            if (IsDisposed || !IsOnOwnerThread || !IsAtSafePoint) throw new InvalidOperationException("Journal changes need a live Session safe point on its owner thread.");
            Journal = journal ?? throw new ArgumentNullException(nameof(journal));
        }

        public SessionRuntime(SessionId id, SessionDefinition definition, ILoopWorldFactory worlds = null)
        {
            if (!id.IsValid)
            {
                throw new ArgumentException("Session id must be valid.", nameof(id));
            }

            Id = id;
            Definition = definition ?? throw new ArgumentNullException(nameof(definition));
            _worlds = worlds ?? InitialLoopWorldFactory.Instance;
        }

        public SessionId Id { get; }

        public SessionDefinition Definition { get; }

        /// <summary>The sequence the next loop will get. Loop 001 is the first.</summary>
        public int NextLoopSequence { get; private set; } = LoopId.First.Sequence;

        /// <summary>The loop being played, or null before the first loop starts.</summary>
        public LoopRuntime ActiveLoop { get; private set; }

        /// <summary>Final records of the finished loops, oldest first (16-15 TimelineArchive subset).</summary>
        public IReadOnlyList<LoopArchiveRecord> Archive => _archive;

        /// <summary>
        /// Endings recorded in the finished loops, oldest first (Handover 16-14 ExperiencedEndingIndex subset, ADR-607).
        /// The active loop's own records are in its world until its transition commits.
        /// </summary>
        public IReadOnlyList<EndingRecord> ExperiencedEndings => _endings.AsReadOnly();

        /// <summary>Every ending of this session: the finished loops' and then the active loop's, oldest first.</summary>
        public IReadOnlyList<EndingRecord> AllEndings
        {
            get
            {
                var all = new List<EndingRecord>(_endings);
                if (ActiveLoop != null) all.AddRange(ActiveLoop.World.Endings.Records);
                return all.AsReadOnly();
            }
        }

        /// <summary>What the player keeps across loops (ADR-586).</summary>
        public PersistentKnowledgeStore PersistentKnowledge { get; private set; } = PersistentKnowledgeStore.Empty;

        /// <summary>A transition that has started and not yet activated its loop (after a failure), or null.</summary>
        public LoopTransitionRecord PendingTransition { get; private set; }

        /// <summary>The last transition that activated a loop, or null.</summary>
        public LoopTransitionRecord LastTransition { get; private set; }

        /// <summary>True when the active loop has ended and the next one should be started.</summary>
        public bool IsLoopEnding => ActiveLoop != null && ActiveLoop.IsTerminationRequested;

        /// <summary>The id the next new transition will get (saved, ADR-588).</summary>
        public long NextTransitionId => _nextTransitionId;

        /// <summary>
        /// True at a stable boundary where the session may be captured (16-16 "안정적인 경계", ADR-588): the active loop is not
        /// processing, every committed event was delivered, and no Command waits — except in an ended loop, whose
        /// waiting Commands will never run.
        /// </summary>
        public bool IsAtSafePoint
        {
            get
            {
                var loop = ActiveLoop;
                if (loop == null)
                {
                    return false;
                }

                var simulation = loop.Simulation;
                return !simulation.IsProcessing
                       && simulation.UndeliveredEventCount == 0
                       && (simulation.PendingCommandCount == 0 || loop.IsTerminationRequested || !loop.IsActive);
            }
        }

        /// <summary>A new session with a new random id (LOOP_T001). The Domain never makes session ids itself.</summary>
        public static SessionRuntime CreateNew(SessionDefinition definition) => new SessionRuntime(new SessionId(Guid.NewGuid()), definition);

        /// <summary>
        /// Builds, validates and activates Loop 001. If the candidate world is invalid nothing changes: no active loop and
        /// the same next sequence. Later loops start through <see cref="AdvanceToNextLoop"/>.
        /// </summary>
        public LoopRuntime StartFirstLoop()
        {
            if (ActiveLoop != null || NextLoopSequence != LoopId.First.Sequence)
            {
                throw new InvalidOperationException("The first loop was already started; later loops start through AdvanceToNextLoop.");
            }

            var loop = CreateLoop(LoopId.First);
            NextLoopSequence++;
            ActiveLoop = loop;
            return loop;
        }

        /// <summary>
        /// Fixes the transition of the ended active loop — its TransitionId and TargetLoopId — without starting it (16-16
        /// 전환 복구 A, ADR-588), so that it can be saved first. Returns the pending transition if there is one already.
        /// Throws if there is no active loop or it has not ended.
        /// </summary>
        public LoopTransitionRecord PrepareTransition()
        {
            var source = ActiveLoop ?? throw new InvalidOperationException("No loop has started.");
            if (!source.IsTerminationRequested)
            {
                throw new InvalidOperationException($"{source.Id} has not ended.");
            }

            if (PendingTransition == null)
            {
                PendingTransition = new LoopTransitionRecord(
                    _nextTransitionId++,
                    Id,
                    source.Id,
                    new LoopId(NextLoopSequence),
                    source.World.LoopState.Termination.Reason,
                    source.World.Revision);
            }

            return PendingTransition;
        }

        /// <summary>
        /// Replaces the ended active loop with the next one (ADR-585). Call it outside the simulation's Tick. Throws if
        /// there is no active loop or it has not ended; returns a failed result, and changes nothing of the session, if
        /// the new world cannot be prepared or validated.
        /// </summary>
        public LoopTransitionResult AdvanceToNextLoop()
        {
            var source = ActiveLoop ?? throw new InvalidOperationException("No loop has started.");
            if (!source.IsTerminationRequested)
            {
                throw new InvalidOperationException($"{source.Id} has not ended.");
            }

            var transition = PrepareTransition().NextAttempt();
            PendingTransition = transition;

            // Quiesce: nothing of the old loop runs any more; its world is final.
            source.Quiesce();
            source.MarkTransition(LoopLifecycleState.Finalizing);
            transition = transition.WithPhase(LoopTransitionPhase.Quiesced);

            LoopRuntime target;
            LoopArchiveRecord record;
            PersistentKnowledgeStore inherited;
            var endings = source.World.Endings.Records;
            try
            {
                record = LoopArchiveRecord.Finalize(transition.TransitionId, source.World);
                transition = transition.WithPhase(LoopTransitionPhase.Finalized);

                inherited = PersistentKnowledge.Merged(PersistentKnowledgeStore.ProjectFrom(source.World, source.Protagonist));
                transition = transition.WithPhase(LoopTransitionPhase.Projected);

                var candidate = _worlds.Build(Id, transition.TargetLoop, Definition)
                                ?? throw new InvalidOperationException("The world factory returned no world.");
                transition = transition.WithPhase(LoopTransitionPhase.Prepared);

                Validate(candidate, transition.TargetLoop);
                transition = transition.WithPhase(LoopTransitionPhase.Validated);

                target = new LoopRuntime(Id, transition.TargetLoop, Definition, candidate, inherited);
            }
            catch (Exception e)
            {
                // Earlier records are never deleted before the new world is valid (16-15); retry with the same ids.
                PendingTransition = transition.Faulted(e.Message);
                source.MarkTransition(LoopLifecycleState.TransitionFaulted);
                return new LoopTransitionResult(PendingTransition, null, e);
            }

            // Commit: the record, the inherited knowledge, the next sequence and the active loop change together.
            _archive.Add(record);
            _endings.AddRange(endings);
            PersistentKnowledge = inherited;
            NextLoopSequence = transition.TargetLoop.Sequence + 1;
            ActiveLoop = target;
            source.MarkTransition(LoopLifecycleState.Archived);
            PendingTransition = null;
            LastTransition = transition.WithPhase(LoopTransitionPhase.Activated);
            return new LoopTransitionResult(LastTransition, target, null);
        }

        public void Dispose()
        {
            IsDisposed = true;
            ActiveLoop?.Dispose();
        }

        public override string ToString() => $"{Id} next {NextLoopSequence}";

        /// <summary>
        /// A session as it was saved (ADR-588), with its active loop in a new execution generation. Every part is given
        /// already read and checked; this only puts them together and checks that they belong together.
        /// </summary>
        internal static SessionRuntime Restore(
            SessionId id,
            SessionDefinition definition,
            ILoopWorldFactory worlds,
            int nextLoopSequence,
            long nextTransitionId,
            IReadOnlyList<LoopArchiveRecord> archive,
            PersistentKnowledgeStore persistentKnowledge,
            IReadOnlyList<EndingRecord> endings,
            LoopTransitionRecord pendingTransition,
            LoopTransitionRecord lastTransition,
            Func<SessionRuntime, LoopRuntime> activeLoop)
        {
            var session = new SessionRuntime(id, definition, worlds);
            if (nextLoopSequence <= LoopId.First.Sequence || nextTransitionId < 1)
            {
                throw new InvalidOperationException("A saved session has started a loop and its counters are positive.");
            }

            for (var i = 0; i < archive.Count; i++)
            {
                var record = archive[i];
                if (record.Session != id || record.Loop.Sequence != i + 1 || record.TransitionId >= nextTransitionId)
                {
                    throw new InvalidOperationException($"Archive record {i} ({record}) does not follow the session's loops.");
                }
            }

            ValidateEndings(endings, archive, definition.Loop.Protagonist);
            session.NextLoopSequence = nextLoopSequence;
            session._nextTransitionId = nextTransitionId;
            session._archive.AddRange(archive);
            session._endings.AddRange(endings);
            session.PersistentKnowledge = persistentKnowledge;
            session.LastTransition = lastTransition;
            var loop = activeLoop(session);
            if (loop.Id.Sequence != nextLoopSequence - 1 || loop.Id.Sequence != archive.Count + 1)
            {
                throw new InvalidOperationException($"{loop.Id} is not the session's latest loop.");
            }

            if (pendingTransition != null
                && (pendingTransition.Session != id
                    || pendingTransition.SourceLoop != loop.Id
                    || pendingTransition.TargetLoop.Sequence != nextLoopSequence
                    || pendingTransition.TransitionId >= nextTransitionId
                    || !loop.IsTerminationRequested
                    || pendingTransition.Reason != loop.World.LoopState.Termination.Reason))
            {
                throw new InvalidOperationException($"The pending transition {pendingTransition} does not belong to {loop.Id}.");
            }

            session.PendingTransition = pendingTransition;
            session.ActiveLoop = loop;
            return session;
        }

        /// <summary>
        /// Saved endings of finished loops (ADR-607): each of an archived loop and the protagonist, in loop and time
        /// order, one per ending and loop, an accident death only in a loop that ended by the protagonist's death at that
        /// instant, and never both outcomes of the accident in one loop.
        /// </summary>
        private static void ValidateEndings(IReadOnlyList<EndingRecord> endings, IReadOnlyList<LoopArchiveRecord> archive, EntityId protagonist)
        {
            var seen = new HashSet<(int, string)>();
            EndingRecord previous = null;
            foreach (var ending in endings ?? throw new ArgumentNullException(nameof(endings)))
            {
                if (ending == null) throw new InvalidOperationException("A saved ending is missing.");
                var index = ending.Loop.Sequence - 1;
                if (index < 0 || index >= archive.Count || ending.Actor != protagonist || !seen.Add((ending.Loop.Sequence, ending.Id))
                    || (previous != null && (ending.Loop.Sequence < previous.Loop.Sequence || (ending.Loop == previous.Loop && ending.Time < previous.Time))))
                    throw new InvalidOperationException($"Ending {ending} does not follow the session's finished loops.");
                var loop = archive[index];
                if (ending.Time > loop.FinalTime
                    || (EndingCatalog.IsAccidentDeath(ending.Id)
                        && (loop.Reason != LoopTerminationReason.PlayerDeath || loop.Death == null || loop.Death.Time != ending.Time
                            || !loop.Death.Cause.Equals(ending.Cause))))
                    throw new InvalidOperationException($"Ending {ending} does not match {loop}.");
                previous = ending;
            }

            foreach (var (loop, id) in seen)
                if (id == TestEndings.AccidentDeath && seen.Contains((loop, TestEndings.SurvivedAccident)))
                    throw new InvalidOperationException($"Loop {loop} cannot both die in and survive the test accident.");
        }

        private LoopRuntime CreateLoop(LoopId id)
        {
            var world = _worlds.Build(Id, id, Definition) ?? throw new InvalidOperationException("The world factory returned no world.");
            Validate(world, id);
            return new LoopRuntime(Id, id, Definition, world, PersistentKnowledge);
        }

        private void Validate(RuntimeWorldState world, LoopId id)
        {
            if (world.Session != Id || world.Loop != id)
            {
                throw new InvalidOperationException($"The candidate {world} is not {Id}/{id}.");
            }

            var problems = InitialWorldBuilder.Validate(world, Definition);
            if (problems.Count > 0)
            {
                throw new InvalidOperationException($"The candidate world of {id} is invalid: {string.Join("; ", problems)}");
            }
        }
    }
}
