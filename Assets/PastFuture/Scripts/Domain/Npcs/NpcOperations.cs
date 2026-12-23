using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Npcs
{
    public static class NpcOperations
    {
        public static WorldOperation Initialize(NpcRoutineDefinition definition) => new InitializeOperation(definition);
        /// <summary>Starts the walk of <paramref name="step"/>; <paramref name="via"/> are the corners of its route (ADR-630), none for a straight walk.</summary>
        public static WorldOperation BeginStep(EntityId actor, int step, NpcRoutineStep definition, IReadOnlyList<PastFuture.Domain.Spatial.WorldPosition> via = null) => new BeginOperation(actor, step, definition, via);
        public static WorldOperation CompleteAction(EntityId actor, int step, NpcRoutineStatus status, GameDuration activityTime) => new CompleteOperation(actor, step, status, activityTime);

        private static void Replace(RuntimeWorldState world, WorldOperationContext context, NpcState before, NpcState after, WorldEventType type)
        {
            world.Npcs.Set(after);
            context.RecordUndo(() => world.Npcs.Set(before));
            context.Emit(type, after.Actor);
        }

        internal static void InterruptForDeath(RuntimeWorldState world, WorldOperationContext context, EntityId actor)
        {
            if (!world.Npcs.TryGet(actor, out var state) || state.Status == NpcRoutineStatus.Completed || state.Status == NpcRoutineStatus.Interrupted) return;
            var position = state.PositionAt(context.Time);
            Replace(world, context, state, new NpcState(actor, state.Routine, state.StepCount, state.StepIndex,
                NpcRoutineStatus.Interrupted, position, position, context.Time, context.Time), WorldEventType.NpcRoutineInterrupted);
        }

        internal static void InterruptForInjury(RuntimeWorldState world, WorldOperationContext context, EntityId actor, PastFuture.Domain.Spatial.WorldPosition position)
        {
            if (!world.Npcs.TryGet(actor,out var state) || state.Status==NpcRoutineStatus.Completed || state.Status==NpcRoutineStatus.Interrupted) return;
            Replace(world,context,state,new NpcState(actor,state.Routine,state.StepCount,state.StepIndex,
                NpcRoutineStatus.Interrupted,position,position,context.Time,context.Time),WorldEventType.NpcRoutineInterrupted);
        }

        private sealed class InitializeOperation : WorldOperation
        {
            private readonly NpcRoutineDefinition _definition;
            public InitializeOperation(NpcRoutineDefinition definition) => _definition = definition ?? throw new ArgumentNullException(nameof(definition));
            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (!world.Entities.TryGetKind(_definition.Actor, out var kind) || kind != EntityKind.Actor) return WorldRuleViolation.InvalidActor;
                if (world.Health.IsDead(_definition.Actor)) return WorldRuleViolation.ActorDead;
                if (world.Npcs.TryGet(_definition.Actor, out _)) return WorldRuleViolation.NpcAlreadyRegistered;
                var state = new NpcState(_definition.Actor, _definition.Id, _definition.Steps.Count, 0, NpcRoutineStatus.Waiting,
                    _definition.InitialPosition, _definition.InitialPosition, context.Time, context.Time);
                world.Npcs.Set(state);
                context.RecordUndo(() => world.Npcs.Remove(state.Actor));
                context.Emit(WorldEventType.NpcInitialized, state.Actor);
                if (_definition.Social != null) return NpcSocialOperations.Initialize(_definition.Actor,_definition.Social).Apply(world,context);
                return WorldRuleViolation.None;
            }
        }

        private sealed class BeginOperation : WorldOperation
        {
            private readonly EntityId _actor;
            private readonly int _step;
            private readonly NpcRoutineStep _definition;
            private readonly IReadOnlyList<PastFuture.Domain.Spatial.WorldPosition> _via;
            public BeginOperation(EntityId actor, int step, NpcRoutineStep definition, IReadOnlyList<PastFuture.Domain.Spatial.WorldPosition> via)
            { _actor = actor; _step = step; _definition = definition ?? throw new ArgumentNullException(nameof(definition)); _via = via; }
            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (!world.Npcs.TryGet(_actor, out var state)) return WorldRuleViolation.UnknownNpc;
                if (world.Health.IsDead(_actor)) return WorldRuleViolation.ActorDead;
                if (world.Health.IsIncapacitated(_actor)) return WorldRuleViolation.ActorIncapacitated;
                if (state.Status != NpcRoutineStatus.Waiting || state.StepIndex != _step) return WorldRuleViolation.NpcStateConflict;
                if (context.Time < _definition.NotBefore) return WorldRuleViolation.NpcActionNotDue;
                Replace(world, context, state, new NpcState(_actor, state.Routine, state.StepCount, _step, NpcRoutineStatus.Moving,
                    state.Origin, _definition.Destination, context.Time, context.Time + _definition.TravelTime, _via), WorldEventType.NpcTravelStarted);
                return WorldRuleViolation.None;
            }
        }

        private sealed class CompleteOperation : WorldOperation
        {
            private readonly EntityId _actor;
            private readonly int _step;
            private readonly NpcRoutineStatus _status;
            private readonly GameDuration _activityTime;
            public CompleteOperation(EntityId actor, int step, NpcRoutineStatus status, GameDuration activityTime)
            { _actor = actor; _step = step; _status = status; _activityTime = activityTime; }
            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (!world.Npcs.TryGet(_actor, out var state)) return WorldRuleViolation.UnknownNpc;
                if (world.Health.IsDead(_actor)) return WorldRuleViolation.ActorDead;
                if (world.Health.IsIncapacitated(_actor)) return WorldRuleViolation.ActorIncapacitated;
                if (!state.HasActiveAction || state.Status != _status || state.StepIndex != _step) return WorldRuleViolation.NpcStateConflict;
                if (context.Time < state.EndsAt) return WorldRuleViolation.NpcActionNotDue;
                NpcState next;
                if (state.Status == NpcRoutineStatus.Moving)
                {
                    if (_activityTime == GameDuration.Zero) return WorldRuleViolation.NpcStateConflict;
                    next = new NpcState(_actor, state.Routine, state.StepCount, _step, NpcRoutineStatus.Acting,
                        state.Destination, state.Destination, context.Time, context.Time + _activityTime);
                }
                else
                {
                    var nextStep = _step + 1;
                    next = new NpcState(_actor, state.Routine, state.StepCount, nextStep,
                        nextStep == state.StepCount ? NpcRoutineStatus.Completed : NpcRoutineStatus.Waiting,
                        state.Origin, state.Origin, context.Time, context.Time);
                }

                Replace(world, context, state, next, state.Status == NpcRoutineStatus.Moving ? WorldEventType.NpcArrived : WorldEventType.NpcActivityCompleted);
                if (state.Status == NpcRoutineStatus.Moving) ClaimOperations.ObserveArrival(world, context, next);
                return WorldRuleViolation.None;
            }
        }
    }
}
