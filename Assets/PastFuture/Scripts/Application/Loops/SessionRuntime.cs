using System;
using System.Collections.Generic;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Loops;
using PastFuture.Domain.World;

namespace PastFuture.Application.Loops
{
    /// <summary>
    /// One play-through (Handover 16-15 SessionRuntimeState; ADR-581, ADR-585, ADR-586 subset): SessionId, definition,
    /// NextLoopSequence, the active loop, the archive of finished loops, the inherited knowledge and the pending loop
    /// transition. Profile, journal, map discovery, prologue and saving come later. Main thread only.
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
        private long _nextTransitionId = 1;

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

        /// <summary>What the player keeps across loops (ADR-586).</summary>
        public PersistentKnowledgeStore PersistentKnowledge { get; private set; } = PersistentKnowledgeStore.Empty;

        /// <summary>A transition that has started and not yet activated its loop (after a failure), or null.</summary>
        public LoopTransitionRecord PendingTransition { get; private set; }

        /// <summary>The last transition that activated a loop, or null.</summary>
        public LoopTransitionRecord LastTransition { get; private set; }

        /// <summary>True when the active loop has ended and the next one should be started.</summary>
        public bool IsLoopEnding => ActiveLoop != null && ActiveLoop.IsTerminationRequested;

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

            var transition = (PendingTransition ?? new LoopTransitionRecord(
                _nextTransitionId++,
                Id,
                source.Id,
                new LoopId(NextLoopSequence),
                source.World.LoopState.Termination.Reason,
                source.World.Revision)).NextAttempt();
            PendingTransition = transition;

            // Quiesce: nothing of the old loop runs any more; its world is final.
            source.Quiesce();
            source.MarkTransition(LoopLifecycleState.Finalizing);
            transition = transition.WithPhase(LoopTransitionPhase.Quiesced);

            LoopRuntime target;
            LoopArchiveRecord record;
            PersistentKnowledgeStore inherited;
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
            ActiveLoop?.Dispose();
        }

        public override string ToString() => $"{Id} next {NextLoopSequence}";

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
