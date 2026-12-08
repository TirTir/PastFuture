using System;
using System.Collections.Generic;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Application.Simulation
{
    /// <summary>
    /// Decides, when an instance of one event type comes due in phase 4, whether it runs, waits, is cancelled, expires or
    /// faults (Handover 16-4 "조건 평가", ADR-599). Called only by the SimulationCoordinator, before the event handler.
    /// Reads only: return a <see cref="EventGateDecision"/>; the coordinator commits the evaluation with the defer or
    /// finish (and the decision's extra operations, e.g. causal trace facts) as one change. Do not commit or submit.
    /// </summary>
    public interface IScheduledEventGate
    {
        EventGateDecision Evaluate(ScheduledEventGateContext context);
    }

    /// <summary>What a gate may read while one due event is evaluated (ADR-599).</summary>
    public sealed class ScheduledEventGateContext
    {
        internal ScheduledEventGateContext(RuntimeWorldState world, ScheduledEvent scheduledEvent, GameTime now, long executionSequence)
        {
            World = world;
            Event = scheduledEvent;
            Now = now;
            ExecutionSequence = executionSequence;
        }

        public RuntimeWorldState World { get; }

        public ScheduledEvent Event { get; }

        /// <summary>The processing time: the event's current scheduled time.</summary>
        public GameTime Now { get; }

        /// <summary>The ExecutionSequence of this evaluation, for causal trace facts.</summary>
        public long ExecutionSequence { get; }
    }

    /// <summary>The result of a gate (ADR-599). Immutable.</summary>
    public sealed class EventGateDecision
    {
        private readonly WorldOperation[] _operations;

        private EventGateDecision(EventEvaluation evaluation, GameTime? deferTo, IEnumerable<WorldOperation> operations)
        {
            Evaluation = evaluation ?? throw new ArgumentNullException(nameof(evaluation));
            DeferTo = deferTo;
            var list = new List<WorldOperation>(operations ?? Array.Empty<WorldOperation>());
            foreach (var operation in list) if (operation == null) throw new ArgumentException("Null operation.", nameof(operations));
            _operations = list.ToArray();
            if ((evaluation.Decision == EventEvaluationDecision.Waiting) != deferTo.HasValue)
                throw new ArgumentException("Only a waiting decision defers, and it needs a time.", nameof(deferTo));
        }

        public EventEvaluation Evaluation { get; }

        public GameTime? DeferTo { get; }

        /// <summary>Extra operations committed with a cancel, expiry or fault (e.g. causal trace facts). Not used to proceed.</summary>
        public IReadOnlyList<WorldOperation> Operations => _operations;

        public static EventGateDecision Proceed(EventEvaluation evaluation) => Make(evaluation, EventEvaluationDecision.Proceed, null, null);

        public static EventGateDecision Wait(EventEvaluation evaluation, GameTime deferTo) => Make(evaluation, EventEvaluationDecision.Waiting, deferTo, null);

        public static EventGateDecision Finish(EventEvaluation evaluation, IEnumerable<WorldOperation> operations = null)
        {
            if (evaluation == null) throw new ArgumentNullException(nameof(evaluation));
            if (evaluation.Decision != EventEvaluationDecision.Cancelled && evaluation.Decision != EventEvaluationDecision.Expired
                && evaluation.Decision != EventEvaluationDecision.Faulted)
                throw new ArgumentException("Finish needs a cancelled, expired or faulted evaluation.", nameof(evaluation));
            return new EventGateDecision(evaluation, null, operations);
        }

        private static EventGateDecision Make(EventEvaluation evaluation, EventEvaluationDecision expected, GameTime? deferTo, IEnumerable<WorldOperation> operations)
        {
            if (evaluation == null) throw new ArgumentNullException(nameof(evaluation));
            if (evaluation.Decision != expected) throw new ArgumentException($"Expected a {expected} evaluation.", nameof(evaluation));
            return new EventGateDecision(evaluation, deferTo, operations);
        }

        internal ScheduledEventOutcome FinishOutcome
        {
            get
            {
                switch (Evaluation.Decision)
                {
                    case EventEvaluationDecision.Cancelled: return ScheduledEventOutcome.ConditionCancelled;
                    case EventEvaluationDecision.Expired: return ScheduledEventOutcome.WindowExpired;
                    case EventEvaluationDecision.Faulted: return ScheduledEventOutcome.ConditionFault;
                    default: return ScheduledEventOutcome.None;
                }
            }
        }
    }
}
