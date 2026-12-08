using System;
using System.Collections.Generic;
using PastFuture.Application.Commands;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Causality;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Medical;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Application.Medical
{
    /// <summary>The only injured-NPC command exception: a request for its own already-discovered injury.</summary>
    public sealed class CareRequestCommand:ICommandPayload,IEquatable<CareRequestCommand>
    {
        public const string TypeName="Medical.RequestCare";
        public CareRequestCommand(string key)=>Key=key;
        public string Key { get; }
        public string CommandType=>TypeName;
        public bool Equals(CareRequestCommand other)=>other!=null&&other.Key==Key;
        public override bool Equals(object obj)=>Equals(obj as CareRequestCommand);
        public override int GetHashCode()=>Key?.GetHashCode()??0;
    }
    public sealed class CareService:IStateReactionWork,INpcSimulationWork,ICommandHandler
    {
        private readonly SimulationCoordinator _simulation;
        private readonly SortedDictionary<EntityId,CareProfile> _profiles=new SortedDictionary<EntityId,CareProfile>();
        private readonly Dictionary<EntityId,CommandId> _pending=new Dictionary<EntityId,CommandId>();
        public CareService(SimulationCoordinator simulation,IReadOnlyList<CareProfile> profiles)
        {
            _simulation=simulation??throw new ArgumentNullException(nameof(simulation));
            foreach(var p in profiles)_profiles.Add(p.Actor,p);
            foreach(var care in simulation.World.Care.GetCases())
                if(!_profiles.TryGetValue(care.Actor,out var p)||!SameProfile(p,care.Profile))throw new ArgumentException("Saved care differs from its definition.");
            if(_profiles.Count==0)return;
            simulation.RegisterStateReactionWork(this);simulation.RegisterNpcWork(this);simulation.RegisterHandler(CareRequestCommand.TypeName,this);
        }
        private static bool SameProfile(CareProfile a,CareProfile b)=>a.Actor==b.Actor&&a.Hospital.Equals(b.Hospital)
            &&a.Wait==b.Wait&&a.Transport==b.Transport&&a.Treatment==b.Treatment&&a.ReturnTravel==b.ReturnTravel;
        public string Name=>"Medical.Fixture";
        public bool HasWork(RuntimeWorldState world,GameTime time)
        {
            foreach(var injury in world.Health.GetInjuries())
                if(_profiles.ContainsKey(injury.Actor)&&!world.Health.IsDead(injury.Actor)&&!world.Health.TryGetRecovery(injury.Actor,injury.Hazard,out _)
                    &&!world.Care.TryGet(injury.Actor,injury.Hazard,out _)&&!world.Care.HasActiveCase(injury.Actor))return true;
            foreach(var care in world.Care.GetCases())
                if(care.Status==CareStatus.Aborted&&!world.Causality.TryGetByOccurrence(care.TraceOccurrence("aborted"),out _))return true;
            return false;
        }
        public void React(StateReactionContext context)
        {
            var change=context.BeginChange();var owners=new HashSet<EntityId>();
            foreach(var injury in context.World.Health.GetInjuries())
                if(_profiles.TryGetValue(injury.Actor,out var p)&&!context.World.Health.IsDead(injury.Actor)
                    &&!context.World.Health.TryGetRecovery(injury.Actor,injury.Hazard,out _)
                    &&!context.World.Care.TryGet(injury.Actor,injury.Hazard,out _)&&!context.World.Care.HasActiveCase(injury.Actor)&&owners.Add(injury.Actor))
                    change.Add(CareOperations.Discover(p,injury.Hazard,context.ExecutionSequence));
            foreach(var care in context.World.Care.GetCases())
            {
                if(care.Status!=CareStatus.Aborted||context.World.Causality.TryGetByOccurrence(care.TraceOccurrence("aborted"),out _))continue;
                long parent=0;
                foreach(var stage in new[]{"injury","requested","transport","treating"})
                    if(context.World.Causality.TryGetByOccurrence(care.TraceOccurrence(stage),out var node))parent=node.Id;
                change.Add(CausalTraceOperations.Record(care.TraceOccurrence("aborted"),Name,"CareAborted",care.Actor,care.Hazard,care.Key,context.ExecutionSequence,new[]{parent}));
            }
            var result=context.Commit(change.Build());if(!result.IsCommitted)throw new InvalidOperationException("Care reaction failed: "+result);
        }
        public GameTime? NextBoundaryAfter(GameTime time)
        {
            GameTime? next=null;
            foreach(var c in _simulation.World.Care.GetCases())
                if(c.IsRunning&&c.DueAt>time&&(!next.HasValue||c.DueAt<next.Value))next=c.DueAt;
            return next;
        }
        public bool HasActionCompletions(GameTime time)
        {foreach(var c in _simulation.World.Care.GetCases())if(c.IsRunning&&c.DueAt<=time)return true;return false;}
        public void CompleteActions(NpcActionContext context)
        {
            var change=context.BeginChange();
            foreach(var c in _simulation.World.Care.GetCases())if(c.IsRunning&&c.DueAt<=context.Now)
                change.Add(CareOperations.Advance(c.Key,c.Status,context.ExecutionSequence));
            var result=context.Commit(change.Build());if(!result.IsCommitted)throw new InvalidOperationException("Care completion failed: "+result);
        }
        private bool NeedsRequest(CareCase c)=>c.Status==CareStatus.NeedsRequest&&!_simulation.World.Health.IsDead(c.Actor)
            &&(!_pending.TryGetValue(c.Actor,out var id)||!_simulation.IsPending(id));
        public bool HasDecisions(GameTime time)
        {foreach(var c in _simulation.World.Care.GetCases())if(NeedsRequest(c))return true;return false;}
        public void Decide(GameTime time)
        {
            if(_simulation.CurrentPhase!=SimulationPhase.NpcDecisions)throw new InvalidOperationException("Care requests start in phase 5.");
            foreach(var c in _simulation.World.Care.GetCases())
                if(NeedsRequest(c))_pending[c.Actor]=Request(c.Actor,c.Key).Id;
        }
        public CommandSubmission Request(EntityId actor,string key)=>_simulation.Submit(CommandSource.Npc,actor,new CareRequestCommand(key));
        public CommandHandlerResult Handle(CommandContext context)
        {
            if(context.Command.Source!=CommandSource.Npc)return CommandHandlerResult.Rejected(CommandRejection.SourceNotAllowed);
            if(!(context.Command.Payload is CareRequestCommand c)||string.IsNullOrEmpty(c.Key)||!_profiles.ContainsKey(context.Command.Actor))
                return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
            return CommandHandlerResult.FromCommit(context.Commit(context.BeginChange().Add(CareOperations.Request(context.Command.Actor,c.Key,_simulation.ExecutionSequence)).Build()));
        }
    }
}
