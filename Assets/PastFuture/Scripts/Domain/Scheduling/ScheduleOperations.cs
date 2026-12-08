using System;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Scheduling
{
    /// <summary>
    /// Change-set operations on scheduled events and their rules (Handover 16-4; ADR-055/057/063/064 titles, ADR-580).
    /// Scheduling, deferring and cancelling commit atomically with the other operations of the same set (ADR-063 title
    /// "상태 및 Event 등록 원자화"). Rules:
    /// <list type="bullet">
    /// <item>A new event's time must be later than the change's time; work for "now" belongs in the same change or a
    /// Command. This keeps any boundary from re-entering phase 4 at the same time.</item>
    /// <item>One instance per occurrence key (event type + occurrence identity), whatever its status: a terminal
    /// occurrence is never revived (16-4 "Terminal 부활 금지").</item>
    /// <item>Only Scheduled events can be deferred, cancelled or finished. Deferring keeps the id, increases the
    /// ScheduleVersion and must move the time later.</item>
    /// <item>Finishing names the ScheduleVersion it ran for; an older version is refused.</item>
    /// </list>
    /// </summary>
    public static class ScheduleOperations
    {
        public static WorldOperation Schedule(string eventType, string occurrenceIdentity, GameTime time, int priority = 0, IScheduledEventPayload payload = null)
        {
            if (string.IsNullOrEmpty(eventType))
            {
                throw new ArgumentException("Event type must not be empty.", nameof(eventType));
            }

            if (string.IsNullOrEmpty(occurrenceIdentity))
            {
                throw new ArgumentException("Occurrence identity must not be empty.", nameof(occurrenceIdentity));
            }

            return new ScheduleOperation(eventType, occurrenceIdentity, time, priority, payload);
        }

        public static WorldOperation Defer(ScheduledEventId id, GameTime newTime) => new DeferOperation(id, newTime);

        public static WorldOperation Cancel(ScheduledEventId id) => new FinishOperation(id, null, ScheduledEventStatus.Cancelled, ScheduledEventOutcome.None, WorldRuleViolation.None, 0);

        /// <summary>
        /// Records the condition evaluation of a due gated event (ADR-599) for the ScheduleVersion it was made for. Put it
        /// in the same change as the resulting defer or finish.
        /// </summary>
        public static WorldOperation RecordEvaluation(ScheduledEventId id, long scheduleVersion, EventEvaluation evaluation) =>
            new EvaluationOperation(id, scheduleVersion, evaluation ?? throw new ArgumentNullException(nameof(evaluation)));

        /// <summary>
        /// Marks the event as having run at the change's time. Outcome Executed or EffectRejected → Completed;
        /// NoHandler or HandlerFault → Faulted. Used by the SimulationCoordinator in phase 4.
        /// </summary>
        public static WorldOperation Finish(
            ScheduledEventId id,
            long scheduleVersion,
            ScheduledEventOutcome outcome,
            long executionSequence,
            WorldRuleViolation effectViolation = WorldRuleViolation.None)
        {
            ScheduledEventStatus status;
            switch (outcome)
            {
                case ScheduledEventOutcome.Executed:
                case ScheduledEventOutcome.EffectRejected:
                    status = ScheduledEventStatus.Completed;
                    break;
                case ScheduledEventOutcome.NoHandler:
                case ScheduledEventOutcome.HandlerFault:
                case ScheduledEventOutcome.ConditionFault:
                    status = ScheduledEventStatus.Faulted;
                    break;
                case ScheduledEventOutcome.ConditionCancelled:
                    status = ScheduledEventStatus.Cancelled;
                    break;
                case ScheduledEventOutcome.WindowExpired:
                    status = ScheduledEventStatus.Expired;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "A finished event needs an outcome.");
            }

            return new FinishOperation(id, scheduleVersion, status, outcome, effectViolation, executionSequence);
        }

        private sealed class ScheduleOperation : WorldOperation
        {
            private readonly string _eventType;
            private readonly string _identity;
            private readonly GameTime _time;
            private readonly int _priority;
            private readonly IScheduledEventPayload _payload;

            public ScheduleOperation(string eventType, string identity, GameTime time, int priority, IScheduledEventPayload payload)
            {
                _eventType = eventType;
                _identity = identity;
                _time = time;
                _priority = priority;
                _payload = payload;
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var store = world.Schedule;
                if (_time <= context.Time)
                {
                    return WorldRuleViolation.ScheduleNotInFuture;
                }

                if (store.ContainsOccurrence(_eventType, _identity))
                {
                    return WorldRuleViolation.DuplicateOccurrence;
                }

                var previousNextId = store.NextIdValue;
                var previousNextSequence = store.NextEntrySequence;
                var created = new ScheduledEvent(store.TakeNextId(), _eventType, _identity, _payload, context.Time, _time, _time, _priority,
                    1, 0, ScheduledEventStatus.Scheduled, ScheduledEventOutcome.None, WorldRuleViolation.None, null, 0);
                store.Add(created);
                var entry = store.Push(created);
                context.RecordUndo(() =>
                {
                    store.RemoveEntry(entry);
                    store.Remove(created);
                    store.SetNextIdValue(previousNextId);
                    store.SetNextEntrySequence(previousNextSequence);
                });
                return WorldRuleViolation.None;
            }
        }

        private sealed class DeferOperation : WorldOperation
        {
            private readonly ScheduledEventId _id;
            private readonly GameTime _newTime;

            public DeferOperation(ScheduledEventId id, GameTime newTime)
            {
                _id = id;
                _newTime = newTime;
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var store = world.Schedule;
                if (!store.TryGet(_id, out var current))
                {
                    return WorldRuleViolation.UnknownEvent;
                }

                if (current.Status != ScheduledEventStatus.Scheduled)
                {
                    return WorldRuleViolation.EventNotScheduled;
                }

                if (_newTime <= context.Time)
                {
                    return WorldRuleViolation.ScheduleNotInFuture;
                }

                if (_newTime <= current.ScheduledTime)
                {
                    return WorldRuleViolation.DeferNotLater;
                }

                var previousNextSequence = store.NextEntrySequence;
                var deferred = current.Deferred(_newTime);
                store.Replace(deferred);
                var entry = store.Push(deferred);
                context.RecordUndo(() =>
                {
                    store.RemoveEntry(entry);
                    store.Replace(current);
                    store.SetNextEntrySequence(previousNextSequence);
                });
                return WorldRuleViolation.None;
            }
        }

        private sealed class EvaluationOperation : WorldOperation
        {
            private readonly ScheduledEventId _id;
            private readonly long _scheduleVersion;
            private readonly EventEvaluation _evaluation;

            public EvaluationOperation(ScheduledEventId id, long scheduleVersion, EventEvaluation evaluation)
            {
                _id = id;
                _scheduleVersion = scheduleVersion;
                _evaluation = evaluation;
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var store = world.Schedule;
                if (!store.TryGet(_id, out var current))
                {
                    return WorldRuleViolation.UnknownEvent;
                }

                if (current.Status != ScheduledEventStatus.Scheduled)
                {
                    return WorldRuleViolation.EventNotScheduled;
                }

                if (_scheduleVersion != current.ScheduleVersion)
                {
                    return WorldRuleViolation.EventVersionMismatch;
                }

                if (_evaluation.Time != context.Time || context.Time < current.ScheduledTime)
                {
                    return WorldRuleViolation.EventEvaluationMismatch;
                }

                store.Replace(current.WithEvaluation(_evaluation));
                context.RecordUndo(() => store.Replace(current));
                return WorldRuleViolation.None;
            }
        }

        private sealed class FinishOperation : WorldOperation
        {
            private readonly ScheduledEventId _id;
            private readonly long? _scheduleVersion;
            private readonly ScheduledEventStatus _status;
            private readonly ScheduledEventOutcome _outcome;
            private readonly WorldRuleViolation _effectViolation;
            private readonly long _executionSequence;

            public FinishOperation(
                ScheduledEventId id,
                long? scheduleVersion,
                ScheduledEventStatus status,
                ScheduledEventOutcome outcome,
                WorldRuleViolation effectViolation,
                long executionSequence)
            {
                _id = id;
                _scheduleVersion = scheduleVersion;
                _status = status;
                _outcome = outcome;
                _effectViolation = effectViolation;
                _executionSequence = executionSequence;
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var store = world.Schedule;
                if (!store.TryGet(_id, out var current))
                {
                    return WorldRuleViolation.UnknownEvent;
                }

                if (current.Status != ScheduledEventStatus.Scheduled)
                {
                    return WorldRuleViolation.EventNotScheduled;
                }

                if (_scheduleVersion.HasValue && _scheduleVersion.Value != current.ScheduleVersion)
                {
                    return WorldRuleViolation.EventVersionMismatch;
                }

                store.Replace(current.Finished(_status, _outcome, _effectViolation, context.Time, _executionSequence));
                context.RecordUndo(() => store.Replace(current));
                return WorldRuleViolation.None;
            }
        }
    }
}
