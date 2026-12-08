using System;
using System.Collections.Generic;
using PastFuture.Domain.Communication;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Persistence
{
    internal static class NpcSocialSnapshots
    {
        internal static NpcSocialData Capture(NpcSocialStore store)
        {
            var minds=new List<NpcMindData>();var goals=new List<NpcGoalData>();var memories=new List<NpcMemoryData>();
            var relations=new List<NpcRelationshipData>();var responses=new List<NpcResponseData>();
            foreach(var m in store.Minds)minds.Add(new NpcMindData{Owner=m.Owner.Value,Profile=m.Profile,LastAction=(int)m.LastAction,LastDecision=m.LastDecision.Milliseconds,NextDecision=m.NextDecision.Milliseconds});
            foreach(var g in store.Goals)goals.Add(new NpcGoalData{Owner=g.Owner.Value,Id=g.Definition.Id,Peer=g.Definition.Peer.Value,Information=g.Definition.Information.Value,
                NotBefore=g.Definition.NotBefore.Milliseconds,Deadline=g.Definition.Deadline.Milliseconds,Utility=g.Definition.Utility,TrustReward=g.Definition.TrustReward,
                Status=(int)g.Status,RequestMessage=g.RequestMessage,CompletionMessage=g.CompletionMessage,ChangedAt=g.ChangedAt.Milliseconds});
            foreach(var m in store.Memories)memories.Add(new NpcMemoryData{Id=m.Id,Owner=m.Owner.Value,Counterpart=m.Counterpart.Value,Kind=(int)m.Kind,Message=m.Message,Claim=m.Claim,Goal=m.Goal,Time=m.Time.Milliseconds});
            foreach(var r in store.Relationships)relations.Add(new NpcRelationshipData{Owner=r.Owner.Value,Peer=r.Peer.Value,InitialTrust=r.InitialTrust,Trust=r.Trust,Memory=r.Memory});
            foreach(var r in store.Responses)responses.Add(new NpcResponseData{Owner=r.Owner.Value,Rule=r.Rule,Request=r.Request,Response=r.Response,Outcome=(int)r.Outcome,Time=r.Time.Milliseconds});
            return new NpcSocialData{NextMemoryId=store.NextMemoryId,Minds=minds.ToArray(),Goals=goals.ToArray(),Memories=memories.ToArray(),Relationships=relations.ToArray(),Responses=responses.ToArray()};
        }
        internal static void Restore(NpcSocialStore store,NpcSocialData data)
        {
            WorldSnapshot.Require(data,"NPC social state");
            foreach(var m in WorldSnapshot.Require(data.Minds,"NPC minds"))
            {WorldSnapshot.Require(m,"NPC mind");var owner=new EntityId(m.Owner);if(store.TryGetMind(owner,out _))throw new SnapshotException("Duplicate NPC mind.");
                store.Set(new NpcMindState(owner,m.Profile,WorldSnapshot.Enum<NpcSocialAction>(m.LastAction),new GameTime(m.LastDecision),new GameTime(m.NextDecision)));}
            foreach(var g in WorldSnapshot.Require(data.Goals,"NPC goals"))
            {WorldSnapshot.Require(g,"NPC goal");var owner=new EntityId(g.Owner);if(store.TryGetGoal(owner,g.Id,out _))throw new SnapshotException("Duplicate NPC goal.");
                store.Set(new NpcGoalState(owner,new NpcInformationGoal(g.Id,new EntityId(g.Peer),new KnowledgeKey(g.Information),new GameTime(g.NotBefore),new GameTime(g.Deadline),g.Utility,g.TrustReward),
                    WorldSnapshot.Enum<NpcGoalStatus>(g.Status),g.RequestMessage,g.CompletionMessage,new GameTime(g.ChangedAt)));}
            foreach(var m in WorldSnapshot.Require(data.Memories,"NPC memories"))
            {WorldSnapshot.Require(m,"NPC memory");store.Add(new NpcMemoryRecord(m.Id,new EntityId(m.Owner),new EntityId(m.Counterpart),WorldSnapshot.Enum<NpcMemoryKind>(m.Kind),m.Message,m.Claim,m.Goal,new GameTime(m.Time)));}
            foreach(var r in WorldSnapshot.Require(data.Relationships,"NPC relationships"))
            {WorldSnapshot.Require(r,"NPC relationship");var owner=new EntityId(r.Owner);var peer=new EntityId(r.Peer);if(store.TryGetRelationship(owner,peer,out _))throw new SnapshotException("Duplicate relationship.");
                store.Set(new NpcRelationship(owner,peer,r.InitialTrust,r.Trust,r.Memory));}
            foreach(var r in WorldSnapshot.Require(data.Responses,"NPC responses"))
            {WorldSnapshot.Require(r,"NPC response");var owner=new EntityId(r.Owner);if(store.TryGetResponse(owner,r.Rule,out _))throw new SnapshotException("Duplicate disclosure result.");
                store.Set(new NpcResponseRecord(owner,r.Rule,r.Request,r.Response,WorldSnapshot.Enum<NpcResponseOutcome>(r.Outcome),new GameTime(r.Time)));}
            store.RestoreNextMemoryId(data.NextMemoryId);
        }

        internal static void Validate(RuntimeWorldState world,List<string> errors)
        {
            bool Actor(EntityId id)=>world.Entities.TryGetKind(id,out var kind)&&kind==EntityKind.Actor;
            var store=world.NpcSocial;
            if(store.NextMemoryId<1)errors.Add("Invalid memory allocator.");
            foreach(var mind in store.Minds)
                if(!world.Npcs.TryGet(mind.Owner,out _)||mind.LastDecision>world.LastCommitTime
                    ||(mind.LastAction==NpcSocialAction.None&&(mind.LastDecision!=GameTime.Start||mind.NextDecision!=GameTime.Start)))errors.Add("Invalid NPC decision owner/time.");
            var readEpisodes=new HashSet<(EntityId,long)>();var fulfilled=new HashSet<(EntityId,string)>();
            var shareEpisodes=new HashSet<(EntityId,long,NpcMemoryKind)>();
            foreach(var memory in store.Memories)
            {
                if(memory.Kind==NpcMemoryKind.RescueWitnessed)
                {
                    // Its perceived source is checked with the rescue credit (PerceptionSnapshots, ADR-600).
                    if(memory.Id>=store.NextMemoryId||!world.Npcs.TryGet(memory.Owner,out _)||!Actor(memory.Counterpart)||memory.Time>world.LastCommitTime
                        ||!world.Knowledge.KnowsClaim(memory.Owner,memory.Claim))errors.Add("Invalid rescue memory source.");
                    continue;
                }
                if(memory.Id>=store.NextMemoryId||!world.Npcs.TryGet(memory.Owner,out _)||!Actor(memory.Counterpart)||memory.Time>world.LastCommitTime
                    ||!world.Knowledge.KnowsClaim(memory.Owner,memory.Claim)||!world.Communication.TryGet(memory.Message,out var message))
                {errors.Add("Invalid NPC memory source.");continue;}
                if(world.Health.TryGetDeath(memory.Owner,out var death)&&memory.Time>death.Time)errors.Add("NPC memory after death.");
                if(memory.Kind==NpcMemoryKind.MessageRead||memory.Kind==NpcMemoryKind.InformationReceived)
                {
                    if(message.Recipient!=memory.Owner||message.Sender!=memory.Counterpart||message.Status!=MessageStatus.Read||message.ReadClaimId!=memory.Claim||message.ReadAt!=memory.Time
                        ||!readEpisodes.Add((memory.Owner,memory.Message)))errors.Add("Invalid or duplicated reading memory.");
                    if(memory.Kind==NpcMemoryKind.InformationReceived)
                    {
                        if(!fulfilled.Add((memory.Owner,memory.Goal))||!store.TryGetGoal(memory.Owner,memory.Goal,out var goal)||goal.Status!=NpcGoalStatus.Completed
                            ||goal.CompletionMessage!=memory.Message||goal.Definition.Peer!=memory.Counterpart)errors.Add("Invalid goal fulfillment memory.");
                    }
                    else if(memory.Goal.Length!=0)errors.Add("Uninterpreted memory has a goal reward.");
                }
                else if(memory.Kind==NpcMemoryKind.InformationShared)
                {
                    if(message.Sender!=memory.Owner||message.Recipient!=memory.Counterpart||message.ClaimId!=memory.Claim||message.SentAt!=memory.Time||message.ReplyToMessageId==0)
                        errors.Add("Invalid sharing memory.");
                }
                else if(message.Recipient!=memory.Owner||message.Sender!=memory.Counterpart||message.ReadClaimId!=memory.Claim)errors.Add("Invalid unsuccessful response memory.");
                if(memory.Kind==NpcMemoryKind.InformationShared||memory.Kind==NpcMemoryKind.ShareUnavailable)
                {
                    if(!shareEpisodes.Add((memory.Owner,memory.Message,memory.Kind)))errors.Add("Duplicate disclosure experience.");
                    var found=false;
                    foreach(var response in store.Responses)
                        if(response.Owner==memory.Owner&&response.Time==memory.Time
                            &&(memory.Kind==NpcMemoryKind.InformationShared?response.Outcome==NpcResponseOutcome.Sent&&response.Response==memory.Message
                                :response.Outcome==NpcResponseOutcome.Unavailable&&response.Request==memory.Message))found=true;
                    if(!found)errors.Add("Disclosure memory has no action result.");
                }
            }
            foreach(var goal in store.Goals)
            {
                if(!store.TryGetMind(goal.Owner,out _)||!Actor(goal.Definition.Peer)||goal.ChangedAt>world.LastCommitTime)errors.Add("Invalid goal owner/peer/time.");
                if(world.Health.IsDead(goal.Owner)&&!goal.IsTerminal)errors.Add("Dead NPC has a live goal.");
                if(goal.RequestMessage>0)
                {
                    if(!world.Communication.TryGet(goal.RequestMessage,out var request)||request.Sender!=goal.Owner||request.Recipient!=goal.Definition.Peer
                        ||!world.KnowledgeSources.TryGetClaim(request.ClaimId,out var claim)||claim.Key!=goal.Definition.RequestKey||claim.Value!=goal.Definition.Information.Value
                        ||request.SentAt<goal.Definition.NotBefore)errors.Add("Invalid goal request.");
                }
                if(goal.Status==NpcGoalStatus.Completed)
                {
                    if(!world.Communication.TryGet(goal.CompletionMessage,out var reply)||reply.Recipient!=goal.Owner||reply.Sender!=goal.Definition.Peer||reply.Status!=MessageStatus.Read
                        ||reply.ReplyToMessageId!=goal.RequestMessage||reply.ReadAt!=goal.ChangedAt||goal.ChangedAt>goal.Definition.Deadline
                        ||!world.KnowledgeSources.TryGetClaim(reply.ReadClaimId,out var claim)||claim.Key!=goal.Definition.Information
                        ||!fulfilled.Contains((goal.Owner,goal.Definition.Id)))errors.Add("Goal completed without an experienced reply.");
                }
            }
            foreach(var relation in store.Relationships)
            {
                // A witness without a social profile may still hold a perceived-rescue relationship (ADR-600).
                if((!store.TryGetMind(relation.Owner,out _)&&!world.Npcs.TryGet(relation.Owner,out _))||!Actor(relation.Peer))errors.Add("Invalid relationship participants.");
                var expected=relation.InitialTrust;long last=0;
                foreach(var memory in store.Memories)
                {
                    if(memory.Owner!=relation.Owner||memory.Counterpart!=relation.Peer)continue;
                    if(memory.Kind==NpcMemoryKind.InformationReceived&&store.TryGetGoal(memory.Owner,memory.Goal,out var goal))
                    {expected=Math.Min(100,expected+goal.Definition.TrustReward);last=memory.Id;}
                    else if(memory.Kind==NpcMemoryKind.RescueWitnessed&&world.Perception.Profile!=null)
                    {expected=Math.Min(100,expected+world.Perception.Profile.RescueTrustReward);last=memory.Id;}
                }
                if(expected!=relation.Trust||last!=relation.Memory)errors.Add("Relationship has no matching perceived experience.");
            }
            foreach(var memory in store.Memories)
                if((memory.Kind==NpcMemoryKind.InformationReceived||memory.Kind==NpcMemoryKind.RescueWitnessed)
                    &&!store.TryGetRelationship(memory.Owner,memory.Counterpart,out _))errors.Add("Trust experience has no relationship state.");
            foreach(var response in store.Responses)
            {
                if(!store.TryGetMind(response.Owner,out _)||response.Time>world.LastCommitTime||!world.Communication.TryGet(response.Request,out var request)
                    ||request.Recipient!=response.Owner||request.Status!=MessageStatus.Read||request.ReadAt>response.Time)
                {errors.Add("Invalid disclosure request source.");continue;}
                if(response.Outcome==NpcResponseOutcome.Sent)
                {
                    if(!world.Communication.TryGet(response.Response,out var reply)||reply.Sender!=response.Owner||reply.Recipient!=request.Sender||reply.ReplyToMessageId!=request.Id||reply.SentAt!=response.Time)
                        errors.Add("Disclosure has no actual response.");
                }
                else if(!world.Health.TryGetDeath(request.Sender,out var death)||death.Time>response.Time)errors.Add("Unavailable disclosure has no failure cause.");
                var kind=response.Outcome==NpcResponseOutcome.Sent?NpcMemoryKind.InformationShared:NpcMemoryKind.ShareUnavailable;
                var source=response.Outcome==NpcResponseOutcome.Sent?response.Response:response.Request;
                if(!shareEpisodes.Contains((response.Owner,source,kind)))errors.Add("Disclosure result has no matching experience memory.");
            }
        }
    }
}
