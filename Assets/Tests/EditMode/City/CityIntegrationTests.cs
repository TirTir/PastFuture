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
using PastFuture.Application.Player;
using PastFuture.Application.Spatial;
using PastFuture.Domain.Commerce;
using PastFuture.Domain.Crime;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.Transit;
using PastFuture.Domain.World;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.City
{
    // ADR-636 (M6 step 9): the systems of M6 in one loop of Main, not each in its own fixture. Work, purchase, trespass, report,
    // arrest, fine, custody, release, both bus rides, payday, the Day 2 19:00 accident and the next loop. Handover ID 없음.
    // Same source is linked by headless.
    public sealed class CityIntegrationTests
    {
        private static readonly EntityId Player = MainScenarioContent.Protagonist;
        private static readonly EntityId Keeper = HarborShedContent.Keeper;
        private static readonly EntityId Officer = HarborPoliceContent.Officer;
        private static readonly SessionId FixedSession = new SessionId(new Guid("66666666-0000-0000-0000-000000000009"));
        private static readonly WorldPosition InShed = new WorldPosition(14, 0.05f, -110), NearScene = new WorldPosition(7, 0.05f, -107);
        private static readonly WorldPosition AtHarborDoor = new WorldPosition(-4, 0, -118.6f), AtCentralDoor = new WorldPosition(-304, 0, -118.6f);
        private static readonly WorldPosition Quiet = new WorldPosition(0, 0.05f, -60);

        private readonly ScheduledEventPayloadCodecs _codecs = ScheduledEventPayloadCodecs.CreateDefault();
        private readonly List<SessionRuntime> _sessions = new List<SessionRuntime>();
        private string _folder;

        private sealed class View : IEntityPresentation
        {
            public View(EntityId id) => EntityId = id;
            public EntityId EntityId { get; }
            public string DebugName => EntityId.ToString();
        }

        private sealed class Run
        {
            public SessionRuntime Session;
            public EntityPresentationRegistry Views;
            public EntityBinding Binding;
            public LoopRuntime Loop => Session.ActiveLoop;
            public RuntimeWorldState World => Loop.World;
            public GameTime Now => Loop.Simulation.Now;
        }

        [SetUp]
        public void SetUp() => _folder = Path.Combine(Path.GetTempPath(), "PastFutureCity", Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            foreach (var session in _sessions) session.Dispose();
            _sessions.Clear();
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        private Run Start(SessionDefinition definition = null)
        {
            var run = new Run { Session = new SessionRuntime(FixedSession, definition ?? MainScenarioContent.CreateSessionDefinition()) };
            _sessions.Add(run.Session);
            run.Session.StartFirstLoop();
            Begin(run);
            return run;
        }

        private static void Begin(Run run)
        {
            Bind(run);
            Execute(run, run.Loop.Abilities.Select(Player, new EntityId(109)));
            run.Loop.Simulation.Tick(0);
            Assert.That(run.Loop.Simulation.Clock.IsHeld, Is.False);
        }

        private static void Bind(Run run)
        {
            run.Loop.Simulation.SetTimeScale(1);
            run.Views = new EntityPresentationRegistry();
            Assert.That(run.Views.TryBind(Player, new View(Player), out run.Binding), Is.EqualTo(BindResult.Bound));
        }

        private static CommandReceipt Submit(Run run, CommandSubmission command)
        {
            Assert.That(command.IsAccepted, Is.True, command.ToString());
            run.Loop.Simulation.Tick(0);
            Assert.That(run.Loop.Simulation.TryGetReceipt(command.Id, out var receipt), Is.True);
            return receipt;
        }

        private static void Execute(Run run, CommandSubmission command)
        {
            var receipt = Submit(run, command);
            Assert.That(receipt.IsCompleted, Is.True, receipt.ToString());
        }

        private static void Move(Run run, WorldPosition position)
        {
            var poses = run.Loop.PlayerPoses;
            Execute(run, poses.Observe(new PlayerPoseObservation(poses.Context, run.Binding, poses.IssueSequence(), PlayerPose.At(position)), run.Views));
        }

        private static void AdvanceTo(Run run, GameTime time)
        {
            var ms = time.Milliseconds - run.Now.Milliseconds;
            Assert.That(ms, Is.GreaterThanOrEqualTo(0));
            while (ms > 0)
            {
                var step = Math.Min(ms, 60_000);
                run.Loop.Simulation.Tick(step / 1000.0);
                ms -= step;
            }

            Assert.That(run.Now, Is.EqualTo(time));
            Consistent(run);
        }

        /// <summary>The world is valid and no money was made or lost since the loop's opening balances, whatever happened.</summary>
        private static void Consistent(Run run)
        {
            Assert.That(WorldSnapshot.Validate(run.World), Is.Empty, run.Now.ToString());
            var accounts = run.World.Commerce.Accounts;
            Assert.That(accounts.Sum(a => run.World.Commerce.BalanceOf(a.Id)), Is.EqualTo(accounts.Sum(a => a.Opening)), "money is conserved at " + run.Now);
            Assert.That(run.World.Commerce.Transactions.All(t => t.Postings.Sum(p => p.Amount) == 0), Is.True);
        }

        private Run SaveAndLoad(Run run)
        {
            Assert.That(run.Session.IsAtSafePoint, Is.True, "a save point at " + run.Now);
            var store = new FileSessionSaveStore(Path.Combine(_folder, Guid.NewGuid().ToString("N")), run.Session.Id);
            Assert.That(new SessionSaveService(store, _codecs).Save(run.Session, SaveReasons.Manual).IsSaved, Is.True);
            var load = SessionSaveService.Load(store, run.Session.Definition, _codecs);
            Assert.That(load.Succeeded, Is.True, load.ToString());
            _sessions.Add(load.Session);
            var loaded = new Run { Session = load.Session };
            Assert.That(World(loaded), Is.EqualTo(World(run)), "the loaded world is the saved one");
            Bind(loaded);
            return loaded;
        }

        /// <summary>Lets the work of this instant finish, as the game does before it saves.</summary>
        private static Run ToSafePoint(Run run)
        {
            for (var i = 0; i < 10 && !run.Session.IsAtSafePoint; i++) run.Loop.Simulation.Tick(1);
            return run;
        }

        private string World(Run run) => System.Text.Encoding.UTF8.GetString(SaveJson.ToBytes(WorldSnapshot.Capture(run.World, _codecs)));

        private static NpcState Npc(Run run, EntityId id)
        {
            Assert.That(run.World.Npcs.TryGet(id, out var state), Is.True);
            return state;
        }

        private static LocationRef Where(Run run)
        {
            Assert.That(LocationQueries.TryLocatePlayer(run.Loop, out var where), Is.True);
            return where;
        }

        private static long Money(Run run) => run.Loop.Commerce.Balance;

        /// <summary>
        /// The protagonist's Day 1 through every M6 system. At each named point <paramref name="at"/> may replace the run by its
        /// saved and loaded self. Returns the run on Day 1 20:30.
        /// </summary>
        private static Run LiveDayOne(Run run, Func<string, Run, Run> at)
        {
            // The lane: a wage and a purchase.
            AdvanceTo(run, GameTime.At(1, 7, 6));
            Move(run, TestShopContent.Workplace);
            Execute(run, run.Loop.Commerce.StartWork());
            AdvanceTo(run, GameTime.At(1, 7, 10));
            run = at("working", run);
            AdvanceTo(run, GameTime.At(1, 7, 18));
            Assert.That(Money(run), Is.EqualTo(11_000), "1,000 and a wage of 10,000");
            Execute(run, run.Loop.Commerce.Buy(TestShopContent.Product));
            Assert.That(Money(run), Is.EqualTo(6_000), "a snack of 5,000");

            // The harbor before opening time: a trespass that the keeper sees when it comes to work, and reports.
            AdvanceTo(run, GameTime.At(1, 7, 20));
            Move(run, InShed);
            Assert.That(run.World.Crime.Crimes.Count, Is.EqualTo(1), "an actual crime though nobody sees it yet");
            Assert.That(run.World.Crime.Cases, Is.Empty);
            AdvanceTo(run, GameTime.At(1, 7, 58));
            run = at("reported", run);
            AdvanceTo(run, GameTime.At(1, 8, 4));
            var walk = Npc(run, Officer);
            Assert.That((walk.Status, walk.Destination), Is.EqualTo((NpcRoutineStatus.Responding, HarborPoliceContent.ShedScene)));
            Assert.That(run.World.Crime.Cases.Single().Suspect, Is.EqualTo(Player));
            run = at("dispatched", run);
            AdvanceTo(run, walk.EndsAt + GameDuration.FromMinutes(1));
            Move(run, NearScene);
            run.Loop.Simulation.Tick(1);
            Assert.That(run.World.Crime.Dispatches.Single().Phase, Is.EqualTo(DispatchPhase.Approaching));
            AdvanceTo(run, Npc(run, Officer).EndsAt);
            var custody = run.World.Crime.Custodies.Single();
            Assert.That((custody.IsHeld, custody.FinePaid, Money(run)), Is.EqualTo((true, true, 1_000L)), "a fine of 5,000");
            Assert.That(Where(run).Site, Is.EqualTo(MainCityContent.HarborCellSite));
            AdvanceTo(run, GameTime.At(1, 9, 30));
            run = at("in custody", run);
            Assert.That(Submit(run, run.Loop.Transit.Board()).IsCompleted, Is.False, "no bus from the cell");
            AdvanceTo(run, custody.ReleaseAt);
            Assert.That(run.World.Crime.Custodies.Single().Status, Is.EqualTo(CustodyStatus.Released));

            // To 01 and back with the last 1,000 won.
            AdvanceTo(run, GameTime.At(1, 10, 31));
            Move(run, AtHarborDoor);
            Execute(run, run.Loop.Transit.Board());
            AdvanceTo(run, GameTime.At(1, 10, 39));
            run = at("on the bus", run);
            AdvanceTo(run, GameTime.At(1, 10, 50));
            Assert.That((Where(run).District, Money(run)), Is.EqualTo((MainCityContent.Central, 500L)));
            AdvanceTo(run, GameTime.At(1, 11, 16));
            Move(run, AtCentralDoor);
            Execute(run, run.Loop.Transit.Board());
            AdvanceTo(run, GameTime.At(1, 11, 31));
            Assert.That((Where(run).Site, Money(run)), Is.EqualTo((MainCityContent.HarborStopSite, 0L)));
            Move(run, AtHarborDoor);
            Assert.That(Submit(run, run.Loop.Transit.Board()).Violation, Is.EqualTo(WorldRuleViolation.InsufficientFunds), "nothing left for a third ride");
            Assert.That(run.World.Transit.Rides.Select(r => r.Status), Is.EqualTo(new[] { RideStatus.Arrived, RideStatus.Arrived }));
            Move(run, Quiet);

            // The keeper's payday.
            AdvanceTo(run, GameTime.At(1, 19, 30));
            run = at("before payday", run);
            AdvanceTo(run, GameTime.At(1, 20, 30));
            Assert.That(run.World.Commerce.BalanceOf(HarborShedContent.KeeperAccount), Is.EqualTo(HarborShedContent.DailyWage));
            return run;
        }

        [Test]
        public void OneDay_ThroughWorkPurchaseCrimeCustodyBusAndPayday_BooksEveryMovementOnce_AndConservesMoney()
        {
            var run = LiveDayOne(Start(), (_, r) => r);
            var money = run.World.Commerce;
            Assert.That(money.Transactions.Select(t => (t.Kind, t.Amount)), Is.EqualTo(new[]
            {
                (LedgerKind.Wage, TestShopContent.Wage), (LedgerKind.Purchase, TestShopContent.Price), (LedgerKind.Fine, HarborPoliceContent.Fine),
                (LedgerKind.Fare, HarborBusContent.Fare), (LedgerKind.Fare, HarborBusContent.Fare), (LedgerKind.Payroll, HarborShedContent.DailyWage),
            }), "in the order it happened, nothing else");
            Assert.That(money.Transactions.Select(t => t.Key).Distinct().Count(), Is.EqualTo(6));
            Assert.That((money.BalanceOf(HarborPoliceContent.FineAccount), money.BalanceOf(HarborBusContent.FareAccount)), Is.EqualTo((5_000L, 1_000L)));
            var record = run.World.Crime.Cases.Single();
            Assert.That((run.World.Crime.Crimes.Count, record.Status, run.World.Crime.Dispatches.Single().Phase),
                Is.EqualTo((1, CaseStatus.Arrested, DispatchPhase.Done)));
            Assert.That(run.World.PlayerPose.Current.Relocations, Is.EqualTo(5), "the cell once, two rides on and off");
            Assert.That(run.Loop.IsTerminationRequested, Is.False);
        }

        [Test]
        public void SavingAndLoadingAtEveryStage_EndsInTheSameWorldAsNeverSaving()
        {
            var straight = LiveDayOne(Start(), (_, r) => ToSafePoint(r));
            var stages = new List<string>();
            var reloaded = LiveDayOne(Start(), (stage, r) => { stages.Add(stage); return SaveAndLoad(ToSafePoint(r)); });
            Assert.That(stages, Is.EqualTo(new[] { "working", "reported", "dispatched", "in custody", "on the bus", "before payday" }));
            Assert.That(World(reloaded), Is.EqualTo(World(straight)));
            AdvanceTo(straight, GameTime.At(3, 7, 0));
            AdvanceTo(reloaded, GameTime.At(3, 7, 0));
            Assert.That(World(reloaded), Is.EqualTo(World(straight)), "and stays the same afterwards");
        }

        [Test]
        public void NpcsLiveTheirOwnDays_WhateverTheProtagonistDoes()
        {
            var idle = Start();
            AdvanceTo(idle, GameTime.At(1, 20, 30));
            var busy = LiveDayOne(Start(), (_, r) => r);
            foreach (var hour in new[] { 21, 24 + 8, 24 + 12, 24 + 20, 48 + 12 })
            {
                var time = GameTime.At(1 + (hour / 24), hour % 24, 0);
                AdvanceTo(idle, time);
                AdvanceTo(busy, time);
                foreach (var npc in new[] { Keeper, Officer, TestShopContent.Keeper, TestShopContent.Passerby })
                {
                    var (a, b) = (Npc(idle, npc), Npc(busy, npc));
                    Assert.That((b.Status, b.StepIndex, b.PositionAt(time)), Is.EqualTo((a.Status, a.StepIndex, a.PositionAt(time))), npc + " at " + time);
                }
            }

            Assert.That(busy.World.Commerce.Shifts.Select(s => (s.Contract, s.Day, s.Start, s.End)), Is.EqualTo(idle.World.Commerce.Shifts.Select(s => (s.Contract, s.Day, s.Start, s.End))),
                "a trespass and a report do not cost the keeper its work");
            Assert.That(idle.World.Crime.Crimes, Is.Empty, "and nothing is reported when nothing happened");
        }

        [Test]
        public void DeathAtTheAccident_StartsANewLoop_WithNothingOfTheCityLeftOver()
        {
            var run = Start();
            var first = WorldSnapshot.Capture(InitialWorldBuilder.Build(FixedSession, new LoopId(2), run.Session.Definition), _codecs);
            run = LiveDayOne(run, (_, r) => r);
            AdvanceTo(run, GameTime.At(2, 18, 59));
            Move(run, WestCityContent.Crosswalk);
            for (var i = 0; i < 90 && !run.Session.IsLoopEnding; i++) run.Loop.Simulation.Tick(1);
            Assert.That(run.World.LoopState.Termination?.EffectiveTime, Is.EqualTo(GameTime.At(2, 19, 0)));
            Assert.That(run.World.Endings.Records.Single().Id, Is.EqualTo("END_001"));
            Assert.That(run.Session.AdvanceToNextLoop().Succeeded, Is.True);

            Assert.That(run.Now, Is.EqualTo(GameTime.Start));
            Assert.That((run.World.Commerce.Transactions.Count, run.World.Commerce.Shifts.Count, run.World.Commerce.Obligations.Count, run.World.Crime.Crimes.Count,
                run.World.Crime.Cases.Count, run.World.Crime.Custodies.Count, run.World.Transit.Rides.Count), Is.EqualTo((0, 0, 0, 0, 0, 0, 0)));
            Assert.That(Money(run), Is.EqualTo(TestShopContent.OpeningMoney));
            Assert.That(run.World.Commerce.Accounts.All(a => run.World.Commerce.BalanceOf(a.Id) == a.Opening), Is.True);
            var world = WorldSnapshot.Capture(run.World, _codecs);
            Assert.That(SaveJson.ToBytes(world.Commerce), Is.EqualTo(SaveJson.ToBytes(first.Commerce)));
            Assert.That(SaveJson.ToBytes(world.Crime), Is.EqualTo(SaveJson.ToBytes(first.Crime)));
            Assert.That(SaveJson.ToBytes(world.Facilities), Is.EqualTo(SaveJson.ToBytes(first.Facilities)));
            Assert.That(SaveJson.ToBytes(world.Npcs), Is.EqualTo(SaveJson.ToBytes(first.Npcs)));
            Assert.That(SaveJson.ToBytes(world.Items), Is.EqualTo(SaveJson.ToBytes(first.Items)));
            Assert.That(SaveJson.ToBytes(world.PlayerPose), Is.EqualTo(SaveJson.ToBytes(first.PlayerPose)));

            // The same day can be lived again with the same result.
            Begin(run);
            run = LiveDayOne(run, (_, r) => r);
            Assert.That((run.World.Commerce.Transactions.Count, Money(run)), Is.EqualTo((6, 0L)));
        }

        // --- The load fixture ------------------------------------------------------------------------------------------

        [Test]
        public void LoadCity_WorksAndPaysEveryWorkerEveryDay_PastDay7_AlsoAfterALoad()
        {
            const int workers = 12, days = 9;
            var straight = Start(LoadCity.Create(workers, days));
            var run = Start(LoadCity.Create(workers, days));
            for (var day = 1; day <= days; day++)
            {
                AdvanceTo(run, GameTime.At(day, 12, 0));
                Assert.That(run.World.Commerce.Shifts.Count(s => s.IsOpen), Is.EqualTo(workers + 1), "everyone is at work on Day " + day);
                if (day == 5) run = SaveAndLoad(run);
                AdvanceTo(run, GameTime.At(day, 20, 30));
                Assert.That(run.World.Commerce.Transactions.Count, Is.EqualTo((workers + 1) * day));
            }

            Assert.That(run.World.Commerce.Obligations.All(o => o.Status == PayrollStatus.Paid), Is.True);
            Assert.That(Enumerable.Range(0, workers).Select(i => run.World.Commerce.BalanceOf(LoadCity.Wallet(i))), Is.All.EqualTo(LoadCity.Wage * days));
            Assert.That(run.World.Commerce.BalanceOf(LoadCity.Business), Is.Zero);
            AdvanceTo(straight, GameTime.At(days, 20, 30));
            Assert.That(World(run), Is.EqualTo(World(straight)));
        }
    }
}
