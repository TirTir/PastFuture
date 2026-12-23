using System;
using PastFuture.Application.Commands;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Commerce;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Application.Commerce
{
    /// <summary>The protagonist starts the shop's job (ADR-606, <c>Commerce.StartWork</c>).</summary>
    public sealed class StartWorkCommand : ICommandPayload, IEquatable<StartWorkCommand>
    {
        public const string TypeName = "Commerce.StartWork";
        public StartWorkCommand(EntityId keeper) => Keeper = keeper;
        public string CommandType => TypeName;
        public EntityId Keeper { get; }
        public bool Equals(StartWorkCommand other) => other != null && Keeper == other.Keeper;
        public override bool Equals(object obj) => Equals(obj as StartWorkCommand);
        public override int GetHashCode() => Keeper.GetHashCode();
    }

    /// <summary>The protagonist buys a product (ADR-606, <c>Commerce.Buy</c>).</summary>
    public sealed class BuyProductCommand : ICommandPayload, IEquatable<BuyProductCommand>
    {
        public const string TypeName = "Commerce.Buy";
        public BuyProductCommand(EntityId item) => Item = item;
        public string CommandType => TypeName;
        public EntityId Item { get; }
        public bool Equals(BuyProductCommand other) => other != null && Item == other.Item;
        public override bool Equals(object obj) => Equals(obj as BuyProductCommand);
        public override int GetHashCode() => Item.GetHashCode();
    }

    /// <summary>
    /// Loop rules of the test shop (ADR-606). Created by <see cref="Loops.LoopRuntime"/> so a prediction sandbox runs the
    /// same rules on its own copy of the money. Starting the job and buying are Player Commands checked again when
    /// processed; payment and interruption are phase 3 state reactions. A loop without a shop registers nothing.
    /// </summary>
    public sealed class CommerceService : ICommandHandler, IStateReactionWork
    {
        private readonly SimulationCoordinator _simulation;
        private readonly EntityId _protagonist;

        public CommerceService(SimulationCoordinator simulation, EntityId protagonist, CommerceDefinition definition)
        {
            _simulation = simulation ?? throw new ArgumentNullException(nameof(simulation));
            _protagonist = protagonist;
            Definition = definition;
            var store = simulation.World.Commerce;
            if (definition == null)
            {
                if (store.TryGetAccount(CommerceDefinition.PlayerAccount, out _) || store.TryGetAccount(CommerceDefinition.TillAccount, out _)
                    || store.Products.Count != 0 || store.Work.Status != WorkStatus.Idle)
                    throw new ArgumentException("The saved world has a shop that its definition does not.");
                foreach (var transaction in store.Transactions)
                    if (transaction.Kind != LedgerKind.Payroll) throw new ArgumentException("The saved world has shop transactions without a shop.");
                return;
            }

            if (store.Products.Count != definition.Products.Count
                || !store.TryGetAccount(CommerceDefinition.PlayerAccount, out var wallet) || wallet.Owner != protagonist
                || wallet.Kind != AccountKind.Ordinary || wallet.Opening != definition.OpeningPlayerBalance
                || !store.TryGetAccount(CommerceDefinition.TillAccount, out var till) || till.Owner != definition.Keeper
                || till.Kind != AccountKind.Ordinary || till.Opening != definition.OpeningShopBalance)
                throw new ArgumentException("The saved shop differs from the definition.");
            foreach (var product in definition.Products)
                if (!store.TryGetProduct(product.Item, out var record) || record.Seller != definition.Keeper)
                    throw new ArgumentException("The saved products differ from the definition.");
            // ADR-631: the shop's transactions move exactly the defined amounts between the wallet and the till.
            foreach (var entry in store.Transactions)
            {
                if (entry.Kind == LedgerKind.Payroll || entry.Kind == LedgerKind.Fine || entry.Kind == LedgerKind.Fare) continue;
                var wage = entry.Kind == LedgerKind.Wage;
                var amount = wage ? definition.Wage : definition.FindProduct(entry.Item)?.Price;
                if (entry.Amount != amount || entry.AmountOn(CommerceDefinition.PlayerAccount) != (wage ? amount : -amount)
                    || entry.AmountOn(CommerceDefinition.TillAccount) != (wage ? -amount : amount))
                    throw new ArgumentException("A saved ledger amount differs from the definition.");
            }

            simulation.RegisterHandler(StartWorkCommand.TypeName, this);
            simulation.RegisterHandler(BuyProductCommand.TypeName, this);
            simulation.RegisterStateReactionWork(this);
        }

        /// <summary>The loop's shop content, or null.</summary>
        public CommerceDefinition Definition { get; }
        public bool IsKeeper(EntityId actor) => Definition != null && Definition.Keeper == actor;
        public bool IsForSale(EntityId item) => _simulation.World.Commerce.IsForSale(item);
        /// <summary>The protagonist's own money; 0 without a shop. Other accounts are not exposed to views.</summary>
        public long Balance => _simulation.World.Commerce.BalanceOf(CommerceDefinition.PlayerAccount);
        public WorkStatus Work => _simulation.World.Commerce.Work.Status;

        /// <summary>The job is not under way and not yet paid today (ADR-607). Attendance and distance are checked when it runs.</summary>
        public bool CanStartWork => Definition != null && CommerceOperations.IsJobOpen(_simulation.World, _simulation.Now);

        public CommandSubmission StartWork() =>
            _simulation.Submit(CommandSource.Player, _protagonist, new StartWorkCommand(Definition?.Keeper ?? EntityId.None));
        public CommandSubmission Buy(EntityId item) => _simulation.Submit(CommandSource.Player, _protagonist, new BuyProductCommand(item));
        public bool TryGetReceipt(CommandId command, out CommandReceipt receipt) => _simulation.TryGetReceipt(command, out receipt);

        public CommandHandlerResult Handle(CommandContext context)
        {
            if (context.Command.Source != CommandSource.Player) return CommandHandlerResult.Rejected(CommandRejection.SourceNotAllowed);
            if (context.Command.Actor != _protagonist || Definition == null) return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
            WorldOperation operation;
            switch (context.Command.Payload)
            {
                case StartWorkCommand start when start.Keeper == Definition.Keeper:
                    operation = CommerceOperations.StartWork(_protagonist, Definition);
                    break;
                case BuyProductCommand buy when Definition.FindProduct(buy.Item) != null:
                    // ADR-631: the purchase's idempotency key and cause are its Command.
                    var command = "Command:" + context.Command.Id.Value;
                    operation = CommerceOperations.Buy(_protagonist, Definition, Definition.FindProduct(buy.Item), "Purchase:" + command, command);
                    break;
                default:
                    return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
            }

            return CommandHandlerResult.FromCommit(context.Commit(context.BeginChange().Add(operation).Build()));
        }

        public string Name => "Commerce.Work";

        public bool HasWork(RuntimeWorldState world, GameTime time) =>
            Definition != null && CommerceOperations.HasWorkDue(world, _protagonist, Definition, time);

        public void React(StateReactionContext context)
        {
            var result = context.Commit(context.BeginChange().Add(CommerceOperations.ProgressWork(_protagonist, Definition)).Build());
            if (!result.IsCommitted && result.Status != WorldCommitStatus.NoChange)
                throw new InvalidOperationException("Work reaction failed: " + result);
        }
    }
}
