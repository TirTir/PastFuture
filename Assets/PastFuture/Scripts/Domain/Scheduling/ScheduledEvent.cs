using System;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Scheduling
{
    /// <summary>Lifecycle of a scheduled event (Handover 16-4 EventInstance.Status, ADR-580 subset).</summary>
    public enum ScheduledEventStatus
    {
        /// <summary>Waiting for its time. Deferring keeps this status with a new time and ScheduleVersion.</summary>
        Scheduled = 1,

        /// <summary>Terminal: it ran at its time (see <see cref="ScheduledEvent.Outcome"/>).</summary>
        Completed = 2,

        /// <summary>Terminal: cancelled before it ran.</summary>
        Cancelled = 3,

        /// <summary>Terminal: it could not run (no handler, handler error, condition error).</summary>
        Faulted = 4,

        /// <summary>Terminal: its preconditions were not met within its window (ADR-599).</summary>
        Expired = 5,
    }

    public enum ScheduledEventOutcome
    {
        None = 0,

        /// <summary>The effects and the completion were committed together.</summary>
        Executed = 1,

        /// <summary>It ran but the world refused its effects; only the completion was committed (16-4 a real failed attempt).</summary>
        EffectRejected = 2,

        /// <summary>No handler is registered for the event type.</summary>
        NoHandler = 3,

        /// <summary>The handler threw.</summary>
        HandlerFault = 4,

        /// <summary>A cancel condition was satisfied when it came due (status Cancelled, ADR-599).</summary>
        ConditionCancelled = 5,

        /// <summary>Its preconditions were still not met at the end of its window (status Expired, ADR-599).</summary>
        WindowExpired = 6,

        /// <summary>A condition could not be evaluated (Error result or the gate threw; status Faulted, ADR-599).</summary>
        ConditionFault = 7,
    }

    /// <summary>
    /// Event-specific data of a scheduled event. Immutable and compared by value; the Application handler of
    /// <see cref="ScheduledEvent.EventType"/> interprets it.
    /// </summary>
    public interface IScheduledEventPayload
    {
    }

    /// <summary>
    /// One scheduled event instance of the loop's world (Handover 16-4 EventInstance, ADR-580 subset). Kept: Id, the
    /// event type (stands for DefinitionId until content definitions exist), the occurrence identity, payload,
    /// Created/Original/Current scheduled time, priority, ScheduleVersion, number of deferrals, status, outcome, finish
    /// time, the ExecutionSequence it ran at and, for condition-gated events, the last evaluation (ADR-599). Not yet:
    /// DefinitionVersion, active actions, effect keys, causes, replacement. Immutable: a change replaces the instance in the <see cref="EventScheduleStore"/>.
    /// </summary>
    public sealed class ScheduledEvent
    {
        internal ScheduledEvent(
            ScheduledEventId id,
            string eventType,
            string occurrenceIdentity,
            IScheduledEventPayload payload,
            GameTime createdTime,
            GameTime originalTime,
            GameTime scheduledTime,
            int priority,
            long scheduleVersion,
            int deferrals,
            ScheduledEventStatus status,
            ScheduledEventOutcome outcome,
            WorldRuleViolation effectViolation,
            GameTime? finishedTime,
            long executionSequence,
            EventEvaluation lastEvaluation = null)
        {
            Id = id;
            EventType = eventType;
            OccurrenceIdentity = occurrenceIdentity;
            Payload = payload;
            CreatedTime = createdTime;
            OriginalTime = originalTime;
            ScheduledTime = scheduledTime;
            Priority = priority;
            ScheduleVersion = scheduleVersion;
            Deferrals = deferrals;
            Status = status;
            Outcome = outcome;
            EffectViolation = effectViolation;
            FinishedTime = finishedTime;
            ExecutionSequence = executionSequence;
            LastEvaluation = lastEvaluation;
        }

        public ScheduledEventId Id { get; }

        /// <summary>Handler key, e.g. "Test.Ring". Stands for the EventDefinition until content exists.</summary>
        public string EventType { get; }

        /// <summary>Which occurrence of the type this is; with the type it forms the occurrence key (16-4 EventOccurrenceKey).</summary>
        public string OccurrenceIdentity { get; }

        /// <summary>Event data, or null.</summary>
        public IScheduledEventPayload Payload { get; }

        public GameTime CreatedTime { get; }

        /// <summary>The first scheduled time, before any deferral.</summary>
        public GameTime OriginalTime { get; }

        /// <summary>The current scheduled time.</summary>
        public GameTime ScheduledTime { get; }

        /// <summary>Order among events at the same time: smaller runs first (16-3 DefinedPriority).</summary>
        public int Priority { get; }

        /// <summary>Starts at 1 and increases with each deferral; queue entries of older versions are stale (ADR-057 title).</summary>
        public long ScheduleVersion { get; }

        public int Deferrals { get; }

        public ScheduledEventStatus Status { get; }

        public ScheduledEventOutcome Outcome { get; }

        /// <summary>The rule that refused the effects when the outcome is EffectRejected, else None.</summary>
        public WorldRuleViolation EffectViolation { get; }

        /// <summary>When it ran, was cancelled or faulted; null while scheduled.</summary>
        public GameTime? FinishedTime { get; }

        /// <summary>The processing order it ran at (16-3 ExecutionSequence), 0 if it has not run.</summary>
        public long ExecutionSequence { get; }

        /// <summary>The last condition evaluation of a gated event, or null (ADR-599).</summary>
        public EventEvaluation LastEvaluation { get; }

        public bool IsTerminal => Status != ScheduledEventStatus.Scheduled;

        internal ScheduledEvent Deferred(GameTime newTime) =>
            new ScheduledEvent(Id, EventType, OccurrenceIdentity, Payload, CreatedTime, OriginalTime, newTime, Priority,
                checked(ScheduleVersion + 1), Deferrals + 1, Status, Outcome, EffectViolation, FinishedTime, ExecutionSequence, LastEvaluation);

        internal ScheduledEvent WithEvaluation(EventEvaluation evaluation) =>
            new ScheduledEvent(Id, EventType, OccurrenceIdentity, Payload, CreatedTime, OriginalTime, ScheduledTime, Priority,
                ScheduleVersion, Deferrals, Status, Outcome, EffectViolation, FinishedTime, ExecutionSequence, evaluation);

        internal ScheduledEvent Finished(
            ScheduledEventStatus status,
            ScheduledEventOutcome outcome,
            WorldRuleViolation effectViolation,
            GameTime finishedTime,
            long executionSequence)
        {
            if (status == ScheduledEventStatus.Scheduled)
            {
                throw new ArgumentException("A finished event needs a terminal status.", nameof(status));
            }

            return new ScheduledEvent(Id, EventType, OccurrenceIdentity, Payload, CreatedTime, OriginalTime, ScheduledTime, Priority,
                ScheduleVersion, Deferrals, status, outcome, effectViolation, finishedTime, executionSequence, LastEvaluation);
        }

        public override string ToString() =>
            $"{Id} {EventType}/{OccurrenceIdentity} @{ScheduledTime} v{ScheduleVersion} {Status}{(Outcome != ScheduledEventOutcome.None ? "(" + Outcome + ")" : string.Empty)}";
    }
}
