using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Perception;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Investigation
{
    /// <summary>
    /// A readable physical record (Handover 16-10 EvidenceDefinition subset, ADR-605): an item whose written content is a
    /// claim its author made before the loop. The definition alone gives nobody the content; reading the actual item does.
    /// One item can carry several records, each with its own evidence id and key (ADR-642).
    /// </summary>
    public sealed class DocumentDefinition
    {
        public DocumentDefinition(string evidenceId, string name, EntityId item, ItemMass mass, EntityId author, KnowledgeKey key, string text, long writtenAt,
            string itemName = null, bool canBeSubmitted = true)
        {
            if (string.IsNullOrEmpty(evidenceId) || string.IsNullOrEmpty(name) || !item.IsValid || item == author
                || !key.IsValid || string.IsNullOrEmpty(text) || writtenAt > 0)
                throw new ArgumentException("Invalid document definition.");
            EvidenceId = evidenceId; Name = name; Item = item; Mass = mass; Author = author; Key = key; Text = text; WrittenAt = writtenAt;
            ItemName = string.IsNullOrEmpty(itemName) ? name : itemName; CanBeSubmitted = canBeSubmitted;
        }

        /// <summary>Content id of the evidence: a formal E_001~035 (ADR-642) or a test id.</summary>
        public string EvidenceId { get; }
        public string Name { get; }

        /// <summary>What the item itself is called; the record's name unless the item carries several records.</summary>
        public string ItemName { get; }
        public EntityId Item { get; }
        public ItemMass Mass { get; }

        /// <summary>Who wrote it; None when nobody knows (ADR-650).</summary>
        public EntityId Author { get; }

        /// <summary>The speaker of its claim: the writer, or the document itself when that is not known.</summary>
        public EntityId Source => Author.IsValid ? Author : Item;
        public KnowledgeKey Key { get; }
        public string Text { get; }

        /// <summary>Signed milliseconds relative to loop start (Historical: not after the start).</summary>
        public long WrittenAt { get; }

        /// <summary>False for the protagonist's own belongings, which no assessor takes (ADR-642).</summary>
        public bool CanBeSubmitted { get; }
    }

    /// <summary>What an NPC says when the protagonist asks (ADR-605). It is a claim, true or not; nothing marks it as a lie.</summary>
    public sealed class TestimonyDefinition
    {
        public TestimonyDefinition(EntityId npc, KnowledgeKey key, string text, KnowledgeTemporalScope scope, long occurrenceTime, GameTime availableFrom,
            GameTime? availableUntil = null, EntityId heardFrom = default)
        {
            if (!npc.IsValid || !key.IsValid || string.IsNullOrEmpty(text) || !Enum.IsDefined(typeof(KnowledgeTemporalScope), scope)
                || scope == KnowledgeTemporalScope.Predictive || availableUntil <= availableFrom || heardFrom == npc
                || (scope == KnowledgeTemporalScope.Historical ? occurrenceTime > 0 : occurrenceTime < 0 || occurrenceTime > availableFrom.Milliseconds))
                throw new ArgumentException("Invalid testimony definition.");
            Npc = npc; Key = key; Text = text; Scope = scope; OccurrenceTime = occurrenceTime; AvailableFrom = availableFrom;
            AvailableUntil = availableUntil; HeardFrom = heardFrom;
        }

        public EntityId Npc { get; }
        public KnowledgeKey Key { get; }
        public string Text { get; }
        public KnowledgeTemporalScope Scope { get; }
        public long OccurrenceTime { get; }

        /// <summary>Before this game time the NPC gives no answer (TestimonyUnavailable).</summary>
        public GameTime AvailableFrom { get; }

        /// <summary>From this game time on the NPC gives no answer any more (ADR-624); null when it always does.</summary>
        public GameTime? AvailableUntil { get; }

        /// <summary>
        /// The NPC whose testimony this one repeats (ADR-624), or None for the NPC's own. The other actually says it to this NPC
        /// once, from <see cref="AvailableFrom"/> on while both can talk; until then this NPC has nothing to tell.
        /// </summary>
        public EntityId HeardFrom { get; }
        public bool IsHearsay => HeardFrom.IsValid;
        public bool IsAvailableAt(GameTime time) => time >= AvailableFrom && !(time >= AvailableUntil);
    }

    /// <summary>
    /// A moment the protagonist can actually see (ADR-605): an NPC doing the activity of one routine step, within the
    /// profile's radius and line of sight of the protagonist's recorded position. Recorded at most once per loop.
    /// With an awareness it is a private moment (ADR-617): the NPC does it only while it notices nobody.
    /// </summary>
    public sealed class SightingDefinition
    {
        public SightingDefinition(EntityId npc, int step, KnowledgeKey key, string text, PerceptionProfile profile, PerceptionProfile awareness = null)
        {
            if (!npc.IsValid || step < 0 || !key.IsValid || string.IsNullOrEmpty(text) || profile == null)
                throw new ArgumentException("Invalid sighting definition.");
            Npc = npc; Step = step; Key = key; Text = text; Profile = profile; Awareness = awareness;
        }

        public EntityId Npc { get; }
        public int Step { get; }
        public KnowledgeKey Key { get; }
        public string Text { get; }
        public PerceptionProfile Profile { get; }

        /// <summary>How the NPC itself looks out for others during a private moment; null for an ordinary activity.</summary>
        public PerceptionProfile Awareness { get; }

        public bool IsPrivate => Awareness != null;
    }

    /// <summary>
    /// What an NPC's memory of one routine step feels like when it is read (AB_004, ADR-615): hazy, without an exact time.
    /// It can be read only after the NPC actually arrived at that step.
    /// </summary>
    public sealed class MemoryDefinition
    {
        public MemoryDefinition(EntityId npc, int step, KnowledgeKey key, string text)
        {
            if (!npc.IsValid || step < 0 || !key.IsValid || string.IsNullOrEmpty(text))
                throw new ArgumentException("Invalid memory definition.");
            Npc = npc; Step = step; Key = key; Text = text;
        }

        public EntityId Npc { get; }
        public int Step { get; }
        public KnowledgeKey Key { get; }
        public string Text { get; }
    }

    /// <summary>The old memory AB_004's chosen object gives once (GDD 5.2 "책의 오래된 기억", ADR-615), from before the loop.</summary>
    public sealed class OldMemoryDefinition
    {
        public OldMemoryDefinition(EntityId owner, KnowledgeKey key, string text, long occurrenceTime)
        {
            if (!owner.IsValid || !key.IsValid || string.IsNullOrEmpty(text) || occurrenceTime > 0)
                throw new ArgumentException("Invalid old memory definition.");
            Owner = owner; Key = key; Text = text; OccurrenceTime = occurrenceTime;
        }

        /// <summary>Whose memory it is.</summary>
        public EntityId Owner { get; }
        public KnowledgeKey Key { get; }
        public string Text { get; }

        /// <summary>Signed milliseconds relative to loop start (Historical: not after the start).</summary>
        public long OccurrenceTime { get; }
    }

    /// <summary>
    /// The afterimage one routine step of an NPC leaves at its place (AB_003, ADR-616): what could be seen there, without a
    /// reason or an exact time. It exists only after the NPC actually arrived and left.
    /// </summary>
    public sealed class AfterimageDefinition
    {
        public AfterimageDefinition(EntityId npc, int step, KnowledgeKey key, string text)
        {
            if (!npc.IsValid || step < 0 || !key.IsValid || string.IsNullOrEmpty(text))
                throw new ArgumentException("Invalid afterimage definition.");
            Npc = npc; Step = step; Key = key; Text = text;
        }

        public EntityId Npc { get; }
        public int Step { get; }
        public KnowledgeKey Key { get; }
        public string Text { get; }
    }

    /// <summary>The loop's investigation content (ADR-605, ADR-615, ADR-616): documents, testimonies, sightings, memories, afterimages and the provisional reach.</summary>
    public sealed class InvestigationDefinition
    {
        /// <summary>Provisional reach of talking and reading, metres (same as the start-room choice distance, ADR-601).</summary>
        public const float DefaultReach = 2.5f;

        public InvestigationDefinition(IEnumerable<DocumentDefinition> documents, IEnumerable<TestimonyDefinition> testimonies,
            IEnumerable<SightingDefinition> sightings, float reach = DefaultReach, IEnumerable<MemoryDefinition> memories = null, OldMemoryDefinition oldMemory = null,
            IEnumerable<AfterimageDefinition> afterimages = null, CaseDefinition @case = null,
            IReadOnlyDictionary<EntityId, string> personNames = null, IEnumerable<DialogueTopicDefinition> topics = null)
        {
            var docs = Copy(documents); var talks = Copy(testimonies); var seen = Copy(sightings);
            if (!(reach > 0) || float.IsInfinity(reach)) throw new ArgumentException("Invalid reach.");
            var items = new HashSet<EntityId>(); var keys = new HashSet<KnowledgeKey>(); var evidence = new HashSet<string>(StringComparer.Ordinal);
            foreach (var d in docs)
            {
                if (!keys.Add(d.Key) || !evidence.Add(d.EvidenceId)) throw new ArgumentException("Duplicate document.");
                if (items.Add(d.Item)) continue;
                // ADR-642: records on one item describe the same item, and handing it over would name no single one of them.
                var first = docs.Find(o => o.Item == d.Item);
                if (first.CanBeSubmitted || d.CanBeSubmitted || first.Mass != d.Mass || first.ItemName != d.ItemName)
                    throw new ArgumentException("Records on one item must share its name and mass and cannot be submitted.");
            }
            var npcs = new HashSet<EntityId>();
            foreach (var t in talks) if (!npcs.Add(t.Npc) || !keys.Add(t.Key)) throw new ArgumentException("Duplicate testimony.");
            foreach (var t in talks)
            {
                if (!t.IsHearsay) continue;
                var origin = talks.Find(o => o.Npc == t.HeardFrom);
                if (origin == null || origin.IsHearsay || !origin.IsAvailableAt(t.AvailableFrom) || origin.Scope != t.Scope || origin.OccurrenceTime != t.OccurrenceTime)
                    throw new ArgumentException("Hearsay must repeat another NPC's own testimony while it is available.");
            }
            var steps = new HashSet<(EntityId, int, bool)>();
            foreach (var s in seen) if (!steps.Add((s.Npc, s.Step, s.IsPrivate)) || !keys.Add(s.Key)) throw new ArgumentException("Duplicate sighting.");
            var recalled = Copy(memories); var remembered = new HashSet<(EntityId, int)>();
            foreach (var m in recalled) if (!remembered.Add((m.Npc, m.Step)) || !keys.Add(m.Key)) throw new ArgumentException("Duplicate memory.");
            if (oldMemory != null && !keys.Add(oldMemory.Key)) throw new ArgumentException("Duplicate memory.");
            var past = Copy(afterimages); var places = new HashSet<(EntityId, int)>();
            foreach (var a in past) if (!places.Add((a.Npc, a.Step)) || !keys.Add(a.Key)) throw new ArgumentException("Duplicate afterimage.");
            if (@case != null)
            {
                // The assessor gives no testimony of its own, and the case must be provable with the authored documents (ADR-619).
                var authors = new HashSet<EntityId>();
                foreach (var d in docs) if (@case.Contradicts(d.Item)) authors.Add(d.Source);
                foreach (var item in @case.Contradicting) if (!docs.Exists(d => d.Item == item && d.CanBeSubmitted)) throw new ArgumentException("A case names an unknown document.");
                foreach (var key in @case.ContradictingRecords) if (!keys.Add(key)) throw new ArgumentException("A record needs its own key.");
                if (!talks.Exists(t => t.Npc == @case.Witness && !t.IsHearsay) || npcs.Contains(@case.Assessor) || !keys.Add(@case.VerdictKey) || authors.Count < @case.RequiredSources)
                    throw new ArgumentException("Invalid case.");
            }

            // ADR-651: an NPC has either topics or one testimony, and what it puts down is a document that lies at its authored place then.
            var dialogue = Copy(topics); var kept = new HashSet<EntityId>();
            for (var i = 0; i < dialogue.Count; i++)
            {
                var t = dialogue[i];
                if (dialogue.FindIndex(o => o.Id == t.Id) != i || !keys.Add(t.AnswerKey) || !keys.Add(t.ToldKey) || npcs.Contains(t.Npc) || @case?.Assessor == t.Npc
                    || (t.Shows != null && dialogue.FindAll(o => o.Npc == t.Npc && o.Shows == t.Shows).Count > 1) // it is learned once
                    || dialogue.FindAll(o => o.Npc == t.Npc).Count > MaxTopicsPerNpc) throw new ArgumentException("Duplicate or excess dialogue topic.");
                foreach (var id in t.After)
                {
                    var earlier = dialogue.FindIndex(o => o.Id == id);
                    if (earlier < 0 || earlier >= i || dialogue[earlier].Npc != t.Npc) throw new ArgumentException("A topic can only follow an earlier one of the same person.");
                }
                if ((t.Shows != null && !docs.Exists(d => d.EvidenceId == t.Shows)) || (t.Puts.IsValid && (!docs.Exists(d => d.Item == t.Puts) || !kept.Add(t.Puts))))
                    throw new ArgumentException("A topic names an unknown document.");
            }

            Topics = dialogue.AsReadOnly();
            var names = new Dictionary<EntityId, string>();
            if (personNames != null)
                foreach (var pair in personNames)
                {
                    if (!pair.Key.IsValid || string.IsNullOrEmpty(pair.Value)) throw new ArgumentException("Invalid person name.");
                    names.Add(pair.Key, pair.Value);
                }

            _personNames = names;
            Case = @case;
            Afterimages = past.AsReadOnly();
            Memories = recalled.AsReadOnly(); OldMemory = oldMemory;
            // The records of one item keep their authored order.
            var authored = new List<DocumentDefinition>(docs);
            docs.Sort((a, b) => a.Item != b.Item ? a.Item.CompareTo(b.Item) : authored.IndexOf(a).CompareTo(authored.IndexOf(b))); talks.Sort((a, b) => a.Npc.CompareTo(b.Npc));
            seen.Sort((a, b) => a.Npc != b.Npc ? a.Npc.CompareTo(b.Npc) : a.Step != b.Step ? a.Step.CompareTo(b.Step) : a.IsPrivate.CompareTo(b.IsPrivate));
            Documents = docs.AsReadOnly(); Testimonies = talks.AsReadOnly(); Sightings = seen.AsReadOnly(); Reach = reach;
        }

        private readonly Dictionary<EntityId, string> _personNames;

        /// <summary>The name shown for the person a piece of information came from (ADR-621), or null when none is authored.</summary>
        public string FindPersonName(EntityId person) => _personNames.TryGetValue(person, out var name) ? name : null;

        /// <summary>As many as the number keys the player chooses with (ADR-651; eight since ADR-653).</summary>
        public const int MaxTopicsPerNpc = 8;

        /// <summary>What can be brought up with the NPCs, in authored order (ADR-651).</summary>
        public IReadOnlyList<DialogueTopicDefinition> Topics { get; }
        public DialogueTopicDefinition FindTopic(string id) { foreach (var t in Topics) if (t.Id == id) return t; return null; }
        public bool HasTopics(EntityId npc) { foreach (var t in Topics) if (t.Npc == npc) return true; return false; }

        /// <summary>The topic with which a kept item is put down, or null when nobody keeps it at the start of a loop.</summary>
        public DialogueTopicDefinition FindKeeping(EntityId item) { foreach (var t in Topics) if (t.Puts.IsValid && t.Puts == item) return t; return null; }

        /// <summary>The named record on whatever item carries it.</summary>
        public DocumentDefinition FindEvidence(string evidenceId) { foreach (var d in Documents) if (d.EvidenceId == evidenceId) return d; return null; }

        /// <summary>The question an assessor judges (ADR-619), or null.</summary>
        public CaseDefinition Case { get; }
        public IReadOnlyList<DocumentDefinition> Documents { get; }
        public IReadOnlyList<TestimonyDefinition> Testimonies { get; }
        public IReadOnlyList<SightingDefinition> Sightings { get; }
        public float Reach { get; }
        public IReadOnlyList<MemoryDefinition> Memories { get; }
        public IReadOnlyList<AfterimageDefinition> Afterimages { get; }

        /// <summary>Null when the content has none.</summary>
        public OldMemoryDefinition OldMemory { get; }

        /// <summary>The item's first record, or null when it carries none.</summary>
        public DocumentDefinition FindDocument(EntityId item) { foreach (var d in Documents) if (d.Item == item) return d; return null; }
        /// <summary>The named record of the item. Without an evidence id, the item's only record; null when that names none or several.</summary>
        public DocumentDefinition FindDocument(EntityId item, string evidenceId)
        {
            var records = FindDocuments(item);
            if (evidenceId == null) return records.Count == 1 ? records[0] : null;
            foreach (var d in records) if (d.EvidenceId == evidenceId) return d;
            return null;
        }

        /// <summary>Every record the item carries, in authored order (ADR-642).</summary>
        public IReadOnlyList<DocumentDefinition> FindDocuments(EntityId item)
        {
            var records = new List<DocumentDefinition>();
            foreach (var d in Documents) if (d.Item == item) records.Add(d);
            return records.AsReadOnly();
        }

        public DocumentDefinition FindDocument(KnowledgeKey key) { foreach (var d in Documents) if (d.Key == key) return d; return null; }
        public TestimonyDefinition FindTestimony(EntityId npc) { foreach (var t in Testimonies) if (t.Npc == npc) return t; return null; }

        public TestimonyDefinition FindTestimony(KnowledgeKey key) { foreach (var t in Testimonies) if (t.Key == key) return t; return null; }

        public MemoryDefinition FindMemory(EntityId npc, int step) { foreach (var m in Memories) if (m.Npc == npc && m.Step == step) return m; return null; }

        public AfterimageDefinition FindAfterimage(EntityId npc, int step) { foreach (var a in Afterimages) if (a.Npc == npc && a.Step == step) return a; return null; }

        private static List<T> Copy<T>(IEnumerable<T> source) where T : class
        {
            var list = new List<T>(source ?? Array.Empty<T>());
            if (list.Contains(null)) throw new ArgumentException("Definitions must not contain null.");
            return list;
        }
    }
}
