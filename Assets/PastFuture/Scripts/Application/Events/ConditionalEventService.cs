using System;
using System.Collections.Generic;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Causality;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Application.Events
{
    /// <summary>
    /// Registers the condition gates of a loop's gated initial events (ADR-599) and, for test fixtures that ask for it,
    /// a handler whose only effect is the causal fact that the event was held. Formal events can also leave their participants the
    /// memory of it (<see cref="EventMemory"/>, ADR-647). Created by <c>LoopRuntime</c> so that the
    /// prediction sandbox runs the same rules (DevelopmentRules 7.15).
    /// <para>
    /// Evaluation order (Handover 16-4 subset): read every condition; any Error → Faulted; any satisfied cancel
    /// condition → Cancelled; all preconditions satisfied → runs; otherwise wait (retry interval, never past the
    /// window's end) until the window ends → Expired. Unavailable and Unsatisfied are never counted as satisfied.
    /// Cancel/expiry and held facts are recorded in the causal trace with the latest earlier fact of the participant
    /// that blocked the event as parent.
    /// </para>
    /// </summary>
    public sealed class ConditionalEventService
    {
        public const string TraceRule = "Event.Conditions";

        /// <param name="finishEffects">
        /// Optional effects of a cancel or expiry by event type (ADR-607), committed with that outcome in the same change.
        /// </param>
        public ConditionalEventService(SimulationCoordinator simulation, IEnumerable<ScheduledEventDefinition> definitions,
            IReadOnlyDictionary<string, IGatedEventFinishEffect> finishEffects = null)
        {
            if (simulation == null) throw new ArgumentNullException(nameof(simulation));
            foreach (var definition in definitions ?? Array.Empty<ScheduledEventDefinition>())
            {
                if (definition?.Conditions == null) continue;
                IGatedEventFinishEffect finish = null;
                finishEffects?.TryGetValue(definition.EventType, out finish);
                simulation.RegisterEventGate(definition.EventType, new Gate(definition.Conditions, finish));
                if (definition.Conditions.TestTraceOnlyEffect || definition.Conditions.Memory != null)
                    simulation.RegisterEventHandler(definition.EventType, new HeldHandler(definition.Conditions));
            }
        }

        /// <summary>The trace occurrence of one outcome of one event occurrence.</summary>
        public static string Occurrence(ScheduledEvent scheduledEvent, string stage) =>
            $"{TraceRule}/{scheduledEvent.EventType}/{scheduledEvent.OccurrenceIdentity}/{stage}";

        private static string SourceKey(ScheduledEvent scheduledEvent) => $"{scheduledEvent.EventType}/{scheduledEvent.OccurrenceIdentity}";

        /// <summary>The newest trace fact about <paramref name="actor"/> committed no later than now, or 0.</summary>
        private static long LatestFactOf(RuntimeWorldState world, EntityId actor, GameTime now, long sequence)
        {
            long latest = 0;
            foreach (var node in world.Causality.Nodes)
                if (node.Subject == actor && node.Time <= now && node.ExecutionSequence <= sequence) latest = node.Id;
            return latest;
        }

        private static long[] Parents(RuntimeWorldState world, IEnumerable<EntityId> actors, GameTime now, long sequence)
        {
            var parents = new SortedSet<long>();
            foreach (var actor in actors)
            {
                var id = LatestFactOf(world, actor, now, sequence);
                if (id > 0) parents.Add(id);
            }

            var array = new long[parents.Count];
            parents.CopyTo(array);
            return array;
        }

        private sealed class Gate : IScheduledEventGate
        {
            private readonly EventConditionPolicy _policy;
            private readonly IGatedEventFinishEffect _finish;

            public Gate(EventConditionPolicy policy, IGatedEventFinishEffect finish)
            {
                _policy = policy;
                _finish = finish;
            }

            private IEnumerable<WorldOperation> With(ScheduledEventGateContext context, EventEvaluationDecision decision, WorldOperation trace)
            {
                var operations = new List<WorldOperation> { trace };
                if (_finish != null) operations.AddRange(_finish.OnFinish(context, decision) ?? Array.Empty<WorldOperation>());
                return operations;
            }

            public EventGateDecision Evaluate(ScheduledEventGateContext context)
            {
                var world = context.World;
                var now = context.Now;
                var checks = new List<EventConditionCheck>();
                var cancels = new List<EventConditionCheck>();
                var preconditions = new List<EventConditionCheck>();
                foreach (var condition in _policy.CancelConditions)
                {
                    var check = condition.Evaluate(world, _policy.Participants, now);
                    checks.Add(check);
                    cancels.Add(check);
                }

                foreach (var condition in _policy.Preconditions)
                {
                    var check = condition.Evaluate(world, _policy.Participants, now);
                    checks.Add(check);
                    preconditions.Add(check);
                }

                foreach (var check in checks)
                    if (check.Result == EventConditionResult.Error)
                        return EventGateDecision.Finish(new EventEvaluation(now, EventEvaluationDecision.Faulted, checks));

                foreach (var check in cancels)
                {
                    if (check.Result != EventConditionResult.Satisfied) continue;
                    var evaluation = new EventEvaluation(now, EventEvaluationDecision.Cancelled, checks);
                    return EventGateDecision.Finish(evaluation,
                        With(context, EventEvaluationDecision.Cancelled, Trace(context, "cancelled", "EventCancelled", check.Actor)));
                }

                EventConditionCheck blocking = null;
                foreach (var check in preconditions)
                    if (check.Result != EventConditionResult.Satisfied) { blocking = check; break; }

                if (blocking == null)
                    return EventGateDecision.Proceed(new EventEvaluation(now, EventEvaluationDecision.Proceed, checks));

                var deadline = context.Event.OriginalTime + _policy.Window;
                if (now < deadline)
                {
                    var retry = now + _policy.RetryInterval;
                    return EventGateDecision.Wait(new EventEvaluation(now, EventEvaluationDecision.Waiting, checks), retry < deadline ? retry : deadline);
                }

                return EventGateDecision.Finish(new EventEvaluation(now, EventEvaluationDecision.Expired, checks),
                    With(context, EventEvaluationDecision.Expired, Trace(context, "expired", "EventExpired", blocking.Actor)));
            }

            private WorldOperation Trace(ScheduledEventGateContext context, string stage, string kind, EntityId actor)
            {
                var subject = actor.IsValid ? actor : _policy.Participants[0].Actor;
                return CausalTraceOperations.Record(Occurrence(context.Event, stage), TraceRule, kind, subject, EntityId.None,
                    SourceKey(context.Event), context.ExecutionSequence,
                    Parents(context.World, new[] { subject }, context.Now, context.ExecutionSequence));
            }
        }

        /// <summary>Records that the event was held, and its participants' memory of it when it has one (ADR-647).</summary>
        private sealed class HeldHandler : IScheduledEventHandler
        {
            private readonly EventConditionPolicy _policy;

            public HeldHandler(EventConditionPolicy policy) => _policy = policy;

            public void Plan(ScheduledEventContext context)
            {
                var participants = _policy.Participants;
                var related = participants.Count > 1 ? participants[1].Actor : EntityId.None;

                // Parents: the latest facts of the participants that kept the event waiting at its previous evaluation.
                var waitedFor = new List<EntityId>();
                var previous = context.Event.LastEvaluation;
                if (previous != null && previous.Decision == EventEvaluationDecision.Waiting)
                    foreach (var check in previous.Checks)
                        if (check.Result != EventConditionResult.Satisfied && check.Actor.IsValid && !waitedFor.Contains(check.Actor))
                            waitedFor.Add(check.Actor);

                context.Change.Add(CausalTraceOperations.Record(Occurrence(context.Event, "held"), TraceRule, "EventHeld",
                    participants[0].Actor, related, SourceKey(context.Event), context.ExecutionSequence,
                    Parents(context.World, waitedFor, context.Now, context.ExecutionSequence)));
                if (_policy.Memory == null) return;
                var actors = new List<EntityId>();
                foreach (var participant in participants) actors.Add(participant.Actor);
                context.Change.Add(ClaimOperations.RememberEvent(actors, _policy.Memory.Key, _policy.Memory.Value, Occurrence(context.Event, "held")));
            }
        }
    }

    /// <summary>
    /// What a cancel or expiry of one gated event type also changes (ADR-607), e.g. the test ending of having lived
    /// through the test accident. Read-only: returns operations committed with the outcome as one change.
    /// </summary>
    public interface IGatedEventFinishEffect
    {
        IEnumerable<WorldOperation> OnFinish(ScheduledEventGateContext context, EventEvaluationDecision decision);
    }
}
