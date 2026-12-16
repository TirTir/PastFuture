using System;
using System.Collections.Generic;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Perception;
using PastFuture.Domain.Physics;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Abilities
{
    public static class AerokinesisOperations
    {
        public static WorldOperation Request(EntityId actor, WorldPosition feet, WorldPosition origin, WorldPosition direction,
            CommandId command, bool initial=false) => new RequestOperation(actor,feet,origin,direction,command,initial);
        public static WorldOperation Complete(long id, WindBurstStatus status, IEnumerable<WindTarget> targets) =>
            new CompleteOperation(id,status,new List<WindTarget>(targets ?? throw new ArgumentNullException(nameof(targets))).AsReadOnly());
        private sealed class RequestOperation : WorldOperation
        {
            private readonly EntityId _actor;
            private readonly WorldPosition _feet,_origin,_direction;
            private readonly CommandId _command;
            private readonly bool _initial;
            public RequestOperation(EntityId actor,WorldPosition feet,WorldPosition origin,WorldPosition direction,CommandId command,bool initial)
            { _actor=actor;_feet=feet;_origin=origin;_direction=direction;_command=command;_initial=initial; }
            internal override WorldRuleViolation Apply(RuntimeWorldState world,WorldOperationContext context)
            {
                if(_actor!=world.Abilities.Selector)return WorldRuleViolation.NotAbilityOwner;
                if(world.Abilities.Selected!=AerokinesisAbility.Id||(!_initial&&world.Abilities.Status!=AbilitySelectionStatus.Completed))return WorldRuleViolation.AbilityNotAvailable;
                if(world.Health.IsDead(_actor))return WorldRuleViolation.ActorDead;
                if(!AerokinesisAbility.IsDirection(_direction)||(_initial ? _command.IsValid||world.Wind.NextId!=1 : !_command.IsValid))return WorldRuleViolation.InvalidWind;
                var store=world.Wind;
                if(store.Pending!=null)return WorldRuleViolation.WindPending;
                var oldNext=store.NextId;var oldBursts=store.Bursts;var oldUses=world.Activations.Current;
                var activation=0L;
                if(!_initial)
                {
                    var use=new AbilityActivation(oldUses.NextId,AerokinesisAbility.Id,_actor,_actor,context.Time,_command,
                        AbilityActivationStatus.Active,context.Time,AbilityActivationEndReason.None,CommandId.None);
                    world.Activations.Set(oldUses.Started(use).Finished(use.Ended(context.Time,AbilityActivationEndReason.InstantUse,_command)));
                    context.RecordUndo(()=>world.Activations.Set(oldUses));activation=use.Id;
                    context.Emit(WorldEventType.AbilityActivationStarted,_actor,_actor);
                    context.Emit(WorldEventType.AbilityActivationEnded,_actor,_actor);
                }
                var burst=new WindBurst(oldNext,_actor,_feet,_origin,_direction,_initial,_command,activation,context.Time,
                    WindBurstStatus.Requested,context.Time,Array.Empty<WindTarget>());
                store.Add(burst);context.RecordUndo(()=>store.Set(oldNext,oldBursts));
                context.Emit(WorldEventType.WindRequested,_actor);return WorldRuleViolation.None;
            }
        }
        private sealed class CompleteOperation : WorldOperation
        {
            private readonly long _id;private readonly WindBurstStatus _status;private readonly IReadOnlyList<WindTarget> _targets;
            public CompleteOperation(long id,WindBurstStatus status,IReadOnlyList<WindTarget> targets) { _id=id;_status=status;_targets=targets; }
            internal override WorldRuleViolation Apply(RuntimeWorldState world,WorldOperationContext context)
            {
                var store=world.Wind;var burst=store.Pending;
                if(burst==null||burst.Id!=_id||_status==WindBurstStatus.Requested||!Enum.IsDefined(typeof(WindBurstStatus),_status))return WorldRuleViolation.InvalidWind;
                WindBurst completed;
                try { completed=burst.Completed(_status,context.Time,_targets); } catch(ArgumentException) {return WorldRuleViolation.InvalidWind;}
                foreach(var t in _targets)
                {
                    if(!world.Items.TryGetPlacement(t.Item,out var placement)||placement.Kind!=ItemPlacementKind.InWorld
                        ||!world.Items.TryGetMass(t.Item,out _)||t.Item==burst.Actor
                        ||(burst.IsInitial&&t.Item==world.Abilities.SelectedItem))return WorldRuleViolation.InvalidWind;
                }
                var before=store.Bursts;store.Complete(completed);context.RecordUndo(()=>store.Set(store.NextId,before));
                foreach(var t in _targets)
                {
                    ItemSpatialOperations.Wake(world,context,t.Item);
                    var falling=world.FallingHazards.TryGet(t.Item,out var hazard)
                        &&(hazard.Status==FallingHazardStatus.ReleaseRequested||hazard.Status==FallingHazardStatus.Falling);
                    PerceptionOperations.RecordStimulus(world,context,StimulusKind.AnomalousMotion,t.Item,burst.Actor,t.Position,
                        burst.ActorPosition,context.Time,falling);
                }
                context.Emit(WorldEventType.WindResolved,burst.Actor);return WorldRuleViolation.None;
            }
        }
    }
}
