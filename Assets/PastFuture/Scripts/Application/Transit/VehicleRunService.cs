using System;
using PastFuture.Application.Loops;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.Transit;

namespace PastFuture.Application.Transit
{
    /// <summary>Reads where the loop's driven car is (ADR-649). It changes nothing: the departure and the accident are scheduled events.</summary>
    public sealed class VehicleRunService
    {
        private readonly LoopRuntime _loop;

        public VehicleRunService(LoopRuntime loop)
        {
            _loop = loop ?? throw new ArgumentNullException(nameof(loop));
            Definition = loop.Definition.VehicleRun;
        }

        /// <summary>The loop's car, or null.</summary>
        public VehicleRunDefinition Definition { get; }

        public WorldPosition Position => Definition.PositionAt(_loop.World, _loop.Simulation.Now);

        /// <summary>Where to draw the car in this frame, at most one heartbeat ahead of <see cref="Position"/> (cf. ADR-638). For views only.</summary>
        public WorldPosition ShownPosition => Definition.PositionAt(_loop.World, ShownTime);

        public bool IsShownMoving => ShownTime < Definition.Arrives && Definition.IsMoving(_loop.World, ShownTime);

        private GameTime ShownTime
        {
            get
            {
                var clock = _loop.Simulation.Clock;
                return new GameTime(clock.CommittedTime.Milliseconds + Math.Min(clock.PendingTimeBudget, GameClock.HeartbeatMilliseconds));
            }
        }
    }
}
