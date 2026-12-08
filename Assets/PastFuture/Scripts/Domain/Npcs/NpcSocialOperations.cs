using System;
using PastFuture.Domain.Communication;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Npcs
{
    public sealed class NpcDecisionPlan : IEquatable<NpcDecisionPlan>
    {
        public NpcDecisionPlan(NpcSocialAction action,string id = "",long message = 0,long claim = 0)
        { Action=action;Id=id??throw new ArgumentNullException(nameof(id));Message=message;Claim=claim; }
        public NpcSocialAction Action { get; }
        public string Id { get; }
        public long Message { get; }
        public long Claim { get; }
        public bool Equals(NpcDecisionPlan other)=>other!=null&&Action==other.Action&&Id==other.Id&&Message==other.Message&&Claim==other.Claim;
        public override bool Equals(object obj)=>Equals(obj as NpcDecisionPlan);
        public override int GetHashCode()=>(int)Action^Id.GetHashCode()^Message.GetHashCode()^Claim.GetHashCode();
    }

    public static class NpcSocialOperations
    {
        public static WorldOperation Initialize(EntityId actor,NpcSocialProfile profile)=>new InitializeOperation(actor,profile);
        public static WorldOperation Act(EntityId actor,NpcSocialProfile profile,NpcDecisionPlan plan)=>new ActOperation(actor,profile,plan);
        public static WorldOperation RecordRoutine(EntityId actor,NpcSocialProfile profile)=>new RoutineOperation(actor,profile);

        private static void SetGoal(RuntimeWorldState world,WorldOperationContext context,NpcGoalState old,NpcGoalState next)
        {world.NpcSocial.Set(next);context.RecordUndo(()=>world.NpcSocial.Set(old));context.Emit(WorldEventType.NpcGoalChanged,next.Owner,next.Definition.Peer);}
        private static void NoteDecision(RuntimeWorldState world,WorldOperationContext context,NpcMindState old,NpcSocialProfile profile,NpcSocialAction action)
        {
            world.NpcSocial.Set(new NpcMindState(old.Owner,old.Profile,action,context.Time,context.Time+profile.Cooldown));
            context.RecordUndo(()=>world.NpcSocial.Set(old));context.Emit(WorldEventType.NpcDecisionCommitted,old.Owner);
        }
        private static long Remember(RuntimeWorldState world,WorldOperationContext context,EntityId actor,EntityId peer,NpcMemoryKind kind,long message,long claim,string goal="")
        {
            var memory=new NpcMemoryRecord(world.NpcSocial.NextMemoryId,actor,peer,kind,message,claim,goal,context.Time);
            world.NpcSocial.Add(memory);context.RecordUndo(()=>world.NpcSocial.RemoveMemory(memory.Id));context.Emit(WorldEventType.NpcMemoryRecorded,actor,peer);return memory.Id;
        }

        internal static void RecordRead(RuntimeWorldState world,WorldOperationContext context,EntityId actor,MessageRecord message,ClaimRecord claim)
        {
            if(!world.Npcs.TryGet(actor,out _))return; // This milestone adds NPC episodic memory; player knowledge already has its archive.
            NpcGoalState completed=null;
            foreach(var goal in world.NpcSocial.Goals)
                if(goal.Owner==actor&&goal.Status==NpcGoalStatus.RequestSent&&goal.RequestMessage==message.ReplyToMessageId
                    &&goal.Definition.Peer==message.Sender&&goal.Definition.Information==claim.Key&&context.Time<=goal.Definition.Deadline){completed=goal;break;}
            var id=Remember(world,context,actor,message.Sender,completed==null?NpcMemoryKind.MessageRead:NpcMemoryKind.InformationReceived,
                message.Id,claim.Id,completed?.Definition.Id??"");
            if(completed==null)return;
            SetGoal(world,context,completed,new NpcGoalState(actor,completed.Definition,NpcGoalStatus.Completed,completed.RequestMessage,message.Id,context.Time));
            var exists=world.NpcSocial.TryGetRelationship(actor,message.Sender,out var before);
            var initial=exists?before.InitialTrust:NpcSocialStore.DefaultTrust;
            var trust=exists?before.Trust:initial;
            world.NpcSocial.Set(new NpcRelationship(actor,message.Sender,initial,Math.Min(100,trust+completed.Definition.TrustReward),id));
            context.RecordUndo(()=>{if(exists)world.NpcSocial.Set(before);else world.NpcSocial.RemoveRelationship(actor,message.Sender);});
            context.Emit(WorldEventType.NpcRelationshipChanged,actor,message.Sender);
        }

        internal static void InterruptForDeath(RuntimeWorldState world,WorldOperationContext context,EntityId actor)
        {
            foreach(var goal in world.NpcSocial.Goals)
                if(goal.Owner==actor&&!goal.IsTerminal)
                    SetGoal(world,context,goal,new NpcGoalState(actor,goal.Definition,NpcGoalStatus.Abandoned,goal.RequestMessage,0,context.Time));
        }

        private sealed class InitializeOperation:WorldOperation
        {
            private readonly EntityId _actor;private readonly NpcSocialProfile _profile;
            public InitializeOperation(EntityId actor,NpcSocialProfile profile){_actor=actor;_profile=profile??throw new ArgumentNullException(nameof(profile));}
            internal override WorldRuleViolation Apply(RuntimeWorldState world,WorldOperationContext context)
            {
                if(!world.Npcs.TryGet(_actor,out _))return WorldRuleViolation.UnknownNpc;
                if(world.Health.IsDead(_actor))return WorldRuleViolation.ActorDead;
                if(world.Health.IsIncapacitated(_actor))return WorldRuleViolation.ActorIncapacitated;
                if(world.NpcSocial.TryGetMind(_actor,out _))return WorldRuleViolation.NpcStateConflict;
                world.NpcSocial.Set(new NpcMindState(_actor,_profile.Id,NpcSocialAction.None,context.Time,context.Time));
                context.RecordUndo(()=>world.NpcSocial.RemoveMind(_actor));
                foreach(var goal in _profile.Goals)
                {world.NpcSocial.Set(new NpcGoalState(_actor,goal,NpcGoalStatus.Pending,0,0,context.Time));context.RecordUndo(()=>world.NpcSocial.RemoveGoal(_actor,goal.Id));}
                foreach(var seed in _profile.InitialTrust)
                {world.NpcSocial.Set(new NpcRelationship(_actor,seed.Key,seed.Value,seed.Value,0));context.RecordUndo(()=>world.NpcSocial.RemoveRelationship(_actor,seed.Key));}
                return WorldRuleViolation.None;
            }
        }

        private sealed class RoutineOperation:WorldOperation
        {
            private readonly EntityId _actor;private readonly NpcSocialProfile _profile;
            public RoutineOperation(EntityId actor,NpcSocialProfile profile){_actor=actor;_profile=profile;}
            internal override WorldRuleViolation Apply(RuntimeWorldState world,WorldOperationContext context)
            {
                if(world.Health.IsDead(_actor))return WorldRuleViolation.ActorDead;
                if(world.Health.IsIncapacitated(_actor))return WorldRuleViolation.ActorIncapacitated;
                if(!world.NpcSocial.TryGetMind(_actor,out var mind)||mind.Profile!=_profile.Id||context.Time<mind.NextDecision)return WorldRuleViolation.NpcDecisionNotAvailable;
                NoteDecision(world,context,mind,_profile,NpcSocialAction.Routine);return WorldRuleViolation.None;
            }
        }

        private sealed class ActOperation:WorldOperation
        {
            private readonly EntityId _actor;private readonly NpcSocialProfile _profile;private readonly NpcDecisionPlan _plan;
            public ActOperation(EntityId actor,NpcSocialProfile profile,NpcDecisionPlan plan){_actor=actor;_profile=profile??throw new ArgumentNullException(nameof(profile));_plan=plan??throw new ArgumentNullException(nameof(plan));}
            internal override WorldRuleViolation Apply(RuntimeWorldState world,WorldOperationContext context)
            {
                if(world.Health.IsDead(_actor))return WorldRuleViolation.ActorDead;
                if(world.Health.IsIncapacitated(_actor))return WorldRuleViolation.ActorIncapacitated;
                if(!world.Npcs.TryGet(_actor,out var npc)||npc.HasActiveAction||npc.Status==NpcRoutineStatus.Interrupted
                    ||!world.NpcSocial.TryGetMind(_actor,out var mind)||mind.Profile!=_profile.Id||context.Time<mind.NextDecision)return WorldRuleViolation.NpcDecisionNotAvailable;
                WorldRuleViolation result;
                switch(_plan.Action)
                {
                    case NpcSocialAction.Read:
                        if(!world.Communication.TryGet(_plan.Message,out var unread)||unread.Recipient!=_actor||unread.Status!=MessageStatus.Delivered)return WorldRuleViolation.NpcDecisionNotAvailable;
                        result=CommunicationOperations.Read(_actor,_plan.Message).Apply(world,context);break;
                    case NpcSocialAction.Request:result=Request(world,context);break;
                    case NpcSocialAction.Share:result=Share(world,context);break;
                    case NpcSocialAction.Expire:
                        if(!world.NpcSocial.TryGetGoal(_actor,_plan.Id,out var expired)||expired.IsTerminal||context.Time<=expired.Definition.Deadline)return WorldRuleViolation.NpcDecisionNotAvailable;
                        SetGoal(world,context,expired,new NpcGoalState(_actor,expired.Definition,NpcGoalStatus.Failed,expired.RequestMessage,0,context.Time));result=WorldRuleViolation.None;break;
                    default:return WorldRuleViolation.NpcDecisionNotAvailable;
                }
                if(result==WorldRuleViolation.None)NoteDecision(world,context,mind,_profile,_plan.Action);
                return result;
            }
            private WorldRuleViolation Request(RuntimeWorldState world,WorldOperationContext context)
            {
                if(!world.NpcSocial.TryGetGoal(_actor,_plan.Id,out var goal)||goal.Status!=NpcGoalStatus.Pending||context.Time<goal.Definition.NotBefore||context.Time>goal.Definition.Deadline)
                    return WorldRuleViolation.NpcDecisionNotAvailable;
                if(world.Health.IsDead(goal.Definition.Peer))
                {SetGoal(world,context,goal,new NpcGoalState(_actor,goal.Definition,NpcGoalStatus.Failed,0,0,context.Time));return WorldRuleViolation.None;}
                var claim=world.KnowledgeSources.NextClaimId;
                var violation=ClaimOperations.Assert(_actor,goal.Definition.RequestKey,goal.Definition.Information.Value,KnowledgeTemporalScope.CurrentLoop,context.Time.Milliseconds).Apply(world,context);
                if(violation!=WorldRuleViolation.None)return violation;
                var message=world.Communication.NextId;
                violation=CommunicationOperations.Send(_actor,goal.Definition.Peer,claim,_profile.DeliveryDelay).Apply(world,context);
                if(violation!=WorldRuleViolation.None)return violation;
                SetGoal(world,context,goal,new NpcGoalState(_actor,goal.Definition,NpcGoalStatus.RequestSent,message,0,context.Time));return WorldRuleViolation.None;
            }
            private WorldRuleViolation Share(RuntimeWorldState world,WorldOperationContext context)
            {
                NpcDisclosureRule rule=null;foreach(var candidate in _profile.Disclosures)if(candidate.Id==_plan.Id){rule=candidate;break;}
                if(rule==null||world.NpcSocial.TryGetResponse(_actor,rule.Id,out _)||world.NpcSocial.ForObserver(_actor).TrustIn(rule.Peer)<rule.MinimumTrust
                    ||!world.Communication.TryGet(_plan.Message,out var request)||request.Status!=MessageStatus.Read||request.Recipient!=_actor||request.Sender!=rule.Peer
                    ||!world.KnowledgeSources.TryGetClaim(request.ReadClaimId,out var question)||question.Key!=rule.Request||question.Value!=rule.Information.Value
                    ||!world.Knowledge.KnowsClaim(_actor,_plan.Claim)||!world.KnowledgeSources.TryGetClaim(_plan.Claim,out var answer)||answer.Key!=rule.Information)
                    return WorldRuleViolation.NpcDecisionNotAvailable;
                var unavailable=world.Health.IsDead(rule.Peer);
                var response=unavailable?0:world.Communication.NextId;
                if(!unavailable)
                {var result=CommunicationOperations.Send(_actor,rule.Peer,answer.Id,_profile.DeliveryDelay,request.Id).Apply(world,context);if(result!=WorldRuleViolation.None)return result;}
                world.NpcSocial.Set(new NpcResponseRecord(_actor,rule.Id,request.Id,response,unavailable?NpcResponseOutcome.Unavailable:NpcResponseOutcome.Sent,context.Time));
                context.RecordUndo(()=>world.NpcSocial.RemoveResponse(_actor,rule.Id));
                Remember(world,context,_actor,rule.Peer,unavailable?NpcMemoryKind.ShareUnavailable:NpcMemoryKind.InformationShared,
                    unavailable?request.Id:response,unavailable?request.ReadClaimId:answer.Id);
                return WorldRuleViolation.None;
            }
        }
    }
}
