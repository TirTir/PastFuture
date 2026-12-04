using System;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Application.Simulation
{
    /// <summary>
    /// Central simulation driver and the single writer of the loop's world (Handover 16-1 SimulationCoordinator,
    /// 16-3; ADR-006/025 titles, ADR-578). Each frame <see cref="Tick"/> turns elapsed real time into game-time budget on
    /// the <see cref="GameClock"/> and processes it in 1-game-second heartbeats, at most <see cref="MaxHeartbeatsPerTick"/>
    /// per call; the rest stays pending for the next frame (16-3 "CPU 예산 초과 시 cursor를 보존", nothing skipped).
    /// Every world change goes through <see cref="BeginChange"/>/<see cref="Commit"/>, stamped with the current committed
    /// game time. Phase work per heartbeat (accepted Commands, scheduled events, NPC decisions) is added in M2 step 3 and
    /// later; today a heartbeat only moves the clock. Main thread only.
    /// </summary>
    public sealed class SimulationCoordinator
    {
        /// <summary>Provisional per-frame cap: 60 game seconds, i.e. 3 real seconds of backlog at 20×.</summary>
        public const int DefaultMaxHeartbeatsPerTick = 60;

        private readonly RuntimeWorldState _world;
        private readonly GameClock _clock;

        public SimulationCoordinator(RuntimeWorldState world, GameClock clock, int maxHeartbeatsPerTick = DefaultMaxHeartbeatsPerTick)
        {
            _world = world ?? throw new ArgumentNullException(nameof(world));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            if (maxHeartbeatsPerTick <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxHeartbeatsPerTick), maxHeartbeatsPerTick, "Must be positive.");
            }

            MaxHeartbeatsPerTick = maxHeartbeatsPerTick;
        }

        /// <summary>The loop's world, for reading. Change it only through <see cref="Commit"/>.</summary>
        public RuntimeWorldState World => _world;

        /// <summary>The clock, for reading. Use <see cref="Pause"/> and <see cref="SetTimeScale"/> to change it.</summary>
        public GameClock Clock => _clock;

        /// <summary>Game time processed so far. Published only after processing (16-3).</summary>
        public GameTime Now => _clock.CommittedTime;

        public int MaxHeartbeatsPerTick { get; }

        /// <summary>
        /// Advances the simulation by elapsed real seconds. Returns the number of heartbeats processed in this call.
        /// While paused, nothing advances and no budget accrues.
        /// </summary>
        public int Tick(double realDeltaSeconds)
        {
            _clock.AccumulateRealTime(realDeltaSeconds);
            var processed = 0;
            while (processed < MaxHeartbeatsPerTick && _clock.TryAdvanceHeartbeat())
            {
                processed++;
            }

            return processed;
        }

        /// <summary>Starts a world change at the current game time.</summary>
        public WorldChangeSetBuilder BeginChange() => _world.BeginChange(Now);

        /// <summary>The single path into <see cref="RuntimeWorldState.Commit"/> for the running game.</summary>
        public WorldCommitResult Commit(WorldChangeSet changeSet) => _world.Commit(changeSet);

        /// <summary>Stops game time until the token is disposed (16-3 Pause token; nests).</summary>
        public GameClock.PauseToken Pause(string reason) => _clock.Pause(reason);

        /// <summary>Changes game seconds per real second (Handover 1절: the 20× default is adjustable).</summary>
        public void SetTimeScale(double scale) => _clock.SetScale(scale);
    }
}
