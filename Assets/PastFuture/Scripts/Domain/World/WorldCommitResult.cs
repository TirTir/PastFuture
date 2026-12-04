using System;
using System.Collections.Generic;

namespace PastFuture.Domain.World
{
    public enum WorldCommitStatus
    {
        /// <summary>Every operation applied; the revision went up by one.</summary>
        Committed = 0,

        /// <summary>Every operation was valid but none changed anything; the revision is unchanged (16-2).</summary>
        NoChange = 1,

        /// <summary>An operation broke a rule; nothing changed.</summary>
        Rejected = 2,

        /// <summary>The set was planned against another revision; nothing changed.</summary>
        RevisionConflict = 3,

        /// <summary>The set belongs to another loop; nothing changed.</summary>
        WrongLoop = 4,

        /// <summary>The set's game time is earlier than the world's last commit; a late change does not rewrite the past (16-4).</summary>
        TimeBehindWorld = 5,
    }

    public readonly struct WorldCommitResult
    {
        private static readonly IReadOnlyList<WorldEvent> NoEvents = Array.Empty<WorldEvent>();

        private readonly IReadOnlyList<WorldEvent> _events;

        private WorldCommitResult(
            WorldCommitStatus status,
            long transactionId,
            long revision,
            int failedOperationIndex,
            WorldRuleViolation violation,
            IReadOnlyList<WorldEvent> events)
        {
            Status = status;
            TransactionId = transactionId;
            Revision = revision;
            FailedOperationIndex = failedOperationIndex;
            Violation = violation;
            _events = events;
        }

        public WorldCommitStatus Status { get; }

        /// <summary>Assigned only when <see cref="Status"/> is Committed, else 0.</summary>
        public long TransactionId { get; }

        /// <summary>The world revision after this call.</summary>
        public long Revision { get; }

        /// <summary>Index of the refused operation when Rejected, else -1.</summary>
        public int FailedOperationIndex { get; }

        public WorldRuleViolation Violation { get; }

        /// <summary>The facts the committed transaction produced; empty otherwise.</summary>
        public IReadOnlyList<WorldEvent> Events => _events ?? NoEvents;

        public bool IsCommitted => Status == WorldCommitStatus.Committed;

        /// <summary>Committed or NoChange: the world now satisfies the plan.</summary>
        public bool Succeeded => Status == WorldCommitStatus.Committed || Status == WorldCommitStatus.NoChange;

        internal static WorldCommitResult Committed(long transactionId, long revision, IReadOnlyList<WorldEvent> events) =>
            new WorldCommitResult(WorldCommitStatus.Committed, transactionId, revision, -1, WorldRuleViolation.None, events);

        internal static WorldCommitResult Unchanged(long revision) =>
            new WorldCommitResult(WorldCommitStatus.NoChange, 0, revision, -1, WorldRuleViolation.None, null);

        internal static WorldCommitResult Refused(WorldCommitStatus status, long revision) =>
            new WorldCommitResult(status, 0, revision, -1, WorldRuleViolation.None, null);

        internal static WorldCommitResult RejectedAt(int operationIndex, WorldRuleViolation violation, long revision) =>
            new WorldCommitResult(WorldCommitStatus.Rejected, 0, revision, operationIndex, violation, null);

        public override string ToString() =>
            Status == WorldCommitStatus.Rejected
                ? $"Rejected(op {FailedOperationIndex}: {Violation}) r{Revision}"
                : $"{Status} txn {TransactionId} r{Revision}";
    }
}
