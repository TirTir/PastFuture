using System;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Physics
{
    /// <summary>
    /// Change-set operations on one-time physical effects (ADR-584): a request names a kind, a registered item lying in the
    /// world and an occurrence key that is unique in the loop; completion records the adapter's outcome once.
    /// </summary>
    public static class PhysicalEffectOperations
    {
        public static WorldOperation Request(PhysicalEffectKind kind, EntityId target, string occurrenceKey)
        {
            if (!Enum.IsDefined(typeof(PhysicalEffectKind), kind))
            {
                throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown physical effect kind.");
            }

            if (!target.IsValid)
            {
                throw new ArgumentException("Target must be a valid entity.", nameof(target));
            }

            if (string.IsNullOrEmpty(occurrenceKey))
            {
                throw new ArgumentException("An occurrence key is needed.", nameof(occurrenceKey));
            }

            return new RequestOperation(kind, target, occurrenceKey);
        }

        /// <summary>Records the adapter's outcome: Applied or TargetUnavailable.</summary>
        public static WorldOperation Complete(long requestId, PhysicalEffectStatus outcome)
        {
            if (outcome != PhysicalEffectStatus.Applied && outcome != PhysicalEffectStatus.TargetUnavailable)
            {
                throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "A completion is Applied or TargetUnavailable.");
            }

            return new CompleteOperation(requestId, outcome);
        }

        private sealed class RequestOperation : WorldOperation
        {
            private readonly PhysicalEffectKind _kind;
            private readonly EntityId _target;
            private readonly string _occurrenceKey;

            public RequestOperation(PhysicalEffectKind kind, EntityId target, string occurrenceKey)
            {
                _kind = kind;
                _target = target;
                _occurrenceKey = occurrenceKey;
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (!world.Items.TryGetPlacement(_target, out var placement))
                {
                    return WorldRuleViolation.UnknownItem;
                }

                if (placement.Kind != ItemPlacementKind.InWorld)
                {
                    return WorldRuleViolation.NotInWorld;
                }

                var store = world.PhysicalEffects;
                if (store.TryGetByOccurrence(_occurrenceKey, out _))
                {
                    return WorldRuleViolation.DuplicateOccurrence;
                }

                var previousNextId = store.NextRequestId;
                var request = new PhysicalEffectRequest(
                    previousNextId, _kind, _target, _occurrenceKey, context.Time, PhysicalEffectStatus.Requested, context.Time);
                store.Add(request);
                context.RecordUndo(() => store.Remove(request, previousNextId));
                context.Emit(WorldEventType.PhysicalEffectRequested, _target);
                return WorldRuleViolation.None;
            }
        }

        private sealed class CompleteOperation : WorldOperation
        {
            private readonly long _requestId;
            private readonly PhysicalEffectStatus _outcome;

            public CompleteOperation(long requestId, PhysicalEffectStatus outcome)
            {
                _requestId = requestId;
                _outcome = outcome;
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var store = world.PhysicalEffects;
                if (!store.TryGet(_requestId, out var request))
                {
                    return WorldRuleViolation.UnknownPhysicalEffect;
                }

                if (!request.IsPending)
                {
                    return WorldRuleViolation.PhysicalEffectNotPending;
                }

                store.Replace(request.Completed(_outcome, context.Time));
                context.RecordUndo(() => store.Replace(request));
                context.Emit(WorldEventType.PhysicalEffectCompleted, request.Target);
                return WorldRuleViolation.None;
            }
        }
    }
}
