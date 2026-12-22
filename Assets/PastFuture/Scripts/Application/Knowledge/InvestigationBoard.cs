using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Time;

namespace PastFuture.Application.Knowledge
{
    /// <summary>How exactly the owner knows when the content of a card took place (ADR-621).</summary>
    public enum BoardTimeKind
    {
        Unknown = 0,
        /// <summary>Before its loop began. How long before is not shown: some old memories say that nobody can tell.</summary>
        BeforeLoop = 1,
        /// <summary>Another person's memory or an afterimage: only the hour (ADR-615, ADR-616).</summary>
        AboutHour = 2,
        /// <summary>What the speaker states, not when anything really took place.</summary>
        Stated = 3,
        /// <summary>Seen by the owner, or stamped by a device.</summary>
        Recorded = 4,
        Predicted = 5,
    }

    /// <summary>One piece of known information laid out for comparison. It never says whether the content is true.</summary>
    public sealed class BoardCard
    {
        internal BoardCard(JournalSource source, LoopId currentLoop, string speakerName, KnowledgeKey repeats = default)
        {
            Repeats = repeats;
            Source = source;
            IsOwn = source.Speaker == source.Owner;
            SpeakerName = IsOwn ? null : speakerName;
            IsPastLoop = source.Loop != currentLoop;
            TimeKind = KindOf(source);
            if (TimeKind != BoardTimeKind.Unknown && TimeKind != BoardTimeKind.BeforeLoop)
                Time = new GameTime(TimeKind == BoardTimeKind.AboutHour
                    ? source.OccurrenceTime - (source.OccurrenceTime % GameTime.MillisecondsPerHour) : source.OccurrenceTime);
        }

        public JournalSource Source { get; }

        /// <summary>The information this one only repeats (ADR-624), or none.</summary>
        internal KnowledgeKey Repeats { get; }

        /// <summary>The owner's own sight, device reading or prediction; no other person stated it.</summary>
        public bool IsOwn { get; }

        /// <summary>Who stated, wrote or remembers it; null when it is the owner's own or the name is not known.</summary>
        public string SpeakerName { get; }
        public bool IsPastLoop { get; }
        public bool IsPrediction => Source.PredictionNoteId > 0;
        public BoardTimeKind TimeKind { get; }

        /// <summary>Only meaningful when <see cref="TimeKind"/> is neither Unknown nor BeforeLoop.</summary>
        public GameTime Time { get; }

        private static BoardTimeKind KindOf(JournalSource source)
        {
            if (!source.Scope.HasValue) return BoardTimeKind.Unknown;
            if (source.Scope == KnowledgeTemporalScope.Historical) return BoardTimeKind.BeforeLoop;
            if (source.Scope == KnowledgeTemporalScope.Predictive) return BoardTimeKind.Predicted;
            switch (source.Verification)
            {
                case KnowledgeVerification.Recalled:
                case KnowledgeVerification.Afterimage: return BoardTimeKind.AboutHour;
                case KnowledgeVerification.DirectObservation:
                case KnowledgeVerification.DeviceRecord: return BoardTimeKind.Recorded;
                default: return BoardTimeKind.Stated;
            }
        }
    }

    public enum BoardRelation
    {
        /// <summary>The cards come from one person, so they are not independent of each other.</summary>
        SamePerson = 1,
        /// <summary>The same information, obtained more than once: again, or by way of someone who repeats it (ADR-624).</summary>
        SameInformation = 2,
    }

    /// <summary>Cards that share a source. The board never reports a contradiction, an agreement or independence.</summary>
    public sealed class BoardNotice
    {
        internal BoardNotice(BoardRelation relation, IReadOnlyList<int> cards) { Relation = relation; Cards = cards; }
        public BoardRelation Relation { get; }

        /// <summary>Zero-based positions on the board.</summary>
        public IReadOnlyList<int> Cards { get; }
    }

    /// <summary>
    /// A read-only comparison of up to four things the protagonist knows (ADR-621, Handover 16-10 Investigation Board).
    /// Nothing here is saved, judged or written back to the world, the knowledge or the journal.
    /// </summary>
    public sealed class InvestigationBoard
    {
        public const int MaxCards = JournalEntry.MaxHypothesisLinks;

        internal InvestigationBoard(IReadOnlyList<BoardCard> cards)
        {
            Cards = cards;
            var notices = new List<BoardNotice>();
            Group(cards, BoardRelation.SamePerson, notices);
            Group(cards, BoardRelation.SameInformation, notices);
            Notices = notices.AsReadOnly();
        }

        public IReadOnlyList<BoardCard> Cards { get; }
        public IReadOnlyList<BoardNotice> Notices { get; }

        private static void Group(IReadOnlyList<BoardCard> cards, BoardRelation relation, List<BoardNotice> notices)
        {
            var grouped = new HashSet<int>();
            for (var i = 0; i < cards.Count; i++)
            {
                if (grouped.Contains(i)) continue;
                var group = new List<int> { i };
                for (var j = i + 1; j < cards.Count; j++)
                    if (Shares(cards[i], cards[j], relation)) { group.Add(j); grouped.Add(j); }
                if (group.Count > 1) notices.Add(new BoardNotice(relation, group.AsReadOnly()));
            }
        }

        private static KnowledgeKey Origin(BoardCard card) => card.Repeats.IsValid ? card.Repeats : card.Source.Key;

        private static bool Shares(BoardCard a, BoardCard b, BoardRelation relation)
        {
            if (a.Source.Value == null || b.Source.Value == null) return false;
            if (relation == BoardRelation.SamePerson) return !a.IsOwn && !b.IsOwn && a.Source.Speaker == b.Source.Speaker;
            // A prediction that looks like something known is not a confirmation of it (ADR-611).
            return !a.IsPrediction && !b.IsPrediction && ((a.Source.Key == b.Source.Key && a.Source.Value == b.Source.Value) || (a.Repeats.IsValid || b.Repeats.IsValid) && Origin(a) == Origin(b));
        }
    }
}
