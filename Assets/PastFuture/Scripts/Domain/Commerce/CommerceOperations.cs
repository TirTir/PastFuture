using System;
using System.Collections.Generic;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Commerce
{
    /// <summary>
    /// Rules of the test shop (ADR-606). The protagonist may start the job once the keeper attends, is paid once per game
    /// day (ADR-607; once per loop before) after staying at the workplace for its duration, and buys an unsold product within reach. Every money movement
    /// updates both balances, the ledger and (for a purchase) the owner in one change.
    /// </summary>
    public static class CommerceOperations
    {
        /// <summary>The reference of the protagonist's shop job in the ledger.</summary>
        public const string Job = "TestShop.Job";

        public static WorldOperation Initialize(EntityId protagonist, CommerceDefinition shop) => new InitializeOperation(protagonist, shop);
        public static WorldOperation StartWork(EntityId protagonist, CommerceDefinition shop) => new StartWorkOperation(protagonist, shop);
        public static WorldOperation ProgressWork(EntityId protagonist, CommerceDefinition shop) => new ProgressWorkOperation(protagonist, shop);
        /// <summary>Buys a product. <paramref name="key"/> and <paramref name="cause"/> name the Command (ADR-631).</summary>
        public static WorldOperation Buy(EntityId protagonist, CommerceDefinition shop, ProductDefinition product, string key, string cause) =>
            new BuyOperation(protagonist, shop, product, key, cause);

        /// <summary>Opens the loop's other accounts (ADR-631). Owners must already be registered actors or facilities.</summary>
        public static WorldOperation InitializeEconomy(EconomyDefinition economy) => new InitializeEconomyOperation(economy);

        /// <summary>
        /// Moves <paramref name="amount"/> between two accounts as one transaction (ADR-631). A key already recorded for the
        /// same movement changes nothing; for another movement it is refused (<see cref="WorldRuleViolation.LedgerKeyConflict"/>).
        /// </summary>
        public static WorldOperation Transfer(string key, string cause, LedgerKind kind, string from, string to, long amount,
            EntityId item = default, string reference = "") => new TransferOperation(key, cause, kind, from, to, amount, item, reference);

        /// <summary>Records that the employee started working at its post on <paramref name="day"/> (ADR-631).</summary>
        public static WorldOperation BeginShift(string contract, int day, GameTime start) => new BeginShiftOperation(contract, day, start);

        /// <summary>Records that the employee's open shift ended now (ADR-631).</summary>
        public static WorldOperation EndShift(string contract) => new EndShiftOperation(contract);

        /// <summary>
        /// The settlement of a contract's working day (ADR-631): a day with recorded work becomes an obligation, then the
        /// contract's unpaid obligations are paid oldest first while the employer's account can pay.
        /// </summary>
        public static WorldOperation Settle(EmploymentDefinition contract, int day, string cause) => new SettleOperation(contract, day, cause);

        /// <summary>The keeper is alive, able and doing one of its post steps now.</summary>
        public static bool IsAttended(RuntimeWorldState world, CommerceDefinition shop) =>
            !world.Health.IsDead(shop.Keeper) && !world.Health.IsIncapacitated(shop.Keeper)
            && world.Npcs.TryGet(shop.Keeper, out var keeper) && shop.IsPostStep(keeper.StepIndex)
            && keeper.Status == NpcRoutineStatus.Acting;

        /// <summary>A wage was already paid on the game day of <paramref name="time"/> (ADR-607: one wage per day).</summary>
        public static bool IsPaidOn(RuntimeWorldState world, GameTime time) =>
            world.Commerce.TryGetTransaction(CommerceDefinition.WageKeyFor(time.Day), out _);

        /// <summary>The job can be started at <paramref name="time"/> as far as the job itself goes: not under way, not paid that day.</summary>
        public static bool IsJobOpen(RuntimeWorldState world, GameTime time) =>
            world.Commerce.Work.Status != WorkStatus.Working && !IsPaidOn(world, time);

        private static bool AtWorkplace(RuntimeWorldState world, EntityId protagonist, CommerceDefinition shop)
        {
            var pose = world.PlayerPose.Current;
            return pose != null && pose.Actor == protagonist && pose.Pose.Position.DistanceTo(shop.Workplace) <= shop.WorkRadius;
        }

        /// <summary>True when an ongoing job must end now, by payment or by interruption.</summary>
        public static bool HasWorkDue(RuntimeWorldState world, EntityId protagonist, CommerceDefinition shop, GameTime time)
        {
            var work = world.Commerce.Work;
            return work.Status == WorkStatus.Working
                && (world.Health.IsDead(protagonist) || !IsAttended(world, shop) || !AtWorkplace(world, protagonist, shop)
                    || time >= work.StartedAt + shop.WorkDuration);
        }

        private static WorldRuleViolation CheckProtagonist(RuntimeWorldState world, EntityId protagonist)
        {
            if (protagonist != world.LoopState.Protagonist || !world.Commerce.TryGetAccount(CommerceDefinition.PlayerAccount, out _))
                return WorldRuleViolation.InvalidActor;
            return world.Health.IsDead(protagonist) ? WorldRuleViolation.ActorDead : WorldRuleViolation.None;
        }

        private static void SetWork(RuntimeWorldState world, WorldOperationContext context, WorkState next)
        {
            var store = world.Commerce;
            var before = store.Work;
            store.Set(next);
            context.RecordUndo(() => store.Set(before));
        }

        /// <summary>
        /// Records one transaction (ADR-631). Returns None and sets <paramref name="recorded"/> false when the key already
        /// holds the same movement; refuses a conflicting key, a missing account, an ordinary account going below zero and
        /// an overflow. Balances and the ledger change together, with undo.
        /// </summary>
        private static WorldRuleViolation Post(RuntimeWorldState world, WorldOperationContext context, string key, string cause, LedgerKind kind,
            IReadOnlyList<LedgerPosting> postings, EntityId item, string reference, out bool recorded)
        {
            recorded = false;
            var store = world.Commerce;
            if (store.TryGetTransaction(key, out var existing))
                return existing.SameMovementAs(kind, postings, item, reference) ? WorldRuleViolation.None : WorldRuleViolation.LedgerKeyConflict;
            var next = new List<AccountRecord>();
            foreach (var posting in postings)
            {
                if (!store.TryGetAccount(posting.Account, out var account)) return WorldRuleViolation.InvalidCommerce;
                long balance;
                try { balance = checked(account.Balance + posting.Amount); }
                catch (OverflowException) { return WorldRuleViolation.InvalidCommerce; }
                if (account.Kind == AccountKind.Ordinary && balance < 0) return WorldRuleViolation.InsufficientFunds;
                next.Add(account.WithBalance(balance));
            }

            LedgerTransaction transaction;
            try { transaction = new LedgerTransaction(store.Transactions.Count + 1, key, cause, kind, context.Time, postings, item, reference); }
            catch (ArgumentException) { return WorldRuleViolation.InvalidCommerce; }
            catch (OverflowException) { return WorldRuleViolation.InvalidCommerce; }
            foreach (var account in next)
            {
                store.TryGetAccount(account.Id, out var before);
                store.Set(account);
                context.RecordUndo(() => store.Set(before));
            }

            store.Append(transaction);
            context.RecordUndo(store.RemoveLastTransaction);
            recorded = true;
            return WorldRuleViolation.None;
        }

        private static WorldRuleViolation Move(RuntimeWorldState world, WorldOperationContext context, string key, string cause, LedgerKind kind,
            string from, string to, long amount, EntityId item, string reference, out bool recorded)
        {
            recorded = false;
            if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(cause) || string.IsNullOrEmpty(from) || string.IsNullOrEmpty(to) || from == to || amount <= 0)
                return WorldRuleViolation.InvalidCommerce;
            return Post(world, context, key, cause, kind, new[] { new LedgerPosting(from, -amount), new LedgerPosting(to, amount) }, item, reference, out recorded);
        }

        private sealed class InitializeOperation : WorldOperation
        {
            private readonly EntityId _protagonist;
            private readonly CommerceDefinition _shop;
            public InitializeOperation(EntityId protagonist, CommerceDefinition shop)
            { _protagonist = protagonist; _shop = shop ?? throw new ArgumentNullException(nameof(shop)); }
            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var store = world.Commerce;
                if (store.TryGetAccount(CommerceDefinition.PlayerAccount, out _) || store.TryGetAccount(CommerceDefinition.TillAccount, out _)
                    || store.Products.Count != 0 || !world.Entities.TryGetKind(_protagonist, out var player) || player != EntityKind.Actor
                    || !world.Entities.TryGetKind(_shop.Keeper, out var keeper) || keeper != EntityKind.Actor || _protagonist == _shop.Keeper)
                    return WorldRuleViolation.InvalidCommerce;
                store.Set(new AccountRecord(CommerceDefinition.PlayerAccount, _protagonist, AccountKind.Ordinary, _shop.OpeningPlayerBalance, _shop.OpeningPlayerBalance));
                context.RecordUndo(() => store.RemoveAccount(CommerceDefinition.PlayerAccount));
                store.Set(new AccountRecord(CommerceDefinition.TillAccount, _shop.Keeper, AccountKind.Ordinary, _shop.OpeningShopBalance, _shop.OpeningShopBalance));
                context.RecordUndo(() => store.RemoveAccount(CommerceDefinition.TillAccount));
                foreach (var product in _shop.Products)
                {
                    var item = product.Item;
                    if (!world.Entities.TryGetKind(item, out var kind) || kind != EntityKind.Item) return WorldRuleViolation.InvalidCommerce;
                    store.Set(new ProductRecord(item, _shop.Keeper, _shop.Keeper));
                    context.RecordUndo(() => store.RemoveProduct(item));
                }
                context.Emit(WorldEventType.CommerceChanged, _shop.Keeper, _protagonist);
                return WorldRuleViolation.None;
            }
        }

        private sealed class StartWorkOperation : WorldOperation
        {
            private readonly EntityId _protagonist;
            private readonly CommerceDefinition _shop;
            public StartWorkOperation(EntityId protagonist, CommerceDefinition shop)
            { _protagonist = protagonist; _shop = shop ?? throw new ArgumentNullException(nameof(shop)); }
            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var violation = CheckProtagonist(world, _protagonist);
                if (violation != WorldRuleViolation.None) return violation;
                if (!IsJobOpen(world, context.Time)) return WorldRuleViolation.WorkUnavailable;
                if (!IsAttended(world, _shop)) return WorldRuleViolation.ShopUnattended;
                if (!AtWorkplace(world, _protagonist, _shop)) return WorldRuleViolation.CommerceOutOfReach;
                SetWork(world, context, new WorkState(WorkStatus.Working, context.Time));
                context.Emit(WorldEventType.CommerceChanged, _shop.Keeper, _protagonist);
                return WorldRuleViolation.None;
            }
        }

        private sealed class ProgressWorkOperation : WorldOperation
        {
            private readonly EntityId _protagonist;
            private readonly CommerceDefinition _shop;
            public ProgressWorkOperation(EntityId protagonist, CommerceDefinition shop)
            { _protagonist = protagonist; _shop = shop ?? throw new ArgumentNullException(nameof(shop)); }
            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var work = world.Commerce.Work;
                if (work.Status != WorkStatus.Working) return WorldRuleViolation.WorkUnavailable;
                // Leaving, an unattended shop or death ends the attempt without pay, even at the due time.
                var interrupted = world.Health.IsDead(_protagonist) || !IsAttended(world, _shop) || !AtWorkplace(world, _protagonist, _shop);
                if (!interrupted && context.Time < work.StartedAt + _shop.WorkDuration) return WorldRuleViolation.None;
                // A shop that cannot pay ends the attempt too; nothing is owed in this slice.
                if (interrupted || IsPaidOn(world, context.Time) || world.Commerce.BalanceOf(CommerceDefinition.TillAccount) < _shop.Wage)
                    SetWork(world, context, new WorkState(WorkStatus.Idle, default));
                else
                {
                    var violation = Move(world, context, CommerceDefinition.WageKeyFor(context.Time.Day), "Work:" + Job, LedgerKind.Wage,
                        CommerceDefinition.TillAccount, CommerceDefinition.PlayerAccount, _shop.Wage, EntityId.None, Job, out _);
                    if (violation != WorldRuleViolation.None) return violation;
                    SetWork(world, context, new WorkState(WorkStatus.Paid, work.StartedAt));
                }
                context.Emit(WorldEventType.CommerceChanged, _shop.Keeper, _protagonist);
                return WorldRuleViolation.None;
            }
        }

        private sealed class BuyOperation : WorldOperation
        {
            private readonly EntityId _protagonist;
            private readonly CommerceDefinition _shop;
            private readonly ProductDefinition _product;
            private readonly string _key;
            private readonly string _cause;
            public BuyOperation(EntityId protagonist, CommerceDefinition shop, ProductDefinition product, string key, string cause)
            {
                _protagonist = protagonist; _shop = shop ?? throw new ArgumentNullException(nameof(shop));
                _product = product ?? throw new ArgumentNullException(nameof(product));
                _key = key; _cause = cause;
            }
            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var violation = CheckProtagonist(world, _protagonist);
                if (violation != WorldRuleViolation.None) return violation;
                var store = world.Commerce;
                if (!store.TryGetProduct(_product.Item, out var record) || !world.Items.TryGetPlacement(_product.Item, out var placement))
                    return WorldRuleViolation.InvalidCommerce;
                if (!record.ForSale) return WorldRuleViolation.AlreadySold;
                if (!IsAttended(world, _shop)) return WorldRuleViolation.ShopUnattended;
                var pose = world.PlayerPose.Current;
                if (placement.Kind != ItemPlacementKind.InWorld || pose == null || pose.Actor != _protagonist)
                    return WorldRuleViolation.CommerceOutOfReach;
                WorldPosition at;
                if (world.Items.TryGetSpatial(_product.Item, out var spatial)) at = spatial.Pose.Position;
                else
                {
                    var resting = world.Items.GetRestingPositionOrNull(_product.Item);
                    if (!resting.HasValue) return WorldRuleViolation.CommerceOutOfReach;
                    at = resting.Value;
                }
                if (!(pose.Pose.Position.DistanceTo(at) <= _shop.Reach)) return WorldRuleViolation.CommerceOutOfReach;
                if (record.Seller != _shop.Keeper) return WorldRuleViolation.InvalidCommerce;
                violation = Move(world, context, _key, _cause, LedgerKind.Purchase, CommerceDefinition.PlayerAccount, CommerceDefinition.TillAccount,
                    _product.Price, _product.Item, "", out _);
                if (violation != WorldRuleViolation.None) return violation;
                store.Set(new ProductRecord(record.Item, record.Seller, _protagonist));
                context.RecordUndo(() => store.Set(record));
                context.Emit(WorldEventType.CommerceChanged, _product.Item, _protagonist);
                return WorldRuleViolation.None;
            }
        }
        private sealed class InitializeEconomyOperation : WorldOperation
        {
            private readonly EconomyDefinition _economy;
            public InitializeEconomyOperation(EconomyDefinition economy) => _economy = economy ?? throw new ArgumentNullException(nameof(economy));
            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var store = world.Commerce;
                foreach (var account in _economy.Accounts)
                {
                    if (store.TryGetAccount(account.Id, out _) || !world.Entities.TryGetKind(account.Owner, out var kind)
                        || (kind != EntityKind.Actor && kind != EntityKind.Facility && kind != EntityKind.Vehicle))
                        return WorldRuleViolation.InvalidCommerce;
                    var id = account.Id;
                    store.Set(new AccountRecord(id, account.Owner, account.Kind, account.Opening, account.Opening));
                    context.RecordUndo(() => store.RemoveAccount(id));
                }

                if (_economy.Accounts.Count > 0) context.Emit(WorldEventType.CommerceChanged, _economy.Accounts[0].Owner);
                return WorldRuleViolation.None;
            }
        }

        private sealed class TransferOperation : WorldOperation
        {
            private readonly string _key, _cause, _from, _to, _reference;
            private readonly LedgerKind _kind;
            private readonly long _amount;
            private readonly EntityId _item;
            public TransferOperation(string key, string cause, LedgerKind kind, string from, string to, long amount, EntityId item, string reference)
            { _key = key; _cause = cause; _kind = kind; _from = from; _to = to; _amount = amount; _item = item; _reference = reference ?? ""; }
            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var violation = Move(world, context, _key, _cause, _kind, _from, _to, _amount, _item, _reference, out var recorded);
                if (violation == WorldRuleViolation.None && recorded && world.Commerce.TryGetAccount(_to, out var to))
                    context.Emit(WorldEventType.CommerceChanged, to.Owner);
                return violation;
            }
        }

        private sealed class BeginShiftOperation : WorldOperation
        {
            private readonly string _contract;
            private readonly int _day;
            private readonly GameTime _start;
            public BeginShiftOperation(string contract, int day, GameTime start) { _contract = contract; _day = day; _start = start; }
            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var store = world.Commerce;
                if (string.IsNullOrEmpty(_contract) || _day < 1 || _start > context.Time || store.OpenShift(_contract) != null)
                    return WorldRuleViolation.InvalidCommerce;
                foreach (var shift in store.Shifts)
                    if (shift.Contract == _contract && shift.End > _start) return WorldRuleViolation.InvalidCommerce;
                store.AppendShift(new WorkShift(_contract, _day, _start, default, true));
                context.RecordUndo(store.RemoveLastShift);
                return WorldRuleViolation.None;
            }
        }

        private sealed class EndShiftOperation : WorldOperation
        {
            private readonly string _contract;
            public EndShiftOperation(string contract) => _contract = contract;
            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var store = world.Commerce;
                var index = store.IndexOfOpenShift(_contract);
                if (index < 0) return WorldRuleViolation.InvalidCommerce;
                var open = store.Shifts[index];
                store.ReplaceShift(index, open.Closed(context.Time));
                context.RecordUndo(() => store.ReplaceShift(index, open));
                return WorldRuleViolation.None;
            }
        }

        private sealed class SettleOperation : WorldOperation
        {
            private readonly EmploymentDefinition _contract;
            private readonly int _day;
            private readonly string _cause;
            public SettleOperation(EmploymentDefinition contract, int day, string cause)
            { _contract = contract ?? throw new ArgumentNullException(nameof(contract)); _day = day; _cause = cause; }
            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var store = world.Commerce;
                if (_day < _contract.FirstDay || _day > _contract.LastDay || store.FindObligation(_contract.Id, _day) != null || string.IsNullOrEmpty(_cause))
                    return WorldRuleViolation.InvalidCommerce;
                if (store.HasWorkedOn(_contract.Id, _day))
                {
                    store.AppendObligation(new PayrollObligation(_contract.Id, _day, _contract.DailyWage, context.Time, PayrollStatus.Unpaid, 0));
                    context.RecordUndo(store.RemoveLastObligation);
                }

                var paid = false;
                for (var i = 0; i < store.Obligations.Count; i++)
                {
                    var owed = store.Obligations[i];
                    if (owed.Contract != _contract.Id || owed.Status != PayrollStatus.Unpaid) continue;
                    if (store.BalanceOf(_contract.EmployerAccount) < owed.Amount) break;
                    var violation = Move(world, context, owed.Key, _cause, LedgerKind.Payroll, _contract.EmployerAccount, _contract.EmployeeAccount,
                        owed.Amount, EntityId.None, _contract.Id, out _);
                    if (violation != WorldRuleViolation.None) return violation;
                    store.TryGetTransaction(owed.Key, out var settlement);
                    var index = i;
                    store.ReplaceObligation(index, new PayrollObligation(owed.Contract, owed.Day, owed.Amount, owed.Due, PayrollStatus.Paid, settlement.Id));
                    context.RecordUndo(() => store.ReplaceObligation(index, owed));
                    paid = true;
                }

                if (paid || store.FindObligation(_contract.Id, _day) != null) context.Emit(WorldEventType.CommerceChanged, _contract.Employee);
                return WorldRuleViolation.None;
            }
        }
    }
}
