using System;
using System.Collections.Generic;
using PastFuture.Application.Commands;
using PastFuture.Application.Entities;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.World;

namespace PastFuture.Application.Items
{
    /// <summary>
    /// Entry point for item placement changes (ADR-574). Since ADR-579 a pick-up or drop is a Player Command:
    /// <see cref="PickUp"/>/<see cref="Drop"/> check the binding, submit the Command to the <see cref="SimulationCoordinator"/>
    /// and return <see cref="ItemInteractionStatus.Pending"/>; the coordinator runs it at the next processing boundary
    /// (the start of the next Tick), where the handler re-checks the binding and the observed reach and commits a
    /// <see cref="WorldChangeSet"/>. <see cref="Refresh"/> gives the final result. Views update only after a completed
    /// result. Registers its two handlers with the coordinator when constructed. Main thread only.
    /// </summary>
    public sealed class ItemInteractionService
    {
        /// <summary>Provisional reach in metres (16-8 Reach; no value in the source).</summary>
        public const float DefaultMaxReach = 2.0f;

        private readonly SimulationCoordinator _simulation;
        private readonly IEntityPresentationRegistry _presentations;

        public ItemInteractionService(SimulationCoordinator simulation, IEntityPresentationRegistry presentations, float maxReach = DefaultMaxReach)
        {
            _simulation = simulation ?? throw new ArgumentNullException(nameof(simulation));
            _presentations = presentations ?? throw new ArgumentNullException(nameof(presentations));
            if (maxReach <= 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(maxReach), maxReach, "Reach must be positive.");
            }

            MaxReach = maxReach;
            _simulation.RegisterHandler(PickUpItemCommand.TypeName, new PickUpHandler(this));
            _simulation.RegisterHandler(DropItemCommand.TypeName, new DropHandler());
        }

        public float MaxReach { get; }

        /// <summary>
        /// M1/M2 interim: declares an item that a loaded scene presents, by registering the entity as an item and
        /// placing it in the world (a direct system commit, not a Command), with its mass when the scene gives one
        /// (ADR-583). Returns true only if that changed the world; an item that already exists keeps its placement (a
        /// scene reload is not a world reset). The initial world will seed items instead (M2 step 4/6).
        /// </summary>
        public bool RegisterWorldItem(EntityId item, ItemMass? mass = null)
        {
            if (!item.IsValid)
            {
                throw new ArgumentException("Item must be a valid entity.", nameof(item));
            }

            var builder = _simulation.BeginChange()
                .Add(EntityOperations.Register(item, EntityKind.Item))
                .Add(ItemOperations.PlaceInWorld(item));
            if (mass.HasValue)
            {
                builder.Add(ItemOperations.DeclareMass(item, mass.Value));
            }

            var change = builder.Build();
            return _simulation.Commit(change).IsCommitted;
        }

        public bool IsItem(EntityId entity) => _simulation.World.Items.TryGetPlacement(entity, out _);

        public bool TryGetPlacement(EntityId item, out ItemPlacement placement) => _simulation.World.Items.TryGetPlacement(item, out placement);

        public IReadOnlyList<EntityId> GetHeldItems(EntityId actor) => _simulation.World.Items.GetHeldItems(actor);

        /// <summary>Where an in-world item last came to rest, as reported by physics (ADR-575).</summary>
        public bool TryGetRestingPosition(EntityId item, out WorldPosition position) => _simulation.World.Items.TryGetRestingPosition(item, out position);

        /// <summary>
        /// Submits a pick-up Command. Returns Pending (queued), or StaleBinding if the item view is already outdated.
        /// </summary>
        public ItemInteractionResult PickUp(PickUpItemRequest request)
        {
            var item = request.ItemBinding.EntityId;
            if (!_presentations.IsCurrent(request.ItemBinding))
            {
                return new ItemInteractionResult(ItemInteractionStatus.StaleBinding, item, WorldRuleViolation.None);
            }

            var submission = _simulation.Submit(CommandSource.Player, request.Actor, new PickUpItemCommand(request.ItemBinding, request.ObservedDistance));
            return FromSubmission(submission, item);
        }

        /// <summary>Submits a drop Command. Returns Pending (queued).</summary>
        public ItemInteractionResult Drop(DropItemRequest request)
        {
            var submission = _simulation.Submit(CommandSource.Player, request.Actor, new DropItemCommand(request.Item));
            return FromSubmission(submission, request.Item);
        }

        /// <summary>The current result of an earlier request: unchanged unless it was Pending and has been processed.</summary>
        public ItemInteractionResult Refresh(ItemInteractionResult result)
        {
            if (!result.IsPending || _simulation.IsPending(result.Command))
            {
                return result;
            }

            return _simulation.TryGetReceipt(result.Command, out var receipt)
                ? FromReceipt(receipt, result.Item)
                : new ItemInteractionResult(ItemInteractionStatus.Conflict, result.Item, WorldRuleViolation.None, result.Command);
        }

        private ItemInteractionResult FromSubmission(CommandSubmission submission, EntityId item)
        {
            switch (submission.Status)
            {
                case CommandSubmissionStatus.Queued:
                case CommandSubmissionStatus.AlreadyQueued:
                    return new ItemInteractionResult(ItemInteractionStatus.Pending, item, WorldRuleViolation.None, submission.Id);
                case CommandSubmissionStatus.AlreadyProcessed:
                    return Refresh(new ItemInteractionResult(ItemInteractionStatus.Pending, item, WorldRuleViolation.None, submission.Id));
                default:
                    return new ItemInteractionResult(ItemInteractionStatus.Conflict, item, WorldRuleViolation.None, submission.Id);
            }
        }

        private static ItemInteractionResult FromReceipt(CommandReceipt receipt, EntityId item)
        {
            ItemInteractionStatus status;
            switch (receipt.Status)
            {
                case CommandResultStatus.Completed:
                    status = ItemInteractionStatus.Completed;
                    break;
                case CommandResultStatus.Faulted:
                    status = ItemInteractionStatus.Faulted;
                    break;
                default:
                    switch (receipt.Rejection)
                    {
                        case CommandRejection.StaleBinding:
                            status = ItemInteractionStatus.StaleBinding;
                            break;
                        case CommandRejection.OutOfReach:
                            status = ItemInteractionStatus.OutOfReach;
                            break;
                        case CommandRejection.RuleViolation:
                            status = ItemInteractionStatus.RuleRejected;
                            break;
                        default:
                            status = ItemInteractionStatus.Conflict;
                            break;
                    }

                    break;
            }

            return new ItemInteractionResult(status, item, receipt.Violation, receipt.CommandId);
        }

        /// <summary>Re-checks the binding and the observed reach at processing time, then picks up (ADR-050 title).</summary>
        private sealed class PickUpHandler : ICommandHandler
        {
            private readonly ItemInteractionService _service;

            public PickUpHandler(ItemInteractionService service) => _service = service;

            public CommandHandlerResult Handle(CommandContext context)
            {
                if (!(context.Command.Payload is PickUpItemCommand command))
                {
                    return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
                }

                if (!_service._presentations.IsCurrent(command.ItemBinding))
                {
                    return CommandHandlerResult.Rejected(CommandRejection.StaleBinding);
                }

                var distance = command.ObservedDistance;
                if (float.IsNaN(distance) || distance < 0f || distance > _service.MaxReach)
                {
                    return CommandHandlerResult.Rejected(CommandRejection.OutOfReach);
                }

                var change = context.BeginChange().Add(ItemOperations.PickUp(command.Item, context.Command.Actor)).Build();
                return CommandHandlerResult.FromCommit(context.Commit(change));
            }
        }

        private sealed class DropHandler : ICommandHandler
        {
            public CommandHandlerResult Handle(CommandContext context)
            {
                if (!(context.Command.Payload is DropItemCommand command))
                {
                    return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
                }

                var change = context.BeginChange().Add(ItemOperations.Drop(command.Item, context.Command.Actor)).Build();
                return CommandHandlerResult.FromCommit(context.Commit(change));
            }
        }
    }
}
