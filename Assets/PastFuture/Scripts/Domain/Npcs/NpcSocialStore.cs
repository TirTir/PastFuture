using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Npcs
{
    public enum NpcSocialAction { None = 0, Read = 1, Request = 2, Share = 3, Routine = 4, Expire = 5 }
    public enum NpcGoalStatus { Pending = 1, RequestSent = 2, Completed = 3, Failed = 4, Abandoned = 5 }
    public enum NpcMemoryKind { MessageRead = 1, InformationReceived = 2, InformationShared = 3, ShareUnavailable = 4, RescueWitnessed = 5 }
    public enum NpcResponseOutcome { Sent = 1, Unavailable = 2 }

    public sealed class NpcMindState
    {
        public NpcMindState(EntityId owner, string profile, NpcSocialAction lastAction, GameTime lastDecision, GameTime nextDecision)
        {
            if (!owner.IsValid || string.IsNullOrEmpty(profile) || !Enum.IsDefined(typeof(NpcSocialAction), lastAction) || nextDecision < lastDecision) throw new ArgumentException("Invalid NPC mind.");
            Owner = owner; Profile = profile; LastAction = lastAction; LastDecision = lastDecision; NextDecision = nextDecision;
        }
        public EntityId Owner { get; }
        public string Profile { get; }
        public NpcSocialAction LastAction { get; }
        public GameTime LastDecision { get; }
        public GameTime NextDecision { get; }
    }
    public sealed class NpcGoalState
    {
        public NpcGoalState(EntityId owner, NpcInformationGoal definition, NpcGoalStatus status, long requestMessage, long completionMessage, GameTime changedAt)
        {
            if (!owner.IsValid || definition == null || !Enum.IsDefined(typeof(NpcGoalStatus), status) || requestMessage < 0 || completionMessage < 0
                || (status == NpcGoalStatus.Pending && requestMessage != 0) || ((status == NpcGoalStatus.RequestSent || status == NpcGoalStatus.Completed) && requestMessage == 0)
                || ((status == NpcGoalStatus.Completed) != (completionMessage > 0))) throw new ArgumentException("Invalid goal state.");
            Owner = owner; Definition = definition; Status = status; RequestMessage = requestMessage; CompletionMessage = completionMessage; ChangedAt = changedAt;
        }
        public EntityId Owner { get; }
        public NpcInformationGoal Definition { get; }
        public NpcGoalStatus Status { get; }
        public long RequestMessage { get; }
        public long CompletionMessage { get; }
        public GameTime ChangedAt { get; }
        public bool IsTerminal => Status == NpcGoalStatus.Completed || Status == NpcGoalStatus.Failed || Status == NpcGoalStatus.Abandoned;
    }
    public sealed class NpcMemoryRecord
    {
        public NpcMemoryRecord(long id, EntityId owner, EntityId counterpart, NpcMemoryKind kind, long message, long claim, string goal, GameTime time)
        {
            if (id <= 0 || !owner.IsValid || !counterpart.IsValid || !Enum.IsDefined(typeof(NpcMemoryKind), kind) || goal == null || (kind == NpcMemoryKind.RescueWitnessed ? message != 0 || goal.Length != 0 : message <= 0) || claim <= 0)
                throw new ArgumentException("Invalid NPC experience memory.");
            Id = id; Owner = owner; Counterpart = counterpart; Kind = kind; Message = message; Claim = claim; Goal = goal; Time = time;
        }
        public long Id { get; }
        public EntityId Owner { get; }
        public EntityId Counterpart { get; }
        public NpcMemoryKind Kind { get; }
        public long Message { get; }
        public long Claim { get; }
        public string Goal { get; }
        public GameTime Time { get; }
    }
    public sealed class NpcRelationship
    {
        public NpcRelationship(EntityId owner, EntityId peer, int initialTrust, int trust, long memory)
        {
            if (!owner.IsValid || !peer.IsValid || owner == peer || initialTrust < 0 || initialTrust > 100 || trust < 0 || trust > 100 || memory < 0) throw new ArgumentException("Invalid directed relationship.");
            Owner = owner; Peer = peer; InitialTrust = initialTrust; Trust = trust; Memory = memory;
        }
        public EntityId Owner { get; }
        public EntityId Peer { get; }
        public int InitialTrust { get; }
        public int Trust { get; }
        public long Memory { get; }
    }
    public sealed class NpcResponseRecord
    {
        public NpcResponseRecord(EntityId owner, string rule, long request, long response, NpcResponseOutcome outcome, GameTime time)
        {
            if (!owner.IsValid || string.IsNullOrEmpty(rule) || request <= 0 || response < 0 || !Enum.IsDefined(typeof(NpcResponseOutcome), outcome)
                || ((outcome == NpcResponseOutcome.Sent) != (response > 0))) throw new ArgumentException("Invalid disclosure result.");
            Owner = owner; Rule = rule; Request = request; Response = response; Outcome = outcome; Time = time;
        }
        public EntityId Owner { get; }
        public string Rule { get; }
        public long Request { get; }
        public long Response { get; }
        public NpcResponseOutcome Outcome { get; }
        public GameTime Time { get; }
    }

    public sealed class NpcSocialStore
    {
        public const int DefaultTrust = 50;
        private readonly SortedDictionary<EntityId,NpcMindState> _minds = new SortedDictionary<EntityId,NpcMindState>();
        private readonly Dictionary<(EntityId,string),NpcGoalState> _goals = new Dictionary<(EntityId,string),NpcGoalState>();
        private readonly SortedDictionary<long,NpcMemoryRecord> _memories = new SortedDictionary<long,NpcMemoryRecord>();
        private readonly Dictionary<(EntityId,EntityId),NpcRelationship> _relationships = new Dictionary<(EntityId,EntityId),NpcRelationship>();
        private readonly Dictionary<(EntityId,string),NpcResponseRecord> _responses = new Dictionary<(EntityId,string),NpcResponseRecord>();
        internal NpcSocialStore() { }
        public long NextMemoryId { get; private set; } = 1;
        internal IReadOnlyList<NpcMindState> Minds => new List<NpcMindState>(_minds.Values);
        internal IReadOnlyList<NpcGoalState> Goals { get { var a=new List<NpcGoalState>(_goals.Values); a.Sort((x,y)=>{var c=x.Owner.CompareTo(y.Owner); return c!=0?c:StringComparer.Ordinal.Compare(x.Definition.Id,y.Definition.Id);});return a; } }
        internal IReadOnlyList<NpcRelationship> Relationships { get { var a=new List<NpcRelationship>(_relationships.Values); a.Sort((x,y)=>{var c=x.Owner.CompareTo(y.Owner);return c!=0?c:x.Peer.CompareTo(y.Peer);});return a; } }
        internal IReadOnlyList<NpcResponseRecord> Responses { get { var a=new List<NpcResponseRecord>(_responses.Values);a.Sort((x,y)=>{var c=x.Owner.CompareTo(y.Owner);return c!=0?c:StringComparer.Ordinal.Compare(x.Rule,y.Rule);});return a; } }
        internal IReadOnlyList<NpcMemoryRecord> Memories => new List<NpcMemoryRecord>(_memories.Values);
        public bool TryGetMind(EntityId owner, out NpcMindState state) => _minds.TryGetValue(owner,out state);
        public bool TryGetGoal(EntityId owner,string goal,out NpcGoalState state) => _goals.TryGetValue((owner,goal),out state);
        internal bool TryGetResponse(EntityId owner,string rule,out NpcResponseRecord response)=>_responses.TryGetValue((owner,rule),out response);
        internal bool TryGetRelationship(EntityId owner,EntityId peer,out NpcRelationship relationship)=>_relationships.TryGetValue((owner,peer),out relationship);
        internal void Set(NpcMindState state)=>_minds[state.Owner]=state;
        internal void Set(NpcGoalState state)=>_goals[(state.Owner,state.Definition.Id)]=state;
        internal void Set(NpcRelationship state)=>_relationships[(state.Owner,state.Peer)]=state;
        internal void Set(NpcResponseRecord state)=>_responses[(state.Owner,state.Rule)]=state;
        internal void Add(NpcMemoryRecord state){_memories.Add(state.Id,state);NextMemoryId=state.Id+1;}
        internal void RemoveMind(EntityId owner)=>_minds.Remove(owner);
        internal void RemoveGoal(EntityId owner,string goal)=>_goals.Remove((owner,goal));
        internal void RemoveRelationship(EntityId owner,EntityId peer)=>_relationships.Remove((owner,peer));
        internal void RemoveResponse(EntityId owner,string rule)=>_responses.Remove((owner,rule));
        internal void RemoveMemory(long id){_memories.Remove(id);NextMemoryId=id;}
        internal void RestoreNextMemoryId(long next)=>NextMemoryId=next;
        public NpcSocialReader ForObserver(EntityId owner)=>new NpcSocialReader(this,owner);
        public IReadOnlyList<NpcMindState> MindsForValidation()=>Minds;
        public IReadOnlyList<NpcRelationship> RelationshipsForValidation()=>Relationships;
        public IReadOnlyList<NpcResponseRecord> ResponsesForValidation()=>Responses;
    }

    public sealed class NpcSocialReader
    {
        private readonly NpcSocialStore _store;
        internal NpcSocialReader(NpcSocialStore store,EntityId owner){_store=store;Owner=owner;}
        public EntityId Owner { get; }
        public int TrustIn(EntityId peer)=>_store.TryGetRelationship(Owner,peer,out var relation)?relation.Trust:NpcSocialStore.DefaultTrust;
        public IReadOnlyList<NpcMemoryRecord> Memories { get { var a=new List<NpcMemoryRecord>();foreach(var m in _store.Memories)if(m.Owner==Owner)a.Add(m);return a.AsReadOnly();} }
        public IReadOnlyList<NpcGoalState> Goals { get {var a=new List<NpcGoalState>();foreach(var g in _store.Goals)if(g.Owner==Owner)a.Add(g);return a.AsReadOnly();} }
        public bool HasResponded(string rule)=>_store.TryGetResponse(Owner,rule,out _);
    }
}
