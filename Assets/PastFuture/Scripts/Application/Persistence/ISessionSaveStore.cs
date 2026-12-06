namespace PastFuture.Application.Persistence
{
    public enum SaveCommitStatus
    {
        /// <summary>A new generation is committed (HEAD points at it).</summary>
        Committed = 1,

        /// <summary>The store moved on since the snapshot's parent: an old request may not overwrite it (SAVE_T032).</summary>
        Conflict = 2,

        /// <summary>Writing failed; the last committed generation is unchanged (SAVE_T022~T026).</summary>
        Failed = 3,

        /// <summary>The committed save is of a newer format this build does not support; it is not overwritten (SAVE_T047).</summary>
        Unsupported = 4,
    }

    public enum SaveLoadStatus
    {
        Loaded = 1,

        /// <summary>Nothing was ever committed.</summary>
        NoSave = 2,

        /// <summary>A file's length or hash, the manifest or a commit record does not match (SAVE_T028, SAVE_T030).</summary>
        Corrupt = 3,

        /// <summary>A required file of the generation is missing (SAVE_T029).</summary>
        MissingFile = 4,

        /// <summary>A newer format or schema than this build supports (SAVE_T047).</summary>
        Unsupported = 5,

        /// <summary>Reading failed for another reason.</summary>
        Failed = 6,
    }

    public sealed class SaveCommitResult
    {
        public SaveCommitResult(SaveCommitStatus status, long generation, string error)
        {
            Status = status;
            Generation = generation;
            Error = error;
        }

        public SaveCommitStatus Status { get; }

        /// <summary>The new generation when committed; otherwise the generation that stays current (0 if none).</summary>
        public long Generation { get; }

        public string Error { get; }

        public bool IsCommitted => Status == SaveCommitStatus.Committed;

        public override string ToString() => Error == null ? $"{Status} gen {Generation}" : $"{Status} gen {Generation}: {Error}";
    }

    public sealed class SaveLoadResult
    {
        public SaveLoadResult(SaveLoadStatus status, SessionSnapshotData snapshot, long generation, bool recoveredWithoutHead, string error)
        {
            Status = status;
            Snapshot = snapshot;
            Generation = generation;
            RecoveredWithoutHead = recoveredWithoutHead;
            Error = error;
        }

        public SaveLoadStatus Status { get; }

        public SessionSnapshotData Snapshot { get; }

        public long Generation { get; }

        /// <summary>True if HEAD was missing or damaged and the generation was found by its commit record (16-16).</summary>
        public bool RecoveredWithoutHead { get; }

        public string Error { get; }

        public bool IsLoaded => Status == SaveLoadStatus.Loaded;

        public override string ToString() => Error == null ? $"{Status} gen {Generation}" : $"{Status} gen {Generation}: {Error}";
    }

    /// <summary>
    /// Durable storage of one session's save generations (Handover 16-16 IAtomicStorageBackend role, ADR-588). A commit
    /// either makes a complete new generation current or leaves the current one as it was; reading checks integrity
    /// before returning anything. Implemented in Infrastructure (files); the Application only sees snapshots.
    /// </summary>
    public interface ISessionSaveStore
    {
        /// <summary>The committed generation HEAD points at, 0 if none (reads the store).</summary>
        long ReadHeadGeneration();

        /// <summary>
        /// Commits <paramref name="snapshot"/> as the next generation if the current one is still
        /// <paramref name="expectedParentGeneration"/> (0 for the first).
        /// </summary>
        SaveCommitResult Commit(SessionSnapshotData snapshot, string reason, long expectedParentGeneration);

        /// <summary>The current generation, checked. Never falls back to an older generation by itself.</summary>
        SaveLoadResult LoadCurrent();
    }
}
