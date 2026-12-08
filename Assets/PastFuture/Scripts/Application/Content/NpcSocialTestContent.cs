using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Application.Content
{
    /// <summary>Opt-in logical fixture: request, disclosure or withholding, experienced reply and directed trust (ADR-595).</summary>
    public static class NpcSocialTestContent
    {
        public const string GoalId="Test.Goal.AskSecondLocation";
        public const string RuleId="Test.Rule.ShareSecondLocation";
        public static KnowledgeKey Information=>ClaimOperations.ArrivalKey(NpcRoutineTestContent.SecondNpc,0);
        public static SessionDefinition CreateSession(int responderTrust=70,int requesterTrust=50,int readUtility=80,int routineUtility=50)
        {
            var baseLoop=NpcRoutineTestContent.CreateSession().Loop;
            var a=baseLoop.Npcs[0];var b=baseLoop.Npcs[1];
            var goal=new NpcInformationGoal(GoalId,b.Actor,Information,new GameTime(13000),new GameTime(40000));
            var requester=new NpcSocialProfile("Test.Policy.Requester",new[]{goal},initialTrust:new Dictionary<EntityId,int>{{b.Actor,requesterTrust}},readUtility:readUtility,routineUtility:routineUtility);
            var responder=new NpcSocialProfile("Test.Policy.Responder",disclosures:new[]{new NpcDisclosureRule(RuleId,a.Actor,goal.RequestKey,Information)},
                initialTrust:new Dictionary<EntityId,int>{{a.Actor,responderTrust}},readUtility:readUtility,routineUtility:routineUtility);
            return new SessionDefinition(new ContentVersion("PastFuture.Test.NpcSocial",1),new LoopDefinition("Loop.Test.NpcSocial",baseLoop.Protagonist,baseLoop.SelectionPolicy,
                baseLoop.Abilities,baseLoop.InitialEvents,baseLoop.InitialActors,new[]{new NpcRoutineDefinition(a.Id,a.Actor,a.InitialPosition,a.Steps,requester),new NpcRoutineDefinition(b.Id,b.Actor,b.InitialPosition,b.Steps,responder)}));
        }
    }
}
