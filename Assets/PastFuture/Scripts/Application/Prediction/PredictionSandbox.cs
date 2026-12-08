using System;
using System.Collections.Generic;
using System.Diagnostics;
using PastFuture.Application.Loops;
using PastFuture.Domain.Persistence;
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
        public PredictionResult Predict(SessionRuntime session, GameDuration horizon)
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
                using (simulation.SubscribeWorldEvents(e => Observe(sandbox.World, e, observations)))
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
    }
}
