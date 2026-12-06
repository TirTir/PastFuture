using System;
using System.Collections.Generic;

namespace PastFuture.Domain.Time
{
    /// <summary>
    /// The loop's logical clock state (Handover 16-3 ClockState, ADR-578 subset): CommittedTime, PendingTimeBudget,
    /// FractionalRemainder, the time scale and nested pause tokens, plus the heartbeat count (16-3 SimulationState
    /// TickIndex). Real time is converted into a game-time budget; the budget is spent in whole 1-game-second
    /// heartbeats, so the committed time moves only in processed steps. RequestedTargetTime and skipping come with
    /// time skip. Owned and changed only by the Application SimulationCoordinator (Single Writer). Not thread-safe.
    /// <para>
    /// Two ways to stop time (ADR-581): a <see cref="Pause"/> stops the whole simulation (menus); a
    /// <see cref="Hold"/> keeps the clock at the current instant while the simulation still processes Commands at that
    /// instant (16-15 "시작 방 선택 중 Day 1 07:00 동결"). Neither accrues budget.
    /// </para>
    /// </summary>
    public sealed class GameClock
    {
        /// <summary>16-3 heartbeat candidate: 1 game second.</summary>
        public const long HeartbeatMilliseconds = GameTime.MillisecondsPerSecond;

        /// <summary>Handover 1절: 20× is the adjustable default.</summary>
        public const double DefaultScale = 20.0;

        private readonly HashSet<PauseToken> _pauses = new HashSet<PauseToken>();
        private readonly HashSet<HoldToken> _holds = new HashSet<HoldToken>();

        public GameClock(double scale = DefaultScale)
        {
            SetScale(scale);
        }

        /// <summary>Game time up to which the simulation has been processed.</summary>
        public GameTime CommittedTime { get; private set; }

        /// <summary>Whole game milliseconds of real time already elapsed but not yet processed.</summary>
        public long PendingTimeBudget { get; private set; }

        /// <summary>Sub-millisecond remainder carried to the next conversion, so small frames do not drift.</summary>
        public double FractionalRemainder { get; private set; }

        /// <summary>Game seconds per real second.</summary>
        public double Scale { get; private set; }

        /// <summary>Heartbeats processed since Day 1 07:00.</summary>
        public long TickIndex { get; private set; }

        public bool IsPaused => _pauses.Count > 0;

        /// <summary>True while any hold is active: time stands still but the current instant is still processed.</summary>
        public bool IsHeld => _holds.Count > 0;

        /// <summary>True if <see cref="TryAdvanceHeartbeat"/> would advance: not paused, not held and a whole heartbeat of budget.</summary>
        public bool CanAdvanceHeartbeat => !IsPaused && !IsHeld && PendingTimeBudget >= HeartbeatMilliseconds;

        public int PauseCount => _pauses.Count;

        public int HoldCount => _holds.Count;

        /// <summary>
        /// A clock with saved time and budget (ADR-588). Pauses and holds are not part of it: their owners take them again.
        /// </summary>
        public static GameClock Restore(GameTime committedTime, long pendingTimeBudget, double fractionalRemainder, double scale, long tickIndex)
        {
            if (pendingTimeBudget < 0 || tickIndex < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(pendingTimeBudget), "Budget and tick index must not be negative.");
            }

            if (double.IsNaN(fractionalRemainder) || fractionalRemainder < 0 || fractionalRemainder >= 1)
            {
                throw new ArgumentOutOfRangeException(nameof(fractionalRemainder), fractionalRemainder, "The remainder is a fraction of a millisecond.");
            }

            return new GameClock(scale)
            {
                CommittedTime = committedTime,
                PendingTimeBudget = pendingTimeBudget,
                FractionalRemainder = fractionalRemainder,
                TickIndex = tickIndex,
            };
        }

        public void SetScale(double scale)
        {
            if (double.IsNaN(scale) || double.IsInfinity(scale) || scale <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(scale), scale, "Scale must be positive and finite.");
            }

            Scale = scale;
        }

        /// <summary>
        /// Converts elapsed real seconds into game budget. Ignored while paused or held. Returns the whole milliseconds added.
        /// </summary>
        public long AccumulateRealTime(double realSeconds)
        {
            if (double.IsNaN(realSeconds) || double.IsInfinity(realSeconds) || realSeconds < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(realSeconds), realSeconds, "Elapsed real time must be finite and not negative.");
            }

            if (IsPaused || IsHeld)
            {
                return 0;
            }

            var exact = (realSeconds * GameTime.MillisecondsPerSecond * Scale) + FractionalRemainder;
            var whole = (long)Math.Floor(exact);
            FractionalRemainder = exact - whole;
            PendingTimeBudget = checked(PendingTimeBudget + whole);
            return whole;
        }

        /// <summary>
        /// Moves the committed time forward by one heartbeat if a whole heartbeat of budget is available and the clock
        /// is neither paused nor held. A pause or hold freezes the committed time; the budget earned before it is kept.
        /// </summary>
        public bool TryAdvanceHeartbeat()
        {
            if (IsPaused || IsHeld || PendingTimeBudget < HeartbeatMilliseconds)
            {
                return false;
            }

            PendingTimeBudget -= HeartbeatMilliseconds;
            CommittedTime = new GameTime(checked(CommittedTime.Milliseconds + HeartbeatMilliseconds));
            TickIndex++;
            return true;
        }

        /// <summary>Stops game time until the returned token is disposed. Pauses nest (16-3 Pause token).</summary>
        public PauseToken Pause(string reason)
        {
            if (string.IsNullOrEmpty(reason))
            {
                throw new ArgumentException("A pause needs a reason.", nameof(reason));
            }

            var token = new PauseToken(this, reason);
            _pauses.Add(token);
            return token;
        }

        /// <summary>Reasons of the active pauses, for debugging.</summary>
        public IReadOnlyList<string> GetPauseReasons()
        {
            var reasons = new List<string>(_pauses.Count);
            foreach (var token in _pauses)
            {
                reasons.Add(token.Reason);
            }

            reasons.Sort(StringComparer.Ordinal);
            return reasons;
        }

        /// <summary>
        /// Keeps the clock at the current instant until the returned token is disposed. Holds nest. Unlike a pause, the
        /// simulation keeps processing work at the current time.
        /// </summary>
        public HoldToken Hold(string reason)
        {
            if (string.IsNullOrEmpty(reason))
            {
                throw new ArgumentException("A hold needs a reason.", nameof(reason));
            }

            var token = new HoldToken(this, reason);
            _holds.Add(token);
            return token;
        }

        /// <summary>Reasons of the active holds, for debugging.</summary>
        public IReadOnlyList<string> GetHoldReasons()
        {
            var reasons = new List<string>(_holds.Count);
            foreach (var token in _holds)
            {
                reasons.Add(token.Reason);
            }

            reasons.Sort(StringComparer.Ordinal);
            return reasons;
        }

        private void Release(PauseToken token) => _pauses.Remove(token);

        private void Release(HoldToken token) => _holds.Remove(token);

        public sealed class PauseToken : IDisposable
        {
            private GameClock _clock;

            internal PauseToken(GameClock clock, string reason)
            {
                _clock = clock;
                Reason = reason;
            }

            public string Reason { get; }

            public bool IsActive => _clock != null;

            /// <summary>Releases this pause. Releasing twice does nothing.</summary>
            public void Dispose()
            {
                _clock?.Release(this);
                _clock = null;
            }
        }

        public sealed class HoldToken : IDisposable
        {
            private GameClock _clock;

            internal HoldToken(GameClock clock, string reason)
            {
                _clock = clock;
                Reason = reason;
            }

            public string Reason { get; }

            public bool IsActive => _clock != null;

            /// <summary>Releases this hold. Releasing twice does nothing.</summary>
            public void Dispose()
            {
                _clock?.Release(this);
                _clock = null;
            }
        }
    }
}
