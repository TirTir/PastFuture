namespace PastFuture.Domain.Persistence
{
    public sealed class ObservationData
    {
        public long Id { get; set; }
        public long Observer { get; set; }
        public string Key { get; set; }
        public string Value { get; set; }
        public long Time { get; set; }
        public PositionData Position { get; set; }
        public string Occurrence { get; set; }
    }
    public sealed class ClaimData
    {
        public long Id { get; set; }
        public string Key { get; set; }
        public string Value { get; set; }
        public long Speaker { get; set; }
        public long AssertedAt { get; set; }
        public int Scope { get; set; }
        public long OccurrenceTime { get; set; }
        public long ObservationId { get; set; }
        public long ParentId { get; set; }
        public long RootId { get; set; }
        public long MessageId { get; set; }
    }
    public sealed class KnowledgeSourcesData
    {
        public long NextObservationId { get; set; }
        public long NextClaimId { get; set; }
        public ObservationData[] Observations { get; set; }
        public ClaimData[] Claims { get; set; }
    }
    public sealed class MessageData
    {
        public long Id { get; set; }
        public long Sender { get; set; }
        public long Recipient { get; set; }
        public long ClaimId { get; set; }
        public long SentAt { get; set; }
        public long DueAt { get; set; }
        public int Status { get; set; }
        public long? DeliveredAt { get; set; }
        public long? ReadAt { get; set; }
        public long ReadClaimId { get; set; }
        public long ReplyToMessageId { get; set; }
    }
    public sealed class CommunicationData
    {
        public long NextId { get; set; }
        public MessageData[] Messages { get; set; }
    }
    public sealed class PersistentClaimData
    {
        public long Owner { get; set; }
        public ClaimData[] Chain { get; set; }
        public ObservationData Observation { get; set; }
        public long AcquiredAt { get; set; }
        public int Channel { get; set; }
        public int Verification { get; set; }
    }
}
