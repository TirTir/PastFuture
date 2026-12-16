using PastFuture.Domain.Persistence;

namespace PastFuture.Application.Persistence
{
    // Save DTOs of a session and its active loop (Handover 16-16 SaveEnvelope: SessionPersistentSnapshot,
    // ActiveLoopSnapshot, PendingTransitionRecord; ADR-588). Plain data, see WorldSnapshotData.

    public sealed class SessionSnapshotData
    {
        public string Session { get; set; }

        public ContentVersionData Content { get; set; }

        public int NextLoopSequence { get; set; }

        public long NextTransitionId { get; set; }

        public ArchiveRecordData[] Archive { get; set; }

        public PersistentKnowledgeData[] PersistentKnowledge { get; set; }
        public JournalData Journal { get; set; }
        public PredictionNotesData PredictionNotes { get; set; }

        /// <summary>Session schema 5 (ADR-607): endings of the finished loops; empty when none.</summary>
        public EndingData[] Endings { get; set; }

        /// <summary>A transition fixed or started and not yet activated (16-16 전환 복구 A/B), or null.</summary>
        public TransitionData PendingTransition { get; set; }

        public TransitionData LastTransition { get; set; }

        public LoopSnapshotData ActiveLoop { get; set; }
    }

    public sealed class LoopSnapshotData
    {
        public int Loop { get; set; }

        /// <summary>The generation that was saved; the loaded loop runs in the next one.</summary>
        public long ExecutionGeneration { get; set; }

        public ClockData Clock { get; set; }

        public long ExecutionSequence { get; set; }

        public long BoundaryCount { get; set; }

        public long LastIssuedCommandId { get; set; }

        public long LastCommandSequence { get; set; }

        public WorldSnapshotData World { get; set; }
    }
}
