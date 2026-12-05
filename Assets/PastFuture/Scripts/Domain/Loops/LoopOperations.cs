using System;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Health;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Loops
{
    /// <summary>
    /// Change-set operations of the loop's own state (Handover 16-15, ADR-585): setting the protagonist in the initial
    /// world and requesting a voluntary restart. A restart is the protagonist's own confirmed request; the confirmation
    /// dialog is presentation (16-15 "자발적 재시작은 확인/취소 가능, 확정 전 최신 상태 검증": the latest state is checked
    /// here when the request is processed). A loop ends once: a second request is refused.
    /// </summary>
    public static class LoopOperations
    {
        /// <summary>Initial world only: records the protagonist, who must be a registered actor.</summary>
        public static WorldOperation Initialize(EntityId protagonist) => new InitializeOperation(protagonist);

        /// <summary><paramref name="actor"/> confirms a voluntary restart with <paramref name="command"/>.</summary>
        public static WorldOperation RequestRestart(EntityId actor, CommandId command)
        {
            if (!command.IsValid)
            {
                throw new ArgumentException("A restart comes from a Command.", nameof(command));
            }

            return new RequestRestartOperation(actor, command);
        }

        /// <summary>The protagonist died: the loop ends with PlayerDeath (for <see cref="HealthOperations"/>).</summary>
        internal static void TerminateForDeath(RuntimeWorldState world, WorldOperationContext context, DeathRecord death)
        {
            var state = world.LoopState;
            var before = state.Termination;
            CauseRef? superseded = null;
            if (before != null)
            {
                if (before.Reason != LoopTerminationReason.VoluntaryRestart)
                {
                    return;
                }

                // The world stops at the termination, so a pending restart is always of the same instant: death wins.
                superseded = before.Cause;
            }

            state.SetTermination(new TerminationContext(LoopTerminationReason.PlayerDeath, context.Time, death.Cause, death, superseded));
            context.RecordUndo(() => state.SetTermination(before));
            context.Emit(WorldEventType.LoopTerminationRequested, death.Actor);
        }

        private sealed class InitializeOperation : WorldOperation
        {
            private readonly EntityId _protagonist;

            public InitializeOperation(EntityId protagonist) => _protagonist = protagonist;

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var state = world.LoopState;
                if (state.IsInitialized)
                {
                    return WorldRuleViolation.LoopStateAlreadyInitialized;
                }

                if (!_protagonist.IsValid || !world.Entities.TryGetKind(_protagonist, out var kind) || kind != EntityKind.Actor)
                {
                    return WorldRuleViolation.InvalidActor;
                }

                state.SetProtagonist(_protagonist);
                context.RecordUndo(() => state.SetProtagonist(EntityId.None));
                return WorldRuleViolation.None;
            }
        }

        private sealed class RequestRestartOperation : WorldOperation
        {
            private readonly EntityId _actor;
            private readonly CommandId _command;

            public RequestRestartOperation(EntityId actor, CommandId command)
            {
                _actor = actor;
                _command = command;
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var state = world.LoopState;
                if (!_actor.IsValid || state.Protagonist != _actor)
                {
                    return WorldRuleViolation.NotProtagonist;
                }

                if (state.IsTerminationRequested)
                {
                    return WorldRuleViolation.LoopAlreadyTerminating;
                }

                if (world.Health.IsDead(_actor))
                {
                    return WorldRuleViolation.ActorDead;
                }

                state.SetTermination(new TerminationContext(LoopTerminationReason.VoluntaryRestart, context.Time, CauseRef.FromCommand(_command)));
                context.RecordUndo(() => state.SetTermination(null));
                context.Emit(WorldEventType.LoopTerminationRequested, _actor);
                return WorldRuleViolation.None;
            }
        }
    }
}
