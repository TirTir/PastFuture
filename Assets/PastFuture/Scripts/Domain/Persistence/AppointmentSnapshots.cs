using System;
using System.Collections.Generic;
using PastFuture.Domain.Appointments;
using PastFuture.Domain.Causality;
using PastFuture.Domain.Communication;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Persistence
{
    public sealed class AppointmentData
    {
        public string Id { get; set; }
        public long Sender { get; set; }
        public long Recipient { get; set; }
        public PositionData Location { get; set; }
        public long OpensAt { get; set; }
        public long ClosesAt { get; set; }
        public float Radius { get; set; }
        public string Information { get; set; }
        public long DeliveryDelay { get; set; }
        public int Status { get; set; }
        public long? HeldAt { get; set; }
        public long? ResolvedAt { get; set; }
        public PositionData SenderPosition { get; set; }
        public PositionData RecipientPosition { get; set; }
        public long MessageId { get; set; }
        public long ReadClaimId { get; set; }
    }

    internal static class AppointmentSnapshots
    {
        private static PositionData Position(WorldPosition p)=>new PositionData{X=p.X,Y=p.Y,Z=p.Z};
        private static WorldPosition Position(PositionData p)
        {WorldSnapshot.Require(p,"appointment position");return new WorldPosition(p.X,p.Y,p.Z);}
        internal static AppointmentData[] Capture(AppointmentStore store)
        {
            var result=new List<AppointmentData>();
            foreach(var state in store.GetAll())
            {
                var d=state.Definition;
                result.Add(new AppointmentData{Id=d.Id,Sender=d.Sender.Value,Recipient=d.Recipient.Value,Location=Position(d.Location),
                    OpensAt=d.OpensAt.Milliseconds,ClosesAt=d.ClosesAt.Milliseconds,Radius=d.Radius,Information=d.Information.Value,DeliveryDelay=d.DeliveryDelay.Milliseconds,
                    Status=(int)state.Status,HeldAt=state.HeldAt?.Milliseconds,ResolvedAt=state.ResolvedAt?.Milliseconds,
                    SenderPosition=state.SenderPosition.HasValue?Position(state.SenderPosition.Value):null,
                    RecipientPosition=state.RecipientPosition.HasValue?Position(state.RecipientPosition.Value):null,
                    MessageId=state.MessageId,ReadClaimId=state.ReadClaimId});
            }
            return result.ToArray();
        }
        internal static void Restore(AppointmentStore store,AppointmentData[] data)
        {
            foreach(var d in WorldSnapshot.Require(data,"appointments"))
            {
                WorldSnapshot.Require(d,"appointment");
                if(string.IsNullOrEmpty(d.Id)||store.TryGet(d.Id,out _))throw new SnapshotException("Duplicate or empty appointment id.");
                var definition=new AppointmentDefinition(d.Id,new EntityId(d.Sender),new EntityId(d.Recipient),Position(d.Location),new GameTime(d.OpensAt),new GameTime(d.ClosesAt),
                    d.Radius,new KnowledgeKey(d.Information),new GameDuration(d.DeliveryDelay));
                store.Set(new AppointmentState(definition,WorldSnapshot.Enum<AppointmentStatus>(d.Status),d.HeldAt.HasValue?(GameTime?)new GameTime(d.HeldAt.Value):null,
                    d.ResolvedAt.HasValue?(GameTime?)new GameTime(d.ResolvedAt.Value):null,d.SenderPosition==null?(WorldPosition?)null:Position(d.SenderPosition),
                    d.RecipientPosition==null?(WorldPosition?)null:Position(d.RecipientPosition),d.MessageId,d.ReadClaimId));
            }
        }
        private static bool Trace(RuntimeWorldState world,AppointmentState state,string stage,string kind,EntityId subject,EntityId related,string source,
            GameTime earliest,GameTime? exact,List<string> errors,HashSet<string> expected,out CausalTraceNode node)
        {
            var occurrence=AppointmentOperations.Occurrence(state.Id,stage);expected.Add(occurrence);
            if(!world.Causality.TryGetByOccurrence(occurrence,out node)||node.Rule!=AppointmentOperations.TraceRule||node.Kind!=kind
                ||node.Subject!=subject||node.Related!=related||node.SourceKey!=source||node.Time<earliest||(exact.HasValue&&node.Time!=exact.Value))
            {errors.Add("Invalid appointment causal source: "+occurrence);return false;}
            return true;
        }
        internal static void Validate(RuntimeWorldState world,List<string> errors)
        {
            var expectedTraces=new HashSet<string>(StringComparer.Ordinal);
            var usedMessages=new HashSet<long>();
            foreach(var state in world.Appointments.GetAll())
            {
                var d=state.Definition;
                if(!world.Npcs.TryGet(d.Sender,out _)||!world.Npcs.TryGet(d.Recipient,out _))errors.Add("Appointment names an unknown NPC.");
                if(state.ResolvedAt.HasValue&&state.ResolvedAt.Value>world.LastCommitTime)errors.Add("Appointment result is in the future.");
                if(state.Status==AppointmentStatus.Scheduled)continue;
                var held=state.Status==AppointmentStatus.Held;
                if(held)
                {
                    if(state.HeldAt.Value<d.OpensAt||state.HeldAt.Value>d.ClosesAt||state.ResolvedAt!=state.HeldAt
                        ||state.SenderPosition.Value.DistanceTo(d.Location)>d.Radius||state.RecipientPosition.Value.DistanceTo(d.Location)>d.Radius)
                        errors.Add("Appointment encounter was outside its window or place.");
                    if((world.Health.TryGetDeath(d.Sender,out var firstDeath)&&firstDeath.Time<state.HeldAt.Value)
                        ||(world.Health.TryGetDeath(d.Recipient,out var secondDeath)&&secondDeath.Time<state.HeldAt.Value))errors.Add("Appointment encounter followed a participant death.");
                }
                else if(state.ResolvedAt.Value<d.ClosesAt)errors.Add("Appointment was missed before its deadline.");
                if(Trace(world,state,held?"held":"missed",held?"AppointmentHeld":"AppointmentMissed",d.Sender,d.Recipient,"appointment/"+d.Id,
                    state.ResolvedAt.Value,state.ResolvedAt,errors,expectedTraces,out var resultNode))
                    foreach(var parent in resultNode.ParentIds)
                        if(!world.Causality.TryGet(parent,out var cause)||cause.Rule!="Medical.Fixture"||!d.HasParticipant(cause.Subject))
                            errors.Add("Appointment result has an unrelated treatment cause.");
                if(state.MessageId<=0)continue;
                if(!usedMessages.Add(state.MessageId)||!world.Communication.TryGet(state.MessageId,out var message)
                    ||message.Sender!=d.Sender||message.Recipient!=d.Recipient||message.SentAt<state.HeldAt.Value||message.SentAt>d.ClosesAt
                    ||message.DueAt-message.SentAt!=d.DeliveryDelay||!world.KnowledgeSources.TryGetClaim(message.ClaimId,out var claim)||claim.Key!=d.Information)
                {errors.Add("Invalid appointment transfer source.");continue;}
                var owned=false;
                foreach(var knowledge in world.Knowledge.GetKnowledgeOf(d.Sender))
                    if(knowledge.ClaimId==message.ClaimId&&knowledge.AcquiredTime<=message.SentAt)owned=true;
                if(!owned)errors.Add("Appointment sender did not own this claim when it was sent.");
                if(Trace(world,state,"sent","AppointmentSent",d.Sender,d.Recipient,"message/"+message.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    message.SentAt,message.SentAt,errors,expectedTraces,out var sentNode))
                {
                    if(resultNode==null||sentNode.ParentIds.Count!=1||sentNode.ParentIds[0]!=resultNode.Id)errors.Add("Appointment send has no encounter cause.");
                }
                if(state.ReadClaimId<=0)continue;
                if(message.Status!=MessageStatus.Read||message.ReadClaimId!=state.ReadClaimId||!world.Knowledge.KnowsClaim(d.Recipient,state.ReadClaimId))
                {errors.Add("Appointment receipt does not match actual reading.");continue;}
                if(Trace(world,state,"read","AppointmentRead",d.Recipient,d.Sender,"message/"+message.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    message.ReadAt.Value,null,errors,expectedTraces,out var readNode))
                {
                    if(sentNode==null||readNode.ParentIds.Count!=1||readNode.ParentIds[0]!=sentNode.Id)errors.Add("Appointment reading has no transmission cause.");
                }
            }
            foreach(var node in world.Causality.Nodes)
                if(node.Rule==AppointmentOperations.TraceRule&&!expectedTraces.Contains(node.Occurrence))errors.Add("Orphan appointment causal result.");
        }
    }
}
