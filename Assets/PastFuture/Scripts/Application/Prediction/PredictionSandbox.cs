using System;
using System.Collections.Generic;
using System.Diagnostics;
using PastFuture.Application.Loops;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Application.Prediction
{
    /// <summary>
    /// AB_007 technical experiment (Handover 16-9 AB_007, 16-3 "예측 Sandbox는 mutable state·RNG·Queue 격리", 16-15
    /// PredictionTimelineContext; ADR-591). Foresees a short stretch of the actual loop's future without touching it:
    /// <list type="number">
    /// <item>At a safe point, the actual world is copied through its snapshot (<see cref="WorldSnapshot"/>) into a new
    /// world with its own clock, schedule, ids and coordinator, run by a separate <see cref="LoopRuntime"/> with the same
    /// rules (lifecycle work, scheduled event handlers). It is never registered with the session.</item>
    /// <item>The sandbox clock starts at the actual committed time with exactly the horizon as budget and processes one
    /// heartbeat per Tick, so the boundary budget is checked at every heartbeat.</item>
    /// <item>Only allowed observations (<see cref="PredictedObservationKind"/>) are read from the sandbox's committed
    /// events. Then the sandbox is closed and dropped.</item>
    /// </list>
    /// Synchronous, main thread. Not an ability use: no Command, no activation record, no cost. Not merged into
    /// knowledge (M3). What the sandbox does not model is listed in <see cref="PredictionAssumptions"/>.
    /// </summary>
    public sealed class PredictionSandbox
    {
        /// <summary>Provisional (no source value): 10 game minutes, 30 real seconds at 20×.</summary>
        public static readonly GameDuration MaxHorizon = GameDuration.FromMinutes(10);

        /// <summary>Provisional: the heartbeats of <see cref="MaxHorizon"/> and as many exact event boundaries again.</summary>
        public const long DefaultMaxBoundaries = 2 * 600 + 100;

        private readonly IScheduledEventPayloadCodec _payloads;
        private long _lastId;

        public PredictionSandbox(IScheduledEventPayloadCodec payloads, long maxBoundaries = DefaultMaxBoundaries)
        {
            _payloads = payloads ?? throw new ArgumentNullException(nameof(payloads));
            if (maxBoundaries <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxBoundaries), maxBoundaries, "Must be positive.");
            }

            MaxBoundaries = maxBoundaries;
        }

        public long MaxBoundaries { get; }

        /// <summary>
        /// Foresees <paramref name="horizon"/> (whole game seconds, at most <see cref="MaxHorizon"/>) of the session's active
        /// loop. The actual session, loop, world, clock and coordinator are only read.
        /// </summary>
        public PredictionResult Predict(SessionRuntime session, GameDuration horizon) => RunPrediction(session, horizon, null);

        /// <summary>
        /// The same sandbox run, projected to new direct experiences of the loop's protagonist (ADR-609).
        /// No private NPC knowledge, death causes or sandbox references are returned. This is still a calculation,
        /// not an ability activation or an acquisition of knowledge in the actual world.
        /// </summary>
        public ProtagonistPredictionResult PredictForProtagonist(SessionRuntime session, GameDuration horizon)
        {
            var observer = new ProtagonistObserver();
            var result = RunPrediction(session, horizon, observer);
            return new ProtagonistPredictionResult(result,
                result.Status == PredictionStatus.Faulted || result.Status == PredictionStatus.Refused
                    ? Array.Empty<PredictedKnowledgeFragment>()
                    : observer.Fragments.ToArray());
        }

        private PredictionResult RunPrediction(SessionRuntime session, GameDuration horizon, ProtagonistObserver observer)
        {
            if (session == null)
            {
                throw new ArgumentNullException(nameof(session));
            }

            if (horizon.Milliseconds <= 0 || horizon.Milliseconds % GameClock.HeartbeatMilliseconds != 0 || horizon.CompareTo(MaxHorizon) > 0)
            {
                throw new ArgumentOutOfRangeException(nameof(horizon), horizon, $"A horizon is whole game seconds, at most {MaxHorizon}.");
            }

            var actual = session.ActiveLoop;
            if (actual == null)
            {
                return Refused(default, horizon, PredictionRefusal.NoActiveLoop);
            }

            var source = PredictionSource.Of(actual);
            if (actual.IsTerminationRequested || !actual.IsActive)
            {
                return Refused(source, horizon, PredictionRefusal.LoopEnded);
            }

            if (!session.IsAtSafePoint)
            {
                return Refused(source, horizon, PredictionRefusal.NotAtSafePoint);
            }

            var id = ++_lastId;
            var watch = Stopwatch.StartNew();
            RuntimeWorldState world;
            try
            {
                world = WorldSnapshot.Restore(WorldSnapshot.Capture(actual.World, _payloads), _payloads);
            }
            catch (SnapshotException e)
            {
                return new PredictionResult(
                    id, source, horizon, PredictionAssumptions.All, PredictionStatus.Faulted, PredictionRefusal.None, source.Time,
                    Array.Empty<PredictedObservation>(), 0, watch.Elapsed, TimeSpan.Zero, "The world could not be copied: " + e.Message);
            }

            // Ending this stop sets a body in motion, which the sandbox does not calculate (ADR-613).
            var resumesMotion = world.TimeStops.Active != null && (!world.TimeStops.Active.IsFrozen || world.TimeStops.Active.WasMoving);
            var actualClock = actual.Simulation.Clock;
            var clock = GameClock.Restore(actual.Simulation.Now, horizon.Milliseconds, 0, actualClock.Scale, actualClock.TickIndex);
            var captured = watch.Elapsed;

            watch.Restart();
            var observations = new List<PredictedObservation>();
            var status = PredictionStatus.Completed;
            string fault = null;
            long boundaries = 0;
            GameTime reached;
            using (var sandbox = new LoopRuntime(
                       actual.Session,
                       actual.Id,
                       session.Definition,
                       world,
                       actual.InheritedKnowledge,
                       clock,
                       actual.ExecutionGeneration,
                       maxHeartbeatsPerTick: 1))
            {
                var simulation = sandbox.Simulation;
                simulation.RestoreCounters(actual.Simulation.ExecutionSequence,0,actual.Simulation.LastIssuedCommandId,actual.Simulation.LastCommandSequence);
                observer?.Initialize(sandbox);
                using (simulation.SubscribeWorldEvents(e =>
                       {
                           Observe(sandbox.World, e, observations);
                           observer?.Observe(sandbox, e);
                       }))
                {
                    var target = source.Time + horizon;
                    try
                    {
                        while (true)
                        {
                            if (simulation.IsFinal)
                            {
                                status = PredictionStatus.LoopEnded;
                                break;
                            }

                            if (simulation.Now >= target)
                            {
                                break;
                            }

                            if (simulation.BoundaryCount >= MaxBoundaries)
                            {
                                status = PredictionStatus.BudgetExceeded;
                                break;
                            }

                            var before = (simulation.Now, simulation.BoundaryCount);
                            simulation.Tick(0);
                            if ((simulation.Now, simulation.BoundaryCount) == before && !simulation.IsFinal)
                            {
                                // Nothing could run: the sandbox holds time (the choice is still open).
                                status = PredictionStatus.TimeHeld;
                                break;
                            }
                        }
                    }
                    catch (AggregateException e)
                    {
                        status = PredictionStatus.Faulted;
                        fault = e.InnerExceptions.Count > 0 ? e.InnerExceptions[0].Message : e.Message;
                    }
                }

                if (status == PredictionStatus.Completed && (world.Wind.Pending != null || resumesMotion)) status = PredictionStatus.PhysicsUnavailable;
                boundaries = simulation.BoundaryCount;
                reached = simulation.Now;
                if(status==PredictionStatus.Completed)
                    foreach(var hazard in world.FallingHazards.GetAll())
                        if(hazard.Status==PastFuture.Domain.Physics.FallingHazardStatus.ReleaseRequested
                            ||hazard.Status==PastFuture.Domain.Physics.FallingHazardStatus.Falling)
                            status=PredictionStatus.PhysicsUnavailable;
            }

            return new PredictionResult(
                id, source, horizon, PredictionAssumptions.All, status, PredictionRefusal.None, reached, observations.ToArray(), boundaries, captured, watch.Elapsed, fault);
        }

        private static void Observe(RuntimeWorldState sandbox, WorldEvent e, List<PredictedObservation> observations)
        {
            switch (e.Type)
            {
                case WorldEventType.ActorDied:
                    sandbox.Health.TryGetDeath(e.Subject, out var death);
                    observations.Add(new PredictedObservation(PredictedObservationKind.ActorDeath, e.Time, e.Subject, death?.CauseKey));
                    break;
                case WorldEventType.LoopTerminationRequested:
                    observations.Add(new PredictedObservation(PredictedObservationKind.LoopEnd, e.Time, e.Subject, null));
                    break;
            }
        }

        private static PredictionResult Refused(PredictionSource source, GameDuration horizon, PredictionRefusal refusal) =>
            new PredictionResult(
                0, source, horizon, PredictionAssumptions.All, PredictionStatus.Refused, refusal, source.Time, Array.Empty<PredictedObservation>(), 0, TimeSpan.Zero, TimeSpan.Zero, null);

        private sealed class ProtagonistObserver
        {
            private ObserverKnowledgeReader _reader;
            private readonly HashSet<long> _seen = new HashSet<long>();
            private bool _sawOwnDeath;
            internal List<PredictedKnowledgeFragment> Fragments { get; } = new List<PredictedKnowledgeFragment>();

            internal void Initialize(LoopRuntime sandbox)
            {
                _reader = sandbox.Knowledge.ForActor(sandbox.Protagonist).Reader;
                foreach (var known in _reader.GetAll()) _seen.Add(known.KnowledgeId);
            }

            internal void Observe(LoopRuntime sandbox, WorldEvent e)
            {
                if (e.Subject != sandbox.Protagonist) return;
                if (e.Type == WorldEventType.ActorDied && !_sawOwnDeath)
                {
                    _sawOwnDeath = true;
                    Fragments.Add(new PredictedKnowledgeFragment(PredictedKnowledgeFragmentKind.OwnDeath, e.Time, default, null));
                }
                else if (e.Type == WorldEventType.KnowledgeAcquired)
                {
                    foreach (var known in _reader.GetAll())
                    {
                        if (!_seen.Add(known.KnowledgeId) || !known.HasClaim
                            || known.Verification != KnowledgeVerification.DirectObservation) continue;
                        Fragments.Add(new PredictedKnowledgeFragment(PredictedKnowledgeFragmentKind.DirectExperience,
                            new GameTime(known.OccurrenceTime), known.Key, known.Value));
                    }
                }
            }
        }
    }
}
