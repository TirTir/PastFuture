using System;
using PastFuture.Application.Commands;
using PastFuture.Application.Entities;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Spatial;

namespace PastFuture.Application.Abilities
{
    /// <summary>
    /// Telekinetic control requests (AB_009, Handover 16-9 "발동은 대상·자원·상태·거리·쿨다운을 검증하고 실제 모듈에 효과
    /// 제출. 능력 발동 승인과 실제 충돌·관측·정보 획득 분리"; ADR-583). <see cref="Begin"/> and <see cref="End"/> submit
    /// Player Commands; when one runs, the handler re-checks the binding and the observed distance against
    /// <see cref="Range"/> and commits <see cref="TelekinesisOperations"/>, which hold the Domain rules. Approval only:
    /// moving the item is the physics adapter's work while the activation is active, and its resting place comes back as
    /// an observation. Registers its two handlers when constructed. One per loop. Main thread only.
    /// </summary>
    public sealed class TelekinesisService
    {
        private readonly SimulationCoordinator _simulation;
        private readonly IEntityPresentationRegistry _presentations;

        public TelekinesisService(
            SimulationCoordinator simulation,
            IEntityPresentationRegistry presentations,
            float range = TelekinesisAbility.DefaultRange,
            ItemMass? maxMass = null,
            int maxTargets = TelekinesisAbility.DefaultMaxTargets)
        {
            _simulation = simulation ?? throw new ArgumentNullException(nameof(simulation));
            _presentations = presentations ?? throw new ArgumentNullException(nameof(presentations));
            if (float.IsNaN(range) || float.IsInfinity(range) || range <= 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(range), range, "Range must be a positive finite number.");
            }

            if (maxTargets < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(maxTargets), maxTargets, "At least one target must be allowed.");
            }

            Range = range;
            MaxMass = maxMass ?? TelekinesisAbility.DefaultMaxMass;
            MaxTargets = maxTargets;
            _simulation.RegisterHandler(BeginTelekinesisCommand.TypeName, new BeginHandler(this));
            _simulation.RegisterHandler(EndTelekinesisCommand.TypeName, new EndHandler());
        }

        public float Range { get; }

        public ItemMass MaxMass { get; }

        public int MaxTargets { get; }

        /// <summary>True when <paramref name="actor"/> has telekinesis in this loop and its initial effect is done.</summary>
        public bool IsAvailableTo(EntityId actor)
        {
            var selection = _simulation.World.Abilities;
            return actor.IsValid
                   && selection.Selector == actor
                   && selection.Selected == TelekinesisAbility.Id
                   && selection.Status == AbilitySelectionStatus.Completed;
        }

        /// <summary>The actor's active telekinetic control, if any (the oldest when more are allowed).</summary>
        public bool TryGetActive(EntityId actor, out AbilityActivation activation)
        {
            foreach (var candidate in _simulation.World.Activations.GetActiveBy(actor))
            {
                if (candidate.Ability == TelekinesisAbility.Id)
                {
                    activation = candidate;
                    return true;
                }
            }

            activation = null;
            return false;
        }

        /// <summary>Submits a request to start controlling the item behind <paramref name="target"/>.</summary>
        public CommandSubmission Begin(EntityId actor, EntityBinding target, float observedDistance) =>
            _simulation.Submit(CommandSource.Player, actor, new BeginTelekinesisCommand(target, observedDistance));

        /// <summary>As <see cref="Begin(EntityId, EntityBinding, float)"/>, with the actor's observed position (ADR-600).</summary>
        public CommandSubmission Begin(EntityId actor, EntityBinding target, float observedDistance, WorldPosition observedActorPosition) =>
            _simulation.Submit(CommandSource.Player, actor, new BeginTelekinesisCommand(target, observedDistance, observedActorPosition));

        /// <summary>Submits a request to end the activation (Released or OutOfRange).</summary>
        public CommandSubmission End(EntityId actor, long activationId, AbilityActivationEndReason reason) =>
            _simulation.Submit(CommandSource.Player, actor, new EndTelekinesisCommand(activationId, reason));

        public bool IsPending(CommandId command) => _simulation.IsPending(command);

        public bool TryGetReceipt(CommandId command, out CommandReceipt receipt) => _simulation.TryGetReceipt(command, out receipt);

        private sealed class BeginHandler : ICommandHandler
        {
            private readonly TelekinesisService _service;

            public BeginHandler(TelekinesisService service) => _service = service;

            public CommandHandlerResult Handle(CommandContext context)
            {
                if (!(context.Command.Payload is BeginTelekinesisCommand command))
                {
                    return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
                }

                if (float.IsNaN(command.ObservedDistance) || float.IsInfinity(command.ObservedDistance) || command.ObservedDistance < 0f)
                {
                    return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
                }

                if (!_service._presentations.IsCurrent(command.TargetBinding))
                {
                    return CommandHandlerResult.Rejected(CommandRejection.StaleBinding);
                }

                if (command.ObservedDistance > _service.Range)
                {
                    return CommandHandlerResult.Rejected(CommandRejection.OutOfReach);
                }

                var change = context.BeginChange()
                    .Add(TelekinesisOperations.Begin(
                        TelekinesisAbility.Id,
                        context.Command.Actor,
                        command.Target,
                        _service.MaxMass,
                        _service.MaxTargets,
                        context.Command.Id,
                        command.ObservedActorPosition))
                    .Build();
                return CommandHandlerResult.FromCommit(context.Commit(change));
            }
        }

        private sealed class EndHandler : ICommandHandler
        {
            public CommandHandlerResult Handle(CommandContext context)
            {
                if (!(context.Command.Payload is EndTelekinesisCommand command)
                    || (command.Reason != AbilityActivationEndReason.Released && command.Reason != AbilityActivationEndReason.OutOfRange))
                {
                    return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
                }

                var change = context.BeginChange()
                    .Add(TelekinesisOperations.End(command.ActivationId, context.Command.Actor, command.Reason, context.Command.Id))
                    .Build();
                return CommandHandlerResult.FromCommit(context.Commit(change));
            }
        }
    }
}
