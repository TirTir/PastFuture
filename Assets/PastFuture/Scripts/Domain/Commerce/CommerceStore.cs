using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Commerce
{
    public enum LedgerKind
    {
        Wage = 1,
        Purchase = 2,
    }

    public enum WorkStatus
    {
        Idle = 0,
        Working = 1,
        Paid = 2,
    }

    /// <summary>Whole won. The balance always equals the opening balance plus this account's ledger entries.</summary>
    public sealed class AccountRecord
    {
        public AccountRecord(EntityId owner, long opening, long balance) { Owner = owner; Opening = opening; Balance = balance; }
        public EntityId Owner { get; }
        public long Opening { get; }
        public long Balance { get; }
    }

    /// <summary>One completed money movement. Item is the bought item, None for a wage.</summary>
    public sealed class LedgerEntry
    {
        public LedgerEntry(long id, LedgerKind kind, EntityId from, EntityId to, long amount, EntityId item, GameTime time)
        { Id = id; Kind = kind; From = from; To = to; Amount = amount; Item = item; Time = time; }
        public long Id { get; }
        public LedgerKind Kind { get; }
        public EntityId From { get; }
        public EntityId To { get; }
        public long Amount { get; }
        public EntityId Item { get; }
        public GameTime Time { get; }
    }

    /// <summary>Who owns a product now: the seller until it is bought.</summary>
    public sealed class ProductRecord
    {
        public ProductRecord(EntityId item, EntityId seller, EntityId owner) { Item = item; Seller = seller; Owner = owner; }
        public EntityId Item { get; }
        public EntityId Seller { get; }
        public EntityId Owner { get; }
        public bool ForSale => Owner == Seller;
    }

    /// <summary>
    /// The protagonist's latest job attempt of this loop. StartedAt is meaningful only while Working or Paid. Paid means
    /// the latest attempt was paid; the job opens again on a later game day (ADR-607).
    /// </summary>
    public sealed class WorkState
    {
        public WorkState(WorkStatus status, GameTime startedAt) { Status = status; StartedAt = startedAt; }
        public WorkStatus Status { get; }
        public GameTime StartedAt { get; }
    }

    /// <summary>Loop-scoped money and shop state (ADR-606). Changes only through <see cref="CommerceOperations"/>.</summary>
    public sealed class CommerceStore
    {
        private readonly SortedDictionary<EntityId, AccountRecord> _accounts = new SortedDictionary<EntityId, AccountRecord>();
        private readonly SortedDictionary<EntityId, ProductRecord> _products = new SortedDictionary<EntityId, ProductRecord>();
        private readonly List<LedgerEntry> _ledger = new List<LedgerEntry>();
        internal CommerceStore() { }

        public IReadOnlyList<AccountRecord> Accounts => new List<AccountRecord>(_accounts.Values).AsReadOnly();
        public IReadOnlyList<ProductRecord> Products => new List<ProductRecord>(_products.Values).AsReadOnly();
        public IReadOnlyList<LedgerEntry> Ledger => _ledger.AsReadOnly();
        public WorkState Work { get; private set; } = new WorkState(WorkStatus.Idle, default);
        public bool TryGetAccount(EntityId owner, out AccountRecord account) => _accounts.TryGetValue(owner, out account);
        public bool TryGetProduct(EntityId item, out ProductRecord product) => _products.TryGetValue(item, out product);
        /// <summary>True while the item is an unsold product: it cannot be taken.</summary>
        public bool IsForSale(EntityId item) => _products.TryGetValue(item, out var product) && product.ForSale;

        internal void Set(AccountRecord account) => _accounts[account.Owner] = account;
        internal void RemoveAccount(EntityId owner) => _accounts.Remove(owner);
        internal void Set(ProductRecord product) => _products[product.Item] = product;
        internal void RemoveProduct(EntityId item) => _products.Remove(item);
        internal void Append(LedgerEntry entry) => _ledger.Add(entry);
        internal void RemoveLast() => _ledger.RemoveAt(_ledger.Count - 1);
        internal void Set(WorkState work) => Work = work;
    }
}
