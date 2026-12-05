using System;
using System.Collections.Generic;
using PastFuture.Application.Commands;
using PastFuture.Application.Entities;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Physics;

namespace PastFuture.Application.Physics
{
    /// <summary>
    /// Hands the Domain's one-time physical effects to the physics adapter and takes its report back (ADR-584): the adapter
    /// reads <see cref="GetPending"/>, applies an effect to the bound item view once, and reports with
    /// <see cref="Complete"/>, a PhysicsAdapter Command that runs in phase 1 and records the outcome. The handler checks
    /// that the reported view is the target's current binding. Registers its handler when constructed. Main thread only.
    /// </summary>
    public sealed class PhysicalEffectService
    {
        private readonly SimulationCoordinator _simulation;
        private readonly IEntityPresentationRegistry _presentations;

        public PhysicalEffectService(SimulationCoordinator simulation, IEntityPresentationRegistry presentations)
        {
            _simulation = simulation ?? throw new ArgumentNullException(nameof(simulation));
            _presentations = presentations ?? throw new ArgumentNullException(nameof(presentations));
            _simulation.RegisterHandler(CompletePhysicalEffectCommand.TypeName, new CompleteHandler(this));
        }

        /// <summary>Requests still waiting for the adapter, oldest first.</summary>
        public IReadOnlyList<PhysicalEffectRequest> GetPending() => _simulation.World.PhysicalEffects.GetPending();

        public bool TryGet(long requestId, out PhysicalEffectRequest request) => _simulation.World.PhysicalEffects.TryGet(requestId, out request);

        /// <summary>Reports what the adapter did with request <paramref name="requestId"/> on the view behind <paramref name="target"/>.</summary>
        public CommandSubmission Complete(long requestId, EntityBinding target, PhysicalEffectStatus outcome) =>
            _simulation.Submit(CommandSource.PhysicsAdapter, EntityId.None, new CompletePhysicalEffectCommand(requestId, target, outcome));

        public bool IsPending(CommandId command) => _simulation.IsPending(command);

        public bool TryGetReceipt(CommandId command, out CommandReceipt receipt) => _simulation.TryGetReceipt(command, out receipt);

        private sealed class CompleteHandler : ICommandHandler
        {
            private readonly PhysicalEffectService _service;

            public CompleteHandler(PhysicalEffectService service) => _service = service;

            public CommandHandlerResult Handle(CommandContext context)
            {
                if (!(context.Command.Payload is CompletePhysicalEffectCommand command)
                    || (command.Outcome != PhysicalEffectStatus.Applied && command.Outcome != PhysicalEffectStatus.TargetUnavailable))
                {
                    return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
                }

                if (context.World.PhysicalEffects.TryGet(command.RequestId, out var request)
                    && (request.Target != command.Target.EntityId || !_service._presentations.IsCurrent(command.Target)))
                {
                    return CommandHandlerResult.Rejected(CommandRejection.StaleBinding);
                }

                var change = context.BeginChange()
                    .Add(PhysicalEffectOperations.Complete(command.RequestId, command.Outcome))
                    .Build();
                return CommandHandlerResult.FromCommit(context.Commit(change));
            }
        }
    }

    /// <summary>Payload of the adapter's report on a one-time physical effect (ADR-584).</summary>
    public sealed class CompletePhysicalEffectCommand : ICommandPayload, IEquatable<CompletePhysicalEffectCommand>
    {
        public const string TypeName = "Physics.CompleteEffect";

        public CompletePhysicalEffectCommand(long requestId, EntityBinding target, PhysicalEffectStatus outcome)
        {
            RequestId = requestId;
            Target = target;
            Outcome = outcome;
        }

        public string CommandType => TypeName;

        public long RequestId { get; }

        public EntityBinding Target { get; }

        public PhysicalEffectStatus Outcome { get; }

        public bool Equals(CompletePhysicalEffectCommand other) =>
            other != null && RequestId == other.RequestId && Target.Equals(other.Target) && Outcome == other.Outcome;

        public override bool Equals(object obj) => Equals(obj as CompletePhysicalEffectCommand);

        public override int GetHashCode() => (((RequestId.GetHashCode() * 397) ^ Target.GetHashCode()) * 397) ^ (int)Outcome;

        public override string ToString() => $"{TypeName} {RequestId} {Target} {Outcome}";
    }
}
