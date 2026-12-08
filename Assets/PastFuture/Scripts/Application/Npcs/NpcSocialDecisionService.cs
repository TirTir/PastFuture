using System;
using System.Collections.Generic;
using PastFuture.Application.Commands;
using PastFuture.Application.Knowledge;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Communication;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Time;

namespace PastFuture.Application.Npcs
{
    public sealed class NpcSocialDecisionCommand:ICommandPayload,IEquatable<NpcSocialDecisionCommand>
    {
        public const string TypeName="Npc.SocialDecision";
        public NpcSocialDecisionCommand(NpcDecisionPlan plan)=>Plan=plan??throw new ArgumentNullException(nameof(plan));
        public string CommandType=>TypeName;
        public NpcDecisionPlan Plan{get;}
        public bool Equals(NpcSocialDecisionCommand other)=>other!=null&&Plan.Equals(other.Plan);
        public override bool Equals(object obj)=>Equals(obj as NpcSocialDecisionCommand);
        public override int GetHashCode()=>Plan.GetHashCode();
    }

    /// <summary>Scores feasible actions from the NPC's own knowledge, inbox, memory and relationships. No truth/provenance lookup.</summary>
    public sealed class NpcSocialDecisionService:ICommandHandler
    {
        private readonly SimulationCoordinator _simulation;
        private readonly KnowledgeService _knowledge;
        private readonly Dictionary<EntityId,NpcSocialProfile> _profiles=new Dictionary<EntityId,NpcSocialProfile>();
        public NpcSocialDecisionService(SimulationCoordinator simulation,KnowledgeService knowledge,IReadOnlyList<NpcRoutineDefinition> definitions)
        {
            _simulation=simulation;_knowledge=knowledge;
            foreach(var definition in definitions)if(definition.Social!=null)_profiles.Add(definition.Actor,definition.Social);
            ValidateState();
            if(_profiles.Count>0)simulation.RegisterHandler(NpcSocialDecisionCommand.TypeName,this);
        }
        public bool HasProfile(EntityId actor)=>_profiles.ContainsKey(actor);
        public NpcSocialProfile Profile(EntityId actor)=>_profiles[actor];
        private void ValidateState()
        {
            var world=_simulation.World;
            if(world.NpcSocial.MindsForValidation().Count!=_profiles.Count)throw new ArgumentException("NPC decision profiles differ from the saved world.");
            foreach(var pair in _profiles)
            {
                var actor=pair.Key;var profile=pair.Value;
                if(!world.NpcSocial.TryGetMind(actor,out var mind)||mind.Profile!=profile.Id
                    ||(mind.LastAction!=NpcSocialAction.None&&mind.NextDecision-mind.LastDecision!=profile.Cooldown))throw new ArgumentException("Invalid saved NPC decision state.");
                var goals=world.NpcSocial.ForObserver(actor).Goals;
                if(goals.Count!=profile.Goals.Count)throw new ArgumentException("NPC goals differ from the definition.");
                foreach(var goal in profile.Goals)if(!world.NpcSocial.TryGetGoal(actor,goal.Id,out var state)||!goal.Equals(state.Definition))throw new ArgumentException("Saved goal definition differs.");
                foreach(var seed in profile.InitialTrust)
                {
                    var found=false;foreach(var relation in world.NpcSocial.RelationshipsForValidation())if(relation.Owner==actor&&relation.Peer==seed.Key&&relation.InitialTrust==seed.Value)found=true;
                    if(!found)throw new ArgumentException("Initial relationship is missing from the save.");
                }
            }
            foreach(var relation in world.NpcSocial.RelationshipsForValidation())
            {
                if(!_profiles.TryGetValue(relation.Owner,out var profile))
                {
                    // Perceived-rescue trust of an NPC without a social profile starts from the default (ADR-600).
                    if(relation.InitialTrust!=NpcSocialStore.DefaultTrust)throw new ArgumentException("Relationship has no NPC policy.");
                    continue;
                }
                var initial=profile.InitialTrust.TryGetValue(relation.Peer,out var value)?value:NpcSocialStore.DefaultTrust;
                if(relation.InitialTrust!=initial)throw new ArgumentException("Saved initial trust differs from the definition.");
            }
            foreach(var response in world.NpcSocial.ResponsesForValidation())
            {
                if(!_profiles.TryGetValue(response.Owner,out var profile))throw new ArgumentException("Disclosure result has no NPC policy.");
                NpcDisclosureRule expected=null;foreach(var rule in profile.Disclosures)if(rule.Id==response.Rule)expected=rule;
                if(expected==null)throw new ArgumentException("Unknown disclosure rule in save.");
                var found=false;var own=world.NpcSocial.ForObserver(response.Owner);
                foreach(var memory in own.Memories)
                    if(memory.Message==response.Request)
                        foreach(var claim in _knowledge.ForActor(response.Owner).Reader.GetClaims(expected.Request))
                            if(claim.ClaimId==memory.Claim&&claim.Speaker==expected.Peer&&claim.Value==expected.Information.Value)found=true;
                if(!found)throw new ArgumentException("Disclosure result does not match its known request.");
            }
        }
        public GameTime? NextBoundaryAfter(EntityId actor,GameTime time)
        {
            if(!HasProfile(actor))return null;
            var own=_simulation.World.NpcSocial.ForObserver(actor);GameTime? next=null;
            void Consider(GameTime due){if(due>time&&(!next.HasValue||due<next.Value))next=due;}
            if(_simulation.World.NpcSocial.TryGetMind(actor,out var mind))Consider(mind.NextDecision);
            foreach(var goal in own.Goals)if(!goal.IsTerminal){if(goal.Status==NpcGoalStatus.Pending)Consider(goal.Definition.NotBefore);Consider(goal.Definition.Deadline+new GameDuration(1));}
            return next;
        }
        public NpcDecisionPlan Select(EntityId actor,GameTime time,bool routineAvailable)
        {
            if(!HasProfile(actor)||!_simulation.World.NpcSocial.TryGetMind(actor,out var mind)||time<mind.NextDecision
                ||_simulation.World.Health.IsDead(actor)||_simulation.World.Health.IsIncapacitated(actor)||!_simulation.World.Npcs.TryGet(actor,out var npc)||npc.HasActiveAction||npc.Status==NpcRoutineStatus.Interrupted)return null;
            var profile=_profiles[actor];var agent=_knowledge.ForActor(actor);var own=_simulation.World.NpcSocial.ForObserver(actor);
            var choices=new List<(int Score,NpcDecisionPlan Plan)>();
            if(routineAvailable)choices.Add((profile.RoutineUtility,new NpcDecisionPlan(NpcSocialAction.Routine)));
            foreach(var message in agent.Inbox.Messages)if(message.Status==MessageStatus.Delivered)choices.Add((profile.ReadUtility,new NpcDecisionPlan(NpcSocialAction.Read,message:message.Id)));
            foreach(var goal in own.Goals)
            {
                if(goal.IsTerminal)continue;
                if(time>goal.Definition.Deadline)choices.Add((100,new NpcDecisionPlan(NpcSocialAction.Expire,goal.Definition.Id)));
                else if(goal.Status==NpcGoalStatus.Pending&&time>=goal.Definition.NotBefore)choices.Add((goal.Definition.Utility,new NpcDecisionPlan(NpcSocialAction.Request,goal.Definition.Id)));
            }
            foreach(var rule in profile.Disclosures)
            {
                var trust=own.TrustIn(rule.Peer);
                if(own.HasResponded(rule.Id)||trust<rule.MinimumTrust)continue;
                var answers=agent.Reader.GetClaims(rule.Information);if(answers.Count==0)continue;
                foreach(var request in agent.Reader.GetClaims(rule.Request))
                {
                    if(request.Speaker!=rule.Peer||request.Value!=rule.Information.Value)continue;
                    foreach(var memory in own.Memories)
                        if(memory.Claim==request.ClaimId&&(memory.Kind==NpcMemoryKind.MessageRead||memory.Kind==NpcMemoryKind.InformationReceived))
                            choices.Add((rule.BaseUtility+trust*rule.TrustWeight/100,new NpcDecisionPlan(NpcSocialAction.Share,rule.Id,memory.Message,answers[0].ClaimId)));
                }
            }
            choices.Sort((a,b)=>{var c=b.Score.CompareTo(a.Score);if(c!=0)return c;c=a.Plan.Action.CompareTo(b.Plan.Action);if(c!=0)return c;
                c=StringComparer.Ordinal.Compare(a.Plan.Id,b.Plan.Id);if(c!=0)return c;c=a.Plan.Message.CompareTo(b.Plan.Message);return c!=0?c:a.Plan.Claim.CompareTo(b.Plan.Claim);});
            return choices.Count==0?null:choices[0].Plan;
        }
        public CommandHandlerResult Handle(CommandContext context)
        {
            if(context.Command.Source!=CommandSource.Npc)return CommandHandlerResult.Rejected(CommandRejection.SourceNotAllowed);
            if(!(context.Command.Payload is NpcSocialDecisionCommand command)||!_profiles.TryGetValue(context.Command.Actor,out var profile))return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
            return CommandHandlerResult.FromCommit(context.Commit(context.BeginChange().Add(NpcSocialOperations.Act(context.Command.Actor,profile,command.Plan)).Build()));
        }
    }
}
