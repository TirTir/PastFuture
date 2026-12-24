using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Commerce
{
    /// <summary>What a ledger transaction is for. Every kind moves money only between accounts (ADR-631).</summary>
    public enum LedgerKind
    {
        Wage = 1,
        Purchase = 2,

        /// <summary>An employer pays an employee's payroll obligation (ADR-631).</summary>
        Payroll = 3,

        /// <summary>A fine charged at an arrest (ADR-633). Its key names the police case.</summary>
        Fine = 4,

        /// <summary>A bus fare paid at boarding (ADR-634). Its key names the ride.</summary>
        Fare = 5,
    }

    public enum WorkStatus
    {
        Idle = 0,
        Working = 1,
        Paid = 2,
    }

    /// <summary>
    /// Ordinary accounts never go below zero. An external account stands for money entering or leaving the city and may
    /// go negative; it is the only way money is created or destroyed (ADR-631).
    /// </summary>
    public enum AccountKind
    {
        Ordinary = 1,
        External = 2,
    }

    public enum PayrollStatus
    {
        Unpaid = 1,
        Paid = 2,
    }

    /// <summary>Whole won. The balance always equals the opening balance plus this account's postings (ADR-631).</summary>
    public sealed class AccountRecord
    {
        public AccountRecord(string id, EntityId owner, AccountKind kind, long opening, long balance)
        {
            if (string.IsNullOrEmpty(id) || !Enum.IsDefined(typeof(AccountKind), kind)) throw new ArgumentException("An account needs an id and a kind.");
            Id = id; Owner = owner; Kind = kind; Opening = opening; Balance = balance;
        }

        public string Id { get; }
        public EntityId Owner { get; }
        public AccountKind Kind { get; }
        public long Opening { get; }
        public long Balance { get; }
        public AccountRecord WithBalance(long balance) => new AccountRecord(Id, Owner, Kind, Opening, balance);
    }

    /// <summary>One line of a transaction: a signed amount on one account (positive credits it).</summary>
    public readonly struct LedgerPosting : IEquatable<LedgerPosting>
    {
        public LedgerPosting(string account, long amount)
        {
            if (string.IsNullOrEmpty(account) || amount == 0) throw new ArgumentException("A posting needs an account and a non-zero amount.");
            Account = account; Amount = amount;
        }

        public string Account { get; }
        public long Amount { get; }
        public bool Equals(LedgerPosting other) => Account == other.Account && Amount == other.Amount;
        public override bool Equals(object obj) => obj is LedgerPosting other && Equals(other);
        public override int GetHashCode() => (Account?.GetHashCode() ?? 0) * 31 + Amount.GetHashCode();
    }

    /// <summary>
    /// One completed money movement (Handover 16-12 LedgerTransaction candidate, ADR-631). Its postings name distinct
    /// accounts and sum to zero, so a transaction never creates money by itself. <see cref="Key"/> is the idempotency key:
    /// a loop records each key once. <see cref="Cause"/> says what made it (a Command or a scheduled event). Item is the
    /// bought item and Reference the contract or job, each empty when it does not apply.
    /// </summary>
    public sealed class LedgerTransaction
    {
        private readonly LedgerPosting[] _postings;

        public LedgerTransaction(long id, string key, string cause, LedgerKind kind, GameTime time, IEnumerable<LedgerPosting> postings,
            EntityId item = default, string reference = "")
        {
            if (id <= 0 || string.IsNullOrEmpty(key) || string.IsNullOrEmpty(cause) || !Enum.IsDefined(typeof(LedgerKind), kind))
                throw new ArgumentException("A transaction needs an id, a key, a cause and a kind.");
            _postings = new List<LedgerPosting>(postings ?? Array.Empty<LedgerPosting>()).ToArray();
            if (_postings.Length < 2) throw new ArgumentException("A transaction moves money between at least two accounts.");
            var accounts = new HashSet<string>();
            long sum = 0;
            foreach (var posting in _postings)
            {
                if (posting.Account == null || posting.Amount == 0) throw new ArgumentException("Every posting needs an account and an amount.");
                if (!accounts.Add(posting.Account)) throw new ArgumentException("A transaction names each account once.");
                sum = checked(sum + posting.Amount);
            }

            if (sum != 0) throw new ArgumentException("The postings of a transaction sum to zero.");
            Id = id; Key = key; Cause = cause; Kind = kind; Time = time; Item = item; Reference = reference ?? "";
        }

        public long Id { get; }
        public string Key { get; }
        public string Cause { get; }
        public LedgerKind Kind { get; }
        public GameTime Time { get; }
        public IReadOnlyList<LedgerPosting> Postings => _postings;
        public EntityId Item { get; }
        public string Reference { get; }

        /// <summary>The amount moved: the sum of the credits.</summary>
        public long Amount
        {
            get
            {
                long total = 0;
                foreach (var posting in _postings) if (posting.Amount > 0) total += posting.Amount;
                return total;
            }
        }

        /// <summary>The signed amount on <paramref name="account"/>, 0 when it is not posted.</summary>
        public long AmountOn(string account)
        {
            foreach (var posting in _postings) if (posting.Account == account) return posting.Amount;
            return 0;
        }

        /// <summary>Same movement: kind, postings, item and reference (not id, cause or time).</summary>
        public bool SameMovementAs(LedgerKind kind, IReadOnlyList<LedgerPosting> postings, EntityId item, string reference)
        {
            if (kind != Kind || item != Item || (reference ?? "") != Reference || postings.Count != _postings.Length) return false;
            for (var i = 0; i < _postings.Length; i++) if (!_postings[i].Equals(postings[i])) return false;
            return true;
        }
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

    /// <summary>
    /// One stretch of actual work under an employment contract (Handover 16-12 WorkRecord candidate, ADR-631): from when
    /// the employee was found working at its post until it stopped. Day is the working day of its routine step.
    /// </summary>
    public sealed class WorkShift
    {
        public WorkShift(string contract, int day, GameTime start, GameTime end, bool isOpen)
        {
            if (string.IsNullOrEmpty(contract) || day < 1) throw new ArgumentException("A shift needs a contract and a day.");
            if (isOpen ? end != default(GameTime) : end < start) throw new ArgumentException("A shift ends after it starts; an open one has no end.");
            Contract = contract; Day = day; Start = start; End = end; IsOpen = isOpen;
        }

        public string Contract { get; }
        public int Day { get; }
        public GameTime Start { get; }
        public GameTime End { get; }
        public bool IsOpen { get; }
        public WorkShift Closed(GameTime end) => new WorkShift(Contract, Day, Start, end, false);
    }

    /// <summary>
    /// What an employer owes for one working day (Handover 16-12 PayrollObligation candidate, ADR-631). Made only for a day
    /// with recorded work. Paid names the transaction that settled it; an unpaid one stays owed.
    /// </summary>
    public sealed class PayrollObligation
    {
        public PayrollObligation(string contract, int day, long amount, GameTime due, PayrollStatus status, long settlement)
        {
            if (string.IsNullOrEmpty(contract) || day < 1 || amount <= 0 || !Enum.IsDefined(typeof(PayrollStatus), status)
                || (status == PayrollStatus.Paid) != (settlement > 0))
                throw new ArgumentException("An obligation needs a contract, a day, an amount and a settlement exactly when paid.");
            Contract = contract; Day = day; Amount = amount; Due = due; Status = status; Settlement = settlement;
        }

        public string Contract { get; }
        public int Day { get; }
        public long Amount { get; }
        public GameTime Due { get; }
        public PayrollStatus Status { get; }
        public long Settlement { get; }
        public string Key => KeyFor(Contract, Day);

        /// <summary>The idempotency key of the transaction that settles a contract's day.</summary>
        public static string KeyFor(string contract, int day) => $"Payroll:{contract}:Day{day}";
    }

    /// <summary>Loop-scoped money, shop and payroll state (ADR-606, ADR-631). Changes only through <see cref="CommerceOperations"/>.</summary>
    public sealed class CommerceStore
    {
        private readonly SortedDictionary<string, AccountRecord> _accounts = new SortedDictionary<string, AccountRecord>(StringComparer.Ordinal);
        private readonly SortedDictionary<EntityId, ProductRecord> _products = new SortedDictionary<EntityId, ProductRecord>();
        private readonly List<LedgerTransaction> _transactions = new List<LedgerTransaction>();
        private readonly Dictionary<string, LedgerTransaction> _byKey = new Dictionary<string, LedgerTransaction>(StringComparer.Ordinal);
        private readonly List<WorkShift> _shifts = new List<WorkShift>();
        // Each contract's latest shift, by index into _shifts. Derived from _shifts, never saved (ADR-640).
        private readonly Dictionary<string, int> _latestShift = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly List<PayrollObligation> _obligations = new List<PayrollObligation>();
        internal CommerceStore() { }

        /// <summary>Accounts in ordinal id order.</summary>
        public IReadOnlyList<AccountRecord> Accounts => new List<AccountRecord>(_accounts.Values).AsReadOnly();
        public IReadOnlyList<ProductRecord> Products => new List<ProductRecord>(_products.Values).AsReadOnly();
        /// <summary>Transactions in the order they were recorded; ids are 1, 2, 3, ...</summary>
        public IReadOnlyList<LedgerTransaction> Transactions => _transactions.AsReadOnly();
        /// <summary>Shifts in the order they started.</summary>
        public IReadOnlyList<WorkShift> Shifts => _shifts.AsReadOnly();
        /// <summary>Obligations in the order they were made.</summary>
        public IReadOnlyList<PayrollObligation> Obligations => _obligations.AsReadOnly();
        public WorkState Work { get; private set; } = new WorkState(WorkStatus.Idle, default);
        public bool TryGetAccount(string id, out AccountRecord account)
        {
            account = null;
            return id != null && _accounts.TryGetValue(id, out account);
        }

        public long BalanceOf(string id) => TryGetAccount(id, out var account) ? account.Balance : 0;
        public bool TryGetTransaction(string key, out LedgerTransaction transaction)
        {
            transaction = null;
            return key != null && _byKey.TryGetValue(key, out transaction);
        }

        public bool TryGetProduct(EntityId item, out ProductRecord product) => _products.TryGetValue(item, out product);
        /// <summary>True while the item is an unsold product: it cannot be taken.</summary>
        public bool IsForSale(EntityId item) => _products.TryGetValue(item, out var product) && product.ForSale;

        /// <summary>The contract's shift still under way, or null.</summary>
        public WorkShift OpenShift(string contract)
        {
            var index = IndexOfOpenShift(contract);
            return index < 0 ? null : _shifts[index];
        }

        public bool HasWorkedOn(string contract, int day)
        {
            foreach (var shift in _shifts) if (shift.Contract == contract && shift.Day == day) return true;
            return false;
        }

        public PayrollObligation FindObligation(string contract, int day)
        {
            foreach (var obligation in _obligations) if (obligation.Contract == contract && obligation.Day == day) return obligation;
            return null;
        }

        internal void Set(AccountRecord account) => _accounts[account.Id] = account;
        internal void RemoveAccount(string id) => _accounts.Remove(id);
        internal void Set(ProductRecord product) => _products[product.Item] = product;
        internal void RemoveProduct(EntityId item) => _products.Remove(item);
        internal void Append(LedgerTransaction transaction)
        {
            if (_byKey.ContainsKey(transaction.Key)) throw new ArgumentException($"Transaction key {transaction.Key} is recorded twice.");
            _transactions.Add(transaction);
            _byKey.Add(transaction.Key, transaction);
        }

        internal void RemoveLastTransaction()
        {
            var last = _transactions[_transactions.Count - 1];
            _transactions.RemoveAt(_transactions.Count - 1);
            _byKey.Remove(last.Key);
        }

        internal void AppendShift(WorkShift shift)
        {
            _shifts.Add(shift);
            _latestShift[shift.Contract] = _shifts.Count - 1;
        }

        internal void RemoveLastShift()
        {
            var contract = _shifts[_shifts.Count - 1].Contract;
            _shifts.RemoveAt(_shifts.Count - 1);
            var previous = _shifts.FindLastIndex(shift => shift.Contract == contract);
            if (previous < 0) _latestShift.Remove(contract);
            else _latestShift[contract] = previous;
        }

        internal int IndexOfOpenShift(string contract) =>
            contract != null && _latestShift.TryGetValue(contract, out var index) && _shifts[index].IsOpen ? index : -1;

        /// <summary>Replaces a shift with another of the same contract.</summary>
        internal void ReplaceShift(int index, WorkShift shift) => _shifts[index] = shift;
        internal void AppendObligation(PayrollObligation obligation) => _obligations.Add(obligation);
        internal void RemoveLastObligation() => _obligations.RemoveAt(_obligations.Count - 1);
        internal void ReplaceObligation(int index, PayrollObligation obligation) => _obligations[index] = obligation;
        internal void Set(WorkState work) => Work = work;
    }
}
