using System.Collections.Generic;
using PastFuture.Domain.Commerce;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Persistence
{
    public sealed class AccountData
    {
        public long Owner { get; set; }
        public long Opening { get; set; }
        public long Balance { get; set; }
    }

    public sealed class LedgerEntryData
    {
        public long Id { get; set; }
        public int Kind { get; set; }
        public long From { get; set; }
        public long To { get; set; }
        public long Amount { get; set; }
        public long Item { get; set; }
        public long Time { get; set; }
    }

    public sealed class ProductData
    {
        public long Item { get; set; }
        public long Seller { get; set; }
        public long Owner { get; set; }
    }

    /// <summary>World schema 12 (ADR-606). Always present; empty arrays and an idle job when the loop has no shop.</summary>
    public sealed class CommerceData
    {
        public AccountData[] Accounts { get; set; }
        public LedgerEntryData[] Ledger { get; set; }
        public ProductData[] Products { get; set; }
        public int WorkStatus { get; set; }
        public long WorkStartedAt { get; set; }
    }

    internal static class CommerceSnapshots
    {
        internal static CommerceData Capture(CommerceStore store)
        {
            var accounts = new List<AccountData>();
            foreach (var a in store.Accounts) accounts.Add(new AccountData { Owner = a.Owner.Value, Opening = a.Opening, Balance = a.Balance });
            var ledger = new List<LedgerEntryData>();
            foreach (var e in store.Ledger)
                ledger.Add(new LedgerEntryData { Id = e.Id, Kind = (int)e.Kind, From = e.From.Value, To = e.To.Value, Amount = e.Amount,
                    Item = e.Item.Value, Time = e.Time.Milliseconds });
            var products = new List<ProductData>();
            foreach (var p in store.Products) products.Add(new ProductData { Item = p.Item.Value, Seller = p.Seller.Value, Owner = p.Owner.Value });
            return new CommerceData
            {
                Accounts = accounts.ToArray(), Ledger = ledger.ToArray(), Products = products.ToArray(),
                WorkStatus = (int)store.Work.Status, WorkStartedAt = store.Work.StartedAt.Milliseconds,
            };
        }

        internal static void Restore(CommerceStore store, CommerceData data)
        {
            WorldSnapshot.Require(data, "commerce");
            try
            {
                foreach (var a in WorldSnapshot.Require(data.Accounts, "accounts"))
                {
                    WorldSnapshot.Require(a, "account");
                    var owner = new EntityId(a.Owner);
                    if (store.TryGetAccount(owner, out _)) throw new SnapshotException("An account is listed twice.");
                    store.Set(new AccountRecord(owner, a.Opening, a.Balance));
                }
                foreach (var e in WorldSnapshot.Require(data.Ledger, "ledger"))
                {
                    WorldSnapshot.Require(e, "ledger entry");
                    store.Append(new LedgerEntry(e.Id, WorldSnapshot.Enum<LedgerKind>(e.Kind), new EntityId(e.From), new EntityId(e.To), e.Amount,
                        e.Item == 0 ? EntityId.None : new EntityId(e.Item), new GameTime(e.Time)));
                }
                foreach (var p in WorldSnapshot.Require(data.Products, "products"))
                {
                    WorldSnapshot.Require(p, "product");
                    var item = new EntityId(p.Item);
                    if (store.TryGetProduct(item, out _)) throw new SnapshotException("A product is listed twice.");
                    store.Set(new ProductRecord(item, new EntityId(p.Seller), new EntityId(p.Owner)));
                }
                store.Set(new WorkState(WorldSnapshot.Enum<WorkStatus>(data.WorkStatus), new GameTime(data.WorkStartedAt)));
            }
            catch (System.ArgumentException e) { throw new SnapshotException("Invalid commerce record.", e); }
        }

        internal static void Validate(RuntimeWorldState world, List<string> errors)
        {
            var store = world.Commerce;
            var protagonist = world.LoopState.Protagonist;
            var replay = new Dictionary<EntityId, long>();
            foreach (var a in store.Accounts)
            {
                if (!world.Entities.TryGetKind(a.Owner, out var kind) || kind != EntityKind.Actor || a.Opening < 0 || a.Balance < 0)
                    errors.Add($"Account of {a.Owner} is invalid.");
                replay[a.Owner] = a.Opening;
            }

            var bought = new Dictionary<EntityId, EntityId>();
            var wages = 0;
            var wageDays = new HashSet<int>();
            GameTime lastWage = default;
            for (var i = 0; i < store.Ledger.Count; i++)
            {
                var e = store.Ledger[i];
                if (e.Id != i + 1 || e.Amount <= 0 || e.From == e.To || !replay.ContainsKey(e.From) || !replay.ContainsKey(e.To)
                    || e.Time > world.LastCommitTime || (i > 0 && e.Time < store.Ledger[i - 1].Time))
                {
                    errors.Add($"Ledger entry {e.Id} is invalid.");
                    continue;
                }
                replay[e.From] -= e.Amount;
                replay[e.To] += e.Amount;
                if (replay[e.From] < 0) errors.Add($"Ledger entry {e.Id} overdraws {e.From}.");
                if (e.Kind == LedgerKind.Wage)
                {
                    wages++;
                    lastWage = e.Time;
                    if (e.To != protagonist || e.Item.IsValid) errors.Add($"Ledger entry {e.Id} is not a wage.");
                    if (!wageDays.Add(e.Time.Day)) errors.Add($"Ledger entry {e.Id} is a second wage on day {e.Time.Day}.");
                }
                else if (e.From != protagonist || !store.TryGetProduct(e.Item, out var product) || product.Seller != e.To || bought.ContainsKey(e.Item))
                    errors.Add($"Ledger entry {e.Id} is not a purchase.");
                else bought[e.Item] = e.From;
            }

            foreach (var a in store.Accounts)
                if (replay[a.Owner] != a.Balance) errors.Add($"Balance of {a.Owner} differs from the ledger.");
            foreach (var p in store.Products)
            {
                var expected = bought.TryGetValue(p.Item, out var buyer) ? buyer : p.Seller;
                if (!world.Entities.TryGetKind(p.Item, out var kind) || kind != EntityKind.Item || p.Owner != expected
                    || !replay.ContainsKey(p.Seller) || !world.Items.TryGetPlacement(p.Item, out var placement)
                    || (p.ForSale && (placement.Kind != ItemPlacementKind.InWorld || world.Activations.TryGetActiveOnTarget(p.Item, out _))))
                    errors.Add($"Product {p.Item} does not match its ledger.");
            }

            var work = store.Work;
            if ((work.Status == WorkStatus.Paid && (wages == 0 || work.StartedAt > lastWage))
                || (work.Status != WorkStatus.Idle && (store.Accounts.Count == 0 || work.StartedAt > world.LastCommitTime))
                || (work.Status == WorkStatus.Idle && work.StartedAt != default(GameTime)))
                errors.Add("The job does not match the ledger.");
        }
    }
}
