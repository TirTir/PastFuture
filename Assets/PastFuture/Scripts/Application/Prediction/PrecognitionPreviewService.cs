using System;
using PastFuture.Application.Loops;
using PastFuture.Application.Knowledge;
using PastFuture.Domain.Persistence;

namespace PastFuture.Application.Prediction
{
    public enum PrecognitionPreviewFailure { None = 0, Checkpoint = 1, Calculation = 2 }

    /// <summary>
    /// A single loop's ephemeral UI calculation. Activation bookkeeping has already committed before capture, so its
    /// own receipt does not immediately invalidate the result. Neither result nor pending request is saved (ADR-610).
    /// </summary>
    public sealed class PrecognitionPreviewService : IDisposable
    {
        private readonly SessionRuntime _session;
        private readonly LoopRuntime _loop;
        private readonly PredictionSandbox _sandbox;
        private ProtagonistPredictionResult _result;
        private bool _disposed;

        public PrecognitionPreviewService(SessionRuntime session, IScheduledEventPayloadCodec payloads)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _loop = session.ActiveLoop ?? throw new ArgumentException("An active loop is required.", nameof(session));
            _sandbox = new PredictionSandbox(payloads);
        }

        public bool IsActive => !_disposed && !_session.IsDisposed && ReferenceEquals(_session.ActiveLoop, _loop)
            && _loop.Precognition.IsAvailable;
        public ProtagonistPredictionResult Result => IsActive ? _result : null;
        public int Version { get; private set; }
        public bool IsInitial { get; private set; }
        public PrecognitionPreviewFailure Failure { get; private set; }
        public JournalEditOutcome? NoteOutcome { get; private set; }
        internal bool BelongsTo(SessionRuntime session, LoopRuntime loop) => IsActive && ReferenceEquals(_session, session) && ReferenceEquals(_loop, loop);
        public PredictionFreshness Freshness => _result == null || !IsActive ? PredictionFreshness.OtherLoop : _result.CheckFreshness(_loop);

        public bool Process(Action checkpoint = null)
        {
            if (!IsActive || !_loop.Precognition.HasPending || !_session.IsAtSafePoint || _loop.Simulation.Clock.PauseCount > 0)
                return false;
            if (!_loop.Precognition.TakeRequest(out var initial)) return false;
            _result = null; IsInitial = initial; Failure = PrecognitionPreviewFailure.None; NoteOutcome = null; Version++;
            try { checkpoint?.Invoke(); }
            catch (Exception) { Failure = PrecognitionPreviewFailure.Checkpoint; return true; }
            if (!IsActive || !_session.IsAtSafePoint)
            { Failure = PrecognitionPreviewFailure.Checkpoint; return true; }
            try { _result = _sandbox.PredictForProtagonist(_session, PredictionSandbox.MaxHorizon); }
            catch (Exception) { Failure = PrecognitionPreviewFailure.Calculation; }
            if (_result != null && _result.Fragments.Count > 0)
                using (var journal = _session.OpenJournal(_loop.Protagonist)) NoteOutcome = journal.RecordPrediction(this);
            return true;
        }

        public void Dispose() { _disposed = true; _result = null; }
    }
}
