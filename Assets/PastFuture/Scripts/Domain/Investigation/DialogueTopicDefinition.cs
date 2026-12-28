using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Spatial;

namespace PastFuture.Domain.Investigation
{
    /// <summary>
    /// One thing the protagonist can bring up with an NPC (Handover 16-7 DialogueTopicDefinition subset, ADR-651) and what the
    /// NPC answers. Only what the protagonist knows now or remembers can be said; only the actual item in its hand can be shown.
    /// The NPC learns what it was told or shown, in this loop only. An answer is a claim; nothing marks it as a lie.
    /// </summary>
    public sealed class DialogueTopicDefinition
    {
        /// <param name="knowsAny">The protagonist must know or remember one of these; none means no condition.</param>
        /// <param name="shows">Evidence id of the document that is shown, on the item in the protagonist's hand; or null.</param>
        /// <param name="told">What the NPC is told in words, as the protagonist's claim; or null.</param>
        /// <param name="after">Topics of the same NPC that must have been brought up in this loop.</param>
        /// <param name="puts">An item the NPC keeps from the start of the loop and puts down with this answer.</param>
        /// <param name="within">Where the NPC must be to be able to put it down; needed exactly with <paramref name="puts"/>.</param>
        public DialogueTopicDefinition(string id, EntityId npc, string prompt, string answer, IEnumerable<KnowledgeKey> knowsAny = null, string shows = null,
            string told = null, IEnumerable<string> after = null, EntityId puts = default, SiteDefinition within = null)
        {
            var knows = new List<KnowledgeKey>(knowsAny ?? Array.Empty<KnowledgeKey>());
            var earlier = new List<string>(after ?? Array.Empty<string>());
            if (string.IsNullOrWhiteSpace(id) || !npc.IsValid || string.IsNullOrEmpty(prompt) || string.IsNullOrEmpty(answer) || knows.Exists(k => !k.IsValid)
                || earlier.Exists(string.IsNullOrEmpty) || earlier.Contains(id) || shows == "" || told == "" || (shows != null && told != null) || puts.IsValid != (within != null))
                throw new ArgumentException("Invalid dialogue topic.");
            Id = id; Npc = npc; Prompt = prompt; Answer = answer; KnowsAny = knows.AsReadOnly(); Shows = shows; Told = told; After = earlier.AsReadOnly();
            Puts = puts; Within = within;
        }

        public string Id { get; }
        public EntityId Npc { get; }

        /// <summary>What the player picks. It names nothing the protagonist does not know.</summary>
        public string Prompt { get; }
        public string Answer { get; }
        public KnowledgeKey AnswerKey => new KnowledgeKey("Dialogue." + Id);
        public KnowledgeKey ToldKey => new KnowledgeKey("Dialogue." + Id + ".Told");
        public IReadOnlyList<KnowledgeKey> KnowsAny { get; }
        public string Shows { get; }
        public string Told { get; }
        public IReadOnlyList<string> After { get; }
        public EntityId Puts { get; }
        public SiteDefinition Within { get; }
        public override string ToString() => Id;
    }
}
