using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Knowledge
{
    /// <summary>A copy of the information visible to its owner. Contains no live handle or private provenance.</summary>
    public sealed class JournalSource : IEquatable<JournalSource>
    {
        public JournalSource(SessionId session, LoopId loop, EntityId owner, KnowledgeKey key, string value,
            EntityId speaker, GameTime acquiredAt, KnowledgeVerification verification,
            KnowledgeTemporalScope? scope, long occurrenceTime, long predictionNoteId = 0, int predictionFragmentIndex = -1)
        {
            if (!session.IsValid || !loop.IsValid || !owner.IsValid || !key.IsValid
                || predictionNoteId < 0 || (predictionNoteId == 0 ? predictionFragmentIndex != -1
                    : predictionFragmentIndex < 0 || predictionFragmentIndex >= PredictionNoteState.MaxFragments
                      || verification != KnowledgeVerification.Unverified || scope != KnowledgeTemporalScope.Predictive)
                || !Enum.IsDefined(typeof(KnowledgeVerification), verification)
                || (value == null ? speaker.IsValid || scope.HasValue || verification != KnowledgeVerification.Unverified || occurrenceTime != 0
                    : string.IsNullOrEmpty(value) || !speaker.IsValid || !scope.HasValue
                      || !Enum.IsDefined(typeof(KnowledgeTemporalScope), scope.Value)
                      || (scope.Value == KnowledgeTemporalScope.Historical ? occurrenceTime > 0 : occurrenceTime < 0)
                      || (scope.Value != KnowledgeTemporalScope.Predictive && occurrenceTime > acquiredAt.Milliseconds)))
                throw new ArgumentException("Invalid public journal source.");
            Session = session; Loop = loop; Owner = owner; Key = key; Value = value; Speaker = speaker;
            AcquiredAt = acquiredAt; Verification = verification; Scope = scope; OccurrenceTime = occurrenceTime;
            PredictionNoteId = predictionNoteId; PredictionFragmentIndex = predictionFragmentIndex;
        }

        public SessionId Session { get; }
        public LoopId Loop { get; }
        public EntityId Owner { get; }
        public KnowledgeKey Key { get; }
        public string Value { get; }
        public EntityId Speaker { get; }
        public GameTime AcquiredAt { get; }
        public KnowledgeVerification Verification { get; }
        public KnowledgeTemporalScope? Scope { get; }
        public long OccurrenceTime { get; }
        public long PredictionNoteId { get; }
        public int PredictionFragmentIndex { get; }
        public bool Equals(JournalSource other) => other != null && Session == other.Session && Loop == other.Loop
            && Owner == other.Owner && Key == other.Key && Value == other.Value && Speaker == other.Speaker
            && AcquiredAt == other.AcquiredAt && Verification == other.Verification && Scope == other.Scope && OccurrenceTime == other.OccurrenceTime
            && PredictionNoteId == other.PredictionNoteId && PredictionFragmentIndex == other.PredictionFragmentIndex;
        public override bool Equals(object obj) => Equals(obj as JournalSource);
        public override int GetHashCode() => Key.GetHashCode() ^ Loop.GetHashCode() ^ AcquiredAt.GetHashCode();
    }

    /// <summary>Kind of a Session journal entry (saved values, ADR-605).</summary>
    public enum JournalEntryKind { Memo = 1, Hypothesis = 2 }

    /// <summary>The player's own judgement of a hypothesis. Never computed or checked against the truth (ADR-605).</summary>
    public enum HypothesisStatus { None = 0, Considering = 1, Supported = 2, Rejected = 3 }

    public sealed class JournalEntry
    {
        /// <summary>A hypothesis links this many known pieces of information (ADR-605, provisional).</summary>
        public const int MinHypothesisLinks = 2, MaxHypothesisLinks = 4;

        public JournalEntry(long id, long revision, EntityId owner, string title, string body,
            LoopId createdLoop, GameTime createdAt, LoopId updatedLoop, GameTime updatedAt, JournalSource source = null,
            JournalEntryKind kind = JournalEntryKind.Memo, HypothesisStatus status = HypothesisStatus.None, IEnumerable<JournalSource> links = null)
        {
            var copy = new List<JournalSource>(links ?? Array.Empty<JournalSource>());
            if (id < 1 || revision < 1 || !owner.IsValid || title == null || title.Length > JournalState.MaxTitleLength
                || string.IsNullOrWhiteSpace(body) || body.Length > JournalState.MaxBodyLength
                || !createdLoop.IsValid || updatedLoop.Sequence < createdLoop.Sequence
                || (updatedLoop == createdLoop && updatedAt < createdAt)
                || (source != null && !Precedes(source, owner, createdLoop, createdAt)))
                throw new ArgumentException("Invalid journal entry.");
            if (kind == JournalEntryKind.Memo ? status != HypothesisStatus.None || copy.Count != 0
                : kind != JournalEntryKind.Hypothesis || source != null || status == HypothesisStatus.None || !Enum.IsDefined(typeof(HypothesisStatus), status)
                  || copy.Count < MinHypothesisLinks || copy.Count > MaxHypothesisLinks)
                throw new ArgumentException("Invalid journal entry kind, status or links.");
            for (var i = 0; i < copy.Count; i++)
            {
                if (copy[i] == null || !Precedes(copy[i], owner, createdLoop, createdAt)) throw new ArgumentException("Invalid hypothesis link.");
                for (var j = 0; j < i; j++) if (copy[j].Equals(copy[i])) throw new ArgumentException("A hypothesis links the same information twice.");
            }
            Id = id; Revision = revision; Owner = owner; Title = title; Body = body;
            CreatedLoop = createdLoop; CreatedAt = createdAt; UpdatedLoop = updatedLoop; UpdatedAt = updatedAt; Source = source;
            Kind = kind; Status = status; Links = copy.AsReadOnly();
        }

        private static bool Precedes(JournalSource source, EntityId owner, LoopId loop, GameTime time) =>
            source.Owner == owner && source.Loop.Sequence <= loop.Sequence && (source.Loop != loop || source.AcquiredAt <= time);

        public JournalEntryKind Kind { get; }
        public HypothesisStatus Status { get; }

        /// <summary>Value copies of the known information a hypothesis connects (empty for a memo).</summary>
        public IReadOnlyList<JournalSource> Links { get; }
        public long Id { get; }
        public long Revision { get; }
        public EntityId Owner { get; }
        public string Title { get; }
        public string Body { get; }
        public LoopId CreatedLoop { get; }
        public GameTime CreatedAt { get; }
        public LoopId UpdatedLoop { get; }
        public GameTime UpdatedAt { get; }
        public JournalSource Source { get; }
    }

    /// <summary>Immutable Session record. Only the Session writer replaces its authoritative instance (ADR-604).</summary>
    public sealed class JournalState
    {
        public const int MaxEntries = 200;
        public const int MaxTitleLength = 80;
        public const int MaxBodyLength = 2000;
        public static JournalState Empty => new JournalState(1, 0, Array.Empty<JournalEntry>());

        public JournalState(long nextId, long revision, IEnumerable<JournalEntry> entries)
        {
            if (nextId < 1 || revision < 0 || entries == null) throw new ArgumentException("Invalid journal counters.");
            var copy = new List<JournalEntry>(entries);
            if (copy.Count > MaxEntries || revision < nextId - 1 || revision < copy.Count)
                throw new ArgumentException("Invalid journal size or revision.");
            var ids = new HashSet<long>();
            foreach (var entry in copy)
                if (entry == null || entry.Id >= nextId || entry.Revision > revision || !ids.Add(entry.Id))
                    throw new ArgumentException("Invalid journal ids or revisions.");
            copy.Sort((a, b) => a.Id.CompareTo(b.Id));
            Entries = copy.AsReadOnly(); NextId = nextId; Revision = revision;
        }

        public long NextId { get; }
        public long Revision { get; }
        public IReadOnlyList<JournalEntry> Entries { get; }
        public JournalEntry Find(long id)
        {
            foreach (var entry in Entries) if (entry.Id == id) return entry;
            return null;
        }

        /// <summary>Pure value construction, never changes this state or a running session.</summary>
        public JournalState WithEntry(JournalEntry entry)
        {
            var entries = new List<JournalEntry>(Entries);
            var old = Find(entry.Id);
            if (old == null && entry.Id != NextId) throw new ArgumentException("New journal id must follow the allocator.");
            if (old != null) entries.Remove(old);
            entries.Add(entry);
            return new JournalState(old == null ? checked(NextId + 1) : NextId, checked(Revision + 1), entries);
        }

        public JournalState Without(long id)
        {
            var old = Find(id) ?? throw new ArgumentException("Journal entry does not exist.");
            var entries = new List<JournalEntry>(Entries); entries.Remove(old);
            return new JournalState(NextId, checked(Revision + 1), entries);
        }
    }
}
