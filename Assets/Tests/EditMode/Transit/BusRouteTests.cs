using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Abilities;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Application.Entities;
using PastFuture.Application.Items;
using PastFuture.Application.Knowledge;
using PastFuture.Application.Loops;
using PastFuture.Application.Persistence;
using PastFuture.Application.Player;
using PastFuture.Application.Prediction;
using PastFuture.Application.Streaming;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Commerce;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.Transit;
using PastFuture.Domain.World;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.Transit
{
    // ADR-634 (M6 step 8): one test bus between the harbor square and 01 by a fixed timetable; the fare, the ride and the seat
    // are one change. Handover ID 없음. Same source is linked by headless.
    public sealed class BusRouteTests
    {
        private static readonly EntityId Player = MainScenarioContent.Protagonist;
        private static readonly TransitDefinition Line = HarborBusContent.Create();
        private static readonly WorldPosition AtHarborDoor = new WorldPosition(-4, 0, -118.6f), AtCentralDoor = new WorldPosition(-304, 0, -118.6f);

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
            public IReadOnlyList<RideRecord> Rides => Loop.World.Transit.Rides;
            public PlayerPoseState Pose => Loop.World.PlayerPose.Current;
        }

        [SetUp]
        public void SetUp() => _folder = Path.Combine(Path.GetTempPath(), "PastFutureBus", Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            foreach (var session in _sessions) session.Dispose();
            _sessions.Clear();
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        private Run Start(long ability = 109)
        {
            var run = new Run { Session = SessionRuntime.CreateNew(MainScenarioContent.CreateSessionDefinition()) };
            _sessions.Add(run.Session);
            run.Session.StartFirstLoop();
            Bind(run);
            run.Loop.Simulation.SetTimeScale(1);
            Execute(run, run.Loop.Abilities.Select(Player, new EntityId(ability)));
            run.Loop.Simulation.Tick(0);
            return run;
        }

        private static void Bind(Run run)
        {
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

        private static void Look(Run run, PlayerPose pose)
        {
            var poses = run.Loop.PlayerPoses;
            Execute(run, poses.Observe(new PlayerPoseObservation(poses.Context, run.Binding, poses.IssueSequence(), pose), run.Views));
        }

        private static void Move(Run run, WorldPosition position) => Look(run, PlayerPose.At(position));

        private static void AdvanceTo(Run run, GameTime time)
        {
            var ms = time.Milliseconds - run.Loop.Simulation.Now.Milliseconds;
            Assert.That(ms, Is.GreaterThanOrEqualTo(0));
            while (ms > 0)
            {
                var step = Math.Min(ms, 60_000);
                run.Loop.Simulation.Tick(step / 1000.0);
                ms -= step;
            }

            Assert.That(run.Loop.Simulation.Now, Is.EqualTo(time));
        }

        private static void Refused(Run run, WorldRuleViolation why)
        {
            var before = run.Rides.Count;
            var money = run.Loop.Commerce.Balance;
            Assert.That(Submit(run, run.Loop.Transit.Board()).Violation, Is.EqualTo(why));
            Assert.That((run.Rides.Count, run.Loop.Commerce.Balance), Is.EqualTo((before, money)), "nothing changed");
        }

        /// <summary>At 07:31 on the harbor stop, on the 07:33 bus.</summary>
        private Run Boarded(long ability = 109)
        {
            var run = Start(ability);
            AdvanceTo(run, GameTime.At(1, 7, 31));
            Move(run, AtHarborDoor);
            Execute(run, run.Loop.Transit.Board());
            return run;
        }

        private Run SaveAndLoad(Run run)
        {
            for (var i = 0; i < 10 && !run.Session.IsAtSafePoint; i++) run.Loop.Simulation.Tick(1);
            Assert.That(run.Session.IsAtSafePoint, Is.True);
            var store = new FileSessionSaveStore(Path.Combine(_folder, Guid.NewGuid().ToString("N")), run.Session.Id);
            Assert.That(new SessionSaveService(store, _codecs).Save(run.Session, SaveReasons.Manual).IsSaved, Is.True);
            var load = SessionSaveService.Load(store, run.Session.Definition, _codecs);
            Assert.That(load.Succeeded, Is.True, load.ToString());
            _sessions.Add(load.Session);
            var loaded = new Run { Session = load.Session };
            Bind(loaded);
            loaded.Loop.Simulation.SetTimeScale(1);
            return loaded;
        }

        private byte[] World(Run run) => SaveJson.ToBytes(WorldSnapshot.Capture(run.Loop.World, _codecs));

        private static Exception Failure(Action action)
        {
            try { action(); return null; }
            catch (Exception e) { return e; }
        }

        private static float Metres(WorldPosition a, WorldPosition b) => a.DistanceTo(b);

        // --- Timetable -------------------------------------------------------------------------------------------------

        [Test]
        public void Timetable_EachStopHasADepartureEvery30Minutes_From0730To2100_OnDays1To7()
        {
            for (var day = 1; day <= 7; day++)
            {
                foreach (var stop in Line.Stops)
                {
                    var departures = new List<GameTime>();
                    var cursor = GameTime.At(day, 7, 0);
                    for (var trip = Line.NextFrom(stop, cursor); trip != null && trip.Departs.Day == day; trip = Line.NextFrom(stop, trip.Departs))
                    {
                        Assert.That(trip.From, Is.SameAs(stop));
                        Assert.That((trip.Departs - trip.StandsFrom, trip.Arrives - trip.Departs), Is.EqualTo((GameDuration.FromMinutes(3), GameDuration.FromMinutes(12))));
                        departures.Add(trip.Departs);
                    }

                    var first = stop == Line.First ? GameTime.At(day, 7, 33) : GameTime.At(day, 7, 48);
                    Assert.That(departures.Count, Is.EqualTo(27));
                    Assert.That(departures, Is.EqualTo(Enumerable.Range(0, 27).Select(i => first + GameDuration.FromMinutes(30 * i))));
                }

                Assert.That(Line.TripAt(GameTime.At(day, 7, 29)), Is.Null);
                Assert.That(Line.TripAt(GameTime.At(day, 7, 30)).From, Is.SameAs(Line.First));
                Assert.That(Line.TripAt(GameTime.At(day, 20, 59)).To, Is.SameAs(Line.First));
                Assert.That(Line.TripAt(GameTime.At(day, 21, 0)), Is.Null, "the service has ended");
            }

            Assert.That(Line.NextFrom(Line.First, GameTime.At(1, 21, 0)).Departs, Is.EqualTo(GameTime.At(2, 7, 33)), "the next morning");
            Assert.That(Line.NextFrom(Line.First, GameTime.At(7, 21, 0)), Is.Null);
            Assert.That(Line.TripAt(GameTime.At(8, 12, 0)), Is.Null);
        }

        [Test]
        public void BusPosition_StandsAndRunsEvenly_30KilometresPerHour_AndIsAFunctionOfTheTimeAlone()
        {
            Assert.That(Line.BusAt(GameTime.Start), Is.EqualTo(Line.First.Bus), "shut at the first stop before service");
            Assert.That(Line.BusAt(GameTime.At(1, 7, 33)), Is.EqualTo(Line.First.Bus));
            Assert.That(Line.BusAt(GameTime.At(1, 7, 39)).X, Is.EqualTo(-154).Within(1e-3), "halfway");
            Assert.That(Line.BusAt(GameTime.At(1, 7, 45)), Is.EqualTo(Line.Second.Bus));
            Assert.That(Line.BusAt(GameTime.At(1, 7, 54)).X, Is.EqualTo(-154).Within(1e-3), "and back");
            Assert.That(Line.BusAt(GameTime.At(1, 8, 0)), Is.EqualTo(Line.First.Bus));
            Assert.That(Line.BusAt(GameTime.At(3, 23, 0)), Is.EqualTo(Line.First.Bus));

            var metres = Metres(Line.First.Bus, Line.Second.Bus);
            Assert.That(metres, Is.EqualTo(300).Within(1e-3));
            var realSeconds = Line.RunTime.Milliseconds / 1000.0 / 20;
            Assert.That(metres / realSeconds * 3.6, Is.EqualTo(30).Within(1e-3), "km/h on screen at the 20x clock");
            var second = Metres(Line.BusAt(GameTime.At(1, 7, 39)), Line.BusAt(GameTime.At(1, 7, 39) + GameDuration.FromSeconds(1)));
            Assert.That(second, Is.EqualTo(300f / 720f).Within(1e-3), "no jumps");
        }

        [Test]
        public void TheWayOnFoot_JoinsTheStops_AndTakesNearlyThreeTimesAsLong()
        {
            var city = MainCityContent.Create();
            Assert.That(city.TryFindWalkingRoute(Line.First.Alight.Position, Line.Second.Alight.Position, out var route), Is.True);
            Assert.That(route.Portals, Is.EqualTo(new[] { MainCityContent.StopRoadEdge, MainCityContent.RoadCentralEdge }));
            Assert.That(route.Metres, Is.EqualTo(300).Within(0.5));
            var walk = route.EstimateGameDuration(3.0, 20);
            Assert.That(walk, Is.GreaterThan(GameDuration.FromMinutes(33)).And.LessThan(GameDuration.FromMinutes(34)));
            Assert.That(city.TryFindWalkingRoute(MainCityContent.HarborSquareCentre, Line.Second.Alight.Position, out var fromSquare), Is.True);
            Assert.That(fromSquare.Portals.First(), Is.EqualTo(MainCityContent.SquareSouthDoor));
            // Every place the bus passes is in a site, so a passenger always has a location.
            for (var time = GameTime.At(1, 7, 30); time <= GameTime.At(1, 8, 0); time += GameDuration.FromSeconds(5))
                Assert.That(city.TryLocate(Line.SeatAt(Line.TripAt(time) ?? Line.TripAt(GameTime.At(1, 7, 59)), time), out _), Is.True, time.ToString());
        }

        // --- Boarding --------------------------------------------------------------------------------------------------

        [Test]
        public void Board_PaysTheFare_RecordsTheRide_AndSeatsThePassenger_InOneChange()
        {
            var run = Start();
            AdvanceTo(run, GameTime.At(1, 7, 31));
            Move(run, AtHarborDoor);
            var revision = run.Loop.World.Revision;
            Execute(run, run.Loop.Transit.Board());
            Assert.That(run.Loop.World.Revision, Is.EqualTo(revision + 1), "one change");
            var ride = run.Rides.Single();
            Assert.That((ride.Actor, ride.Bus, ride.From, ride.To, ride.Status), Is.EqualTo((Player, HarborBusContent.Bus, HarborBusContent.HarborStop, HarborBusContent.CentralStop, RideStatus.Riding)));
            Assert.That((ride.BoardedAt, ride.Departs, ride.Arrives), Is.EqualTo((GameTime.At(1, 7, 31), GameTime.At(1, 7, 33), GameTime.At(1, 7, 45))));
            Assert.That(run.Loop.World.Commerce.TryGetTransaction(TransitOperations.FareKey(1), out var fare), Is.True);
            Assert.That((fare.Kind, fare.Amount, fare.Time), Is.EqualTo((LedgerKind.Fare, HarborBusContent.Fare, ride.BoardedAt)));
            Assert.That((run.Loop.Commerce.Balance, run.Loop.World.Commerce.BalanceOf(HarborBusContent.FareAccount)), Is.EqualTo((500L, 500L)));
            Assert.That((run.Pose.Pose.Position, run.Pose.Pose.Yaw, run.Pose.Relocations), Is.EqualTo((Line.SeatAt(Line.TripAt(ride.BoardedAt), ride.BoardedAt), 270f, 1L)), "seated, facing west");
        }

        [Test]
        public void Ride_CarriesThePassengerWithTheBus_AndPutsItOnTheOtherStop_ExactlyAtTheArrival()
        {
            var run = Boarded();
            AdvanceTo(run, GameTime.At(1, 7, 33));
            Assert.That(run.Pose.Pose.Position, Is.EqualTo(Line.SeatAt(Line.TripAt(GameTime.At(1, 7, 32)), GameTime.At(1, 7, 33))));
            foreach (var minute in new[] { 34, 39, 44 })
            {
                AdvanceTo(run, GameTime.At(1, 7, minute));
                var bus = Line.BusAt(run.Loop.Simulation.Now);
                Assert.That(run.Pose.Pose.Position, Is.EqualTo(new WorldPosition(bus.X + Line.Seat.X, bus.Y + Line.Seat.Y, bus.Z + Line.Seat.Z)));
                Assert.That((run.Pose.Relocations, run.Rides.Single().IsRiding), Is.EqualTo((1L, true)));
            }

            AdvanceTo(run, GameTime.At(1, 7, 45));
            Assert.That(run.Rides.Single().Status, Is.EqualTo(RideStatus.Arrived));
            Assert.That((run.Pose.Pose, run.Pose.Relocations, run.Pose.RelocatedAt), Is.EqualTo((Line.Second.Alight, 2L, GameTime.At(1, 7, 45))));
            Assert.That(LocationQueriesDistrict(run), Is.EqualTo(MainCityContent.Central));

            // It walks freely again, and the same bus takes it back for its last 500 won.
            Move(run, AtCentralDoor);
            Execute(run, run.Loop.Transit.Board());
            Assert.That(run.Pose.Pose.Yaw, Is.EqualTo(90f), "facing east");
            AdvanceTo(run, GameTime.At(1, 8, 0));
            Assert.That((run.Pose.Pose, run.Loop.Commerce.Balance), Is.EqualTo((Line.First.Alight, 0L)));
            Move(run, AtHarborDoor);
            Refused(run, WorldRuleViolation.InsufficientFunds);
        }

        private static DistrictId LocationQueriesDistrict(Run run)
        {
            Assert.That(PastFuture.Application.Spatial.LocationQueries.TryLocatePlayer(run.Loop, out var at), Is.True);
            return at.District;
        }

        [Test]
        public void Board_IsRefused_WithoutABus_TooFar_AtTheMomentItLeaves_OnlyThereAndOnlyOnce()
        {
            var run = Start();
            AdvanceTo(run, GameTime.At(1, 7, 29));
            Move(run, AtHarborDoor);
            Refused(run, WorldRuleViolation.BusNotAtStop);
            AdvanceTo(run, GameTime.At(1, 7, 30));
            Move(run, new WorldPosition(-4, 0, -117.5f));
            Refused(run, WorldRuleViolation.BusOutOfReach);
            Move(run, AtCentralDoor);
            Refused(run, WorldRuleViolation.BusOutOfReach);
            Move(run, AtHarborDoor);
            AdvanceTo(run, GameTime.At(1, 7, 33));
            Refused(run, WorldRuleViolation.BusNotAtStop);
            AdvanceTo(run, GameTime.At(1, 8, 2));
            Move(run, AtHarborDoor);
            // The same request twice in one frame is one Command; a later one is refused while riding.
            var first = run.Loop.Transit.Board();
            var second = run.Loop.Transit.Board();
            Assert.That((second.Status, second.Id), Is.EqualTo((CommandSubmissionStatus.AlreadyQueued, first.Id)));
            run.Loop.Simulation.Tick(0);
            Assert.That(run.Rides.Count, Is.EqualTo(1));
            Refused(run, WorldRuleViolation.ActorRiding);
            Assert.That(run.Loop.World.Commerce.Transactions.Count(t => t.Kind == LedgerKind.Fare), Is.EqualTo(1));
        }

        [Test]
        public void WhileRiding_TheBodyOnlyLooksAround_AndHandsAndTelekinesisWait()
        {
            var run = Boarded();
            AdvanceTo(run, GameTime.At(1, 7, 36));
            var seat = run.Pose.Pose.Position;
            Look(run, new PlayerPose(new WorldPosition(0, 0, -100), 120, 20, new WorldPosition(3, 0, 0)));
            Assert.That((run.Pose.Pose.Position, run.Pose.Pose.Yaw, run.Pose.Pose.Pitch), Is.EqualTo((seat, 120f, 20f)));
            AdvanceTo(run, GameTime.At(1, 7, 37));
            Assert.That((run.Pose.Pose.Yaw, run.Pose.Pose.Position.X < seat.X), Is.EqualTo((120f, true)), "it keeps looking there while the bus goes on");

            var item = MainScenarioContent.CreateSessionDefinition().Loop.SpatialItems[0].Item;
            var violation = run.Loop.World.Commit(run.Loop.World.BeginChange(run.Loop.Simulation.Now).Add(ItemOperationsPickUp(item)).Build());
            Assert.That(violation.Violation, Is.EqualTo(WorldRuleViolation.ActorRiding));

            seat = run.Pose.Pose.Position;
            // The observation alone, before the bus carries the passenger on in the same heartbeat.
            var seen = run.Loop.World.Commit(run.Loop.World.BeginChange(run.Loop.Simulation.Now)
                .Add(PlayerPoseOperations.Record(Player, new PlayerPose(new WorldPosition(0, 0, -100), 90, 10, new WorldPosition(3, 0, 0)), run.Pose.Sequence + 1, run.Loop.Simulation.Now)).Build());
            Assert.That((seen.IsCommitted, run.Pose.Pose.Position, run.Pose.Pose.Yaw), Is.EqualTo((true, seat, 90f)));
        }

        [Test]
        public void AnObjectHeldByTelekinesis_KeepsItsHolderOffTheBus_AndCannotBeTakenHoldOfOnBoard()
        {
            var run = Start();
            AdvanceTo(run, GameTime.At(1, 7, 31));
            Move(run, AtHarborDoor);
            var active = run.Loop.World.Activations.GetActiveBy(Player);
            Assert.That(active, Is.Empty, "the first lift is over");
            var item = new EntityId(101);
            WorldCommitResult Hold() => run.Loop.World.Commit(run.Loop.World.BeginChange(run.Loop.Simulation.Now)
                .Add(PastFuture.Domain.Abilities.TelekinesisOperations.Begin(TelekinesisAbility.Id, Player, item, TelekinesisAbility.DefaultMaxMass, 1, new PastFuture.Domain.Commands.CommandId(1))).Build());
            Assert.That(Hold().IsCommitted, Is.True);
            Refused(run, WorldRuleViolation.ActorControlling);
            var id = run.Loop.World.Activations.GetActiveBy(Player).Single().Id;
            var end = run.Loop.World.Commit(run.Loop.World.BeginChange(run.Loop.Simulation.Now)
                .Add(PastFuture.Domain.Abilities.TelekinesisOperations.End(id, Player, AbilityActivationEndReason.Released, new PastFuture.Domain.Commands.CommandId(2))).Build());
            Assert.That(end.IsCommitted, Is.True, end.ToString());
            Execute(run, run.Loop.Transit.Board());
            Assert.That(Hold().Violation, Is.EqualTo(WorldRuleViolation.ActorRiding));
        }

        private static WorldOperation ItemOperationsPickUp(EntityId item) => PastFuture.Domain.Items.ItemOperations.PickUp(item, Player);

        // --- Persistence, prediction, loops --------------------------------------------------------------------------

        [Test]
        public void SaveAndLoad_AtTheStop_OnTheRoad_AndAfterArrival_GoOnAsWithoutSaving()
        {
            var plain = Boarded();
            AdvanceTo(plain, GameTime.At(1, 7, 46));
            var expected = World(plain);
            foreach (var at in new[] { GameTime.At(1, 7, 32), GameTime.At(1, 7, 39) + GameDuration.FromSeconds(7), GameTime.At(1, 7, 45) + GameDuration.FromSeconds(9) })
            {
                var run = Boarded();
                AdvanceTo(run, at);
                var loaded = SaveAndLoad(run);
                Assert.That(World(loaded), Is.EqualTo(World(run)), at.ToString());
                Assert.That(loaded.Rides.Single().IsRiding, Is.EqualTo(at < GameTime.At(1, 7, 45)));
                AdvanceTo(loaded, GameTime.At(1, 7, 46));
                AdvanceTo(run, GameTime.At(1, 7, 46));
                Assert.That((loaded.Pose.Pose, loaded.Rides.Single().Status, loaded.Loop.Commerce.Balance), Is.EqualTo((Line.Second.Alight, RideStatus.Arrived, 500L)));
                Assert.That(World(loaded), Is.EqualTo(World(run)));
            }

            Assert.That(expected, Is.Not.Empty);
        }

        [Test]
        public void Snapshot_ThatDisagreesWithTheRide_IsRefused()
        {
            var run = Boarded();
            AdvanceTo(run, GameTime.At(1, 7, 40) + GameDuration.FromSeconds(5));
            for (var i = 0; i < 10 && !run.Session.IsAtSafePoint; i++) run.Loop.Simulation.Tick(1);
            var bytes = SaveJson.ToBytes(SessionSnapshots.Capture(run.Session, _codecs));
            Assert.That(Failure(() => SessionSnapshots.Restore(SaveJson.FromBytes<SessionSnapshotData>(bytes), run.Session.Definition, _codecs)), Is.Null);
            void Bad(Action<WorldSnapshotData> tamper, string what)
            {
                var data = SaveJson.FromBytes<SessionSnapshotData>(bytes);
                tamper(data.ActiveLoop.World);
                Assert.That(Failure(() => SessionSnapshots.Restore(data, run.Session.Definition, _codecs)), Is.Not.Null, what);
            }

            Bad(w => w.Transit = null, "no ride module");
            Bad(w => w.Transit.Rides = new RideData[0], "a fare without its ride");
            Bad(w => w.Transit.Rides[0].Fare = 1, "another fare than the ledger");
            Bad(w => w.Transit.Rides[0].Arrives += 60_000, "not on the timetable");
            Bad(w => w.Transit.Rides[0].Departs += 60_000, "a departure that does not exist");
            Bad(w => w.Transit.Rides[0].To = HarborBusContent.HarborStop, "to the stop it left");
            Bad(w => w.Transit.Rides[0].Status = (int)RideStatus.Arrived, "arrived before the arrival");
            Bad(w => w.Transit.Rides[0].Bus = Player.Value, "a ride on something else than the bus");
            Bad(w => w.PlayerPose.Relocations = 0, "seated by nothing");
            Bad(w => w.PlayerPose.Relocations = 2, "moved once more than it was seated");
            Bad(w => w.PlayerPose.Pose.Position.X += 5, "outside the bus");
        }

        [Test]
        public void Death_Restart_AndPrediction_LeaveNoRideInTheNewLoop_AndThePredictedRideInItsSandbox()
        {
            var run = Boarded();
            AdvanceTo(run, GameTime.At(1, 7, 40));
            var before = World(run);
            Assert.That(new PredictionSandbox(_codecs).Predict(run.Session, GameDuration.FromMinutes(10)), Is.Not.Null);
            Assert.That(World(run), Is.EqualTo(before), "the predicted arrival stays in the sandbox");

            Execute(run, run.Loop.Termination.Restart(Player));
            run.Session.AdvanceToNextLoop();
            Assert.That((run.Loop.Id.Sequence, run.Rides.Count, run.Loop.Commerce.Balance), Is.EqualTo((2, 0, TestShopContent.OpeningMoney)));
            Assert.That((run.Pose.Relocations, run.Pose.Pose), Is.EqualTo((0L, run.Pose.InitialPose)));
            Assert.That(run.Loop.Transit.BusPosition, Is.EqualTo(Line.First.Bus));
        }

        [Test]
        public void DeathOnTheRoad_StopsTheRide_WithoutAFault_AndItsWorldStaysValid()
        {
            var run = Boarded();
            AdvanceTo(run, GameTime.At(1, 7, 40));
            var died = run.Loop.World.Commit(run.Loop.World.BeginChange(run.Loop.Simulation.Now).Add(PastFuture.Domain.Health.HealthOperations.ConfirmDeath(Player, "Test.Bus", PastFuture.Domain.Commands.CauseRef.FromCommand(new PastFuture.Domain.Commands.CommandId(1)))).Build());
            Assert.That(died.IsCommitted, Is.True, died.ToString());
            Assert.That(Failure(() => run.Loop.Simulation.Tick(5)), Is.Null);
            Assert.That(run.Rides.Single().IsRiding, Is.True, "it never arrived");
            Assert.That(Failure(() => WorldSnapshot.Restore(WorldSnapshot.Capture(run.Loop.World, _codecs), _codecs)), Is.Null);
        }

        // --- Texts, regions, definitions -------------------------------------------------------------------------------

        [Test]
        public void HudTexts_SayTheNextDepartureAtAStop_AndTheArrivalWhileRiding()
        {
            var run = Start();
            var items = new ItemInteractionService(run.Loop.Simulation, run.Views);
            var hud = new PlayerHudReader(run.Loop, items, new TelekinesisService(run.Loop.Simulation, run.Views));
            Assert.That((hud.StopHint(true), hud.RideText), Is.EqualTo(((string)null, (string)null)), "far from a stop");
            AdvanceTo(run, GameTime.At(1, 7, 29));
            Move(run, AtHarborDoor);
            Assert.That(hud.StopHint(true), Is.EqualTo("항구 광장 정류장 · 다음 버스 중심 시가지 테스트 정류장행 07:33 출발 · 요금 500원"));
            AdvanceTo(run, GameTime.At(1, 7, 31));
            Assert.That(hud.StopHint(false), Does.StartWith("항구 광장 정류장"));
            Assert.That(hud.StopHint(true), Is.EqualTo("[E] 버스 타기 · 중심 시가지 테스트 정류장행 07:33 출발 · 요금 500원"));
            Execute(run, run.Loop.Transit.Board());
            Assert.That((hud.StopHint(true), hud.RideText), Is.EqualTo(((string)null, "버스 탑승 · 07:33 출발 · 중심 시가지 테스트 정류장 07:45 도착 예정")));
            AdvanceTo(run, GameTime.At(1, 7, 40));
            Assert.That(hud.RideText, Is.EqualTo("버스 이동 중 · 중심 시가지 테스트 정류장 07:45 도착 예정"));
        }

        [Test]
        public void Regions_TheSeatIsAlwaysInARegion_AndCrossesOneBoundaryOnTheWay()
        {
            var trip = Line.TripAt(GameTime.At(1, 7, 31));
            var seen = new List<string>();
            var regions = SliceRegions.Create();
            for (var time = trip.StandsFrom; time <= trip.Arrives; time += GameDuration.FromSeconds(1))
            {
                var at = Line.SeatAt(trip, time);
                var id = SliceRegions.At(at);
                Assert.That(regions.Single(r => r.Id == id).Distance(at), Is.Zero);
                if (seen.Count == 0 || seen[seen.Count - 1] != id) seen.Add(id);
            }

            Assert.That(seen, Is.EqualTo(new[] { SliceRegions.BusRoad, SliceRegions.Central }));
        }

        [Test] // ADR-638
        public void ShownBus_MovesOnWithEveryFrame_AndStandsStillWhileTheGameIsPaused()
        {
            foreach (var fps in new[] { 30, 60, 144 })
            {
                var run = Start();
                AdvanceTo(run, GameTime.At(1, 7, 34));
                run.Loop.Simulation.SetTimeScale(20);
                var transit = run.Loop.Transit;
                var x = transit.ShownBusPosition.X;
                Assert.That(x, Is.EqualTo(transit.BusPosition.X), "no time has passed since the heartbeat");
                for (var i = 0; i < fps; i++)
                {
                    run.Loop.Simulation.Tick(1.0 / fps);
                    var shown = transit.ShownBusPosition.X;
                    Assert.That(x - shown, Is.EqualTo(300.0 / 36 / fps).Within(0.001), $"{fps} fps, frame {i}");
                    Assert.That(transit.BusPosition.X - shown, Is.InRange(0, 0.42), "less than a heartbeat ahead of the world");
                    x = shown;
                }

                run.Loop.Simulation.Tick(0.02);
                x = transit.ShownBusPosition.X;
                using (run.Loop.Simulation.Clock.Pause("test"))
                {
                    run.Loop.Simulation.Tick(0.5);
                    Assert.That(transit.ShownBusPosition.X, Is.EqualTo(x), "paused");
                }
            }
        }

        [Test] // ADR-638
        public void ShownBus_IsAtTheStopWhenTheWorldArrives_AndNeverRunsPastAHeartbeat()
        {
            var run = Start();
            AdvanceTo(run, GameTime.At(1, 7, 44) + GameDuration.FromSeconds(59));
            var transit = run.Loop.Transit;
            run.Loop.Simulation.Tick(0.999);
            Assert.That(transit.ShownBusPosition.X, Is.EqualTo(Line.Second.Bus.X).Within(0.001), "about to arrive");
            run.Loop.Simulation.Tick(0.001);
            Assert.That(transit.ShownBusPosition, Is.EqualTo(Line.Second.Bus));

            AdvanceTo(run, GameTime.At(1, 7, 50));
            run.Loop.Simulation.Clock.AccumulateRealTime(30);
            Assert.That(transit.ShownBusPosition, Is.EqualTo(Line.BusAt(GameTime.At(1, 7, 50) + GameDuration.FromSeconds(1))), "a backlog is not drawn as if it had been processed");
        }

        [Test]
        public void Definitions_RejectAnImpossibleTimetable_AndALoopThatCannotHoldTheBus()
        {
            TransitDefinition Make(int start = 450, int trips = 27, long fare = 500, int first = 1, TransitStop second = null, float reach = 2f, string account = HarborBusContent.FareAccount) =>
                new TransitDefinition(HarborBusContent.Bus, "b", Line.First, second ?? Line.Second, Line.BodySize, Line.Seat, first, 7, start, trips, Line.Dwell, Line.RunTime, fare, account, reach);
            Assert.That(Make(), Is.Not.Null);
            Assert.That(Failure(() => Make(start: 400)), Is.TypeOf<ArgumentException>(), "Day 1 begins at 07:00");
            Assert.That(Make(start: 400, first: 2).TripAt(GameTime.At(2, 6, 41)), Is.Not.Null);
            Assert.That(Failure(() => Make(trips: 33)), Is.TypeOf<ArgumentException>(), "past midnight");
            Assert.That(Failure(() => Make(fare: 0)), Is.TypeOf<ArgumentException>());
            Assert.That(Failure(() => Make(second: Line.First)), Is.TypeOf<ArgumentException>());
            Assert.That(Failure(() => Make(reach: 0)), Is.InstanceOf<ArgumentException>());

            LoopDefinition Loop(TransitDefinition line, EconomyDefinition economy, CityDefinition city) => new LoopDefinition("Test.Bus", Player, AbilitySelectionPolicy.NotOfferedTestOnly, null, null,
                playerStart: PlayerPose.At(AtHarborDoor), city: city, economy: economy, transit: line);
            var money = new EconomyDefinition(new[] { HarborBusContent.CreateFareAccount() }, new EmploymentDefinition[0]);
            Assert.That(Loop(Line, money, MainCityContent.Create()).Transit, Is.SameAs(Line));
            Assert.That(Failure(() => Loop(Line, null, MainCityContent.Create())), Is.TypeOf<ArgumentException>(), "no fare account");
            Assert.That(Failure(() => Loop(Make(account: "Other"), money, MainCityContent.Create())), Is.TypeOf<ArgumentException>(), "another account");
            Assert.That(Failure(() => Loop(Line, money, null)), Is.TypeOf<ArgumentException>(), "no city");
            var full = MainCityContent.Create();
            var noWay = new CityDefinition(full.WorldId, full.Districts, full.Sites, full.Portals.Where(p => p.Id != MainCityContent.RoadCentralEdge
                && p.Id != WestCityContent.AvenueStopEast && p.Id != WestCityContent.AvenueStopWest && p.Id != OldTownCoastContent.StopWest)); // ADR-643: the avenue is a second way back
            Assert.That(Failure(() => Loop(Line, money, noWay)), Is.TypeOf<ArgumentException>(), "a stop nobody could walk back from");
        }
    }
}
