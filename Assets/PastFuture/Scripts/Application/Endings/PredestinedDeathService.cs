using System;
using System.Collections.Generic;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Endings;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Health;
using PastFuture.Domain.Scheduling;

namespace PastFuture.Application.Endings
{
    /// <summary>
    /// EVT_010 and END_001 (ADR-649): when the car strikes the protagonist, it actually dies and the ending is recorded in the same
    /// change. The loop's definition gates the event by the real places of both. If it never happens, nothing is recorded: having
    /// avoided the accident solves nothing (GDD 10.4) and END_002 has no authored condition yet. Created by <c>LoopRuntime</c>, so a
    /// prediction sandbox runs the same rule; a loop without the event registers nothing.
    /// </summary>
    public sealed class PredestinedDeathService : IScheduledEventHandler
    {
        public const string EventType = FormalEndings.AccidentEvent;
        public const string CauseKey = FormalEndings.AccidentEvent;

        private readonly EntityId _protagonist;

        public PredestinedDeathService(SimulationCoordinator simulation, EntityId protagonist, IEnumerable<ScheduledEventDefinition> initialEvents)
        {
            if (simulation == null) throw new ArgumentNullException(nameof(simulation));
            _protagonist = protagonist;
            foreach (var definition in initialEvents ?? Array.Empty<ScheduledEventDefinition>())
            {
                if (definition?.EventType != EventType) continue;
                var struck = false;
                if (definition.Conditions != null)
                    foreach (var condition in definition.Conditions.Preconditions)
                        struck |= condition.Kind == EventConditionKind.ProtagonistStruck && definition.Conditions.ActorOf(condition.Role) == protagonist;
                if (!struck || Definition != null) throw new ArgumentException("EVT_010 happens once, and only to a protagonist the car strikes.", nameof(initialEvents));
                Definition = definition;
            }

            if (Definition != null) simulation.RegisterEventHandler(EventType, this);
        }

        /// <summary>The loop's EVT_010, or null.</summary>
        public ScheduledEventDefinition Definition { get; }

        public void Plan(ScheduledEventContext context)
        {
            var cause = CauseRef.FromScheduledEvent(context.Event.Id);
            // The record first: the death ends the loop in the same change.
            context.Change.Add(EndingOperations.Record(FormalEndings.PredestinedDeath, _protagonist, cause));
            context.Change.Add(HealthOperations.ConfirmDeath(_protagonist, CauseKey, cause));
        }
    }
}
