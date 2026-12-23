using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Commerce
{
    /// <summary>An account a loop opens at its start (ADR-631). The owner is an actor or a facility (a business).</summary>
    public sealed class AccountDefinition
    {
        public AccountDefinition(string id, EntityId owner, long opening, AccountKind kind = AccountKind.Ordinary)
        {
            if (string.IsNullOrEmpty(id) || !owner.IsValid || !Enum.IsDefined(typeof(AccountKind), kind) || (kind == AccountKind.Ordinary && opening < 0))
                throw new ArgumentException("An account needs an id, an owner and (if ordinary) a non-negative opening balance.");
            Id = id; Owner = owner; Opening = opening; Kind = kind;
        }

        public string Id { get; }
        public EntityId Owner { get; }
        public long Opening { get; }
        public AccountKind Kind { get; }
    }

    /// <summary>
    /// An NPC's employment (Handover 16-12 EmploymentContract candidate, ADR-631): the employee works the post step of its
    /// work life on each working day, and at <see cref="SettleMinute"/> of that day the employer owes a flat daily wage
    /// for a day with recorded work and pays it if its account can. Every value is content.
    /// </summary>
    public sealed class EmploymentDefinition
    {
        public const string SettleEventType = "Economy.Payroll";

        public EmploymentDefinition(string id, NpcWorkLife life, string employerAccount, string employeeAccount, long dailyWage, int settleMinute)
        {
            if (string.IsNullOrEmpty(id) || life == null || string.IsNullOrEmpty(employerAccount) || string.IsNullOrEmpty(employeeAccount)
                || employerAccount == employeeAccount || dailyWage <= 0)
                throw new ArgumentException("A contract needs an id, a work life, two accounts and a positive wage.");
            if (settleMinute <= life.AtDoorToCloseMinute || settleMinute >= 24 * 60)
                throw new ArgumentException("Pay is settled after the day's work ends, on the same day.", nameof(settleMinute));
            Id = id; Life = life; EmployerAccount = employerAccount; EmployeeAccount = employeeAccount; DailyWage = dailyWage; SettleMinute = settleMinute;
        }

        public string Id { get; }
        public NpcWorkLife Life { get; }
        public EntityId Employee => Life.Actor;
        public string EmployerAccount { get; }
        public string EmployeeAccount { get; }
        public long DailyWage { get; }
        public int SettleMinute { get; }
        public int FirstDay => Life.FirstDay;
        public int LastDay => Life.LastDay;

        public GameTime SettleOn(int day) => GameTime.At(day, SettleMinute / 60, SettleMinute % 60);
        public string SettleOccurrence(int day) => $"{Id}:Day{day}";

        /// <summary>The working day whose post step is <paramref name="step"/>, or 0.</summary>
        public int WorkDayOfStep(int step)
        {
            for (var day = FirstDay; day <= LastDay; day++) if (Life.WorkStepOn(day) == step) return day;
            return 0;
        }

        public IReadOnlyList<PayrollSettlement> Settlements
        {
            get
            {
                var list = new List<PayrollSettlement>();
                for (var day = FirstDay; day <= LastDay; day++) list.Add(new PayrollSettlement(this, day));
                return list.AsReadOnly();
            }
        }
    }

    /// <summary>One scheduled settlement of a contract's working day.</summary>
    public sealed class PayrollSettlement
    {
        internal PayrollSettlement(EmploymentDefinition contract, int day) { Contract = contract; Day = day; }
        public EmploymentDefinition Contract { get; }
        public int Day { get; }
        public string EventType => EmploymentDefinition.SettleEventType;
        public string Occurrence => Contract.SettleOccurrence(Day);
        public GameTime Time => Contract.SettleOn(Day);
    }

    /// <summary>
    /// The accounts a loop opens besides the test shop's and the employment contracts paid from them (ADR-631). Account
    /// ids are unique across the loop.
    /// </summary>
    public sealed class EconomyDefinition
    {
        public EconomyDefinition(IEnumerable<AccountDefinition> accounts, IEnumerable<EmploymentDefinition> contracts)
        {
            var accountList = new List<AccountDefinition>(accounts ?? Array.Empty<AccountDefinition>());
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var account in accountList)
                if (account == null || !ids.Add(account.Id)) throw new ArgumentException("Accounts must be distinct.", nameof(accounts));
            accountList.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            var contractList = new List<EmploymentDefinition>(contracts ?? Array.Empty<EmploymentDefinition>());
            var contractIds = new HashSet<string>(StringComparer.Ordinal);
            var employees = new HashSet<EntityId>();
            foreach (var contract in contractList)
            {
                if (contract == null || !contractIds.Add(contract.Id) || !employees.Add(contract.Employee))
                    throw new ArgumentException("Contracts must be distinct, one per employee.", nameof(contracts));
                var employer = accountList.Find(a => a.Id == contract.EmployerAccount);
                var employee = accountList.Find(a => a.Id == contract.EmployeeAccount);
                if (employer == null || employee == null || employee.Owner != contract.Employee || employer.Owner == contract.Employee
                    || employer.Kind != AccountKind.Ordinary || employee.Kind != AccountKind.Ordinary)
                    throw new ArgumentException("A contract pays from another owner's ordinary account into the employee's own.", nameof(contracts));
            }

            contractList.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            Accounts = accountList.AsReadOnly();
            Contracts = contractList.AsReadOnly();
        }

        public IReadOnlyList<AccountDefinition> Accounts { get; }
        public IReadOnlyList<EmploymentDefinition> Contracts { get; }

        public EmploymentDefinition FindContract(string id)
        {
            foreach (var contract in Contracts) if (contract.Id == id) return contract;
            return null;
        }

        public AccountDefinition FindAccount(string id)
        {
            foreach (var account in Accounts) if (account.Id == id) return account;
            return null;
        }

        public IReadOnlyList<PayrollSettlement> Settlements
        {
            get
            {
                var list = new List<PayrollSettlement>();
                foreach (var contract in Contracts) list.AddRange(contract.Settlements);
                return list.AsReadOnly();
            }
        }
    }
}
