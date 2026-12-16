using System;
using PastFuture.Application.Loops;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Persistence;

namespace PastFuture.Application.Persistence
{
    /// <summary>Reasons written into a save's manifest (16-16 SaveReason).</summary>
    public static class SaveReasons
    {
        public const string Manual = "Manual";

        /// <summary>16-16 전환 복구 A: the loop ended and its transition is fixed.</summary>
        public const string LoopEnded = "Loop.Ended";

        /// <summary>16-16 전환 복구 C: the next loop is committed and active.</summary>
        public const string LoopStarted = "Loop.Started";
    }

    public enum SaveOutcome
    {
        Saved = 1,

        /// <summary>Not at a stable boundary; nothing was captured. Try again after the next Tick.</summary>
        NotAtSafePoint = 2,

        /// <summary>The state could not be captured; nothing was written (SAVE_T021).</summary>
        CaptureFailed = 3,

        /// <summary>The store did not commit; see <see cref="SaveAttempt.Commit"/>.</summary>
        NotCommitted = 4,
    }

    public sealed class SaveAttempt
    {
        public SaveAttempt(SaveOutcome outcome, string reason, SaveCommitResult commit, string error)
        {
            Outcome = outcome;
            Reason = reason;
            Commit = commit;
            Error = error;
        }

        public SaveOutcome Outcome { get; }

        public string Reason { get; }

        public SaveCommitResult Commit { get; }

        public string Error { get; }

        public bool IsSaved => Outcome == SaveOutcome.Saved;

        public override string ToString() => $"Save({Reason}) {Outcome}{(Commit != null ? " " + Commit : string.Empty)}{(Error != null && Commit == null ? ": " + Error : string.Empty)}";
    }

    public sealed class SessionLoad
    {
        public SessionLoad(SaveLoadResult read, SessionRuntime session, string error)
        {
            Read = read;
            Session = session;
            Error = error;
        }

        public SaveLoadResult Read { get; }

        /// <summary>The loaded session, or null.</summary>
        public SessionRuntime Session { get; }

        public string Error { get; }

        public bool Succeeded => Session != null;

        public override string ToString() => Succeeded ? $"Loaded {Session.ActiveLoop} from gen {Read.Generation}" : $"Load failed ({Read}): {Error}";
    }

    /// <summary>
    /// Saving and loading one session (Handover 16-16, ADR-588). A save captures the session at a stable boundary and
    /// commits it as a child of the generation this runtime came from; a store that moved on refuses it (SAVE_T032). The
    /// UI may call a save done only after the commit (16-16 "UI 성공은 실제 commit 후"). Synchronous in M2: capture and
    /// write happen in the call (the worker pipeline of 16-16 is later).
    /// <para>
    /// Loop transitions are saved twice (16-16 전환 복구): A when the loop has ended and its transition is fixed, C when
    /// the next loop is committed. Loading A resumes the same transition (same TransitionId and TargetLoopId), never the
    /// ended loop; loading C continues in the new loop. A failed save does not stop the transition: the state stays in
    /// memory, and the outcome is in <see cref="LastAttempt"/>.
    /// </para>
    /// </summary>
    public sealed class SessionSaveService
    {
        private readonly ISessionSaveStore _store;
        private readonly IScheduledEventPayloadCodec _payloads;
        private long _savedEndOfTransition;

        /// <param name="baseGeneration">The generation the session was loaded from, 0 for a new session.</param>
        public SessionSaveService(ISessionSaveStore store, IScheduledEventPayloadCodec payloads, long baseGeneration = 0)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _payloads = payloads ?? throw new ArgumentNullException(nameof(payloads));
            if (baseGeneration < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(baseGeneration), baseGeneration, "Generations are not negative.");
            }

            CommittedGeneration = baseGeneration;
        }

        /// <summary>
        /// The service for a session that <paramref name="load"/> restored: it follows the loaded generation, and a
        /// transition that was already saved as A is not saved as A again.
        /// </summary>
        public static SessionSaveService Continue(ISessionSaveStore store, IScheduledEventPayloadCodec payloads, SessionLoad load)
        {
            if (load == null || !load.Succeeded)
            {
                throw new ArgumentException("A successful load is required.", nameof(load));
            }

            return new SessionSaveService(store, payloads, load.Read.Generation)
            {
                _savedEndOfTransition = load.Session.PendingTransition?.TransitionId ?? 0,
            };
        }

        /// <summary>The generation this runtime last committed or was loaded from; 0 if none.</summary>
        public long CommittedGeneration { get; private set; }

        public SaveAttempt LastAttempt { get; private set; }

        /// <summary>Reads, checks and restores the current generation. The running session is not touched.</summary>
        public static SessionLoad Load(
            ISessionSaveStore store,
            SessionDefinition definition,
            IScheduledEventPayloadCodec payloads,
            ILoopWorldFactory worlds = null)
        {
            if (store == null)
            {
                throw new ArgumentNullException(nameof(store));
            }

            var read = store.LoadCurrent();
            if (!read.IsLoaded)
            {
                return new SessionLoad(read, null, read.Error ?? read.Status.ToString());
            }

            try
            {
                return new SessionLoad(read, SessionSnapshots.Restore(read.Snapshot, definition, payloads, worlds), null);
            }
            catch (SnapshotException e)
            {
                return new SessionLoad(read, null, e.Message);
            }
        }

        public SaveAttempt Save(SessionRuntime session, string reason)
        {
            if (session == null)
            {
                throw new ArgumentNullException(nameof(session));
            }

            if (string.IsNullOrEmpty(reason))
            {
                throw new ArgumentException("A save needs a reason.", nameof(reason));
            }

            if (!session.IsAtSafePoint)
            {
                return Remember(new SaveAttempt(SaveOutcome.NotAtSafePoint, reason, null, null));
            }

            SessionSnapshotData snapshot;
            try
            {
                session.ActiveLoop?.Aerokinesis.PrepareSave();
                session.ActiveLoop?.TimeControl.PrepareSave();
                session.ActiveLoop?.PlayerPoses.PrepareSave();
                session.ActiveLoop?.ItemSpatial.PrepareSave();
                session.ActiveLoop?.FallingHazards.PrepareSave();
                if(!session.IsAtSafePoint)return Remember(new SaveAttempt(SaveOutcome.NotAtSafePoint,reason,null,null));
                snapshot = SessionSnapshots.Capture(session, _payloads);
            }
            catch (SnapshotException e)
            {
                return Remember(new SaveAttempt(SaveOutcome.CaptureFailed, reason, null, e.Message));
            }

            var commit = _store.Commit(snapshot, reason, CommittedGeneration);
            if (!commit.IsCommitted)
            {
                return Remember(new SaveAttempt(SaveOutcome.NotCommitted, reason, commit, commit.Error));
            }

            CommittedGeneration = commit.Generation;
            return Remember(new SaveAttempt(SaveOutcome.Saved, reason, commit, null));
        }

        /// <summary>
        /// Moves an ended session to its next loop with the two transition saves: A (once per transition) before, C after
        /// a successful commit. Returns the transition result; the saves are in <see cref="LastEndedSave"/> and
        /// <see cref="LastStartedSave"/>.
        /// </summary>
        public LoopTransitionResult AdvanceToNextLoop(SessionRuntime session)
        {
            if (session == null)
            {
                throw new ArgumentNullException(nameof(session));
            }

            var transition = session.PrepareTransition();
            if (_savedEndOfTransition != transition.TransitionId)
            {
                LastEndedSave = Save(session, SaveReasons.LoopEnded);
                if (LastEndedSave.IsSaved)
                {
                    _savedEndOfTransition = transition.TransitionId;
                }
            }

            var result = session.AdvanceToNextLoop();
            LastStartedSave = result.Succeeded ? Save(session, SaveReasons.LoopStarted) : null;
            return result;
        }

        /// <summary>The last A save (loop ended), or null.</summary>
        public SaveAttempt LastEndedSave { get; private set; }

        /// <summary>The C save of the last successful transition, or null.</summary>
        public SaveAttempt LastStartedSave { get; private set; }

        private SaveAttempt Remember(SaveAttempt attempt)
        {
            LastAttempt = attempt;
            return attempt;
        }
    }
}
