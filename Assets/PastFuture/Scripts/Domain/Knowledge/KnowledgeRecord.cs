using System;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Knowledge
{
    /// <summary>
    /// How knowledge was acquired (Handover 16-7 KnowledgeRecord AcquiredChannel, 16-15 channel). Provisional values: the
    /// source lists no channel names. Values are stable (saved later).
    /// </summary>
    public enum KnowledgeChannel
    {
        Observation = 1,
        Communication = 2,
        Document = 3,
        Ability = 4,
    }

    /// <summary>
    /// What kind of knowledge it is (Handover 16-15 "Historical/InitialWorld/LoopSpecific/Conditional/Predictive/
    /// Hypothesis/Procedural 구분"). Values are stable (saved later).
    /// </summary>
    public enum KnowledgeClassification
    {
        Historical = 1,
        InitialWorld = 2,
        LoopSpecific = 3,
        Conditional = 4,
        Predictive = 5,
        Hypothesis = 6,
        Procedural = 7,
    }

    /// <summary>
    /// Something an actor learned in the current loop (Handover 16-7 KnowledgeRecord, ADR-586 subset): owner, key,
    /// channel, classification and acquisition time. Credibility, verification, provenance and beliefs come with M3.
    /// Immutable.
    /// </summary>
    public sealed class KnowledgeRecord
    {
        public KnowledgeRecord(long id, EntityId owner, KnowledgeKey key, KnowledgeChannel channel, KnowledgeClassification classification, GameTime acquiredTime)
        {
            if (id <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(id), id, "Id must be positive.");
            }

            Id = id;
            Owner = owner;
            Key = key;
            Channel = channel;
            Classification = classification;
            AcquiredTime = acquiredTime;
        }

        public long Id { get; }

        public EntityId Owner { get; }

        public KnowledgeKey Key { get; }

        public KnowledgeChannel Channel { get; }

        public KnowledgeClassification Classification { get; }

        public GameTime AcquiredTime { get; }

        public override string ToString() => $"Knowledge#{Id} {Owner} {Key} ({Channel}, {Classification}) @{AcquiredTime}";
    }
}
