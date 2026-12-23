using System;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Commerce;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Application.Commerce
{
    /// <summary>
    /// NPC employment of a loop (M6 step 5, ADR-631). A phase 3 state reaction records each employee's actual work: a
    /// shift opens while the employee is alive, able and acting at a post step of its work life, and closes when that stops.
    /// Each working day's scheduled settlement turns a day with recorded work into an obligation and pays unpaid ones from
    /// the employer's account while it can. Created by every <see cref="Loops.LoopRuntime"/>, so a prediction sandbox runs
    /// the same rules on its own copy. A loop without contracts registers nothing.
    /// </summary>
    public sealed class PayrollService : IScheduledEventHandler, IStateReactionWork
    {
        private readonly SimulationCoordinator _simulation;

        public PayrollService(SimulationCoordinator simulation, EconomyDefinition economy)
        {
            _simulation = simulation ?? throw new ArgumentNullException(nameof(simulation));
            Definition = economy;
            CheckSaved(simulation.World, economy);
            if (economy == null || economy.Contracts.Count == 0) return;
            simulation.RegisterEventHandler(EmploymentDefinition.SettleEventType, this);
            simulation.RegisterStateReactionWork(this);
        }

        /// <summary>The loop's accounts and contracts, or null.</summary>
        public EconomyDefinition Definition { get; }

        public long BalanceOf(string account) => _simulation.World.Commerce.BalanceOf(account);

        /// <summary>The working day the employee is at its post now, or 0.</summary>
        public static int WorkingDay(RuntimeWorldState world, EmploymentDefinition contract)
        {
            var employee = contract.Employee;
            if (world.Health.IsDead(employee) || world.Health.IsIncapacitated(employee) || !world.Npcs.TryGet(employee, out var npc)
                || npc.Status != NpcRoutineStatus.Acting)
                return 0;
            return contract.WorkDayOfStep(npc.StepIndex);
        }

        public void Plan(ScheduledEventContext context)
        {
            foreach (var settlement in Definition.Settlements)
            {
                if (settlement.Occurrence == context.Event.OccurrenceIdentity)
                {
                    context.Change.Add(CommerceOperations.Settle(settlement.Contract, settlement.Day,
                        $"Event:{settlement.EventType}/{settlement.Occurrence}"));
                    return;
                }
            }

            throw new InvalidOperationException($"No payroll settlement for {context.Event}.");
        }

        string IStateReactionWork.Name => "Economy.Shifts";

        bool IStateReactionWork.HasWork(RuntimeWorldState world, GameTime time)
        {
            foreach (var contract in Definition.Contracts)
            {
                var day = WorkingDay(world, contract);
                var open = world.Commerce.OpenShift(contract.Id);
                if (open == null ? day > 0 : open.Day != day) return true;
            }

            return false;
        }

        void IStateReactionWork.React(StateReactionContext context)
        {
            var change = context.BeginChange();
            foreach (var contract in Definition.Contracts)
            {
                var day = WorkingDay(context.World, contract);
                var open = context.World.Commerce.OpenShift(contract.Id);
                if (open != null && open.Day == day) continue;
                if (open != null) change.Add(CommerceOperations.EndShift(contract.Id));
                if (day > 0)
                {
                    // The shift starts when the employee started acting at the post, but never before its last shift ended.
                    context.World.Npcs.TryGet(contract.Employee, out var npc);
                    var start = npc.StartedAt;
                    var lastEnd = LastEnd(context.World.Commerce, contract.Id, open != null ? context.Now : default);
                    if (start < lastEnd) start = lastEnd;
                    if (start > context.Now) start = context.Now;
                    change.Add(CommerceOperations.BeginShift(contract.Id, day, start));
                }
            }

            var result = context.Commit(change.Build());
            if (!result.IsCommitted && result.Status != WorldCommitStatus.NoChange)
                throw new InvalidOperationException("Shift reaction failed: " + result);
        }

        private static GameTime LastEnd(CommerceStore store, string contract, GameTime closingNow)
        {
            var end = closingNow;
            foreach (var shift in store.Shifts)
                if (shift.Contract == contract && !shift.IsOpen && shift.End > end) end = shift.End;
            return end;
        }

        /// <summary>
        /// A loaded world has exactly the defined accounts besides the shop's, shifts and obligations only of defined
        /// contracts at their wages, payroll transactions from each contract's employer to its employee, and an obligation
        /// for every executed settlement of a day with recorded work and none for a settlement that has not run.
        /// </summary>
        private static void CheckSaved(RuntimeWorldState world, EconomyDefinition economy)
        {
            var store = world.Commerce;
            var defined = economy?.Accounts.Count ?? 0;
            var others = 0;
            foreach (var account in store.Accounts)
            {
                if (account.Id == CommerceDefinition.PlayerAccount || account.Id == CommerceDefinition.TillAccount) continue;
                others++;
                var definition = economy?.FindAccount(account.Id);
                if (definition == null || definition.Owner != account.Owner || definition.Kind != account.Kind || definition.Opening != account.Opening)
                    throw new ArgumentException($"Saved account {account.Id} differs from the definition.");
            }

            if (others != defined) throw new ArgumentException("Saved accounts differ from the definition.");
            foreach (var shift in store.Shifts)
            {
                var contract = economy?.FindContract(shift.Contract);
                if (contract == null || shift.Day < contract.FirstDay || shift.Day > contract.LastDay)
                    throw new ArgumentException($"Saved shift of {shift.Contract} has no contract day.");
            }

            foreach (var obligation in store.Obligations)
            {
                var contract = economy?.FindContract(obligation.Contract);
                if (contract == null || obligation.Amount != contract.DailyWage || obligation.Day < contract.FirstDay || obligation.Day > contract.LastDay)
                    throw new ArgumentException($"Saved obligation {obligation.Key} differs from its contract.");
            }

            foreach (var transaction in store.Transactions)
            {
                if (transaction.Kind != LedgerKind.Payroll) continue;
                var contract = economy?.FindContract(transaction.Reference);
                if (contract == null || transaction.AmountOn(contract.EmployerAccount) != -transaction.Amount
                    || transaction.AmountOn(contract.EmployeeAccount) != transaction.Amount)
                    throw new ArgumentException($"Saved payroll transaction {transaction.Id} differs from its contract.");
            }

            if (economy == null) return;
            foreach (var settlement in economy.Settlements)
            {
                if (!world.Schedule.TryGetByOccurrence(settlement.EventType, settlement.Occurrence, out var scheduled))
                    throw new ArgumentException($"Payroll settlement {settlement.Occurrence} is not scheduled.");
                var ran = scheduled.Status != ScheduledEventStatus.Scheduled && scheduled.Outcome == ScheduledEventOutcome.Executed;
                var owed = store.FindObligation(settlement.Contract.Id, settlement.Day) != null;
                if (owed != (ran && store.HasWorkedOn(settlement.Contract.Id, settlement.Day)))
                    throw new ArgumentException($"Saved obligation of {settlement.Occurrence} differs from its settlement.");
            }
        }
    }
}
