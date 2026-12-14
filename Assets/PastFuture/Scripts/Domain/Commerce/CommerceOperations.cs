using System;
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
        public static WorldOperation Initialize(EntityId protagonist, CommerceDefinition shop) => new InitializeOperation(protagonist, shop);
        public static WorldOperation StartWork(EntityId protagonist, CommerceDefinition shop) => new StartWorkOperation(protagonist, shop);
        public static WorldOperation ProgressWork(EntityId protagonist, CommerceDefinition shop) => new ProgressWorkOperation(protagonist, shop);
        public static WorldOperation Buy(EntityId protagonist, CommerceDefinition shop, ProductDefinition product) =>
            new BuyOperation(protagonist, shop, product);

        /// <summary>The keeper is alive, able and doing one of its post steps now.</summary>
        public static bool IsAttended(RuntimeWorldState world, CommerceDefinition shop) =>
            !world.Health.IsDead(shop.Keeper) && !world.Health.IsIncapacitated(shop.Keeper)
            && world.Npcs.TryGet(shop.Keeper, out var keeper) && shop.IsPostStep(keeper.StepIndex)
            && keeper.Status == NpcRoutineStatus.Acting;

        /// <summary>A wage was already paid on the game day of <paramref name="time"/> (ADR-607: one wage per day).</summary>
        public static bool IsPaidOn(RuntimeWorldState world, GameTime time)
        {
            foreach (var entry in world.Commerce.Ledger)
                if (entry.Kind == LedgerKind.Wage && entry.Time.Day == time.Day) return true;
            return false;
        }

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
            if (protagonist != world.LoopState.Protagonist || !world.Commerce.TryGetAccount(protagonist, out _))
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

        private static WorldRuleViolation Transfer(RuntimeWorldState world, WorldOperationContext context, LedgerKind kind,
            EntityId from, EntityId to, long amount, EntityId item)
        {
            var store = world.Commerce;
            if (from == to || amount <= 0 || !store.TryGetAccount(from, out var source) || !store.TryGetAccount(to, out var target))
                return WorldRuleViolation.InvalidCommerce;
            if (source.Balance < amount) return WorldRuleViolation.InsufficientFunds;
            if (target.Balance > long.MaxValue - amount) return WorldRuleViolation.InvalidCommerce;
            store.Set(new AccountRecord(from, source.Opening, source.Balance - amount));
            context.RecordUndo(() => store.Set(source));
            store.Set(new AccountRecord(to, target.Opening, target.Balance + amount));
            context.RecordUndo(() => store.Set(target));
            store.Append(new LedgerEntry(store.Ledger.Count + 1, kind, from, to, amount, item, context.Time));
            context.RecordUndo(store.RemoveLast);
            return WorldRuleViolation.None;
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
                if (store.Accounts.Count != 0 || !world.Entities.TryGetKind(_protagonist, out var player) || player != EntityKind.Actor
                    || !world.Entities.TryGetKind(_shop.Keeper, out var keeper) || keeper != EntityKind.Actor || _protagonist == _shop.Keeper)
                    return WorldRuleViolation.InvalidCommerce;
                store.Set(new AccountRecord(_protagonist, _shop.OpeningPlayerBalance, _shop.OpeningPlayerBalance));
                context.RecordUndo(() => store.RemoveAccount(_protagonist));
                store.Set(new AccountRecord(_shop.Keeper, _shop.OpeningShopBalance, _shop.OpeningShopBalance));
                context.RecordUndo(() => store.RemoveAccount(_shop.Keeper));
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
                if (interrupted || IsPaidOn(world, context.Time) || !world.Commerce.TryGetAccount(_shop.Keeper, out var till) || till.Balance < _shop.Wage)
                    SetWork(world, context, new WorkState(WorkStatus.Idle, default));
                else
                {
                    var violation = Transfer(world, context, LedgerKind.Wage, _shop.Keeper, _protagonist, _shop.Wage, EntityId.None);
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
            public BuyOperation(EntityId protagonist, CommerceDefinition shop, ProductDefinition product)
            {
                _protagonist = protagonist; _shop = shop ?? throw new ArgumentNullException(nameof(shop));
                _product = product ?? throw new ArgumentNullException(nameof(product));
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
                violation = Transfer(world, context, LedgerKind.Purchase, _protagonist, record.Seller, _product.Price, _product.Item);
                if (violation != WorldRuleViolation.None) return violation;
                store.Set(new ProductRecord(record.Item, record.Seller, _protagonist));
                context.RecordUndo(() => store.Set(record));
                context.Emit(WorldEventType.CommerceChanged, _product.Item, _protagonist);
                return WorldRuleViolation.None;
            }
        }
    }
}
