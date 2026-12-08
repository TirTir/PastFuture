using System;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Health;
using PastFuture.Domain.Items;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Perception;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Physics
{
    public static class FallingHazardOperations
    {
        public static WorldOperation Initialize(FallingHazardDefinition definition) => new InitializeOperation(definition);
        public static WorldOperation Release(EntityId item,long scheduledEvent) => new ReleaseOperation(item,scheduledEvent);
        public static WorldOperation Observe(EntityId item,long sequence,GameTime observedAt,HazardBodyState body,bool settled,
            EntityId contactActor,float impactSpeed,long releaseEvent,bool released=true) => new ObserveOperation(item,sequence,observedAt,body,settled,contactActor,impactSpeed,releaseEvent,released);

        private static void Replace(RuntimeWorldState world,WorldOperationContext context,FallingHazardState before,FallingHazardState after)
        {
            world.FallingHazards.Set(after);
            context.RecordUndo(()=>world.FallingHazards.Set(before));
            context.Emit(WorldEventType.HazardChanged,after.Item);
        }
        private sealed class InitializeOperation : WorldOperation
        {
            private readonly FallingHazardDefinition _definition;
            public InitializeOperation(FallingHazardDefinition definition) => _definition=definition??throw new ArgumentNullException(nameof(definition));
            internal override WorldRuleViolation Apply(RuntimeWorldState world,WorldOperationContext context)
            {
                if(world.FallingHazards.TryGet(_definition.Item,out _))return WorldRuleViolation.DuplicateOccurrence;
                if(!world.Items.TryGetMass(_definition.Item,out var mass)||!mass.Equals(_definition.Mass))return WorldRuleViolation.ItemMassConflict;
                var state=new FallingHazardState(_definition,FallingHazardStatus.Armed,_definition.InitialBody,0,context.Time,0);
                world.FallingHazards.Set(state);
                context.RecordUndo(()=>world.FallingHazards.Remove(state.Item));
                context.Emit(WorldEventType.HazardChanged,state.Item);
                return WorldRuleViolation.None;
            }
        }
        private sealed class ReleaseOperation : WorldOperation
        {
            private readonly EntityId _item;
            private readonly long _event;
            public ReleaseOperation(EntityId item,long scheduledEvent) { _item=item; _event=scheduledEvent; }
            internal override WorldRuleViolation Apply(RuntimeWorldState world,WorldOperationContext context)
            {
                if(!world.FallingHazards.TryGet(_item,out var state)||state.Status!=FallingHazardStatus.Armed
                    ||!world.Schedule.TryGet(new ScheduledEventId(_event),out var scheduled)
                    ||scheduled.EventType!=FallingHazardDefinition.EventType||scheduled.OccurrenceIdentity!=state.Definition.Occurrence
                    ||context.Time!=state.Definition.ReleaseAt)return WorldRuleViolation.InvalidHazardObservation;
                var available=world.Items.TryGetPlacement(_item,out var placement)&&placement.Kind==ItemPlacementKind.InWorld;
                Replace(world,context,state,new FallingHazardState(state.Definition,available?FallingHazardStatus.ReleaseRequested:FallingHazardStatus.Unavailable,
                    state.Body,state.Sequence,state.ObservedAt,_event));
                return WorldRuleViolation.None;
            }
        }
        private sealed class ObserveOperation : WorldOperation
        {
            private readonly EntityId _item,_actor;
            private readonly long _sequence,_releaseEvent;
            private readonly GameTime _observedAt;
            private readonly HazardBodyState _body;
            private readonly bool _settled,_released;
            private readonly float _speed;
            public ObserveOperation(EntityId item,long sequence,GameTime observedAt,HazardBodyState body,bool settled,EntityId actor,float speed,long releaseEvent,bool released)
            { _item=item; _sequence=sequence; _observedAt=observedAt; _body=body??throw new ArgumentNullException(nameof(body));
                _settled=settled; _released=released; _actor=actor; _speed=speed; _releaseEvent=releaseEvent; }
            internal override WorldRuleViolation Apply(RuntimeWorldState world,WorldOperationContext context)
            {
                if(!world.FallingHazards.TryGet(_item,out var state)||_sequence<=state.Sequence||_observedAt<state.ObservedAt
                    ||_observedAt>context.Time||_releaseEvent!=state.ReleaseEvent||float.IsNaN(_speed)||float.IsInfinity(_speed)||_speed<0
                    ||!world.Items.TryGetPlacement(_item,out var placement)||placement.Kind!=ItemPlacementKind.InWorld)
                    return WorldRuleViolation.InvalidHazardObservation;
                if(_settled&&(_body.Velocity.DistanceTo(new PastFuture.Domain.Spatial.WorldPosition(0,0,0))>0.05f
                    ||_body.AngularVelocity.DistanceTo(new PastFuture.Domain.Spatial.WorldPosition(0,0,0))>0.1f
                    ||world.Activations.TryGetActiveOnTarget(_item,out _)))return WorldRuleViolation.InvalidHazardObservation;
                var active=(state.Status==FallingHazardStatus.ReleaseRequested&&_released)||state.Status==FallingHazardStatus.Falling||state.Status==FallingHazardStatus.Settled;
                if(active&&_observedAt<state.Definition.ReleaseAt)return WorldRuleViolation.InvalidHazardObservation;
                var status=state.Status;
                if(active) status=_settled?FallingHazardStatus.Settled:FallingHazardStatus.Falling;
                Replace(world,context,state,new FallingHazardState(state.Definition,status,_body,_sequence,_observedAt,state.ReleaseEvent));
                // The first flight checkpoint after the release is the visible fall (ADR-600).
                if(active&&state.Status==FallingHazardStatus.ReleaseRequested)
                    PerceptionOperations.RecordStimulus(world,context,StimulusKind.HazardFalling,_item,EntityId.None,_body.Position,null,_observedAt,false);
                if(!_actor.IsValid||!active||_speed<state.Definition.MinimumImpactSpeed||world.Health.IsDead(_actor)
                    ||!world.Npcs.TryGet(_actor,out var npc)||world.Health.TryGetInjury(_actor,_item,out _))return WorldRuleViolation.None;
                if(_observedAt<npc.StartedAt)return WorldRuleViolation.InvalidHazardObservation;
                var position=npc.PositionAt(_observedAt);
                var injury=new InjuryRecord(_actor,_item,_sequence,_releaseEvent,_observedAt,context.Time,_speed,position);
                world.Health.AddInjury(injury);
                context.RecordUndo(()=>world.Health.RemoveInjury(injury));
                context.Emit(WorldEventType.ActorInjured,_actor,_item);
                NpcOperations.InterruptForInjury(world,context,_actor,position);
                var profile=world.Perception.Profile;
                if(profile!=null)PerceptionOperations.RecordStimulus(world,context,StimulusKind.ActorInjured,_item,_actor,profile.Body(position),null,_observedAt,false);
                return WorldRuleViolation.None;
            }
        }
    }
}
