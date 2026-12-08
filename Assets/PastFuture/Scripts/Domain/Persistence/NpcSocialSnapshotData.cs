namespace PastFuture.Domain.Persistence
{
    public sealed class NpcSocialData
    {
        public long NextMemoryId { get; set; }
        public NpcMindData[] Minds { get; set; }
        public NpcGoalData[] Goals { get; set; }
        public NpcMemoryData[] Memories { get; set; }
        public NpcRelationshipData[] Relationships { get; set; }
        public NpcResponseData[] Responses { get; set; }
    }
    public sealed class NpcMindData
    {
        public long Owner { get; set; }
        public string Profile { get; set; }
        public int LastAction { get; set; }
        public long LastDecision { get; set; }
        public long NextDecision { get; set; }
    }
    public sealed class NpcGoalData
    {
        public long Owner { get; set; }
        public string Id { get; set; }
        public long Peer { get; set; }
        public string Information { get; set; }
        public long NotBefore { get; set; }
        public long Deadline { get; set; }
        public int Utility { get; set; }
        public int TrustReward { get; set; }
        public int Status { get; set; }
        public long RequestMessage { get; set; }
        public long CompletionMessage { get; set; }
        public long ChangedAt { get; set; }
    }
    public sealed class NpcMemoryData
    {
        public long Id { get; set; }
        public long Owner { get; set; }
        public long Counterpart { get; set; }
        public int Kind { get; set; }
        public long Message { get; set; }
        public long Claim { get; set; }
        public string Goal { get; set; }
        public long Time { get; set; }
    }
    public sealed class NpcRelationshipData
    {
        public long Owner { get; set; }
        public long Peer { get; set; }
        public int InitialTrust { get; set; }
        public int Trust { get; set; }
        public long Memory { get; set; }
    }
    public sealed class NpcResponseData
    {
        public long Owner { get; set; }
        public string Rule { get; set; }
        public long Request { get; set; }
        public long Response { get; set; }
        public int Outcome { get; set; }
        public long Time { get; set; }
    }
}
