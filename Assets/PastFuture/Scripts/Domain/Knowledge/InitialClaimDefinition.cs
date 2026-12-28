using System;
using PastFuture.Domain.Entities;

namespace PastFuture.Domain.Knowledge
{
    /// <summary>
    /// Something an actor already knows when a loop starts (ADR-647): its own unverified statement about the fixed past, made
    /// afresh with every initial world. Never the protagonist's: what the protagonist brings along is the session's inherited
    /// knowledge (ADR-586). Content, not a truth the game confirms. Immutable.
    /// </summary>
    public sealed class InitialClaimDefinition
    {
        public InitialClaimDefinition(EntityId owner, KnowledgeKey key, string value)
        {
            if (!owner.IsValid) throw new ArgumentException("A claim needs its owner.", nameof(owner));
            if (!key.IsValid) throw new ArgumentException("A claim needs a key.", nameof(key));
            if (string.IsNullOrEmpty(value)) throw new ArgumentException("A claim says something.", nameof(value));
            Owner = owner;
            Key = key;
            Value = value;
        }

        public EntityId Owner { get; }
        public KnowledgeKey Key { get; }
        public string Value { get; }
    }
}
