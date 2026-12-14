using System;
using PastFuture.Application.Loops;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Time;

namespace PastFuture.Application.Simulation
{
    /// <summary>Asks for the development fast-forward (F4, ADR-607). Editor and Development builds only.</summary>
    public interface IDebugTimeRequests
    {
        bool IsFastForwarding { get; }

        /// <summary>Starts the fast-forward, or stops it when running. Returns true while it runs afterwards.</summary>
        bool ToggleFastForward();
    }

    /// <summary>
    /// Development fast-forward (ADR-607): raises only the game clock's scale (never <c>Time.timeScale</c>, 16-3) so that
    /// every heartbeat and event boundary is processed as in normal play, until <see cref="StopAt"/> (Day 2 18:55, five game
    /// minutes before the accident time), and then puts the previous scale back. It also stops on a pause (the notebook),
    /// an ability-selection hold, the loop's end or a change of loop, and before a manual save so that the saved scale is
    /// the normal one. Not a game feature: sleep and time skip are later work (Handover 16-3).
    /// </summary>
    public sealed class DebugFastForward
    {
        public const double Scale = 1200.0;

        /// <summary>Where it stops by itself: Day 2 18:55.</summary>
        public static readonly GameTime StopAt = new GameTime(LoopDefinition.ScheduledAccidentTime.Milliseconds - 5 * GameTime.MillisecondsPerMinute);

        private LoopRuntime _loop;
        private double _restoreScale;

        public bool IsActive => _loop != null;

        /// <summary>
        /// The highest scale it uses, <see cref="Scale"/> by default. Tests may raise it; the coordinator's heartbeat limit
        /// per Tick still bounds the work of a frame, and the stop time is never passed.
        /// </summary>
        public double MaxScale { get; set; } = Scale;

        /// <summary>Why the last run stopped, for the log.</summary>
        public string LastStopReason { get; private set; }

        public bool Start(LoopRuntime loop)
        {
            if (loop == null) throw new ArgumentNullException(nameof(loop));
            if (IsActive) return true;
            var refusal = Refusal(loop, true);
            if (refusal != null)
            {
                LastStopReason = refusal;
                return false;
            }

            _loop = loop;
            _restoreScale = loop.Simulation.Clock.Scale;
            LastStopReason = null;
            return true;
        }

        /// <summary>
        /// Call before each Tick of <paramref name="current"/> with that Tick's real delta. Sets the scale so the clock
        /// does not accumulate past <see cref="StopAt"/>, or stops.
        /// </summary>
        public void BeforeTick(LoopRuntime current, double realDeltaSeconds)
        {
            if (!IsActive) return;
            if (current != _loop)
            {
                Stop("loop changed");
                return;
            }

            var refusal = Refusal(current, false);
            if (refusal != null)
            {
                Stop(refusal);
                return;
            }

            var clock = current.Simulation.Clock;
            var remaining = StopAt.Milliseconds - clock.CommittedTime.Milliseconds - clock.PendingTimeBudget;
            if (remaining <= 0 || realDeltaSeconds <= 0)
            {
                if (remaining <= 0) Stop("reached " + StopAt);
                return;
            }

            var needed = remaining / (realDeltaSeconds * 1000.0);
            // The last frame may need less than the normal scale: it never runs past StopAt.
            current.Simulation.SetTimeScale(Math.Min(MaxScale, needed));
        }

        /// <summary>Stops and puts the previous scale back on the loop if it still runs.</summary>
        public void Stop(string reason)
        {
            if (!IsActive) return;
            var loop = _loop;
            _loop = null;
            LastStopReason = reason;
            if (loop.IsActive) loop.Simulation.SetTimeScale(_restoreScale);
        }

        private static string Refusal(LoopRuntime loop, bool starting)
        {
            if (!loop.IsActive || loop.IsTerminationRequested) return "loop ended";
            var clock = loop.Simulation.Clock;
            if (clock.IsPaused) return "paused";
            if (clock.IsHeld) return "held (ability selection or loading)";
            if (starting && clock.CommittedTime >= StopAt) return "already at " + StopAt;
            return null;
        }
    }
}
