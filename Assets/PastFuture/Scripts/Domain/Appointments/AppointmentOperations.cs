using System;
using System.Collections.Generic;
using PastFuture.Domain.Causality;
using PastFuture.Domain.Communication;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Appointments
{
    public static class AppointmentOperations
    {
        public const string TraceRule="Appointment.Fixture";
        public static string Occurrence(string id,string stage)=>"appointment/"+id+"/"+stage;
        public static WorldOperation Initialize(AppointmentDefinition definition)=>new InitializeOperation(definition);
        public static WorldOperation Resolve(string id,bool held,long executionSequence)=>new ResolveOperation(id,held,executionSequence);
        public static WorldOperation Send(string id,long claimId,long executionSequence)=>new SendOperation(id,claimId,executionSequence);
        public static WorldOperation RecordRead(string id,long executionSequence)=>new ReadOperation(id,executionSequence);

        /// <summary>Actual interaction eligibility, used only by the owner rule, never to grant remote NPC knowledge.</summary>
        public static bool CanMeet(RuntimeWorldState world,AppointmentDefinition definition,GameTime time)
        {
            if(time<definition.OpensAt||time>definition.ClosesAt)return false;
            return Present(world,definition.Sender,definition,time)&&Present(world,definition.Recipient,definition,time);
        }
        private static bool Present(RuntimeWorldState world,EntityId actor,AppointmentDefinition definition,GameTime time)
        {
            if(world.Health.IsDead(actor)||world.Health.IsIncapacitated(actor)||!world.Npcs.TryGet(actor,out var state))return false;
            if(state.Status!=NpcRoutineStatus.Waiting&&state.Status!=NpcRoutineStatus.Acting&&state.Status!=NpcRoutineStatus.Completed)return false;
            return state.PositionAt(time).DistanceTo(definition.Location)<=definition.Radius;
        }
        private static void Replace(RuntimeWorldState world,WorldOperationContext context,AppointmentState before,AppointmentState after)
        {
            world.Appointments.Set(after);context.RecordUndo(()=>world.Appointments.Set(before));
            context.Emit(WorldEventType.AppointmentChanged,after.Definition.Sender,after.Definition.Recipient);
        }
        private static long[] Parent(RuntimeWorldState world,string id,string stage)
        {
            return world.Causality.TryGetByOccurrence(Occurrence(id,stage),out var node)?new[]{node.Id}:Array.Empty<long>();
        }
        private static long[] MedicalParents(RuntimeWorldState world,AppointmentDefinition definition)
        {
            var latest=new SortedDictionary<long,long>();
            foreach(var node in world.Causality.Nodes)
                if((node.Subject==definition.Sender||node.Subject==definition.Recipient)&&node.Rule=="Medical.Fixture")latest[node.Subject.Value]=node.Id;
            return new List<long>(latest.Values).ToArray();
        }
        private sealed class InitializeOperation:WorldOperation
        {
            private readonly AppointmentDefinition _definition;
            public InitializeOperation(AppointmentDefinition definition)=>_definition=definition??throw new ArgumentNullException(nameof(definition));
            internal override WorldRuleViolation Apply(RuntimeWorldState world,WorldOperationContext context)
            {
                if(world.Appointments.TryGet(_definition.Id,out _)||!world.Npcs.TryGet(_definition.Sender,out _)||!world.Npcs.TryGet(_definition.Recipient,out _))
                    return WorldRuleViolation.InvalidAppointment;
                var state=new AppointmentState(_definition,AppointmentStatus.Scheduled,null,null,null,null,0,0);
                world.Appointments.Set(state);context.RecordUndo(()=>world.Appointments.Remove(state.Id));
                context.Emit(WorldEventType.AppointmentChanged,_definition.Sender,_definition.Recipient);return WorldRuleViolation.None;
            }
        }
        private sealed class ResolveOperation:WorldOperation
        {
            private readonly string _id;private readonly bool _held;private readonly long _sequence;
            public ResolveOperation(string id,bool held,long sequence){_id=id;_held=held;_sequence=sequence;}
            internal override WorldRuleViolation Apply(RuntimeWorldState world,WorldOperationContext context)
            {
                if(!world.Appointments.TryGet(_id,out var before)||_sequence<=0)return WorldRuleViolation.InvalidAppointment;
                var desired=_held?AppointmentStatus.Held:AppointmentStatus.Missed;
                if(before.Status!=AppointmentStatus.Scheduled)return before.Status==desired?WorldRuleViolation.None:WorldRuleViolation.InvalidAppointment;
                var definition=before.Definition;
                var canMeet=CanMeet(world,definition,context.Time);
                if(_held?!canMeet:context.Time<definition.ClosesAt||canMeet)return WorldRuleViolation.InvalidAppointment;
                WorldPosition? sender=null,recipient=null;
                if(_held)
                {
                    world.Npcs.TryGet(definition.Sender,out var first);world.Npcs.TryGet(definition.Recipient,out var second);
                    sender=first.PositionAt(context.Time);recipient=second.PositionAt(context.Time);
                }
                var after=new AppointmentState(definition,desired,_held?(GameTime?)context.Time:null,context.Time,sender,recipient,0,0);
                Replace(world,context,before,after);
                return CausalTraceOperations.Record(Occurrence(_id,_held?"held":"missed"),TraceRule,_held?"AppointmentHeld":"AppointmentMissed",
                    definition.Sender,definition.Recipient,"appointment/"+_id,_sequence,MedicalParents(world,definition)).Apply(world,context);
            }
        }
        private sealed class SendOperation:WorldOperation
        {
            private readonly string _id;private readonly long _claim,_sequence;
            public SendOperation(string id,long claim,long sequence){_id=id;_claim=claim;_sequence=sequence;}
            internal override WorldRuleViolation Apply(RuntimeWorldState world,WorldOperationContext context)
            {
                if(!world.Appointments.TryGet(_id,out var before)||before.Status!=AppointmentStatus.Held||_sequence<=0)return WorldRuleViolation.InvalidAppointment;
                if(before.MessageId!=0)return WorldRuleViolation.None;
                var definition=before.Definition;
                if(!CanMeet(world,definition,context.Time)||!world.Knowledge.KnowsClaim(definition.Sender,_claim)
                    ||!world.KnowledgeSources.TryGetClaim(_claim,out var claim)||claim.Key!=definition.Information)return WorldRuleViolation.InvalidAppointment;
                var message=world.Communication.NextId;
                var violation=CommunicationOperations.Send(definition.Sender,definition.Recipient,_claim,definition.DeliveryDelay).Apply(world,context);
                if(violation!=WorldRuleViolation.None)return violation;
                Replace(world,context,before,new AppointmentState(definition,before.Status,before.HeldAt,before.ResolvedAt,
                    before.SenderPosition,before.RecipientPosition,message,0));
                return CausalTraceOperations.Record(Occurrence(_id,"sent"),TraceRule,"AppointmentSent",definition.Sender,definition.Recipient,
                    "message/"+message.ToString(System.Globalization.CultureInfo.InvariantCulture),_sequence,Parent(world,_id,"held")).Apply(world,context);
            }
        }
        private sealed class ReadOperation:WorldOperation
        {
            private readonly string _id;private readonly long _sequence;
            public ReadOperation(string id,long sequence){_id=id;_sequence=sequence;}
            internal override WorldRuleViolation Apply(RuntimeWorldState world,WorldOperationContext context)
            {
                if(!world.Appointments.TryGet(_id,out var before)||before.MessageId<=0||_sequence<=0)return WorldRuleViolation.InvalidAppointment;
                if(before.ReadClaimId!=0)return WorldRuleViolation.None;
                if(!world.Communication.TryGet(before.MessageId,out var message)||message.Status!=MessageStatus.Read)return WorldRuleViolation.InvalidAppointment;
                Replace(world,context,before,new AppointmentState(before.Definition,before.Status,before.HeldAt,before.ResolvedAt,
                    before.SenderPosition,before.RecipientPosition,before.MessageId,message.ReadClaimId));
                return CausalTraceOperations.Record(Occurrence(_id,"read"),TraceRule,"AppointmentRead",before.Definition.Recipient,before.Definition.Sender,
                    "message/"+message.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),_sequence,Parent(world,_id,"sent")).Apply(world,context);
            }
        }
    }
}
