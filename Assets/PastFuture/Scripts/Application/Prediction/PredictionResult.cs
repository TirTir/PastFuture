using System;
using System.Collections.Generic;
using PastFuture.Application.Loops;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Time;

namespace PastFuture.Application.Prediction
{
    /// <summary>How a prediction ended (ADR-591).</summary>
    public enum PredictionStatus
    {
        /// <summary>Not run: see <see cref="PredictionRefusal"/>. No sandbox was made.</summary>
        Refused = 1,

        /// <summary>The sandbox reached the end of the horizon.</summary>
        Completed = 2,

        /// <summary>The sandbox's loop ended before the horizon (its protagonist died); nothing follows that instant.</summary>
        LoopEnded = 3,

        /// <summary>The sandbox's time was held (for example the ability choice is still open); nothing could be foreseen.</summary>
        TimeHeld = 4,

        /// <summary>The boundary budget ran out before the horizon. The observations are those before it.</summary>
        BudgetExceeded = 5,

        /// <summary>A rule of the sandbox threw. The observations are those before it.</summary>
        Faulted = 6,

        /// <summary>Logical horizon reached, but physical accident outcomes remain uncomputed (NoPhysics).</summary>
        PhysicsUnavailable = 7,
    }

    /// <summary>Why a prediction was not run.</summary>
    public enum PredictionRefusal
    {
        None = 0,
        NoActiveLoop = 1,

        /// <summary>The actual loop is processing or has queued Commands or undelivered events (16-2 안정 경계).</summary>
        NotAtSafePoint = 2,

        /// <summary>The actual loop has ended; its world does not go on.</summary>
        LoopEnded = 3,
    }

    /// <summary>What a prediction is allowed to tell (ADR-591): an observation of the sandbox, never a fact of the actual world.</summary>
    public enum PredictedObservationKind
    {
        /// <summary>Subject: the actor who would die. CauseKey: the death's cause.</summary>
        ActorDeath = 1,

        /// <summary>Subject: the protagonist. The loop would end here.</summary>
        LoopEnd = 2,
    }

    /// <summary>Whether a prediction still describes the actual world (Handover 16-9 "결과가 늦으면 source revision/time/generation 검증", T_015).</summary>
    public enum PredictionFreshness
    {
        Current = 0,
        OtherSession = 1,
        OtherLoop = 2,
        OtherExecutionGeneration = 3,

        /// <summary>The actual world changed since the prediction (a Command, a physics report, an event).</summary>
        WorldChanged = 4,

        /// <summary>The actual world did not change but its time moved on.</summary>
        TimeMoved = 5,
    }

    /// <summary>The actual state a prediction started from (Handover 16-15 PredictionTimelineContext Source*).</summary>
    public readonly struct PredictionSource : IEquatable<PredictionSource>
    {
        public PredictionSource(SessionId session, LoopId loop, long executionGeneration, long worldRevision, GameTime time)
        {
            Session = session;
            Loop = loop;
            ExecutionGeneration = executionGeneration;
            WorldRevision = worldRevision;
            Time = time;
        }

        public SessionId Session { get; }

        public LoopId Loop { get; }

        public long ExecutionGeneration { get; }

        public long WorldRevision { get; }

        /// <summary>The actual loop's committed clock time.</summary>
        public GameTime Time { get; }

        public static PredictionSource Of(LoopRuntime loop) =>
            new PredictionSource(loop.Session, loop.Id, loop.ExecutionGeneration, loop.World.Revision, loop.Simulation.Now);

        public bool Equals(PredictionSource other) =>
            Session == other.Session && Loop == other.Loop && ExecutionGeneration == other.ExecutionGeneration
            && WorldRevision == other.WorldRevision && Time == other.Time;

        public override bool Equals(object obj) => obj is PredictionSource other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(Session, Loop, ExecutionGeneration, WorldRevision, Time);

        public override string ToString() => $"{Session}/{Loop} gen {ExecutionGeneration} r{WorldRevision} {Time}";
    }

    /// <summary>One allowed observation of the sandbox.</summary>
    public readonly struct PredictedObservation : IEquatable<PredictedObservation>
    {
        public PredictedObservation(PredictedObservationKind kind, GameTime time, EntityId subject, string causeKey)
        {
            Kind = kind;
            Time = time;
            Subject = subject;
            CauseKey = causeKey;
        }

        public PredictedObservationKind Kind { get; }

        public GameTime Time { get; }

        public EntityId Subject { get; }

        /// <summary>For a death, its cause key; otherwise null.</summary>
        public string CauseKey { get; }

        public bool Equals(PredictedObservation other) =>
            Kind == other.Kind && Time == other.Time && Subject == other.Subject && string.Equals(CauseKey, other.CauseKey, StringComparison.Ordinal);

        public override bool Equals(object obj) => obj is PredictedObservation other && Equals(other);

        public override int GetHashCode() => HashCode.Combine((int)Kind, Time, Subject, CauseKey);

        public override string ToString() => CauseKey == null ? $"{Time} {Kind} {Subject}" : $"{Time} {Kind} {Subject} ({CauseKey})";
    }

    /// <summary>
    /// What one prediction foresaw (Handover 16-15 PredictionTimelineContext subset; ADR-591): its id, source, horizon,
    /// assumptions, status and the allowed observations. A result is data only. Nothing in it is merged into the actual
    /// world, the session's knowledge, saves or records.
    /// </summary>
    public sealed class PredictionResult
    {
        internal PredictionResult(
            long id,
            PredictionSource source,
            GameDuration horizon,
            IReadOnlyList<string> assumptions,
            PredictionStatus status,
            PredictionRefusal refusal,
            GameTime reachedTime,
            IReadOnlyList<PredictedObservation> observations,
            long boundaries,
            TimeSpan captureDuration,
            TimeSpan runDuration,
            string fault)
        {
            Id = id;
            Source = source;
            Horizon = horizon;
            Assumptions = assumptions;
            Status = status;
            Refusal = refusal;
            ReachedTime = reachedTime;
            Observations = observations;
            Boundaries = boundaries;
            CaptureDuration = captureDuration;
            RunDuration = runDuration;
            Fault = fault;
        }

        /// <summary>Increasing per <see cref="PredictionSandbox"/>; 0 for a refused prediction.</summary>
        public long Id { get; }

        public PredictionSource Source { get; }

        public GameDuration Horizon { get; }

        /// <summary>What the sandbox did not model (<see cref="PredictionAssumptions"/>).</summary>
        public IReadOnlyList<string> Assumptions { get; }

        public PredictionStatus Status { get; }

        public PredictionRefusal Refusal { get; }

        /// <summary>The sandbox time when it stopped. The source time if nothing ran.</summary>
        public GameTime ReachedTime { get; }

        /// <summary>The allowed observations, in the order the sandbox committed them.</summary>
        public IReadOnlyList<PredictedObservation> Observations { get; }

        /// <summary>Processing boundaries the sandbox ran.</summary>
        public long Boundaries { get; }

        /// <summary>Real time to copy the actual world into the sandbox (measured, not a limit).</summary>
        public TimeSpan CaptureDuration { get; }

        /// <summary>Real time the sandbox ran (measured, not a limit).</summary>
        public TimeSpan RunDuration { get; }

        /// <summary>The fault message when <see cref="Status"/> is Faulted.</summary>
        public string Fault { get; }

        /// <summary>
        /// Whether the actual loop is still in the state the prediction started from. A prediction is the future of that
        /// state; once the world changed it does not force the changed future (T_015).
        /// </summary>
        public PredictionFreshness CheckFreshness(LoopRuntime loop)
        {
            if (loop == null)
            {
                throw new ArgumentNullException(nameof(loop));
            }

            if (loop.Session != Source.Session)
            {
                return PredictionFreshness.OtherSession;
            }

            if (loop.Id != Source.Loop)
            {
                return PredictionFreshness.OtherLoop;
            }

            if (loop.ExecutionGeneration != Source.ExecutionGeneration)
            {
                return PredictionFreshness.OtherExecutionGeneration;
            }

            if (loop.World.Revision != Source.WorldRevision)
            {
                return PredictionFreshness.WorldChanged;
            }

            return loop.Simulation.Now != Source.Time ? PredictionFreshness.TimeMoved : PredictionFreshness.Current;
        }

        public override string ToString() =>
            Status == PredictionStatus.Refused
                ? $"Prediction refused ({Refusal}) at {Source}"
                : $"Prediction #{Id} {Status} from {Source} +{Horizon} → {ReachedTime}, {Observations.Count} observation(s), {Boundaries} boundaries";
    }

    /// <summary>What a sandbox does not model in this experiment (ADR-591). Recorded with each result.</summary>
    public static class PredictionAssumptions
    {
        /// <summary>No external player input is assumed. Authored NPC routines run through the same Command pipeline.</summary>
        public const string NoPlayerCommands = "NoPlayerCommands";

        /// <summary>No Unity physics: items stay where the actual world last recorded them; physical effect requests stay open.</summary>
        public const string NoPhysics = "NoPhysics";

        /// <summary>The world has no random streams yet, so none is copied or drawn.</summary>
        public const string NoRandomStreams = "NoRandomStreams";

        public static readonly IReadOnlyList<string> All = new[] { NoPlayerCommands, NoPhysics, NoRandomStreams };
    }
}
