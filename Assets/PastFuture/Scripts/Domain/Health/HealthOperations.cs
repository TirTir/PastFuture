using System;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Health
{
    /// <summary>
    /// Change-set operations of health (ADR-585). A confirmed death is final for the loop: it is never undone except by
    /// the commit that failed, and a dead actor cannot die again. The protagonist's death requests the loop's termination
    /// in the same operation (16-15 "Health의 확정 사망→필수 피해/인과→종료 요청"); if a voluntary restart was already
    /// requested at that instant, the actual death takes precedence (16-15 후보, 2026-12-05 user decision).
    /// </summary>
    public static class HealthOperations
    {
        /// <summary>Confirms the death of <paramref name="actor"/> from <paramref name="cause"/>.</summary>
        public static WorldOperation ConfirmDeath(EntityId actor, string causeKey, CauseRef cause)
        {
            if (string.IsNullOrEmpty(causeKey))
            {
                throw new ArgumentException("A death needs a cause key.", nameof(causeKey));
            }

            return new ConfirmDeathOperation(actor, causeKey, cause);
        }

        private sealed class ConfirmDeathOperation : WorldOperation
        {
            private readonly EntityId _actor;
            private readonly string _causeKey;
            private readonly CauseRef _cause;

            public ConfirmDeathOperation(EntityId actor, string causeKey, CauseRef cause)
            {
                _actor = actor;
                _causeKey = causeKey;
                _cause = cause;
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (!_actor.IsValid || !world.Entities.TryGetKind(_actor, out var kind) || kind != EntityKind.Actor)
                {
                    return WorldRuleViolation.InvalidActor;
                }

                var health = world.Health;
                if (health.IsDead(_actor))
                {
                    return WorldRuleViolation.ActorAlreadyDead;
                }

                var death = new DeathRecord(_actor, context.Time, _causeKey, _cause);
                health.Add(death);
                context.RecordUndo(() => health.Remove(_actor));
                context.Emit(WorldEventType.ActorDied, _actor);

                if (world.LoopState.Protagonist == _actor)
                {
                    LoopOperations.TerminateForDeath(world, context, death);
                }

                return WorldRuleViolation.None;
            }
        }
    }
}
