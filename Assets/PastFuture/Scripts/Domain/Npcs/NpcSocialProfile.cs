using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Npcs
{
    public sealed class NpcInformationGoal : IEquatable<NpcInformationGoal>
    {
        public NpcInformationGoal(string id, EntityId peer, KnowledgeKey information, GameTime notBefore, GameTime deadline, int utility = 70, int trustReward = 5)
        {
            if (string.IsNullOrEmpty(id) || !peer.IsValid || !information.IsValid || deadline <= notBefore || utility < 1 || utility > 100 || trustReward < 0 || trustReward > 100)
                throw new ArgumentException("Invalid information goal.");
            Id = id; Peer = peer; Information = information; NotBefore = notBefore; Deadline = deadline; Utility = utility; TrustReward = trustReward;
        }
        public string Id { get; }
        public EntityId Peer { get; }
        public KnowledgeKey Information { get; }
        public KnowledgeKey RequestKey => new KnowledgeKey("Npc.Request." + Id);
        public GameTime NotBefore { get; }
        public GameTime Deadline { get; }
        public int Utility { get; }
        public int TrustReward { get; }
        public bool Equals(NpcInformationGoal other) => other != null && Id == other.Id && Peer == other.Peer && Information == other.Information
            && NotBefore == other.NotBefore && Deadline == other.Deadline && Utility == other.Utility && TrustReward == other.TrustReward;
        public override bool Equals(object obj) => Equals(obj as NpcInformationGoal);
        public override int GetHashCode() => Id.GetHashCode();
    }

    public sealed class NpcDisclosureRule
    {
        public NpcDisclosureRule(string id, EntityId peer, KnowledgeKey request, KnowledgeKey information, int minimumTrust = 30, int baseUtility = 10, int trustWeight = 80)
        {
            if (string.IsNullOrEmpty(id) || !peer.IsValid || !request.IsValid || !information.IsValid || minimumTrust < 0 || minimumTrust > 100
                || baseUtility < 0 || trustWeight < 0 || baseUtility + trustWeight > 100) throw new ArgumentException("Invalid disclosure rule.");
            Id = id; Peer = peer; Request = request; Information = information; MinimumTrust = minimumTrust; BaseUtility = baseUtility; TrustWeight = trustWeight;
        }
        public string Id { get; }
        public EntityId Peer { get; }
        public KnowledgeKey Request { get; }
        public KnowledgeKey Information { get; }
        public int MinimumTrust { get; }
        public int BaseUtility { get; }
        public int TrustWeight { get; }
    }

    /// <summary>Small authored decision policy. All default scores are prototype values, not final character balance (ADR-595).</summary>
    public sealed class NpcSocialProfile
    {
        public NpcSocialProfile(string id, IEnumerable<NpcInformationGoal> goals = null, IEnumerable<NpcDisclosureRule> disclosures = null,
            IDictionary<EntityId, int> initialTrust = null, int readUtility = 80, int routineUtility = 50, GameDuration? cooldown = null, GameDuration? deliveryDelay = null)
        {
            if (string.IsNullOrEmpty(id) || readUtility < 1 || readUtility > 100 || routineUtility < 1 || routineUtility > 100) throw new ArgumentException("Invalid social profile.");
            Id = id; ReadUtility = readUtility; RoutineUtility = routineUtility;
            Cooldown = cooldown ?? GameDuration.FromSeconds(1); DeliveryDelay = deliveryDelay ?? GameDuration.FromSeconds(1);
            if (Cooldown == GameDuration.Zero || DeliveryDelay == GameDuration.Zero) throw new ArgumentException("Decision and delivery delays must be positive.");
            var goalList = new List<NpcInformationGoal>(goals ?? Array.Empty<NpcInformationGoal>());
            var ruleList = new List<NpcDisclosureRule>(disclosures ?? Array.Empty<NpcDisclosureRule>());
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var goal in goalList) if (goal == null || !ids.Add(goal.Id)) throw new ArgumentException("Duplicate or missing goal.");
            ids.Clear();
            foreach (var rule in ruleList) if (rule == null || !ids.Add(rule.Id)) throw new ArgumentException("Duplicate or missing disclosure rule.");
            goalList.Sort((a,b) => StringComparer.Ordinal.Compare(a.Id,b.Id)); ruleList.Sort((a,b) => StringComparer.Ordinal.Compare(a.Id,b.Id));
            Goals = goalList.AsReadOnly(); Disclosures = ruleList.AsReadOnly();
            var trust = new Dictionary<EntityId, int>(initialTrust ?? new Dictionary<EntityId, int>());
            foreach (var seed in trust) if (!seed.Key.IsValid || seed.Value < 0 || seed.Value > 100) throw new ArgumentException("Invalid initial relationship.");
            InitialTrust = new ReadOnlyDictionary<EntityId, int>(trust);
        }
        public string Id { get; }
        public IReadOnlyList<NpcInformationGoal> Goals { get; }
        public IReadOnlyList<NpcDisclosureRule> Disclosures { get; }
        public IReadOnlyDictionary<EntityId, int> InitialTrust { get; }
        public int ReadUtility { get; }
        public int RoutineUtility { get; }
        public GameDuration Cooldown { get; }
        public GameDuration DeliveryDelay { get; }
    }
}
