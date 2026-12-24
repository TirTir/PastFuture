using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Application.Entities;
using PastFuture.Application.Loops;
using PastFuture.Application.Persistence;
using PastFuture.Application.Prediction;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Commerce;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.Commerce
{
    // ADR-631 (M6 step 5): one ledger of accounts and keyed transactions for the shop and NPC payroll; the test shed keeper
    // is employed, its actual work is recorded and each working day is settled at 20:00. Handover ID 없음 (16-12 has no
    // original test ids). Same source is linked by headless.
    public sealed class LedgerAndPayrollTests
    {
        private static readonly EntityId Player = MainScenarioContent.Protagonist;
        private static readonly EntityId Keeper = HarborShedContent.Keeper;
        private const string Business = HarborShedContent.BusinessAccount;
        private const string Wallet = HarborShedContent.KeeperAccount;
        private const string Contract = HarborShedContent.Employment;

        private readonly ScheduledEventPayloadCodecs _codecs = ScheduledEventPayloadCodecs.CreateDefault();
        private readonly List<SessionRuntime> _sessions = new List<SessionRuntime>();
        private string _folder;

        [SetUp]
        public void SetUp() => _folder = Path.Combine(Path.GetTempPath(), "PastFuturePayroll", Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            foreach (var session in _sessions) session.Dispose();
            _sessions.Clear();
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        private SessionRuntime Start(SessionDefinition definition = null)
        {
            var session = SessionRuntime.CreateNew(definition ?? MainScenarioContent.CreateSessionDefinition());
            _sessions.Add(session);
            session.StartFirstLoop();
            session.ActiveLoop.Simulation.SetTimeScale(1);
            var select = session.ActiveLoop.Abilities.Select(Player, new EntityId(109));
            Assert.That(select.IsAccepted, Is.True, select.ToString());
            session.ActiveLoop.Simulation.Tick(0);
            session.ActiveLoop.Simulation.Tick(0);
            Assert.That(session.ActiveLoop.Simulation.Clock.IsHeld, Is.False);
            return session;
        }

        /// <summary>The shed, its keeper (late on Day 1 by <paramref name="late"/>) and the keeper's employment, nothing else.</summary>
        private static SessionDefinition ShedOnly(GameDuration late = default, EconomyDefinition economy = null) =>
            new SessionDefinition(new ContentVersion("Test.Payroll", 1),
                new LoopDefinition("Test.Payroll", Player, AbilitySelectionPolicy.ChooseOne, MainScenarioContent.CreateAbilities(), null,
                    new[] { Keeper }, new[] { HarborShedContent.CreateKeeperRoutine(late) }, playerStart: PlayerPose.At(new WorldPosition(0, 0.05f, -100)),
                    city: MainCityContent.Create(), facilities: new[] { HarborShedContent.Create() }, npcPace: MainCityContent.NpcPace,
                    economy: economy ?? HarborShedContent.CreateEconomy()));

        private static void AdvanceTo(SessionRuntime session, GameTime time)
        {
            var simulation = session.ActiveLoop.Simulation;
            var ms = time.Milliseconds - simulation.Now.Milliseconds;
            Assert.That(ms, Is.GreaterThanOrEqualTo(0));
            while (ms > 0)
            {
                var step = Math.Min(ms, 60_000);
                simulation.Tick(step / 1000.0);
                ms -= step;
            }

            Assert.That(simulation.Now, Is.EqualTo(time));
        }

        private static void ToSafePoint(SessionRuntime session)
        {
            for (var i = 0; i < 10 && !session.IsAtSafePoint; i++) session.ActiveLoop.Simulation.Tick(1);
            Assert.That(session.IsAtSafePoint, Is.True);
        }

        private static CommerceStore Money(SessionRuntime session) => session.ActiveLoop.World.Commerce;

        private static WorldCommitResult Commit(SessionRuntime session, params WorldOperation[] operations)
        {
            var change = session.ActiveLoop.World.BeginChange(session.ActiveLoop.Simulation.Now);
            foreach (var operation in operations) change.Add(operation);
            return session.ActiveLoop.World.Commit(change.Build());
        }

        private static Exception Failure(Func<object> create)
        {
            try { create(); return null; }
            catch (Exception e) { return e; }
        }

        private static (int, PayrollStatus)[] Owed(SessionRuntime session) => Money(session).Obligations.Select(o => (o.Day, o.Status)).ToArray();

        // --- The ledger ------------------------------------------------------------------------------------------------

        [Test]
        public void Transactions_SumToZero_NameEachAccountOnce_AndContractsNeedAnEmployeeLivingTheirWorkLife()
        {
            LedgerPosting P(string account, long amount) => new LedgerPosting(account, amount);
            var time = GameTime.At(1, 9, 0);
            Assert.That(new LedgerTransaction(1, "k", "c", LedgerKind.Payroll, time, new[] { P("a", -5), P("b", 3), P("c", 2) }).Amount, Is.EqualTo(5));
            Assert.That(Failure(() => new LedgerTransaction(1, "k", "c", LedgerKind.Payroll, time, new[] { P("a", -5), P("b", 4) })), Is.TypeOf<ArgumentException>(), "money from nowhere");
            Assert.That(Failure(() => new LedgerTransaction(1, "k", "c", LedgerKind.Payroll, time, new[] { P("a", -5), P("a", 5) })), Is.TypeOf<ArgumentException>(), "one account twice");
            Assert.That(Failure(() => new LedgerTransaction(1, "k", "c", LedgerKind.Payroll, time, new[] { P("a", 0) })), Is.TypeOf<ArgumentException>(), "a zero posting");
            Assert.That(Failure(() => new LedgerTransaction(1, "", "c", LedgerKind.Payroll, time, new[] { P("a", -5), P("b", 5) })), Is.TypeOf<ArgumentException>(), "no key");
            Assert.That(Failure(() => new LedgerTransaction(0, "k", "c", LedgerKind.Payroll, time, new[] { P("a", -5), P("b", 5) })), Is.TypeOf<ArgumentException>(), "no id");

            var life = HarborShedContent.Life;
            Assert.That(Failure(() => new EmploymentDefinition("e", life, "x", "y", 1, life.AtDoorToCloseMinute)), Is.TypeOf<ArgumentException>(), "settled before work ends");
            Assert.That(Failure(() => new EmploymentDefinition("e", life, "x", "x", 1, 1200)), Is.TypeOf<ArgumentException>(), "paid into the paying account");
            Assert.That(Failure(() => new EconomyDefinition(new[] { new AccountDefinition("x", HarborShedContent.Facility, 1), new AccountDefinition("y", Player, 0) },
                new[] { new EmploymentDefinition("e", life, "x", "y", 1, 1200) })), Is.TypeOf<ArgumentException>(), "paid into someone else's account");
            Assert.That(Failure(() => new AccountDefinition("x", Player, -1)), Is.TypeOf<ArgumentException>(), "an ordinary account opens below zero");
            Assert.That(new AccountDefinition("x", Player, -1, AccountKind.External).Opening, Is.EqualTo(-1));

            Assert.That(ShedOnly().Loop.Economy.Contracts.Single().Id, Is.EqualTo(Contract));
            var other = new NpcWorkLife("Other.Life", Keeper, "Other", life.Home, life.Door, life.Post, 1, 7, life.AtDoorToOpenMinute, life.AtDoorToCloseMinute);
            var stranger = new EconomyDefinition(HarborShedContent.CreateEconomy().Accounts,
                new[] { new EmploymentDefinition(Contract, other, Business, Wallet, 1, 1200) });
            Assert.That(Failure(() => ShedOnly(economy: stranger)), Is.TypeOf<ArgumentException>(), "the employee lives another life");
            var unowned = new EconomyDefinition(new[] { new AccountDefinition("x", new EntityId(999), 0) }, null);
            Assert.That(Failure(() => ShedOnly(economy: unowned)), Is.TypeOf<ArgumentException>(), "nobody of the loop owns the account");
        }

        [Test]
        public void SameKeyAgain_ChangesNothing_AnotherMovementUnderIt_IsRefused_AndARefusedChangeLeavesNoTrace()
        {
            var outside = new AccountDefinition("Test.Outside", HarborShedContent.Facility, 0, AccountKind.External);
            var economy = new EconomyDefinition(HarborShedContent.CreateEconomy().Accounts.Concat(new[] { outside }),
                HarborShedContent.CreateEconomy().Contracts);
            var session = Start(ShedOnly(economy: economy));
            var money = Money(session);

            Assert.That(Commit(session, CommerceOperations.Transfer("T.1", "Test", LedgerKind.Payroll, Business, Wallet, 100)).IsCommitted, Is.True);
            var revision = session.ActiveLoop.World.Revision;
            var again = Commit(session, CommerceOperations.Transfer("T.1", "Test.Retry", LedgerKind.Payroll, Business, Wallet, 100));
            Assert.That((again.Status, session.ActiveLoop.World.Revision, money.Transactions.Count), Is.EqualTo((WorldCommitStatus.NoChange, revision, 1)),
                "a retry of the same movement is the first result");
            var conflict = Commit(session, CommerceOperations.Transfer("T.1", "Test", LedgerKind.Payroll, Business, Wallet, 200));
            Assert.That((conflict.IsCommitted, conflict.Violation), Is.EqualTo((false, WorldRuleViolation.LedgerKeyConflict)));
            Assert.That((money.BalanceOf(Business), money.BalanceOf(Wallet)), Is.EqualTo((29_900L, 100L)));

            var partly = Commit(session,
                CommerceOperations.Transfer("T.2", "Test", LedgerKind.Payroll, Business, Wallet, 1_000),
                CommerceOperations.Transfer("T.3", "Test", LedgerKind.Payroll, Wallet, Business, 5_000));
            Assert.That((partly.IsCommitted, partly.Violation), Is.EqualTo((false, WorldRuleViolation.InsufficientFunds)));
            Assert.That((money.BalanceOf(Business), money.BalanceOf(Wallet), money.Transactions.Count, money.TryGetTransaction("T.2", out _)),
                Is.EqualTo((29_900L, 100L, 1, false)), "the first transfer of a refused change is undone with it");

            Assert.That(Commit(session, CommerceOperations.Transfer("T.4", "Test", LedgerKind.Payroll, "Test.Outside", Wallet, 500)).IsCommitted, Is.True,
                "only an external account brings money in, going below zero");
            Assert.That((money.BalanceOf("Test.Outside"), money.BalanceOf(Wallet)), Is.EqualTo((-500L, 600L)));
            Assert.That(Commit(session, CommerceOperations.Transfer("T.5", "Test", LedgerKind.Payroll, "Nowhere", Wallet, 1)).Violation,
                Is.EqualTo(WorldRuleViolation.InvalidCommerce));
        }

        // --- Payroll ---------------------------------------------------------------------------------------------------

        [Test]
        public void Keeper_IsPaidAt2000_ForEachDayItWorked_UntilTheBusinessCannotPay_AndDay4StaysOwed()
        {
            var session = Start();
            Assert.That(session.ActiveLoop.Definition.Economy.Settlements.Select(s => s.Time),
                Is.EqualTo(Enumerable.Range(1, 7).Select(d => GameTime.At(d, 20, 0))));
            AdvanceTo(session, GameTime.At(1, 12, 0));
            var open = Money(session).OpenShift(Contract);
            Assert.That(open, Is.Not.Null, "the keeper is at work");
            Assert.That((open.Day, open.Start >= GameTime.At(1, 7, 52), open.Start <= GameTime.At(1, 7, 56)), Is.EqualTo((1, true, true)), open.Start.ToString());
            AdvanceTo(session, GameTime.At(1, 19, 59));
            Assert.That((Money(session).OpenShift(Contract), Money(session).Obligations.Count), Is.EqualTo(((WorkShift)null, 0)), "nothing owed before 20:00");
            var shift = Money(session).Shifts.Single();
            Assert.That(shift.End >= GameTime.At(1, 19, 2) && shift.End <= GameTime.At(1, 19, 6), Is.True, shift.End.ToString());
            AdvanceTo(session, GameTime.At(1, 20, 1));
            Assert.That(Owed(session), Is.EqualTo(new[] { (1, PayrollStatus.Paid) }));
            var pay = Money(session).Transactions.Single();
            Assert.That((pay.Kind, pay.Key, pay.Reference, pay.AmountOn(Business), pay.AmountOn(Wallet)),
                Is.EqualTo((LedgerKind.Payroll, PayrollObligation.KeyFor(Contract, 1), Contract, -8_000L, 8_000L)));

            AdvanceTo(session, GameTime.At(4, 21, 0));
            Assert.That(Owed(session), Is.EqualTo(new[] { (1, PayrollStatus.Paid), (2, PayrollStatus.Paid), (3, PayrollStatus.Paid), (4, PayrollStatus.Unpaid) }));
            Assert.That(Money(session).Shifts.Select(s => s.Day), Is.EqualTo(new[] { 1, 2, 3, 4 }));
            Assert.That((Money(session).BalanceOf(Business), Money(session).BalanceOf(Wallet), Money(session).TryGetTransaction(PayrollObligation.KeyFor(Contract, 4), out _)),
                Is.EqualTo((6_000L, 24_000L, false)));
            Assert.That(session.ActiveLoop.Commerce.Balance, Is.EqualTo(1_000L), "the protagonist's money is another account");
            Assert.That(WorldSnapshot.Validate(session.ActiveLoop.World), Is.Empty);
        }

        [Test]
        public void LateKeeper_StartsItsShiftLater_AndADeadKeeperIsPaidOnlyForTheDaysItWorked()
        {
            var session = Start(ShedOnly(GameDuration.FromMinutes(120)));
            AdvanceTo(session, GameTime.At(1, 12, 0));
            var late = Money(session).OpenShift(Contract);
            Assert.That(late.Start >= GameTime.At(1, 9, 50) && late.Start <= GameTime.At(1, 9, 56), Is.True, late.Start.ToString());
            AdvanceTo(session, GameTime.At(2, 12, 0));
            Assert.That(Money(session).OpenShift(Contract)?.Day, Is.EqualTo(2));
            Assert.That(Commit(session, PastFuture.Domain.Health.HealthOperations.ConfirmDeath(Keeper, "Test.Payroll", default)).IsCommitted, Is.True);
            AdvanceTo(session, GameTime.At(3, 21, 0));
            var day2 = Money(session).Shifts.Last();
            Assert.That((day2.Day, day2.IsOpen, day2.End <= GameTime.At(2, 12, 1)), Is.EqualTo((2, false, true)), day2.End.ToString());
            Assert.That(Owed(session), Is.EqualTo(new[] { (1, PayrollStatus.Paid), (2, PayrollStatus.Paid) }), "the dead keeper worked part of Day 2, not Day 3");
            Assert.That(session.ActiveLoop.World.Schedule.TryGetByOccurrence(EmploymentDefinition.SettleEventType, HarborShedContent.CreateEconomy().Contracts[0].SettleOccurrence(3),
                out var day3) && day3.Status != Domain.Scheduling.ScheduledEventStatus.Scheduled, Is.True, "Day 3 was settled with nothing owed");
            Assert.That((Money(session).BalanceOf(Business), Money(session).BalanceOf(Wallet)), Is.EqualTo((14_000L, 16_000L)));
            Assert.That(WorldSnapshot.Validate(session.ActiveLoop.World), Is.Empty);
        }

        [Test]
        public void SaveAndLoad_DuringAShift_AndAfterPayday_PaysEveryDayExactlyOnce_AsWithoutSaving()
        {
            var straight = Start();
            AdvanceTo(straight, GameTime.At(2, 21, 0));

            var session = Start();
            AdvanceTo(session, GameTime.At(1, 12, 0));
            ToSafePoint(session);
            Assert.That(Money(session).OpenShift(Contract), Is.Not.Null);
            var loaded = SaveAndLoad(session);
            Assert.That(Money(loaded).OpenShift(Contract)?.Start, Is.EqualTo(Money(session).OpenShift(Contract).Start), "the open shift is saved");
            AdvanceTo(loaded, GameTime.At(1, 20, 30));
            ToSafePoint(loaded);
            var again = SaveAndLoad(loaded);
            AdvanceTo(again, GameTime.At(2, 21, 0));

            Assert.That(Money(again).Transactions.Select(t => t.Key), Is.EqualTo(new[] { PayrollObligation.KeyFor(Contract, 1), PayrollObligation.KeyFor(Contract, 2) }));
            Assert.That(Owed(again), Is.EqualTo(Owed(straight)));
            Assert.That((Money(again).BalanceOf(Business), Money(again).BalanceOf(Wallet)), Is.EqualTo((Money(straight).BalanceOf(Business), Money(straight).BalanceOf(Wallet))));
            Assert.That(Money(again).Shifts.Select(s => (s.Day, s.Start, s.IsOpen)), Is.EqualTo(Money(straight).Shifts.Select(s => (s.Day, s.Start, s.IsOpen))));
        }

        [Test]
        public void OpenShift_OfEveryContract_IsItsLatestShift_ThroughRefusedChanges_AndLoading()
        {
            // The store finds it by index (ADR-640); a plain search of the shifts must agree.
            WorkShift Search(CommerceStore money, string contract)
            {
                var latest = money.Shifts.LastOrDefault(s => s.Contract == contract);
                return latest != null && latest.IsOpen ? latest : null;
            }

            const int workers = 5;
            var contracts = Enumerable.Range(0, workers).Select(City.LoadCity.Contract).Concat(new[] { Contract }).ToArray();
            void Same(SessionRuntime of, string when)
            {
                foreach (var contract in contracts)
                    Assert.That(Money(of).OpenShift(contract), Is.SameAs(Search(Money(of), contract)), $"{contract} {when}");
            }

            var session = Start(City.LoadCity.Create(workers, 2));
            Same(session, "before work");
            AdvanceTo(session, GameTime.At(1, 12, 0));
            Same(session, "at work");
            Assert.That(contracts.Count(c => Money(session).OpenShift(c) != null), Is.EqualTo(contracts.Length));

            var refused = CommerceOperations.Transfer("T", "Test", LedgerKind.Payroll, "Nowhere", Wallet, 1);
            Assert.That(Commit(session, CommerceOperations.EndShift(contracts[1]), refused).IsCommitted, Is.False);
            Same(session, "after a refused end");
            Assert.That(Money(session).OpenShift(contracts[1]), Is.Not.Null);

            AdvanceTo(session, GameTime.At(1, 21, 0));
            Same(session, "after work");
            var count = Money(session).Shifts.Count;
            Assert.That(Commit(session, CommerceOperations.BeginShift(contracts[1], 1, session.ActiveLoop.Simulation.Now), refused).IsCommitted, Is.False);
            Same(session, "after a refused start");
            Assert.That((Money(session).Shifts.Count, Money(session).OpenShift(contracts[1])), Is.EqualTo((count, (WorkShift)null)));

            AdvanceTo(session, GameTime.At(2, 12, 0));
            ToSafePoint(session);
            Same(session, "on Day 2");
            var loaded = SaveAndLoad(session);
            Same(loaded, "after loading");
            Assert.That(contracts.Select(c => Money(loaded).OpenShift(c)?.Day), Is.All.EqualTo(2));
            Assert.That(Money(loaded).OpenShift(null), Is.Null);
        }

        private SessionRuntime SaveAndLoad(SessionRuntime session)
        {
            var store = new FileSessionSaveStore(Path.Combine(_folder, Guid.NewGuid().ToString("N")), session.Id);
            Assert.That(new SessionSaveService(store, _codecs).Save(session, SaveReasons.Manual).IsSaved, Is.True);
            var load = SessionSaveService.Load(store, session.Definition, _codecs);
            Assert.That(load.Succeeded, Is.True, load.ToString());
            _sessions.Add(load.Session);
            load.Session.ActiveLoop.Simulation.SetTimeScale(1);
            return load.Session;
        }

        [Test]
        public void Snapshot_ThatDisagreesWithThePayroll_IsRefused()
        {
            var session = Start();
            AdvanceTo(session, GameTime.At(4, 21, 0));
            ToSafePoint(session);
            var bytes = SaveJson.ToBytes(SessionSnapshots.Capture(session, _codecs));
            Assert.That(Failure(() => SessionSnapshots.Restore(SaveJson.FromBytes<SessionSnapshotData>(bytes), session.Definition, _codecs)), Is.Null);
            void Refused(Action<CommerceData> tamper, string what)
            {
                var data = SaveJson.FromBytes<SessionSnapshotData>(bytes);
                tamper(data.ActiveLoop.World.Commerce);
                Assert.That(Failure(() => SessionSnapshots.Restore(data, session.Definition, _codecs)), Is.Not.Null, what);
            }

            TransactionData Pay(CommerceData c, int day) => c.Transactions.Single(t => t.Key == PayrollObligation.KeyFor(Contract, day));
            PayrollObligationData Day(CommerceData c, int day) => c.Obligations.Single(o => o.Day == day);
            Refused(c => Day(c, 4).Status = (int)PayrollStatus.Paid, "paid without a transaction");
            Refused(c => c.Obligations = c.Obligations.Where(o => o.Day != 4).ToArray(), "a settled working day owes nothing");
            Refused(c => c.Obligations = c.Obligations.Where(o => o.Day != 2).ToArray(), "a payment without its obligation");
            Refused(c => { Pay(c, 2).Postings[0].Amount -= 1; Pay(c, 2).Postings[1].Amount += 1; }, "a payment of another amount");
            Refused(c => Pay(c, 2).Postings[1].Amount += 1, "money from nowhere");
            Refused(c => Pay(c, 3).Key = Pay(c, 2).Key, "two payments under one key");
            Refused(c => c.Shifts[1].Start = c.Shifts[0].Start, "overlapping shifts");
            Refused(c => c.Shifts = c.Shifts.Where(s => s.Day != 3).ToArray(), "pay for a day without work");
            Refused(c => c.Accounts.Single(a => a.Id == Business).Opening += 8_000, "an opening balance other than the definition's");
            Refused(c => c.Accounts.Single(a => a.Id == Wallet).Owner = Player.Value, "the wallet of someone else");
            Refused(c => { Day(c, 1).Status = (int)PayrollStatus.Unpaid; Day(c, 1).Settlement = 0; c.Transactions = c.Transactions.Where(t => t.Key != PayrollObligation.KeyFor(Contract, 1)).ToArray(); },
                "a newer day paid while an older one is owed");
        }

        // --- Loops and prediction --------------------------------------------------------------------------------------

        [Test]
        public void NewLoop_OpensTheMoneyAgain_AndAPredictionPaysOnlyInsideItsSandbox()
        {
            var session = Start();
            AdvanceTo(session, GameTime.At(1, 19, 55));
            ToSafePoint(session);
            var before = SaveJson.ToBytes(WorldSnapshot.Capture(session.ActiveLoop.World, _codecs));
            Assert.That(new PredictionSandbox(_codecs).Predict(session, GameDuration.FromMinutes(10)), Is.Not.Null);
            Assert.That(SaveJson.ToBytes(WorldSnapshot.Capture(session.ActiveLoop.World, _codecs)), Is.EqualTo(before));
            Assert.That(Money(session).Obligations, Is.Empty);

            AdvanceTo(session, GameTime.At(1, 20, 5));
            Assert.That(Owed(session), Is.EqualTo(new[] { (1, PayrollStatus.Paid) }));
            var restart = session.ActiveLoop.Termination.Restart(Player);
            Assert.That(restart.IsAccepted, Is.True, restart.ToString());
            session.ActiveLoop.Simulation.Tick(0);
            session.AdvanceToNextLoop();
            Assert.That(session.ActiveLoop.Id.Sequence, Is.EqualTo(2));
            var money = Money(session);
            Assert.That((money.Transactions.Count, money.Shifts.Count, money.Obligations.Count, money.BalanceOf(Business), money.BalanceOf(Wallet)),
                Is.EqualTo((0, 0, 0, 30_000L, 0L)), "a new loop starts from the opening money; only knowledge carries over");
        }
    }
}
