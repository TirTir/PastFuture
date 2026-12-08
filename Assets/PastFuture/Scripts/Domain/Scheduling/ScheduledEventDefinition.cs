using System;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Scheduling
{
    /// <summary>
    /// One row of an event definition table (Handover 16-4 EventDefinition, GDD 10.3; ADR-581 subset): which event type
    /// the initial world schedules, at what time, priority and occurrence identity, with which payload. The event type
    /// stands for the DefinitionId and is the handler key (ADR-580). An optional <see cref="EventConditionPolicy"/> binds
    /// participants and gates the event by real world state when it comes due (ADR-599). Triggers other than the time
    /// and effect definitions are not part of the table yet. Immutable.
    /// <para>
    /// GDD EVT_001~010 are not loaded into any table yet (ADR-581): EVT_001 (wake-up and selection) is the loop's
    /// lifecycle, and EVT_002~010 have no authored location, conditions or effects yet. Recording them as completed with
    /// no effect would write events that did not happen; their source rows are kept apart, unscheduled (ADR-599,
    /// <c>MainScenarioEvents</c>).
    /// </para>
    /// </summary>
    public sealed class ScheduledEventDefinition
    {
        /// <summary>The occurrence identity of an event the initial world schedules once.</summary>
        public const string InitialOccurrence = "initial";

        public ScheduledEventDefinition(
            string eventType,
            GameTime time,
            int priority = 0,
            IScheduledEventPayload payload = null,
            string occurrenceIdentity = InitialOccurrence,
            EventConditionPolicy conditions = null)
        {
            if (string.IsNullOrEmpty(eventType))
            {
                throw new ArgumentException("Event type must not be empty.", nameof(eventType));
            }

            if (string.IsNullOrEmpty(occurrenceIdentity))
            {
                throw new ArgumentException("Occurrence identity must not be empty.", nameof(occurrenceIdentity));
            }

            EventType = eventType;
            Time = time;
            Priority = priority;
            Payload = payload;
            OccurrenceIdentity = occurrenceIdentity;
            Conditions = conditions;
        }

        public string EventType { get; }

        public string OccurrenceIdentity { get; }

        public GameTime Time { get; }

        public int Priority { get; }

        public IScheduledEventPayload Payload { get; }

        /// <summary>Participants and conditions that gate the event when it comes due, or null for an ungated event (ADR-599).</summary>
        public EventConditionPolicy Conditions { get; }

        public override string ToString() => $"{EventType}/{OccurrenceIdentity} @{Time} p{Priority}";
    }
}
