using System;
using System.Collections.Generic;
using PastFuture.Application.Events;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Endings;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Health;
using PastFuture.Domain.Scheduling;

namespace PastFuture.Application.Endings
{
    /// <summary>
    /// The M4 test accident and its test endings (ADR-607). Not GDD EVT_010: no vehicle, driver or 박진수 condition is
    /// defined; the formal event stays a reference row (ADR-599). The loop's definition gates it by real state
    /// (<see cref="EventConditionPolicy"/>): only when the protagonist is alive and within the accident point at its time
    /// does it run, and then the protagonist actually dies and <see cref="TestEndings.AccidentDeath"/> is recorded in the
    /// same change. If it expires or is cancelled while the protagonist lives, <see cref="TestEndings.SurvivedAccident"/>
    /// is recorded with that outcome, and the loop simply goes on (Handover 1절 "살아 있으면 Day 3 이후 계속").
    /// Created by <c>LoopRuntime</c> so a prediction sandbox runs the same rule; a loop without it registers nothing.
    /// </summary>
    public sealed class TestAccidentService : IScheduledEventHandler, IGatedEventFinishEffect
    {
        public const string EventType = "Test.Accident";
        public const string CauseKey = "Test.Accident";

        private readonly EntityId _protagonist;

        public TestAccidentService(SimulationCoordinator simulation, EntityId protagonist, IEnumerable<ScheduledEventDefinition> initialEvents)
        {
            if (simulation == null) throw new ArgumentNullException(nameof(simulation));
            _protagonist = protagonist;
            foreach (var definition in initialEvents ?? Array.Empty<ScheduledEventDefinition>())
            {
                if (definition?.EventType != EventType) continue;
                if (Definition != null) throw new ArgumentException("The test accident is defined twice.", nameof(initialEvents));
                var conditions = definition.Conditions;
                if (conditions == null || conditions.TestTraceOnlyEffect || conditions.Participants.Count != 1
                    || conditions.Participants[0].Actor != protagonist)
                    throw new ArgumentException("The test accident must be gated with the protagonist as its only participant.", nameof(initialEvents));
                Definition = definition;
            }

            if (Definition != null) simulation.RegisterEventHandler(EventType, this);
        }

        /// <summary>The loop's test accident, or null.</summary>
        public ScheduledEventDefinition Definition { get; }

        /// <summary>The finish effect to give the loop's conditional event gates; empty without an accident.</summary>
        public IReadOnlyDictionary<string, IGatedEventFinishEffect> FinishEffects =>
            Definition == null
                ? new Dictionary<string, IGatedEventFinishEffect>()
                : new Dictionary<string, IGatedEventFinishEffect> { { EventType, this } };

        public void Plan(ScheduledEventContext context)
        {
            var cause = CauseRef.FromScheduledEvent(context.Event.Id);
            // The record first: the death ends the loop in the same change.
            context.Change.Add(EndingOperations.Record(TestEndings.AccidentDeath, _protagonist, cause));
            context.Change.Add(HealthOperations.ConfirmDeath(_protagonist, CauseKey, cause));
        }

        public IEnumerable<Domain.World.WorldOperation> OnFinish(ScheduledEventGateContext context, EventEvaluationDecision decision)
        {
            if (context.World.Health.IsDead(_protagonist)) yield break;
            yield return EndingOperations.Record(TestEndings.SurvivedAccident, _protagonist, CauseRef.FromScheduledEvent(context.Event.Id));
        }
    }
}
