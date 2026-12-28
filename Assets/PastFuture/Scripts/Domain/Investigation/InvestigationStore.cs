using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Investigation
{
    /// <summary>The loop's actual document instance: the item and the claim of its written content (EvidenceInstance subset).</summary>
    public sealed class DocumentRecord
    {
        public DocumentRecord(EntityId item, string evidenceId, long claim)
        {
            if (!item.IsValid || string.IsNullOrEmpty(evidenceId) || claim <= 0) throw new ArgumentException("Invalid document record.");
            Item = item; EvidenceId = evidenceId; Claim = claim;
        }
        public EntityId Item { get; }
        public string EvidenceId { get; }
        public long Claim { get; }
    }

    /// <summary>The testimony an NPC actually gave this loop (first answer); later answers repeat the same claim.</summary>
    public sealed class TestimonyRecord
    {
        public TestimonyRecord(EntityId npc, long claim)
        {
            if (!npc.IsValid || claim <= 0) throw new ArgumentException("Invalid testimony record.");
            Npc = npc; Claim = claim;
        }
        public EntityId Npc { get; }
        public long Claim { get; }
    }

    /// <summary>One NPC actually told its testimony to another (ADR-624). The listener knows it only from here on.</summary>
    public sealed class RelayRecord
    {
        public RelayRecord(EntityId listener, EntityId speaker, GameTime at)
        {
            if (!listener.IsValid || !speaker.IsValid || listener == speaker) throw new ArgumentException("Invalid relay record.");
            Listener = listener; Speaker = speaker; At = at;
        }
        public EntityId Listener { get; }

        /// <summary>Whose testimony it is.</summary>
        public EntityId Speaker { get; }
        public GameTime At { get; }
    }

    /// <summary>The protagonist's actual sighting of an NPC's routine activity (one per definition per loop).</summary>
    public sealed class SightingRecord
    {
        public SightingRecord(EntityId npc, int step, bool isPrivate, long observation, long claim)
        {
            if (!npc.IsValid || step < 0 || observation <= 0 || claim <= 0) throw new ArgumentException("Invalid sighting record.");
            Npc = npc; Step = step; IsPrivate = isPrivate; Observation = observation; Claim = claim;
        }
        public EntityId Npc { get; }
        public int Step { get; }

        /// <summary>A private moment (ADR-617), not the step's ordinary activity.</summary>
        public bool IsPrivate { get; }
        public long Observation { get; }
        public long Claim { get; }
    }

    /// <summary>
    /// What the assessor actually received (ADR-619 SubmissionRecord subset): a document handed over as the real item, or
    /// another NPC's testimony passed on by word of mouth (no item). One per claim per loop.
    /// </summary>
    public sealed class SubmissionRecord
    {
        public SubmissionRecord(long claim, EntityId recipient, EntityId item, GameTime at)
        {
            if (claim <= 0 || !recipient.IsValid) throw new ArgumentException("Invalid submission record.");
            Claim = claim; Recipient = recipient; Item = item; At = at;
        }
        public long Claim { get; }
        public EntityId Recipient { get; }

        /// <summary>The handed-over item, or None for a statement.</summary>
        public EntityId Item { get; }
        public GameTime At { get; }
        public bool IsStatement => !Item.IsValid;
    }

    /// <summary>One topic the protagonist brought up in this loop (ADR-651), once however often it is repeated.</summary>
    public sealed class DialogueRecord
    {
        public DialogueRecord(string topic, EntityId npc, long answer, long told, GameTime at)
        {
            if (string.IsNullOrEmpty(topic) || !npc.IsValid || answer <= 0 || told < 0 || told == answer) throw new ArgumentException("Invalid dialogue record.");
            Topic = topic; Npc = npc; Answer = answer; Told = told; At = at;
        }
        public string Topic { get; }
        public EntityId Npc { get; }

        /// <summary>The claim of what the NPC said.</summary>
        public long Answer { get; }

        /// <summary>The claim the NPC was told, or that of the document it was shown; 0 when it learned nothing.</summary>
        public long Told { get; }
        public GameTime At { get; }
    }

    /// <summary>Loop-scoped investigation state (ADR-605). Changes only through <see cref="InvestigationOperations"/>.</summary>
    public sealed class InvestigationStore
    {
        private readonly SortedDictionary<long, DocumentRecord> _documents = new SortedDictionary<long, DocumentRecord>(); // By claim: one item can carry several (ADR-642).
        private readonly SortedDictionary<EntityId, TestimonyRecord> _testimonies = new SortedDictionary<EntityId, TestimonyRecord>();
        private readonly SortedDictionary<(long, int, bool), SightingRecord> _sightings = new SortedDictionary<(long, int, bool), SightingRecord>();
        private readonly SortedDictionary<long, SubmissionRecord> _submissions = new SortedDictionary<long, SubmissionRecord>();
        private readonly SortedDictionary<EntityId, RelayRecord> _relays = new SortedDictionary<EntityId, RelayRecord>();
        private readonly List<DialogueRecord> _dialogues = new List<DialogueRecord>();
        internal InvestigationStore() { }

        /// <summary>In the order they were brought up.</summary>
        public IReadOnlyList<DialogueRecord> Dialogues => new List<DialogueRecord>(_dialogues).AsReadOnly();
        public bool TryGetDialogue(string topic, out DialogueRecord record) { record = _dialogues.Find(d => d.Topic == topic); return record != null; }

        public IReadOnlyList<RelayRecord> Relays => new List<RelayRecord>(_relays.Values).AsReadOnly();
        public bool TryGetRelay(EntityId listener, out RelayRecord record) => _relays.TryGetValue(listener, out record);

        /// <summary>The speaker states the witness's testimony: as the witness itself, or as someone the witness told it to (ADR-624).</summary>
        public bool StatesTestimonyOf(EntityId speaker, EntityId witness) =>
            speaker == witness || (_relays.TryGetValue(speaker, out var relay) && relay.Speaker == witness);

        public IReadOnlyList<DocumentRecord> Documents => new List<DocumentRecord>(_documents.Values).AsReadOnly();
        public IReadOnlyList<TestimonyRecord> Testimonies => new List<TestimonyRecord>(_testimonies.Values).AsReadOnly();
        public IReadOnlyList<SightingRecord> Sightings => new List<SightingRecord>(_sightings.Values).AsReadOnly();
        public IReadOnlyList<SubmissionRecord> Submissions => new List<SubmissionRecord>(_submissions.Values).AsReadOnly();
        public bool TryGetSubmission(long claim, out SubmissionRecord record) => _submissions.TryGetValue(claim, out record);
        public bool TryGetDocument(EntityId item, string evidenceId, out DocumentRecord record)
        {
            foreach (var document in _documents.Values)
                if (document.Item == item && document.EvidenceId == evidenceId) { record = document; return true; }
            record = null;
            return false;
        }

        public bool TryGetDocument(long claim, out DocumentRecord record) => _documents.TryGetValue(claim, out record);
        public bool IsDocument(EntityId item)
        {
            foreach (var document in _documents.Values) if (document.Item == item) return true;
            return false;
        }
        public bool TryGetTestimony(EntityId npc, out TestimonyRecord record) => _testimonies.TryGetValue(npc, out record);
        public bool TryGetSighting(EntityId npc, int step, bool isPrivate, out SightingRecord record) => _sightings.TryGetValue((npc.Value, step, isPrivate), out record);

        internal void Add(DialogueRecord record) => _dialogues.Add(record);
        internal void Remove(DialogueRecord record) => _dialogues.Remove(record);
        internal void Add(SubmissionRecord record) => _submissions.Add(record.Claim, record);
        internal void Remove(SubmissionRecord record) => _submissions.Remove(record.Claim);
        internal void Add(RelayRecord record) => _relays.Add(record.Listener, record);
        internal void Remove(RelayRecord record) => _relays.Remove(record.Listener);
        internal void Add(DocumentRecord record) => _documents.Add(record.Claim, record);
        internal void Remove(DocumentRecord record) => _documents.Remove(record.Claim);
        internal void Add(TestimonyRecord record) => _testimonies.Add(record.Npc, record);
        internal void Remove(TestimonyRecord record) => _testimonies.Remove(record.Npc);
        internal void Add(SightingRecord record) => _sightings.Add((record.Npc.Value, record.Step, record.IsPrivate), record);
        internal void Remove(SightingRecord record) => _sightings.Remove((record.Npc.Value, record.Step, record.IsPrivate));
    }
}
