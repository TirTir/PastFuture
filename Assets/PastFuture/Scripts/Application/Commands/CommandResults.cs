using PastFuture.Application.Simulation;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Application.Commands
{
    public enum CommandResultStatus
    {
        /// <summary>The handler carried the Command out; the world now satisfies it (it may have needed no change).</summary>
        Completed = 0,

        /// <summary>The Command was invalid against the latest state; nothing changed (16-4).</summary>
        Rejected = 1,

        /// <summary>The handler threw. The world commit, if it started, was undone by the world (ADR-577).</summary>
        Faulted = 2,
    }

    /// <summary>Why a Command was refused, at submission or at processing (ADR-579).</summary>
    public enum CommandRejection
    {
        None = 0,

        /// <summary>No payload, empty type or undefined source.</summary>
        Malformed = 1,

        /// <summary>The CommandId was not issued by this coordinator.</summary>
        InvalidCommandId = 2,

        /// <summary>No handler is registered for the CommandType.</summary>
        UnknownCommandType = 3,

        /// <summary>The payload is not what the handler of its type expects.</summary>
        InvalidPayload = 4,

        /// <summary>A presentation binding in the payload is no longer current (UNITY_T023).</summary>
        StaleBinding = 5,

        OutOfReach = 6,

        /// <summary>A Domain rule refused the change; see <see cref="CommandReceipt.Violation"/>.</summary>
        RuleViolation = 7,

        /// <summary>The world refused the change set as a whole (wrong loop, revision or time); see the commit status.</summary>
        CommitRefused = 8,

        /// <summary>
        /// The actor is not an Actor of this world: Player and NPC Commands need one, other sources may name none (ADR-581).
        /// Checked at submission and again at processing.
        /// </summary>
        UnknownActor = 9,

        /// <summary>The loop this coordinator served is no longer active (ended and replaced, ADR-585).</summary>
        LoopNotActive = 10,

        /// <summary>The loop's termination was requested; the world takes no more Player or NPC Commands (ADR-585).</summary>
        LoopTerminated = 11,

        /// <summary>The actor is dead (16-2 "실제 사망 이후 정상 행동 불가"). Checked at submission and processing.</summary>
        ActorDead = 12,

        /// <summary>This Command type is not accepted from that source (e.g. a debug death from the player).</summary>
        SourceNotAllowed = 13,

        /// <summary>A fixture injury disables this NPC's actions until a later recovery rule exists.</summary>
        ActorIncapacitated = 14,

        /// <summary>The actor is held in custody and cannot work doors (ADR-633).</summary>
        InCustody = 15,
    }

    /// <summary>What a handler reports back to the coordinator.</summary>
    public readonly struct CommandHandlerResult
    {
        private CommandHandlerResult(CommandResultStatus status, CommandRejection rejection, WorldRuleViolation violation)
        {
            Status = status;
            Rejection = rejection;
            Violation = violation;
        }

        public CommandResultStatus Status { get; }

        public CommandRejection Rejection { get; }

        public WorldRuleViolation Violation { get; }

        public static CommandHandlerResult Completed() =>
            new CommandHandlerResult(CommandResultStatus.Completed, CommandRejection.None, WorldRuleViolation.None);

        public static CommandHandlerResult Rejected(CommandRejection rejection, WorldRuleViolation violation = WorldRuleViolation.None) =>
            new CommandHandlerResult(CommandResultStatus.Rejected, rejection, violation);

        /// <summary>Completed for Committed/NoChange, else the matching rejection.</summary>
        public static CommandHandlerResult FromCommit(WorldCommitResult commit)
        {
            switch (commit.Status)
            {
                case WorldCommitStatus.Committed:
                case WorldCommitStatus.NoChange:
                    return Completed();
                case WorldCommitStatus.Rejected:
                    return Rejected(CommandRejection.RuleViolation, commit.Violation);
                default:
                    return Rejected(CommandRejection.CommitRefused);
            }
        }
    }

    /// <summary>
    /// The final result of one processed Command (Handover 16-4 CommandReceipt, ADR-052 title, ADR-579): the envelope
    /// (whose payload is the fingerprint), the result, the transaction it committed (0 if none), the game time and phase
    /// it was processed at, and its ExecutionSequence. Receipts are kept for the loop so a resubmission of the same
    /// request gets this receipt back instead of running twice.
    /// </summary>
    public sealed class CommandReceipt
    {
        internal CommandReceipt(
            CommandEnvelope command,
            CommandResultStatus status,
            CommandRejection rejection,
            WorldRuleViolation violation,
            WorldCommitStatus? commitStatus,
            long transactionId,
            GameTime processedTime,
            SimulationPhase phase,
            long executionSequence)
        {
            Command = command;
            Status = status;
            Rejection = rejection;
            Violation = violation;
            CommitStatus = commitStatus;
            TransactionId = transactionId;
            ProcessedTime = processedTime;
            Phase = phase;
            ExecutionSequence = executionSequence;
        }

        public CommandEnvelope Command { get; }

        public CommandId CommandId => Command.Id;

        public CommandResultStatus Status { get; }

        public CommandRejection Rejection { get; }

        public WorldRuleViolation Violation { get; }

        /// <summary>Status of the world commit the handler made, or null if it made none.</summary>
        public WorldCommitStatus? CommitStatus { get; }

        /// <summary>The committed transaction, 0 if the world did not change.</summary>
        public long TransactionId { get; }

        /// <summary>The game time at which the Command took effect (16-4 EffectiveGameTime / ProcessedTime).</summary>
        public GameTime ProcessedTime { get; }

        public SimulationPhase Phase { get; }

        /// <summary>Global processing order of this unit of work within the loop (16-3 ExecutionSequence).</summary>
        public long ExecutionSequence { get; }

        public bool IsCompleted => Status == CommandResultStatus.Completed;

        public override string ToString() =>
            Status == CommandResultStatus.Rejected
                ? $"{CommandId} Rejected({Rejection}{(Violation != WorldRuleViolation.None ? ":" + Violation : string.Empty)}) @{ProcessedTime} exec {ExecutionSequence}"
                : $"{CommandId} {Status} txn {TransactionId} @{ProcessedTime} exec {ExecutionSequence}";
    }

    public enum CommandSubmissionStatus
    {
        /// <summary>Accepted into the queue; it runs at the next processing boundary.</summary>
        Queued = 0,

        /// <summary>The same request with this ID is already waiting in the queue.</summary>
        AlreadyQueued = 1,

        /// <summary>The same request with this ID was already processed; its receipt is available.</summary>
        AlreadyProcessed = 2,

        /// <summary>This ID belongs to a different request. Nothing was queued.</summary>
        IdConflict = 3,

        /// <summary>Refused before queueing; see <see cref="CommandSubmission.Rejection"/>. No receipt is kept.</summary>
        Rejected = 4,
    }

    /// <summary>
    /// The answer to a submission: accepted into the queue is not the same as completed (16-4). Read the result later
    /// with <see cref="SimulationCoordinator.TryGetReceipt"/>.
    /// </summary>
    public readonly struct CommandSubmission
    {
        public CommandSubmission(CommandSubmissionStatus status, CommandId id, CommandRejection rejection)
        {
            Status = status;
            Id = id;
            Rejection = rejection;
        }

        public CommandSubmissionStatus Status { get; }

        public CommandId Id { get; }

        public CommandRejection Rejection { get; }

        /// <summary>The request is in the queue or already processed.</summary>
        public bool IsAccepted =>
            Status == CommandSubmissionStatus.Queued
            || Status == CommandSubmissionStatus.AlreadyQueued
            || Status == CommandSubmissionStatus.AlreadyProcessed;

        public override string ToString() =>
            Status == CommandSubmissionStatus.Rejected ? $"{Id} Rejected({Rejection})" : $"{Id} {Status}";
    }
}
