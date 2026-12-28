using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Application.Endings;
using PastFuture.Application.Entities;
using PastFuture.Application.Loops;
using PastFuture.Application.Persistence;
using PastFuture.Application.Player;
using PastFuture.Application.Prediction;
using PastFuture.Domain.Endings;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Player;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.Transit;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.Events
{
    // ADR-649 (M7 step 4-3): 박진수, his car, EVT_010 and END_001. Handover END_T001/END_T002 with the real accident; 조사 조건은 NotRun.
    // Same source is linked by Unity and headless.
    public sealed class FormalAccidentTests
    {
        private static readonly EntityId Player = MainScenarioContent.Protagonist, Jinsu = FormalAccidentContent.ParkJinsu, Car = FormalAccidentContent.Car;
        private static readonly GameTime Departs = GameTime.At(2, 18, 58), Accident = GameTime.At(2, 19, 0), Stops = Departs + GameDuration.FromSeconds(210);
        private static readonly WorldPosition Crosswalk = WestCityContent.Crosswalk;
        private readonly ScheduledEventPayloadCodecs _codecs = ScheduledEventPayloadCodecs.CreateDefault();
        private readonly List<SessionRuntime> _sessions = new List<SessionRuntime>();
        private string _folder;

        // Living to Day 2 18:55 takes a second or two; every test that starts there loads this one.
        private static byte[] _beforeTheAccident;

        private sealed class View : IEntityPresentation
        {
            public View(EntityId id) => EntityId = id;
            public EntityId EntityId { get; }
            public string DebugName => EntityId.ToString();
        }

        [SetUp]
        public void SetUp() => _folder = Path.Combine(Path.GetTempPath(), "PastFutureFormalAccident", Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            foreach (var session in _sessions) session.Dispose();
            _sessions.Clear();
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        private static CommandReceipt Execute(LoopRuntime loop, CommandSubmission command)
        {
            Assert.That(command.IsAccepted, Is.True, command.ToString());
            loop.Simulation.Tick(0);
            Assert.That(loop.Simulation.TryGetReceipt(command.Id, out var receipt) && receipt.IsCompleted, Is.True, receipt?.ToString());
            return receipt;
        }

        private static void Choose(LoopRuntime loop)
        {
            loop.Simulation.SetTimeScale(1);
            Execute(loop, loop.Abilities.Select(Player, new EntityId(109)));
            loop.Simulation.Tick(0);
        }

        private SessionRuntime Running()
        {
            var session = SessionRuntime.CreateNew(MainScenarioContent.CreateSessionDefinition());
            _sessions.Add(session);
            session.StartFirstLoop();
            Choose(session.ActiveLoop);
            return session;
        }

        private byte[] Capture(SessionRuntime session)
        {
            for (var i = 0; i < 10 && !session.IsAtSafePoint; i++) session.ActiveLoop.Simulation.Tick(1);
            return SaveJson.ToBytes(SessionSnapshots.Capture(session, _codecs));
        }

        private SessionRuntime Restore(byte[] bytes)
        {
            var session = SessionSnapshots.Restore(SaveJson.FromBytes<SessionSnapshotData>(bytes), MainScenarioContent.CreateSessionDefinition(), _codecs);
            _sessions.Add(session);
            session.ActiveLoop.Simulation.SetTimeScale(1);
            return session;
        }

        /// <summary>Day 2 18:55, the protagonist where given.</summary>
        private SessionRuntime BeforeTheAccident(WorldPosition? player = null)
        {
            if (_beforeTheAccident == null)
            {
                var lived = Running();
                AdvanceTo(lived.ActiveLoop, GameTime.At(2, 18, 55));
                _beforeTheAccident = Capture(lived);
            }

            var session = Restore(_beforeTheAccident);
            if (player.HasValue) Move(session.ActiveLoop, player.Value);
            return session;
        }

        private static void Move(LoopRuntime loop, WorldPosition position)
        {
            var views = new EntityPresentationRegistry();
            Assert.That(views.TryBind(Player, new View(Player), out var binding), Is.EqualTo(BindResult.Bound));
            var poses = loop.PlayerPoses;
            Execute(loop, poses.Observe(new PlayerPoseObservation(poses.Context, binding, poses.IssueSequence(), PlayerPose.At(position)), views));
        }

        private static void AdvanceTo(LoopRuntime loop, GameTime time)
        {
            var ms = time.Milliseconds - loop.Simulation.Now.Milliseconds;
            Assert.That(ms, Is.GreaterThanOrEqualTo(0));
            while (ms > 0 && !loop.Simulation.IsFinal)
            {
                var step = Math.Min(ms, 60_000);
                loop.Simulation.Tick(step / 1000.0);
                ms -= step;
            }
        }

        private static GameTime After(GameTime time, int seconds) => new GameTime(time.Milliseconds + (seconds * 1000L));
        private static WorldPosition At(LoopRuntime loop, EntityId npc) => loop.World.Npcs.TryGet(npc, out var state) ? state.PositionAt(loop.Simulation.Now) : throw new AssertionException(npc.ToString());
        private static ScheduledEvent Event(LoopRuntime loop, string id) => loop.World.Schedule.GetAll().Single(e => e.EventType == id);
        private static EventEvaluationDecision Decision(LoopRuntime loop, string id) => Event(loop, id).LastEvaluation.Decision;
        private static WorldPosition OnRoad(float z, float x = -304) => new WorldPosition(x, 0, z);

        private static void Survives(LoopRuntime loop, string what)
        {
            AdvanceTo(loop, GameTime.At(2, 19, 10));
            Assert.That(loop.IsTerminationRequested, Is.False, what);
            Assert.That(loop.World.Health.IsDead(Player), Is.False, what);
            Assert.That(loop.World.Endings.Records, Is.Empty, what);
        }

        // --- Content ---------------------------------------------------------------------------------------------------

        [Test]
        public void Content_IsTheFormalAccident_AtTheFormalPlaceAndHour()
        {
            var loop = MainScenarioContent.CreateSessionDefinition().Loop;
            Assert.That(Jinsu, Is.EqualTo(MainScenarioCast.ParkJinsu.Entity));
            Assert.That(loop.InitialActors.Last(), Is.EqualTo(Jinsu));
            var row = MainScenarioEvents.Find("EVT_010");
            Assert.That((row.Authoring, row.BaseTime), Is.EqualTo((FormalEventAuthoring.Authored, Accident)));
            var run = loop.VehicleRun;
            Assert.That((run.Vehicle, run.Driver, run.Departs, run.Arrives), Is.EqualTo((Car, Jinsu, Departs, Stops)));
            var accident = loop.InitialEvents.Single(e => e.EventType == "EVT_010");
            Assert.That(accident.Conditions.Participants.Select(p => p.Actor), Is.EqualTo(row.Participants.Select(p => p.Entity)));
            Assert.That(accident.Conditions.Preconditions.Single(c => c.Run != null).Run, Is.SameAs(run));
            Assert.That(accident.Time + accident.Conditions.Window, Is.EqualTo(Stops), "as long as the car moves");
            foreach (var p in new[] { run.From, run.To, Crosswalk })
                Assert.That(loop.City.TryLocate(p, out var at) && at.Site == WestCityContent.CrosswalkRoadSite && at.District == MainCityContent.Central, Is.True, p.ToString());
        }

        [Test]
        public void Content_TellsThePlayerNothing_AndNamesNobody()
        {
            var loop = MainScenarioContent.CreateSessionDefinition().Loop;
            Assert.That(loop.Investigation.Testimonies.Any(t => t.Npc == Jinsu) || loop.Investigation.Memories.Any(m => m.Npc == Jinsu)
                || loop.Investigation.Afterimages.Any(a => a.Npc == Jinsu) || loop.Investigation.Sightings.Any(s => s.Npc == Jinsu), Is.False);
            Assert.That(loop.InitialClaims.Any(c => c.Owner == Jinsu), Is.False);
            var ids = new[] { FormalAccidentContent.HouseSite, FormalAccidentContent.HouseDoor, FormalAccidentContent.DepartureId };
            foreach (var word in new[] { "Park", "Jinsu", "009", "Driver", "Accident" })
                Assert.That(ids.Any(id => id.IndexOf(word, StringComparison.Ordinal) >= 0), Is.False, word);
            foreach (var word in new[] { "박진수", "백정헌", "주인공" })
                Assert.That(loop.InitialEvents.Single(e => e.EventType == FormalAccidentContent.DepartureId).Conditions.Memory.Value, Does.Not.Contain(word));
        }

        // --- The car and its driver ------------------------------------------------------------------------------------

        [Test]
        public void TheCar_StandsUntil1858_RunsEvenly_AndStandsAtTheSouthEnd()
        {
            var loop = BeforeTheAccident().ActiveLoop;
            Assert.That(loop.World.Entities.TryGetKind(Car, out var kind) && kind == EntityKind.Vehicle, Is.True);
            Assert.That(loop.VehicleRun.Position, Is.EqualTo(FormalAccidentContent.CarNorth));
            AdvanceTo(loop, Departs);
            Assert.That(loop.VehicleRun.Position, Is.EqualTo(FormalAccidentContent.CarNorth));
            for (var second = 1; second <= 210; second++)
            {
                AdvanceTo(loop, After(Departs, second));
                Assert.That(loop.VehicleRun.Position.Z, Is.EqualTo(-13 - (0.4 * second)).Within(0.001), second.ToString());
                Assert.That(Math.Abs(At(loop, Jinsu).Z - loop.VehicleRun.Position.Z), Is.LessThan(0.5), "he sits in it");
            }

            AdvanceTo(loop, GameTime.At(2, 20, 0));
            Assert.That(loop.VehicleRun.Position, Is.EqualTo(FormalAccidentContent.CarSouth));
        }

        [Test]
        public void HeIsAtHome_ExceptForTheDriveOnDay2()
        {
            var loop = Running().ActiveLoop;
            foreach (var (time, place) in new[]
                     {
                         (GameTime.At(1, 7, 30), FormalAccidentContent.House), (GameTime.At(1, 19, 0), FormalAccidentContent.House), (GameTime.At(2, 16, 0), FormalAccidentContent.House),
                         (GameTime.At(2, 18, 32), FormalAccidentContent.CarNorth), (GameTime.At(2, 19, 4), FormalAccidentContent.CarSouth),
                         (GameTime.At(2, 21, 30), FormalAccidentContent.House), (GameTime.At(3, 19, 0), FormalAccidentContent.House), (GameTime.At(7, 23, 0), FormalAccidentContent.House),
                     })
            {
                AdvanceTo(loop, time);
                Assert.That(At(loop, Jinsu), Is.EqualTo(place), time.ToString());
            }
        }

        [Test]
        public void WithoutHim_TheCarNeverMoves_AndNobodyIsStruck()
        {
            foreach (var time in new[] { GameTime.At(2, 18, 55), GameTime.At(2, 18, 57) })
            {
                var loop = BeforeTheAccident(Crosswalk).ActiveLoop;
                AdvanceTo(loop, time);
                Execute(loop, loop.Termination.DebugKill(Jinsu));
                Survives(loop, time.ToString());
                Assert.That(Decision(loop, FormalAccidentContent.DepartureId), Is.EqualTo(EventEvaluationDecision.Cancelled));
                Assert.That(Decision(loop, "EVT_010"), Is.EqualTo(EventEvaluationDecision.Expired));
                Assert.That(loop.VehicleRun.Position, Is.EqualTo(FormalAccidentContent.CarNorth));
            }
        }

        [Test]
        public void WhenHeIsLate_TheCarStaysWhereItIs()
        {
            var main = MainScenarioContent.CreateSessionDefinition();
            var l = main.Loop;
            var steps = l.Npcs.Single(n => n.Actor == Jinsu).Steps;
            var wait = steps[0];
            var late = new NpcRoutineDefinition("Life.ParkJinsu", Jinsu, FormalAccidentContent.House,
                new[] { new NpcRoutineStep(wait.Activity, GameTime.At(2, 18, 0), wait.Destination, wait.TravelTime, wait.ActivityTime) }.Concat(steps.Skip(1)));
            var session = SessionRuntime.CreateNew(new SessionDefinition(main.Content, new LoopDefinition("Test.Late", Player, l.SelectionPolicy, l.Abilities, l.InitialEvents.Where(e => e.Conditions.Participants.Any(p => p.Actor == Jinsu)),
                new[] { Jinsu }, new[] { late }, playerStart: l.PlayerStart, city: l.City, npcPace: l.NpcPace, vehicleRun: l.VehicleRun)));
            _sessions.Add(session);
            session.StartFirstLoop();
            Choose(session.ActiveLoop);
            Move(session.ActiveLoop, Crosswalk);
            Survives(session.ActiveLoop, "he is still on his way");
            Assert.That(Event(session.ActiveLoop, FormalAccidentContent.DepartureId).LastEvaluation.Checks.Single(c => c.ConditionId == "driver.at").Reason, Is.EqualTo("Outside"));
            Assert.That(session.ActiveLoop.VehicleRun.Position, Is.EqualTo(FormalAccidentContent.CarNorth));
        }

        // --- The accident ----------------------------------------------------------------------------------------------

        [Test]
        public void OnTheCrosswalk_TheProtagonistDiesAt1900_AndEnd001IsRecorded()
        {
            var session = BeforeTheAccident(Crosswalk);
            var loop = session.ActiveLoop;
            AdvanceTo(loop, After(Accident, -1));
            Assert.That(loop.IsTerminationRequested, Is.False);
            AdvanceTo(loop, GameTime.At(2, 19, 5));
            Assert.That(loop.World.LoopState.Termination.Reason, Is.EqualTo(LoopTerminationReason.PlayerDeath));
            Assert.That(loop.World.Health.TryGetDeath(Player, out var death), Is.True);
            Assert.That((death.CauseKey, death.Time), Is.EqualTo(("EVT_010", Accident)));
            var record = loop.World.Endings.Records.Single();
            Assert.That((record.Id, record.Loop, record.Time, record.Actor), Is.EqualTo(("END_001", LoopId.First, Accident, Player)));
            Assert.That(record.Cause, Is.EqualTo(death.Cause));
            Assert.That(EndingCatalog.DisplayName(record.Id), Is.EqualTo("예정된 죽음"));
            Assert.That(Event(loop, "EVT_010").Outcome, Is.EqualTo(ScheduledEventOutcome.Executed));
            Assert.That(WorldSnapshot.Validate(loop.World), Is.Empty);
        }

        [Test]
        public void AnywhereInItsWay_ItStrikes_AsTheSameAccident()
        {
            foreach (var (place, seconds) in new[] { (OnRoad(-20), 12), (OnRoad(-40, -304.8f), 62), (OnRoad(-80, -303.2f), 162), (OnRoad(-97), 205) })
            {
                var loop = BeforeTheAccident(place).ActiveLoop;
                AdvanceTo(loop, GameTime.At(2, 19, 5));
                var record = loop.World.Endings.Records.Single();
                Assert.That(record.Id, Is.EqualTo("END_001"), place.ToString());
                Assert.That((record.Time.Milliseconds - Departs.Milliseconds) / 1000.0, Is.EqualTo(seconds).Within(1), place.ToString());
            }
        }

        [Test]
        public void OutOfItsWay_NobodyIsStruck_NothingIsRecorded_AndTheWorldGoesOn()
        {
            foreach (var (place, what) in new[]
                     {
                         (new WorldPosition(-309.5f, 0, -63), "the pavement"), (OnRoad(-63, -305.2f), "beside its way"), (OnRoad(-10.5f), "behind it"), (OnRoad(-100), "past where it stops"),
                         (new WorldPosition(-304, 3, -63), "far above"), (new WorldPosition(0.5f, 0, -0.8f), "at home"),
                     })
                Survives(BeforeTheAccident(place).ActiveLoop, what);

            var session = BeforeTheAccident();
            var loop = session.ActiveLoop;
            AdvanceTo(loop, GameTime.At(3, 7, 10));
            Assert.That((loop.Simulation.Now.Day, loop.Id, loop.World.Endings.Records.Count), Is.EqualTo((3, LoopId.First, 0)));
            Assert.That(WorldSnapshot.Validate(loop.World), Is.Empty);
        }

        [Test]
        public void OnlyWhereOneIsWhenItPasses_Counts()
        {
            var left = BeforeTheAccident(Crosswalk).ActiveLoop;
            AdvanceTo(left, After(Accident, -1));
            Move(left, new WorldPosition(-308, 0, -63));
            Survives(left, "stepped aside in time");

            var late = BeforeTheAccident(new WorldPosition(-308, 0, -63)).ActiveLoop;
            AdvanceTo(late, After(Accident, 20));
            Move(late, Crosswalk);
            Survives(late, "stepped onto the road behind it");

            var stopped = BeforeTheAccident().ActiveLoop;
            AdvanceTo(stopped, After(Stops, 1));
            Move(stopped, OnRoad(-99));
            Survives(stopped, "a standing car strikes nobody");
            var run = stopped.Definition.VehicleRun;
            Assert.That(run.Strikes(stopped.World, Stops, OnRoad(-99)), Is.True);
            Assert.That(run.Strikes(stopped.World, After(Stops, 1), OnRoad(-99)), Is.False, "whatever the event's window is");
            Assert.That(run.Strikes(stopped.World, Departs, OnRoad(-15)), Is.False, "nor before it sets out");
        }

        [Test]
        public void AnotherDeath_EvenOnTheRoadJustBefore_IsNotEnd001()
        {
            var session = BeforeTheAccident(Crosswalk);
            AdvanceTo(session.ActiveLoop, After(Accident, -5));
            Execute(session.ActiveLoop, session.ActiveLoop.Termination.DebugKill(Player));
            Assert.That(session.ActiveLoop.IsTerminationRequested, Is.True);
            Assert.That(session.AdvanceToNextLoop().Succeeded, Is.True);
            Assert.That(session.AllEndings, Is.Empty, "END_T002");
        }

        // --- The player's knowledge ------------------------------------------------------------------------------------

        [Test]
        public void TheSurvivor_LearnsNothing_AndSeesNoNotice()
        {
            var loop = BeforeTheAccident(new WorldPosition(-309.5f, 0, -63)).ActiveLoop;
            var known = loop.Knowledge.ForActor(Player).Reader.GetAll().Count;
            Survives(loop, "beside the crosswalk");
            Assert.That(loop.Knowledge.ForActor(Player).Reader.GetAll().Count, Is.EqualTo(known));
            Assert.That(loop.Knowledge.ForActor(Player).Inbox.Messages, Is.Empty);
            Assert.That(loop.Definition.InitialActors.Where(a => loop.Knowledge.ForActor(a).Reader.GetAll().Any(v => v.Key == FormalAccidentContent.DepartureMemory)), Is.EqualTo(new[] { Jinsu }));
        }

        [Test]
        public void AForecast_ShowsOnlyOnesOwnDeath_AndChangesNothing()
        {
            var struck = BeforeTheAccident(Crosswalk);
            var before = Capture(struck);
            var result = new PredictionSandbox(_codecs).PredictForProtagonist(struck, GameDuration.FromMinutes(10));
            Assert.That(result.Fragments.Count, Is.EqualTo(1), result.Refusal.ToString());
            Assert.That(result.Fragments.Single().ToString(), Does.Not.Contain("EVT_010").And.Not.Contain("9)"));
            Assert.That(Capture(struck), Is.EqualTo(before));
            Assert.That(struck.AllEndings, Is.Empty);

            var safe = BeforeTheAccident();
            Assert.That(new PredictionSandbox(_codecs).PredictForProtagonist(safe, GameDuration.FromMinutes(10)).Fragments, Is.Empty);
        }

        // --- Saves and loops -------------------------------------------------------------------------------------------

        [Test]
        public void TheSame_AfterASaveBeforeDuringAndAfterTheRun()
        {
            foreach (var time in new[] { GameTime.At(2, 18, 56), Departs, After(Departs, 1), After(Departs, 61), After(Accident, -1), After(Accident, 30), After(Stops, 5) })
                foreach (var place in new[] { Crosswalk, OnRoad(-90) })
                {
                    var session = BeforeTheAccident(place);
                    AdvanceTo(session.ActiveLoop, time);
                    if (session.IsLoopEnding || session.ActiveLoop.IsTerminationRequested) continue; // its save is the transition's, below
                    var loaded = Restore(Capture(session));
                    Assert.That(loaded.ActiveLoop.VehicleRun.Position, Is.EqualTo(session.ActiveLoop.VehicleRun.Position), time.ToString());
                    AdvanceTo(session.ActiveLoop, GameTime.At(2, 19, 5));
                    AdvanceTo(loaded.ActiveLoop, GameTime.At(2, 19, 5));
                    Assert.That(loaded.AllEndings.Single(), Is.EqualTo(session.AllEndings.Single()), time + " " + place);
                }

            var after = BeforeTheAccident();
            AdvanceTo(after.ActiveLoop, After(Stops, 5));
            var later = Restore(Capture(after));
            Assert.That(later.ActiveLoop.VehicleRun.Position, Is.EqualTo(FormalAccidentContent.CarSouth));
            Survives(later.ActiveLoop, "loaded after it");
        }

        [Test]
        public void TheNextLoop_HasTheCarBackAndTheEndingRemembered_AlsoFromAFile()
        {
            var session = BeforeTheAccident(Crosswalk);
            AdvanceTo(session.ActiveLoop, GameTime.At(2, 19, 5));
            var store = new FileSessionSaveStore(_folder, session.Id);
            Assert.That(new SessionSaveService(store, _codecs).AdvanceToNextLoop(session).Succeeded, Is.True);
            var load = SessionSaveService.Load(store, MainScenarioContent.CreateSessionDefinition(), _codecs);
            Assert.That(load.Succeeded, Is.True, load.ToString());
            _sessions.Add(load.Session);
            foreach (var s in new[] { session, load.Session })
            {
                Assert.That(s.ActiveLoop.Id.Sequence, Is.EqualTo(2));
                Assert.That(s.ActiveLoop.VehicleRun.Position, Is.EqualTo(FormalAccidentContent.CarNorth));
                Assert.That(s.ActiveLoop.World.Endings.Records, Is.Empty);
                var ending = s.ExperiencedEndings.Single();
                Assert.That((ending.Id, ending.Time), Is.EqualTo(("END_001", Accident)));
                Assert.That(s.Archive.Single().Death.CauseKey, Is.EqualTo("EVT_010"));
                using var journal = s.OpenJournal(Player);
                Assert.That(journal.Endings.Single().Id, Is.EqualTo("END_001"));
            }
        }

        [Test]
        public void ASaveWhoseEndingDisagrees_IsNotRestored()
        {
            var session = BeforeTheAccident(Crosswalk);
            AdvanceTo(session.ActiveLoop, GameTime.At(2, 19, 5));
            var world = SaveJson.ToBytes(WorldSnapshot.Capture(session.ActiveLoop.World, _codecs));
            void World(Action<WorldSnapshotData> tamper, string what)
            {
                var data = SaveJson.FromBytes<WorldSnapshotData>(world);
                tamper(data);
                Assert.That(Failure(() => WorldSnapshot.Restore(data, _codecs)), Is.InstanceOf<SnapshotException>(), what);
            }

            Assert.That(WorldSnapshot.Restore(SaveJson.FromBytes<WorldSnapshotData>(world), _codecs), Is.Not.Null);
            World(d => d.Endings[0].Id = TestEndings.AccidentDeath, "the test ending of the real accident");
            World(d => d.Endings[0].Id = TestEndings.SurvivedAccident, "survived and dead");
            World(d => d.Endings[0].Time -= 1000, "another time");
            World(d => d.Endings[0].Cause.Id = Event(session.ActiveLoop, "EVT_007").Id.Value, "another event");

            Assert.That(session.AdvanceToNextLoop().Succeeded, Is.True);
            var bytes = Capture(session);
            var changed = SaveJson.FromBytes<SessionSnapshotData>(bytes);
            changed.Endings[0].Time -= 1000;
            Assert.That(Failure(() => SessionSnapshots.Restore(changed, MainScenarioContent.CreateSessionDefinition(), _codecs)), Is.InstanceOf<SnapshotException>(), "not the archived death");
        }

        // --- Rules -----------------------------------------------------------------------------------------------------

        [Test]
        public void ADefinition_RejectsACarWithoutADriverADepartureOrAWay()
        {
            var main = MainScenarioContent.CreateSessionDefinition().Loop;
            LoopDefinition With(VehicleRunDefinition run, IEnumerable<ScheduledEventDefinition> events = null, IEnumerable<NpcRoutineDefinition> npcs = null) =>
                new LoopDefinition("Test.Car", Player, AbilitySelectionPolicy.ChooseOne, main.Abilities, events ?? FormalAccidentContent.CreateEvents(Player, run),
                    new[] { Jinsu }, npcs ?? FormalAccidentContent.CreateRoutines(), playerStart: main.PlayerStart, city: main.City, npcPace: main.NpcPace, vehicleRun: run);
            VehicleRunDefinition Run(EntityId? car = null, WorldPosition? to = null, string departure = FormalAccidentContent.DepartureId) => new VehicleRunDefinition(car ?? Car, Jinsu,
                FormalAccidentContent.CarNorth, to ?? FormalAccidentContent.CarSouth, Departs, FormalAccidentContent.RunTime, FormalAccidentContent.CarSize, departure);
            void Throws(Action action, string what) => Assert.That(Failure(action), Is.InstanceOf<ArgumentException>(), what);

            Assert.That(With(Run()).VehicleRun, Is.Not.Null);
            Throws(() => With(Run(), new ScheduledEventDefinition[0]), "no departure");
            Throws(() => With(Run(), FormalAccidentContent.CreateEvents(Player, Run())), "another car strikes");
            Throws(() => With(null, FormalAccidentContent.CreateEvents(Player, Run())), "no car");
            NpcRoutineDefinition[] DrivingTo(WorldPosition to) => new[] { new NpcRoutineDefinition("x", Jinsu, FormalAccidentContent.House, FormalAccidentContent.CreateRoutines()[0].Steps
                .Select((s, i) => i == 1 ? new NpcRoutineStep(s.Activity, s.NotBefore, to, s.TravelTime, s.ActivityTime) : s).Take(2)) };
            Assert.That(With(Run(to: OnRoad(-95)), npcs: DrivingTo(OnRoad(-95))).VehicleRun, Is.Not.Null);
            Throws(() => With(Run(to: OnRoad(-107)), npcs: DrivingTo(OnRoad(-107))), "off its road");
            Throws(() => With(Run(to: OnRoad(-90))), "he does not ride there");
            Throws(() => With(Run(car: Jinsu)), "the driver is no car");
            Throws(() => With(Run(), npcs: new[] { new NpcRoutineDefinition("x", Jinsu, FormalAccidentContent.House, new[] { new NpcRoutineStep("Home", Departs, FormalAccidentContent.House, GameDuration.FromMinutes(1), GameDuration.FromMinutes(1)) }) }), "nobody drives");
            Throws(() => EventConditionDefinition.Struck("c", "a", null), "no car named");
            Throws(() => Run(to: FormalAccidentContent.CarNorth), "no way");
        }

        private static Exception Failure(Action action) { try { action(); return null; } catch (Exception e) { return e; } }
    }
}
