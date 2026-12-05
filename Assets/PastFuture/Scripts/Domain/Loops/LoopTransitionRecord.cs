using System;

namespace PastFuture.Domain.Loops
{
    /// <summary>
    /// Steps of a loop transition (Handover 16-15 "Quiesce → Finalize → Project → Prepare candidate → Validate → Commit →
    /// Activate → Awaken"). Values are stable (saved later).
    /// </summary>
    public enum LoopTransitionPhase
    {
        Started = 1,
        Quiesced = 2,
        Finalized = 3,
        Projected = 4,
        Prepared = 5,
        Validated = 6,
        Committed = 7,
        Activated = 8,
    }

    /// <summary>
    /// One transition from a finished loop to the next (Handover 16-15 LoopTransitionRecord, ADR-585 subset): ids, reason,
    /// the source's final revision, the last phase reached, attempts and the last failure. A failed transition keeps its
    /// TransitionId and TargetLoopId and is retried with them (16-15 "전환 실패 시 동일 TransitionId/TargetLoopId로 재시도").
    /// Recovery after a crash needs saving (M2 step 7). Immutable.
    /// </summary>
    public sealed class LoopTransitionRecord
    {
        public LoopTransitionRecord(
            long transitionId,
            SessionId session,
            LoopId sourceLoop,
            LoopId targetLoop,
            LoopTerminationReason reason,
            long sourceFinalRevision,
            LoopTransitionPhase phase = LoopTransitionPhase.Started,
            int attempts = 0,
            string lastError = null)
        {
            if (transitionId <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(transitionId), transitionId, "Transition id must be positive.");
            }

            if (!session.IsValid || !sourceLoop.IsValid || !targetLoop.IsValid || targetLoop.Sequence <= sourceLoop.Sequence)
            {
                throw new ArgumentException("A transition goes from a valid loop to a later one of the same session.");
            }

            TransitionId = transitionId;
            Session = session;
            SourceLoop = sourceLoop;
            TargetLoop = targetLoop;
            Reason = reason;
            SourceFinalRevision = sourceFinalRevision;
            Phase = phase;
            Attempts = attempts;
            LastError = lastError;
        }

        public long TransitionId { get; }

        public SessionId Session { get; }

        public LoopId SourceLoop { get; }

        public LoopId TargetLoop { get; }

        public LoopTerminationReason Reason { get; }

        public long SourceFinalRevision { get; }

        /// <summary>The last phase completed.</summary>
        public LoopTransitionPhase Phase { get; }

        public int Attempts { get; }

        /// <summary>Why the last attempt failed, or null.</summary>
        public string LastError { get; }

        public bool IsFaulted => LastError != null;

        public bool IsActivated => Phase == LoopTransitionPhase.Activated;

        public LoopTransitionRecord WithPhase(LoopTransitionPhase phase) =>
            new LoopTransitionRecord(TransitionId, Session, SourceLoop, TargetLoop, Reason, SourceFinalRevision, phase, Attempts, null);

        public LoopTransitionRecord NextAttempt() =>
            new LoopTransitionRecord(TransitionId, Session, SourceLoop, TargetLoop, Reason, SourceFinalRevision, LoopTransitionPhase.Started, Attempts + 1, null);

        public LoopTransitionRecord Faulted(string error) =>
            new LoopTransitionRecord(TransitionId, Session, SourceLoop, TargetLoop, Reason, SourceFinalRevision, Phase, Attempts, error ?? "unknown");

        public override string ToString() =>
            $"Transition#{TransitionId} {SourceLoop}→{TargetLoop} {Reason} {Phase} x{Attempts}{(IsFaulted ? " faulted: " + LastError : string.Empty)}";
    }
}
