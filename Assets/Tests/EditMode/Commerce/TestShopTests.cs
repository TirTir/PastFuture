using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Application.Entities;
using PastFuture.Application.Items;
using PastFuture.Application.Knowledge;
using PastFuture.Application.Loops;
using PastFuture.Application.Persistence;
using PastFuture.Application.Player;
using PastFuture.Application.Prediction;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Commerce;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Health;
using PastFuture.Domain.Items;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.Commerce
{
    // ADR-606. Handover ID 없음 (16-12 Life/Economy의 축소 사례; 고용·재고·가격 계약은 NotRun). Shared Unity/headless source.
    public sealed class TestShopTests
    {
        private static readonly EntityId Player = MainScenarioContent.Protagonist;
        private static readonly EntityId Keeper = TestShopContent.Keeper;
        private static readonly EntityId Product = TestShopContent.Product;
        private static readonly EntityId Book = new EntityId(104);
        private static readonly WorldPosition AtShop = TestShopContent.Workplace;
        private static readonly WorldPosition Away = new WorldPosition(1f, 0, -25f);
        private readonly ScheduledEventPayloadCodecs _codec = ScheduledEventPayloadCodecs.CreateDefault();
        private readonly List<SessionRuntime> _sessions = new List<SessionRuntime>();
        private EntityPresentationRegistry _registry;
        private EntityBinding _playerBinding;
        private SessionRuntime _session;
        private string _folder;
        private LoopRuntime Loop => _session.ActiveLoop;
        private CommerceStore Money => Loop.World.Commerce;

        private sealed class View : IEntityPresentation
        {
            public View(EntityId id) => EntityId = id;
            public EntityId EntityId { get; }
            public string DebugName => EntityId.ToString();
        }

        [SetUp] public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "PastFutureShop", Guid.NewGuid().ToString("N"));
            _session = SessionRuntime.CreateNew(MainScenarioContent.CreateSessionDefinition());
            _sessions.Add(_session);
            _session.StartFirstLoop();
            Attach(_session);
        }

        [TearDown] public void TearDown()
        {
            foreach (var session in _sessions) session.Dispose();
            _sessions.Clear();
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        private void Attach(SessionRuntime session)
        {
            _registry = new EntityPresentationRegistry();
            Assert.That(_registry.TryBind(Player, new View(Player), out _playerBinding), Is.EqualTo(BindResult.Bound));
            var loop = session.ActiveLoop;
            loop.Simulation.SetTimeScale(1);
            if (loop.World.Abilities.Status == AbilitySelectionStatus.Completed) return;
            Execute(loop, loop.Abilities.Select(Player, new EntityId(105)));
        }

        private static CommandReceipt Execute(LoopRuntime loop, CommandSubmission submission, bool success = true)
        {
            Assert.That(submission.IsAccepted, Is.True, submission.ToString());
            loop.Simulation.Tick(0);
            Assert.That(loop.Simulation.TryGetReceipt(submission.Id, out var receipt), Is.True);
            if (success) Assert.That(receipt.IsCompleted, Is.True, receipt.ToString());
            return receipt;
        }

        private void MoveTo(WorldPosition position, SessionRuntime session = null)
        {
            var loop = (session ?? _session).ActiveLoop;
            var service = loop.PlayerPoses;
            Execute(loop, service.Observe(new PlayerPoseObservation(service.Context, _playerBinding, service.IssueSequence(), PlayerPose.At(position)), _registry));
        }

        private static void RunTo(LoopRuntime loop, GameTime time)
        {
            var guard = 0;
            while (loop.Simulation.Now < time && !loop.Simulation.IsFinal)
            {
                loop.Simulation.Tick(Math.Min((time.Milliseconds - loop.Simulation.Now.Milliseconds) / 1000.0, 30));
                Assert.That(++guard, Is.LessThan(10000), "Clock did not advance.");
            }
        }

        private static void Settle(SessionRuntime session)
        {
            for (var i = 0; i < 10 && !session.IsAtSafePoint; i++) session.ActiveLoop.Simulation.Tick(0);
            Assert.That(session.IsAtSafePoint, Is.True);
        }

        private static Exception Failure(Action action) { try { action(); return null; } catch (Exception e) { return e; } }
        private byte[] WorldBytes(LoopRuntime loop = null) => SaveJson.ToBytes(WorldSnapshot.Capture((loop ?? Loop).World, _codec));
        private long Wallet(LoopRuntime loop = null) => (loop ?? Loop).World.Commerce.BalanceOf(CommerceDefinition.PlayerAccount);
        private long Till() => Money.BalanceOf(CommerceDefinition.TillAccount);

        private void OpenShop()
        {
            RunTo(Loop, GameTime.At(1, 7, 6));
            MoveTo(AtShop);
        }

        private void FinishJob() => RunTo(Loop, Money.Work.StartedAt + new GameDuration(10 * 60_000 + 1000));

        private void WorkOnce()
        {
            OpenShop();
            Execute(Loop, Loop.Commerce.StartWork());
            FinishJob();
        }

        // ---- content and initial world ----

        [Test] public void Content_UsesTestIds_AndTheInitialWorldHasTheOpeningMoneyAndOneUnsoldProduct()
        {
            Assert.That(MainScenarioContent.Version, Is.EqualTo(new ContentVersion("PastFuture.Main", 38)));
            foreach (var id in new[] { Keeper, TestShopContent.Passerby, Product })
                Assert.That(EntityIdRanges.Classify(id), Is.EqualTo(EntityIdRange.TestFixture));
            Assert.That(Loop.Definition.Npcs.Count, Is.EqualTo(21), "ADR-649 and ADR-648 added one person each, ADR-647 added two people, ADR-629 added the shed keeper, ADR-632 the test officer, ADR-643 four people of 02 and 01, ADR-644 three shop keepers, ADR-645 two people of 06, ADR-646 two people of 07 and 06.");
            Assert.That((Wallet(), Till()), Is.EqualTo((1_000L, 100_000L)));
            Assert.That(Money.Transactions.Count, Is.Zero);
            Assert.That(Money.IsForSale(Product), Is.True);
            Assert.That(Money.Work.Status, Is.EqualTo(WorkStatus.Idle));
            Assert.That(WorldSnapshot.Validate(Loop.World), Is.Empty);
        }

        [Test] public void LoopDefinition_RejectsAShopWhoseKeeperHasNoRoutineStep()
        {
            var shop = new CommerceDefinition(Keeper, new[] { 0, 14 }, AtShop, 3, 2.5f, new GameDuration(1000), 1, 0, 0, null);
            var routine = TestShopContent.CreateKeeperRoutine();
            Assert.That(Failure(() => new LoopDefinition("Test.Shop.Invalid", Player, AbilitySelectionPolicy.ChooseOne,
                MainScenarioContent.CreateAbilities(), null, new[] { Keeper }, new[] { routine },
                playerStart: PlayerPose.At(default), commerce: shop)), Is.InstanceOf<ArgumentException>());
        }

        // ---- the job ----

        [Test] public void Work_NeedsTheKeeperAtTheShopAndThePlayerAtTheWorkplace()
        {
            MoveTo(AtShop);
            Assert.That(Execute(Loop, Loop.Commerce.StartWork(), false).Violation, Is.EqualTo(WorldRuleViolation.ShopUnattended), "07:00, still at home");
            RunTo(Loop, GameTime.At(1, 7, 6));
            MoveTo(Away);
            Assert.That(Execute(Loop, Loop.Commerce.StartWork(), false).Violation, Is.EqualTo(WorldRuleViolation.CommerceOutOfReach));
            Assert.That(Money.Work.Status, Is.EqualTo(WorkStatus.Idle));
        }

        [Test] public void Work_PaysTheWageExactlyOnce_AfterItsDuration()
        {
            OpenShop();
            Execute(Loop, Loop.Commerce.StartWork());
            var started = Money.Work.StartedAt;
            Assert.That(Execute(Loop, Loop.Commerce.StartWork(), false).Violation, Is.EqualTo(WorldRuleViolation.WorkUnavailable));
            // The operation itself refuses to pay early, not only the reaction that schedules it.
            var early = Loop.World.BeginChange(Loop.Simulation.Now)
                .Add(CommerceOperations.ProgressWork(Player, Loop.Definition.Commerce)).Build();
            Assert.That(Loop.Simulation.Commit(early).Status, Is.EqualTo(WorldCommitStatus.NoChange));
            Assert.That(Money.Transactions.Count, Is.Zero);
            RunTo(Loop, started + new GameDuration(10 * 60_000 - 1000));
            Assert.That((Money.Work.Status, Wallet()), Is.EqualTo((WorkStatus.Working, 1_000L)), "not before the duration");
            RunTo(Loop, started + new GameDuration(10 * 60_000 + 1000));
            Assert.That((Money.Work.Status, Wallet(), Till()), Is.EqualTo((WorkStatus.Paid, 11_000L, 90_000L)));
            var entry = Money.Transactions.Single();
            Assert.That((entry.Kind, entry.AmountOn(CommerceDefinition.TillAccount), entry.AmountOn(CommerceDefinition.PlayerAccount), entry.Key),
                Is.EqualTo((LedgerKind.Wage, -10_000L, 10_000L, CommerceDefinition.WageKeyFor(1))), "a wage moves from the till to the wallet under its day's key (ADR-631)");
            RunTo(Loop, started + new GameDuration(30 * 60_000));
            Assert.That(Money.Transactions.Count, Is.EqualTo(1));
            Assert.That(Execute(Loop, Loop.Commerce.StartWork(), false).Violation, Is.EqualTo(WorldRuleViolation.WorkUnavailable), "once per game day");
        }

        [Test] public void Work_OpensAgainOnTheNextGameDay_AndPaysOncePerDay()
        {
            // ADR-607: one wage per game day (once per loop before).
            WorkOnce();
            Assert.That(Loop.Commerce.CanStartWork, Is.False);
            RunTo(Loop, GameTime.At(2, 7, 6));
            Assert.That(Loop.Commerce.CanStartWork, Is.True);
            MoveTo(AtShop);
            Execute(Loop, Loop.Commerce.StartWork());
            FinishJob();
            Assert.That((Money.Work.Status, Wallet(), Till()), Is.EqualTo((WorkStatus.Paid, 21_000L, 80_000L)));
            Assert.That(Money.Transactions.Where(e => e.Kind != LedgerKind.Payroll).Select(e => (e.Kind, e.Time.Day)),
                Is.EqualTo(new[] { (LedgerKind.Wage, 1), (LedgerKind.Wage, 2) }), "the shed keeper's payroll is in the same ledger (ADR-631)");
            Assert.That(Execute(Loop, Loop.Commerce.StartWork(), false).Violation, Is.EqualTo(WorldRuleViolation.WorkUnavailable));
            Assert.That(WorldSnapshot.Validate(Loop.World), Is.Empty);
            var data = SaveJson.FromBytes<WorldSnapshotData>(WorldBytes());
            // ADR-631: a day's wage has one idempotency key, so a second wage of Day 1 cannot be recorded or restored.
            var wages = data.Commerce.Transactions.Where(t => t.Kind == (int)LedgerKind.Wage).ToArray();
            wages[1].Key = wages[0].Key;
            Assert.That(Failure(() => WorldSnapshot.Restore(data, _codec)), Is.InstanceOf<SnapshotException>(), "two wages under one day's key");
        }

        [Test] public void Keeper_AttendsOnDays1To7_ThenStaysHome()
        {
            var routine = TestShopContent.CreateKeeperRoutine();
            var shop = Loop.Definition.Commerce;
            Assert.That(routine.Steps.Count, Is.EqualTo(14));
            Assert.That(shop.PostSteps, Is.EqualTo(new[] { 0, 2, 4, 6, 8, 10, 12 }));
            for (var day = 1; day <= 7; day++)
            {
                var attend = routine.Steps[(day - 1) * 2];
                var home = routine.Steps[(day - 1) * 2 + 1];
                Assert.That((attend.Activity, attend.NotBefore, attend.Destination), Is.EqualTo(("TestShop.AttendShop", GameTime.At(day, 7, 3), TestShopContent.KeeperPost)), "day " + day);
                Assert.That((home.Activity, home.NotBefore, shop.IsPostStep((day - 1) * 2 + 1)), Is.EqualTo(("TestShop.GoHome", GameTime.At(day, 18, 0), false)), "day " + day);
                if (day < 7) Assert.That(home.NotBefore + home.TravelTime + home.ActivityTime, Is.EqualTo(GameTime.At(day + 1, 7, 3)), "back home until the next morning");
            }
        }

        [Test] public void Work_LeavingTheWorkplace_EndsItWithoutPay_AndItCanStartAgainFromZero()
        {
            OpenShop();
            Execute(Loop, Loop.Commerce.StartWork());
            RunTo(Loop, GameTime.At(1, 7, 10));
            MoveTo(Away);
            RunTo(Loop, GameTime.At(1, 7, 11));
            Assert.That((Money.Work.Status, Money.Transactions.Count), Is.EqualTo((WorkStatus.Idle, 0)));
            MoveTo(AtShop);
            Execute(Loop, Loop.Commerce.StartWork());
            RunTo(Loop, GameTime.At(1, 7, 17));
            Assert.That(Money.Work.Status, Is.EqualTo(WorkStatus.Working), "the earlier attempt's time does not count");
            FinishJob();
            Assert.That(Wallet(), Is.EqualTo(11_000L));
        }

        [Test] public void Work_TheKeeperDying_EndsItWithoutPay()
        {
            OpenShop();
            Execute(Loop, Loop.Commerce.StartWork());
            var death = Loop.World.BeginChange(Loop.Simulation.Now)
                .Add(HealthOperations.ConfirmDeath(Keeper, "Test.Shop.KeeperDeath", CauseRef.FromCommand(new Domain.Commands.CommandId(1)))).Build();
            Assert.That(Loop.Simulation.Commit(death).IsCommitted, Is.True);
            RunTo(Loop, Loop.Simulation.Now + new GameDuration(15 * 60_000));
            Assert.That((Money.Work.Status, Wallet()), Is.EqualTo((WorkStatus.Idle, 1_000L)));
        }

        [Test] public void Work_AtClosingTime_TheKeeperLeaving_EndsItWithoutPay()
        {
            RunTo(Loop, GameTime.At(1, 17, 55));
            MoveTo(AtShop);
            Execute(Loop, Loop.Commerce.StartWork());
            RunTo(Loop, GameTime.At(1, 18, 10));
            Assert.That((Money.Work.Status, Wallet()), Is.EqualTo((WorkStatus.Idle, 1_000L)));
        }

        // ---- buying ----

        [Test] public void Buy_IsRefusedWithoutTheKeeper_OutOfReach_OrWithoutEnoughMoney_AndChangesNothing()
        {
            MoveTo(AtShop);
            Assert.That(Execute(Loop, Loop.Commerce.Buy(Product), false).Violation, Is.EqualTo(WorldRuleViolation.ShopUnattended));
            RunTo(Loop, GameTime.At(1, 7, 6));
            MoveTo(Away);
            Assert.That(Execute(Loop, Loop.Commerce.Buy(Product), false).Violation, Is.EqualTo(WorldRuleViolation.CommerceOutOfReach));
            MoveTo(AtShop);
            var revision = Loop.World.Revision;
            Assert.That(Execute(Loop, Loop.Commerce.Buy(Product), false).Violation, Is.EqualTo(WorldRuleViolation.InsufficientFunds));
            Assert.That(Loop.World.Revision, Is.EqualTo(revision));
            Assert.That((Wallet(), Money.Transactions.Count, Money.IsForSale(Product)), Is.EqualTo((1_000L, 0, true)));
            Assert.That(Execute(Loop, Loop.Commerce.Buy(Book), false).IsCompleted, Is.False, "not a product");
        }

        [Test] public void Buy_AfterWorking_MovesMoneyAndOwnershipInOneChange_AndASecondRequestIsRefused()
        {
            WorkOnce();
            var first = Loop.Commerce.Buy(Product);
            var second = Loop.Commerce.Buy(Product);
            Execute(Loop, first);
            Assert.That(Loop.Simulation.TryGetReceipt(second.Id, out var receipt), Is.True);
            Assert.That(receipt.Violation, Is.EqualTo(WorldRuleViolation.AlreadySold));
            Assert.That((Wallet(), Till()), Is.EqualTo((6_000L, 95_000L)));
            Assert.That(Money.TryGetProduct(Product, out var record) && record.Owner == Player, Is.True);
            Assert.That(Money.Transactions.Count, Is.EqualTo(2));
            Assert.That((Money.Transactions[1].Kind, Money.Transactions[1].Item, Money.Transactions[1].Amount), Is.EqualTo((LedgerKind.Purchase, Product, 5_000L)));
            Assert.That(WorldSnapshot.Validate(Loop.World), Is.Empty);
        }

        [Test] public void AnUnsoldProduct_CannotBePickedUpOrMovedByTelekinesis_ABoughtOneCanBePickedUp()
        {
            var pickUp = Loop.World.BeginChange(Loop.Simulation.Now).Add(ItemOperations.PickUp(Product, Player)).Build();
            Assert.That(Loop.Simulation.Commit(pickUp).Violation, Is.EqualTo(WorldRuleViolation.ItemNotOwned));
            WorkOnce();
            Execute(Loop, Loop.Commerce.Buy(Product));
            var again = Loop.World.BeginChange(Loop.Simulation.Now).Add(ItemOperations.PickUp(Product, Player)).Build();
            Assert.That(Loop.Simulation.Commit(again).IsCommitted, Is.True);
        }

        [Test] public void Telekinesis_OnAnUnsoldProduct_IsRefused()
        {
            var session = SessionRuntime.CreateNew(MainScenarioContent.CreateSessionDefinition());
            _sessions.Add(session);
            session.StartFirstLoop();
            var loop = session.ActiveLoop;
            Execute(loop, loop.Abilities.Select(Player, new EntityId(109)));
            loop.Simulation.Tick(0); // AB_009 is usable once its initial effect is requested.
            var begin = loop.World.BeginChange(loop.Simulation.Now).Add(TelekinesisOperations.Begin(Application.Abilities.TelekinesisAbility.Id, Player, Product,
                new ItemMass(5_000), 1, default, null)).Build();
            Assert.That(loop.Simulation.Commit(begin).Violation, Is.EqualTo(WorldRuleViolation.ItemNotOwned));
        }

        [Test] public void Hud_ShowsOnlyThePlayersMoney_AndHintsForTheKeeperAndTheUnsoldProduct()
        {
            var hud = new PlayerHudReader(Loop, new ItemInteractionService(Loop.Simulation, _registry), new Application.Abilities.TelekinesisService(Loop.Simulation, _registry));
            Assert.That(hud.MoneyText, Is.EqualTo("잔액 1,000원"));
            Assert.That(hud.WorkHint(Keeper, 1), Is.EqualTo("[E] 일 시작"));
            Assert.That(hud.WorkHint(TestMysteryContent.Resident, 1), Is.Null);
            Assert.That(hud.BuyHint(Product, 1), Does.Contain("5,000원"));
            Assert.That(hud.BuyHint(Product, 4), Is.Null);
            Assert.That(hud.Hint(Product, 1), Is.Null, "no pick-up or telekinesis hint for an unsold product");
            OpenShop();
            Execute(Loop, Loop.Commerce.StartWork());
            Assert.That(hud.MoneyText, Does.EndWith("근무 중"));
            Assert.That(hud.WorkHint(Keeper, 1), Is.Null);
        }

        // ---- loop reset, save, prediction ----

        [Test] public void Restart_RestoresTheOpeningMoneyAndStock()
        {
            WorkOnce();
            Execute(Loop, Loop.Commerce.Buy(Product));
            Execute(Loop, Loop.Termination.Restart(Player));
            Assert.That(_session.AdvanceToNextLoop().Succeeded, Is.True);
            Attach(_session);
            Assert.That((Wallet(), Till(), Money.Transactions.Count), Is.EqualTo((1_000L, 100_000L, 0)));
            Assert.That(Money.IsForSale(Product), Is.True);
            Assert.That(Money.Work.Status, Is.EqualTo(WorkStatus.Idle));
        }

        [Test] public void SaveLoad_WhileWorking_PaysOnceAfterwards_AndAfterBuyingRestoresTheSameWorld()
        {
            var store = new FileSessionSaveStore(_folder, _session.Id);
            var saver = new SessionSaveService(store, _codec);
            OpenShop();
            Execute(Loop, Loop.Commerce.StartWork());
            Settle(_session);
            Assert.That(saver.Save(_session, SaveReasons.Manual).IsSaved, Is.True);
            var load = SessionSaveService.Load(store, _session.Definition, _codec);
            Assert.That(load.Session, Is.Not.Null, load.ToString());
            _sessions.Add(load.Session);
            var loop = load.Session.ActiveLoop;
            loop.Simulation.SetTimeScale(1);
            Attach(load.Session);
            // The restored loop keeps the saved player position, so the job goes on and is paid once.
            RunTo(loop, GameTime.At(1, 7, 30));
            Assert.That((Wallet(loop), loop.World.Commerce.Transactions.Count), Is.EqualTo((11_000L, 1)));
            MoveTo(AtShop, load.Session);
            Execute(loop, loop.Commerce.Buy(Product));
            Settle(load.Session);
            var bytes = WorldBytes(loop);
            Assert.That(saver.Save(load.Session, SaveReasons.Manual).IsSaved, Is.True);
            var second = SessionSaveService.Load(store, _session.Definition, _codec);
            _sessions.Add(second.Session);
            Assert.That(WorldBytes(second.Session.ActiveLoop), Is.EqualTo(bytes));
        }

        [Test] public void Snapshot_ThatDisagreesWithTheLedger_IsNotRestored()
        {
            WorkOnce();
            Execute(Loop, Loop.Commerce.Buy(Product));
            var bytes = WorldBytes();
            void Rejected(Action<WorldSnapshotData> tamper, string what)
            {
                var data = SaveJson.FromBytes<WorldSnapshotData>(bytes);
                tamper(data);
                Assert.That(Failure(() => WorldSnapshot.Restore(data, _codec)), Is.InstanceOf<SnapshotException>(), what);
            }
            Rejected(d => d.Commerce.Accounts[0].Balance += 1, "balance");
            Rejected(d => d.Commerce.Transactions = new[] { d.Commerce.Transactions[0] }, "missing purchase");
            Rejected(d => d.Commerce.Products[0].Owner = d.Commerce.Products[0].Seller, "owner");
            Rejected(d => d.Commerce.WorkStartedAt = d.Commerce.Transactions[0].Time + 1, "a paid job that started after its wage");
            Rejected(d => d.Commerce.Transactions[1].Id = 1, "ledger id");
            Rejected(d => d.Commerce = null, "missing section");
        }

        [Test] public void Prediction_PaysOnlyInsideTheSandbox()
        {
            OpenShop();
            Execute(Loop, Loop.Commerce.StartWork());
            RunTo(Loop, Money.Work.StartedAt + new GameDuration(5 * 60_000));
            Settle(_session);
            var before = WorldBytes();
            Assert.That(new PredictionSandbox(_codec).Predict(_session, GameDuration.FromSeconds(600)), Is.Not.Null);
            Assert.That(WorldBytes(), Is.EqualTo(before));
            Assert.That(Wallet(), Is.EqualTo(1_000L));
        }
    }
}
