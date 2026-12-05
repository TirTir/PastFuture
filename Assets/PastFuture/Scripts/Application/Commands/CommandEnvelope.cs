using System;
using System.Collections.Generic;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Time;

namespace PastFuture.Application.Commands
{
    /// <summary>
    /// One accepted Command (Handover 16-4 CommandEnvelope, ADR-579 subset). Kept: CommandId, CommandType, LoopId,
    /// SourceType, ActorId, RequestedTime, SequenceNumber, CauseReferences, Payload. The effective game time is the
    /// boundary at which it is processed and is recorded on the <see cref="CommandReceipt"/>. Not yet:
    /// ExecutionGeneration (Loop lifecycle, M2 step 4/6), CorrelationId, ExpectedStateVersions. Created only by the
    /// SimulationCoordinator when it accepts a submission.
    /// </summary>
    public sealed class CommandEnvelope
    {
        private readonly CauseRef[] _causes;

        internal CommandEnvelope(
            CommandId id,
            LoopId loop,
            CommandSource source,
            EntityId actor,
            GameTime requestedTime,
            long sequenceNumber,
            IEnumerable<CauseRef> causes,
            ICommandPayload payload,
            bool submittedDuringProcessing)
        {
            Id = id;
            Loop = loop;
            Source = source;
            Actor = actor;
            RequestedTime = requestedTime;
            SequenceNumber = sequenceNumber;
            _causes = causes == null ? Array.Empty<CauseRef>() : new List<CauseRef>(causes).ToArray();
            Payload = payload;
            SubmittedDuringProcessing = submittedDuringProcessing;
        }

        public CommandId Id { get; }

        public string CommandType => Payload.CommandType;

        public LoopId Loop { get; }

        public CommandSource Source { get; }

        /// <summary>The acting entity, or None (physics, system).</summary>
        public EntityId Actor { get; }

        /// <summary>Committed game time when the Command was accepted into the queue.</summary>
        public GameTime RequestedTime { get; }

        /// <summary>Order of acceptance within the loop; the tie-breaker within a phase (16-3).</summary>
        public long SequenceNumber { get; }

        public IReadOnlyList<CauseRef> Causes => _causes;

        public ICommandPayload Payload { get; }

        /// <summary>
        /// Submitted by a handler or subscriber while a boundary was processed. Such Commands run only at the next
        /// boundary of the simulation itself (exact event time or heartbeat), never in a frame pass, so the history does
        /// not depend on how real time was split into frames (ADR-580).
        /// </summary>
        public bool SubmittedDuringProcessing { get; }

        /// <summary>True if a resubmission with these values is the same request (duplicate), not a conflict.</summary>
        public bool IsSameRequest(CommandSource source, EntityId actor, ICommandPayload payload) =>
            Source == source && Actor == actor && payload != null && Payload.Equals(payload);

        public override string ToString() => $"{Id} {CommandType} {Source} {Actor} seq {SequenceNumber} @{RequestedTime}";
    }
}
