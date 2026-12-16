using System;
using PastFuture.Application.Abilities;
using PastFuture.Application.Entities;
using PastFuture.Application.Knowledge;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Items;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Spatial;
using PastFuture.UnityAdapters.Entities;
using PastFuture.UnityAdapters.Items;

namespace PastFuture.UnityAdapters.Physics
{
    /// <summary>
    /// Makes one body follow the world's time stop (ADR-613): freezes it, reports once the pose and motion it had, and gives
    /// exactly that motion back when the stop has ended. A restored or replaced view is frozen again with the reported
    /// motion, without a second report. One per loop; main thread.
    /// </summary>
    public sealed class TimeStopApplier
    {
        private readonly TimeControlService _time;
        private readonly IEntityPresentationRegistry _registry;
        private readonly IGameplayPauseState _pause;
        private long _stopId;
        private ItemView _view;
        private EntityBinding _binding;
        private ItemSpatialPose _motion;
        private CommandId _report;

        public TimeStopApplier(TimeControlService time, IEntityPresentationRegistry registry, IGameplayPauseState pause = null)
        {
            _time = time ?? throw new ArgumentNullException(nameof(time));
            _registry = registry ?? throw new ArgumentNullException(nameof(registry));
            _pause = pause;
            _time.RegisterFlush(Flush);
        }

        /// <summary>The frozen view, or null.</summary>
        public ItemView Stopped => _view;

        /// <summary>Once per physics step, before it is simulated.</summary>
        public void Step()
        {
            if (_pause?.IsPaused != true)
            {
                Sync();
            }
        }

        private void Sync()
        {
            if (!_time.IsActive)
            {
                return;
            }

            var stop = _time.Active;
            if (_stopId != 0 && (stop == null || stop.Id != _stopId || _view == null || !_registry.IsCurrent(_binding)))
            {
                if (_view != null)
                {
                    _view.EndTimeStop(Vector(_motion.Velocity), Vector(_motion.AngularVelocity));
                }

                _stopId = 0;
                _view = null;
                _report = CommandId.None;
            }

            if (stop == null)
            {
                return;
            }

            if (_stopId == 0 && !TryFreeze(stop))
            {
                return;
            }

            if (!stop.IsFrozen && !(_report.IsValid && _time.IsPending(_report)))
            {
                var submission = _time.ReportFrozen(stop.Id, _binding, _motion, _registry);
                _report = submission.IsAccepted ? submission.Id : CommandId.None;
            }
        }

        private bool TryFreeze(TimeStop stop)
        {
            if (!_registry.TryGetPresentation(stop.Item, out var presentation) || !(presentation is EntityView entity) || !entity.IsBound
                || !entity.TryGetComponent<ItemView>(out var view) || view.IsShownHeld)
            {
                return false;
            }

            _motion = stop.Frozen ?? Capture(view.GetComponent<UnityEngine.Rigidbody>());
            view.BeginTimeStop();
            _view = view;
            _binding = entity.Binding;
            _stopId = stop.Id;
            return true;
        }

        /// <summary>For a save: bodies match the world and the report is committed before positions are captured.</summary>
        private void Flush()
        {
            Sync();
            for (var i = 0; i < 2 && _report.IsValid && _time.IsPending(_report); i++)
            {
                _time.CommitReports();
            }

            if (_stopId != 0 && _time.Active?.IsFrozen == false)
            {
                throw new SnapshotException("The time stop report did not reach a stable boundary.");
            }
        }

        private static ItemSpatialPose Capture(UnityEngine.Rigidbody body)
        {
            var still = body.isKinematic || body.IsSleeping();
            var q = body.rotation;
            return new ItemSpatialPose(Position(body.position), new WorldRotation(q.x, q.y, q.z, q.w),
                still ? default : Position(body.linearVelocity), still ? default : Position(body.angularVelocity), false);
        }

        private static WorldPosition Position(UnityEngine.Vector3 v) => new WorldPosition(v.x, v.y, v.z);

        private static UnityEngine.Vector3 Vector(WorldPosition p) => new UnityEngine.Vector3(p.X, p.Y, p.Z);
    }
}
