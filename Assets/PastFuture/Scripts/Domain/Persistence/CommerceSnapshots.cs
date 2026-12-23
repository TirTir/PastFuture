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
        public string Id { get; set; }
        public long Owner { get; set; }
        public int Kind { get; set; }
        public long Opening { get; set; }
        public long Balance { get; set; }
    }

    public sealed class PostingData
    {
        public string Account { get; set; }
        public long Amount { get; set; }
    }

    /// <summary>World schema 27 (ADR-631): one transaction with its postings and idempotency key.</summary>
    public sealed class TransactionData
    {
        public long Id { get; set; }
        public string Key { get; set; }
        public string Cause { get; set; }
        public int Kind { get; set; }
        public long Time { get; set; }
        public long Item { get; set; }
        public string Reference { get; set; }
        public PostingData[] Postings { get; set; }
    }

    public sealed class WorkShiftData
    {
        public string Contract { get; set; }
        public int Day { get; set; }
        public long Start { get; set; }
        public long End { get; set; }
        public bool Open { get; set; }
    }

    public sealed class PayrollObligationData
    {
        public string Contract { get; set; }
        public int Day { get; set; }
        public long Amount { get; set; }
        public long Due { get; set; }
        public int Status { get; set; }
        public long Settlement { get; set; }
    }

    public sealed class ProductData
    {
        public long Item { get; set; }
        public long Seller { get; set; }
        public long Owner { get; set; }
    }

    /// <summary>
    /// World schema 12 (ADR-606), transactions, shifts and obligations since schema 27 (ADR-631). Always present; empty
    /// arrays and an idle job when the loop has no money.
    /// </summary>
    public sealed class CommerceData
    {
        public AccountData[] Accounts { get; set; }
        public TransactionData[] Transactions { get; set; }
        public ProductData[] Products { get; set; }
        public int WorkStatus { get; set; }
        public long WorkStartedAt { get; set; }
        public WorkShiftData[] Shifts { get; set; }
        public PayrollObligationData[] Obligations { get; set; }
    }

    internal static class CommerceSnapshots
    {
        internal static CommerceData Capture(CommerceStore store)
        {
            var accounts = new List<AccountData>();
            foreach (var a in store.Accounts)
                accounts.Add(new AccountData { Id = a.Id, Owner = a.Owner.Value, Kind = (int)a.Kind, Opening = a.Opening, Balance = a.Balance });
            var transactions = new List<TransactionData>();
            foreach (var t in store.Transactions)
            {
                var postings = new List<PostingData>();
                foreach (var p in t.Postings) postings.Add(new PostingData { Account = p.Account, Amount = p.Amount });
                transactions.Add(new TransactionData { Id = t.Id, Key = t.Key, Cause = t.Cause, Kind = (int)t.Kind, Time = t.Time.Milliseconds,
                    Item = t.Item.Value, Reference = t.Reference, Postings = postings.ToArray() });
            }

            var products = new List<ProductData>();
            foreach (var p in store.Products) products.Add(new ProductData { Item = p.Item.Value, Seller = p.Seller.Value, Owner = p.Owner.Value });
            var shifts = new List<WorkShiftData>();
            foreach (var w in store.Shifts)
                shifts.Add(new WorkShiftData { Contract = w.Contract, Day = w.Day, Start = w.Start.Milliseconds, End = w.End.Milliseconds, Open = w.IsOpen });
            var obligations = new List<PayrollObligationData>();
            foreach (var o in store.Obligations)
                obligations.Add(new PayrollObligationData { Contract = o.Contract, Day = o.Day, Amount = o.Amount, Due = o.Due.Milliseconds,
                    Status = (int)o.Status, Settlement = o.Settlement });
            return new CommerceData
            {
                Accounts = accounts.ToArray(), Transactions = transactions.ToArray(), Products = products.ToArray(),
                WorkStatus = (int)store.Work.Status, WorkStartedAt = store.Work.StartedAt.Milliseconds,
                Shifts = shifts.ToArray(), Obligations = obligations.ToArray(),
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
                    if (store.TryGetAccount(a.Id, out _)) throw new SnapshotException("An account is listed twice.");
                    store.Set(new AccountRecord(a.Id, new EntityId(a.Owner), WorldSnapshot.Enum<AccountKind>(a.Kind), a.Opening, a.Balance));
                }

                foreach (var t in WorldSnapshot.Require(data.Transactions, "transactions"))
                {
                    WorldSnapshot.Require(t, "transaction");
                    var postings = new List<LedgerPosting>();
                    foreach (var p in WorldSnapshot.Require(t.Postings, "postings"))
                    {
                        WorldSnapshot.Require(p, "posting");
                        postings.Add(new LedgerPosting(p.Account, p.Amount));
                    }

                    if (store.TryGetTransaction(t.Key, out _)) throw new SnapshotException("A transaction key is listed twice.");
                    store.Append(new LedgerTransaction(t.Id, t.Key, t.Cause, WorldSnapshot.Enum<LedgerKind>(t.Kind), new GameTime(t.Time), postings,
                        t.Item == 0 ? EntityId.None : new EntityId(t.Item), WorldSnapshot.Require(t.Reference, "reference")));
                }

                foreach (var p in WorldSnapshot.Require(data.Products, "products"))
                {
                    WorldSnapshot.Require(p, "product");
                    var item = new EntityId(p.Item);
                    if (store.TryGetProduct(item, out _)) throw new SnapshotException("A product is listed twice.");
                    store.Set(new ProductRecord(item, new EntityId(p.Seller), new EntityId(p.Owner)));
                }

                store.Set(new WorkState(WorldSnapshot.Enum<WorkStatus>(data.WorkStatus), new GameTime(data.WorkStartedAt)));
                foreach (var w in WorldSnapshot.Require(data.Shifts, "shifts"))
                {
                    WorldSnapshot.Require(w, "shift");
                    store.AppendShift(new WorkShift(w.Contract, w.Day, new GameTime(w.Start), new GameTime(w.End), w.Open));
                }

                foreach (var o in WorldSnapshot.Require(data.Obligations, "obligations"))
                {
                    WorldSnapshot.Require(o, "obligation");
                    store.AppendObligation(new PayrollObligation(o.Contract, o.Day, o.Amount, new GameTime(o.Due),
                        WorldSnapshot.Enum<PayrollStatus>(o.Status), o.Settlement));
                }
            }
            catch (System.ArgumentException e) { throw new SnapshotException("Invalid commerce record.", e); }
            catch (System.OverflowException e) { throw new SnapshotException("Invalid commerce record.", e); }
        }

        /// <summary>
        /// Checks the money as a whole (ADR-631): every balance replays from its opening through the ledger without an
        /// ordinary account going below zero; each kind of transaction has its own shape; products, the job, shifts and
        /// obligations agree with the ledger. What the definition says (amounts, accounts, contracts) is checked by the
        /// services when a loop is loaded.
        /// </summary>
        internal static void Validate(RuntimeWorldState world, List<string> errors)
        {
            var store = world.Commerce;
            var protagonist = world.LoopState.Protagonist;
            var replay = new Dictionary<string, long>(System.StringComparer.Ordinal);
            foreach (var a in store.Accounts)
            {
                if (!world.Entities.TryGetKind(a.Owner, out var kind) || (kind != EntityKind.Actor && kind != EntityKind.Facility && kind != EntityKind.Vehicle)
                    || (a.Kind == AccountKind.Ordinary && (a.Opening < 0 || a.Balance < 0)))
                    errors.Add($"Account {a.Id} is invalid.");
                replay[a.Id] = a.Opening;
            }

            var bought = new Dictionary<EntityId, EntityId>();
            var wages = 0;
            GameTime lastWage = default;
            for (var i = 0; i < store.Transactions.Count; i++)
            {
                var t = store.Transactions[i];
                var known = true;
                foreach (var p in t.Postings) known &= replay.ContainsKey(p.Account);
                if (t.Id != i + 1 || !known || t.Time > world.LastCommitTime || (i > 0 && t.Time < store.Transactions[i - 1].Time))
                {
                    errors.Add($"Transaction {t.Id} is invalid.");
                    continue;
                }

                foreach (var p in t.Postings)
                {
                    replay[p.Account] += p.Amount;
                    if (replay[p.Account] < 0 && store.TryGetAccount(p.Account, out var account) && account.Kind == AccountKind.Ordinary)
                        errors.Add($"Transaction {t.Id} overdraws {p.Account}.");
                }

                var debit = Owner(store, t, false);
                var credit = Owner(store, t, true);
                switch (t.Kind)
                {
                    case LedgerKind.Wage:
                        wages++;
                        lastWage = t.Time;
                        if (t.Postings.Count != 2 || credit != protagonist || t.Item.IsValid || t.Key != CommerceDefinition.WageKeyFor(t.Time.Day)
                            || t.AmountOn(CommerceDefinition.PlayerAccount) <= 0)
                            errors.Add($"Transaction {t.Id} is not a wage.");
                        break;
                    case LedgerKind.Purchase:
                        if (t.Postings.Count != 2 || debit != protagonist || t.AmountOn(CommerceDefinition.PlayerAccount) >= 0
                            || !store.TryGetProduct(t.Item, out var product) || product.Seller != credit || bought.ContainsKey(t.Item))
                            errors.Add($"Transaction {t.Id} is not a purchase.");
                        else bought[t.Item] = protagonist;
                        break;
                    case LedgerKind.Fine:
                        // ADR-633: the custody that charged it is checked with the crimes.
                        if (t.Postings.Count != 2 || debit != protagonist || t.Item.IsValid || !t.Key.StartsWith("Fine:Case", System.StringComparison.Ordinal)
                            || t.AmountOn(CommerceDefinition.PlayerAccount) >= 0)
                            errors.Add($"Transaction {t.Id} is not a fine.");
                        break;
                    case LedgerKind.Fare:
                        // ADR-634: the ride it paid for is checked with the rides.
                        if (t.Postings.Count != 2 || debit != protagonist || t.Item.IsValid || !t.Key.StartsWith("Fare:Ride", System.StringComparison.Ordinal)
                            || t.AmountOn(CommerceDefinition.PlayerAccount) >= 0)
                            errors.Add($"Transaction {t.Id} is not a fare.");
                        break;
                    default:
                        var obligation = FindByKey(store, t.Key);
                        if (t.Postings.Count != 2 || t.Item.IsValid || obligation == null || obligation.Settlement != t.Id || obligation.Contract != t.Reference
                            || t.Amount != obligation.Amount || credit == debit)
                            errors.Add($"Transaction {t.Id} does not settle an obligation.");
                        break;
                }
            }

            foreach (var a in store.Accounts)
                if (replay[a.Id] != a.Balance) errors.Add($"Balance of {a.Id} differs from the ledger.");
            foreach (var p in store.Products)
            {
                var expected = bought.TryGetValue(p.Item, out var buyer) ? buyer : p.Seller;
                if (!world.Entities.TryGetKind(p.Item, out var kind) || kind != EntityKind.Item || p.Owner != expected
                    || !world.Entities.TryGetKind(p.Seller, out var sellerKind) || sellerKind != EntityKind.Actor
                    || !world.Items.TryGetPlacement(p.Item, out var placement)
                    || (p.ForSale && (placement.Kind != ItemPlacementKind.InWorld || world.Activations.TryGetActiveOnTarget(p.Item, out _))))
                    errors.Add($"Product {p.Item} does not match its ledger.");
            }

            var work = store.Work;
            if ((work.Status == WorkStatus.Paid && (wages == 0 || work.StartedAt > lastWage))
                || (work.Status != WorkStatus.Idle && (!store.TryGetAccount(CommerceDefinition.PlayerAccount, out _) || work.StartedAt > world.LastCommitTime))
                || (work.Status == WorkStatus.Idle && work.StartedAt != default(GameTime)))
                errors.Add("The job does not match the ledger.");

            ValidatePayroll(world, store, errors);
        }

        private static void ValidatePayroll(RuntimeWorldState world, CommerceStore store, List<string> errors)
        {
            var lastEnd = new Dictionary<string, GameTime>(System.StringComparer.Ordinal);
            var open = new HashSet<string>(System.StringComparer.Ordinal);
            foreach (var w in store.Shifts)
            {
                if (open.Contains(w.Contract) || (lastEnd.TryGetValue(w.Contract, out var end) && w.Start < end)
                    || w.Start > world.LastCommitTime || (!w.IsOpen && w.End > world.LastCommitTime))
                    errors.Add($"A shift of {w.Contract} on day {w.Day} is out of order.");
                if (w.IsOpen) open.Add(w.Contract);
                lastEnd[w.Contract] = w.IsOpen ? w.Start : w.End;
            }

            var days = new HashSet<string>(System.StringComparer.Ordinal);
            var unpaid = new HashSet<string>(System.StringComparer.Ordinal);
            foreach (var o in store.Obligations)
            {
                if (!days.Add(o.Key) || o.Due > world.LastCommitTime || !store.HasWorkedOn(o.Contract, o.Day))
                    errors.Add($"Obligation {o.Key} is invalid.");
                var hasTransaction = store.TryGetTransaction(o.Key, out var settlement);
                if (o.Status == PayrollStatus.Paid)
                {
                    if (!hasTransaction || settlement.Id != o.Settlement || settlement.Kind != LedgerKind.Payroll || settlement.Time < o.Due)
                        errors.Add($"Obligation {o.Key} is paid without its transaction.");
                    else if (unpaid.Contains(o.Contract)) errors.Add($"Obligation {o.Key} was paid before an older one of {o.Contract}.");
                }
                else
                {
                    if (hasTransaction) errors.Add($"Obligation {o.Key} is unpaid but has a transaction.");
                    unpaid.Add(o.Contract);
                }
            }
        }

        private static EntityId Owner(CommerceStore store, LedgerTransaction t, bool credited)
        {
            foreach (var p in t.Postings)
                if ((p.Amount > 0) == credited && store.TryGetAccount(p.Account, out var account)) return account.Owner;
            return EntityId.None;
        }

        private static PayrollObligation FindByKey(CommerceStore store, string key)
        {
            foreach (var o in store.Obligations) if (o.Key == key) return o;
            return null;
        }
    }
}
