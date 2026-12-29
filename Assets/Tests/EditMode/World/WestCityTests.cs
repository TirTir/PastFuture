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
using PastFuture.Application.Streaming;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.World
{
    // ADR-643 (M7 step 3-1): the first formal places and the days of the first formal people. Handover ID 없음.
    // Same source is linked by Unity and headless.
    public sealed class WestCityTests
    {
        private static readonly EntityId Player = MainScenarioContent.Protagonist;
        private static readonly EntityId Kang = WestCityContent.KangTaeseok, Lee = WestCityContent.LeeJunho, Kim = WestCityContent.KimSuyeon, Oh = WestCityContent.OhMinjae;
        private static readonly EntityId[] People = { Kang, Lee, Kim, Oh };
        private static readonly WorldPosition Start = new WorldPosition(0, 0.05f, -0.6f);
        private readonly ScheduledEventPayloadCodecs _codecs = ScheduledEventPayloadCodecs.CreateDefault();
        private readonly List<SessionRuntime> _sessions = new List<SessionRuntime>();
        private string _folder;

        private sealed class View : IEntityPresentation
        {
            public View(EntityId id) => EntityId = id;
            public EntityId EntityId { get; }
            public string DebugName => EntityId.ToString();
        }

        [SetUp]
        public void SetUp() => _folder = Path.Combine(Path.GetTempPath(), "PastFutureWestCity", Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            foreach (var session in _sessions) session.Dispose();
            _sessions.Clear();
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        private static Exception Failure(Func<object> create)
        {
            try { create(); return null; }
            catch (Exception e) { return e; }
        }

        private static void Execute(LoopRuntime loop, CommandSubmission command)
        {
            Assert.That(command.IsAccepted, Is.True, command.ToString());
            loop.Simulation.Tick(0);
            Assert.That(loop.Simulation.TryGetReceipt(command.Id, out var receipt) && receipt.IsCompleted, Is.True, receipt?.ToString());
        }

        private static void Choose(LoopRuntime loop)
        {
            loop.Simulation.SetTimeScale(1);
            Execute(loop, loop.Abilities.Select(Player, new EntityId(109)));
            loop.Simulation.Tick(0);
        }

        private SessionRuntime Running(WorldPosition? player = null)
        {
            var session = SessionRuntime.CreateNew(MainScenarioContent.CreateSessionDefinition());
            _sessions.Add(session);
            session.StartFirstLoop();
            var loop = session.ActiveLoop;
            Choose(loop);
            if (player.HasValue)
            {
                var views = new EntityPresentationRegistry();
                Assert.That(views.TryBind(Player, new View(Player), out var binding), Is.EqualTo(BindResult.Bound));
                var poses = loop.PlayerPoses;
                Execute(loop, poses.Observe(new PlayerPoseObservation(poses.Context, binding, poses.IssueSequence(), PlayerPose.At(player.Value)), views));
            }

            return session;
        }

        private static void AdvanceTo(LoopRuntime loop, GameTime time)
        {
            var ms = time.Milliseconds - loop.Simulation.Now.Milliseconds;
            Assert.That(ms, Is.GreaterThanOrEqualTo(0));
            while (ms > 0)
            {
                var step = Math.Min(ms, 60_000);
                loop.Simulation.Tick(step / 1000.0);
                ms -= step;
            }
        }

        private static NpcState State(LoopRuntime loop, EntityId npc)
        {
            Assert.That(loop.World.Npcs.TryGet(npc, out var state), Is.True, npc.ToString());
            return state;
        }

        private static string Fingerprint(LoopRuntime loop, IEnumerable<EntityId> npcs) => string.Join("\n", npcs.Select(id =>
        {
            var s = State(loop, id);
            return $"{id} {s.StepIndex} {s.Status} {s.StartedAt} {s.EndsAt} {s.Origin} {s.Destination} [{string.Join(";", s.Via)}] {s.PositionAt(loop.Simulation.Now)}";
        }));

        private static CityDefinition CityWithoutTheWest()
        {
            var city = MainCityContent.Create();
            var sites = city.Sites.Where(s => s.Id.StartsWith("Site.Test.")).ToList();
            var districts = city.Districts.Select(d => sites.Any(x => x.District == d.Id) ? d : new DistrictDefinition(d.Id, d.Number, d.Name, d.EnglishName, DistrictAuthoring.Unauthored));
            return new CityDefinition(city.WorldId, districts, sites, city.Portals.Where(p => sites.Count(s => p.Joins(s.Id)) == 2));
        }

        // --- Places ----------------------------------------------------------------------------------------------------

        [Test]
        public void FormalPlaces_EachLieWithinOneRegion_AndRegionsDoNotOverlap()
        {
            var city = MainCityContent.Create();
            var regions = SliceRegions.Create().ToList();
            var formal = city.Sites.Where(s => !s.Id.StartsWith("Site.Test.")).ToList();
            Assert.That(formal.Count, Is.EqualTo(50), "one of ADR-653, one of ADR-652, one of ADR-650, one of ADR-649, one of ADR-648, three of ADR-647, nine of ADR-643, fifteen of ADR-644, nine of ADR-645 and nine of ADR-646");
            Assert.That(city.Sites.Count, Is.EqualTo(59));
            foreach (var site in formal)
            {
                var region = regions.Single(r => r.Id == SliceRegions.At(new WorldPosition((site.Min.X + site.Max.X) / 2, 0, (site.Min.Z + site.Max.Z) / 2)));
                Assert.That(site.Min.X >= region.Min.X && site.Min.Z >= region.Min.Z && site.Max.X <= region.Max.X && site.Max.Z <= region.Max.Z, Is.True, site.Id);
            }

            for (var i = 0; i < regions.Count; i++)
                for (var j = i + 1; j < regions.Count; j++)
                    Assert.That(regions[i].Min.X < regions[j].Max.X && regions[j].Min.X < regions[i].Max.X && regions[i].Min.Z < regions[j].Max.Z && regions[j].Min.Z < regions[i].Max.Z,
                        Is.False, regions[i].Id + " overlaps " + regions[j].Id);
            Assert.That(regions.Select(r => r.Scene).Distinct().Count(), Is.EqualTo(regions.Count));
        }

        [Test]
        public void Route_FromTheStartRoomToTheCompany_GoesThroughTheLanesWestOpening()
        {
            var city = MainCityContent.Create();
            Assert.That(city.TryFindWalkingRoute(Start, WestCityContent.LeePost, out var route), Is.True);
            Assert.That(route.Portals, Is.EqualTo(new[] { MainCityContent.RoomDoor, WestCityContent.LaneWestDoor, WestCityContent.RoadAvenueEast, WestCityContent.CompanyDoor }));
            Assert.That(route.Metres, Is.InRange(345.0, 370.0));
            // About 39 game minutes on foot with the provisional sizes.
            Assert.That(route.EstimateGameDuration(3, 20), Is.GreaterThan(GameDuration.FromMinutes(37)).And.LessThan(GameDuration.FromMinutes(42)));
            Assert.That(city.TryFindWalkingRoute(WestCityContent.LeePost, WestCityContent.KangPost, out var across), Is.True);
            Assert.That(across.Sites, Does.Contain(WestCityContent.CrosswalkRoadSite), "the station is across the road");
            Assert.That(city.TryLocate(WestCityContent.Crosswalk, out var middle) && middle.Site == WestCityContent.CrosswalkRoadSite, Is.True);
        }

        [Test]
        public void TheCityIsARing_ButTheTestPeopleKeepTheirOldRoutes()
        {
            var city = MainCityContent.Create();
            foreach (var cut in new[] { WestCityContent.LaneWestDoor, MainCityContent.RoadCentralEdge, MainCityContent.LaneSouthDoor })
            {
                var open = new CityDefinition(city.WorldId, city.Districts, city.Sites, city.Portals.Where(p => p.Id != cut));
                Assert.That(open.TryFindWalkingRoute(new WorldPosition(0, 0, -10), new WorldPosition(-304, 0, -110), out _), Is.True, "still a way round without " + cut);
            }

            var before = CityWithoutTheWest();
            var walks = 0;
            foreach (var npc in MainScenarioContent.CreateSessionDefinition().Loop.Npcs.Where(n => n.Actor.Value >= 900000))
            {
                var from = npc.InitialPosition;
                foreach (var step in npc.Steps)
                {
                    Assert.That(before.TryFindWalkingRoute(from, step.Destination, out var old), Is.True);
                    Assert.That(city.TryFindWalkingRoute(from, step.Destination, out var now), Is.True);
                    Assert.That(now.Waypoints, Is.EqualTo(old.Waypoints), npc.Id);
                    Assert.That(now.Metres, Is.EqualTo(old.Metres), npc.Id);
                    from = step.Destination;
                    walks++;
                }
            }

            Assert.That(walks, Is.GreaterThan(20));
        }

        // --- People ----------------------------------------------------------------------------------------------------

        [Test]
        public void People_AreTheCastWithTheirFormalIds_AndCannotBeAskedOrInvestigatedYet()
        {
            Assert.That(People, Is.EqualTo(new[] { MainScenarioCast.KangTaeseok.Entity, MainScenarioCast.LeeJunho.Entity, MainScenarioCast.KimSuyeon.Entity, MainScenarioCast.OhMinjae.Entity }));
            var loop = MainScenarioContent.CreateSessionDefinition().Loop;
            Assert.That(loop.InitialActors.Skip(6).Take(4), Is.EqualTo(People));
            Assert.That(loop.Npcs.Select(n => n.Actor).Where(People.Contains), Is.EqualTo(People));
            foreach (var npc in loop.Npcs.Where(n => People.Contains(n.Actor)))
            {
                Assert.That(npc.Social, Is.Null, npc.Id);
                Assert.That(npc.Steps.Count, Is.EqualTo(14), npc.Id);
                Assert.That(loop.Investigation.Memories.Any(m => m.Npc == npc.Actor), Is.False, npc.Id);
                Assert.That(loop.Investigation.Afterimages.Any(a => a.Npc == npc.Actor), Is.False, npc.Id);
            }
        }

        [Test]
        public void People_LeaveAndArriveOnTime_OnEveryDay()
        {
            var expected = new[]
            {
                (Kang, WestCityContent.KangHome, WestCityContent.KangPost, 8 * 60, 21 * 60),
                (Lee, WestCityContent.LeeHome, WestCityContent.LeePost, 9 * 60, 18 * 60),
                (Kim, WestCityContent.KimHome, WestCityContent.KimPost, 9 * 60, 18 * 60),
                (Oh, WestCityContent.OhHome, WestCityContent.OhOuting, 14 * 60, 18 * 60),
            };
            var loop = Running().ActiveLoop;
            var routines = loop.Definition.Npcs.ToDictionary(n => n.Actor);
            foreach (var (npc, home, _, _, _) in expected) Assert.That(State(loop, npc).PositionAt(loop.Simulation.Now), Is.EqualTo(home));
            for (var day = 1; day <= 7; day++)
            {
                foreach (var minute in new[] { (7 * 60) + 10, 8 * 60, 9 * 60, 12 * 60, 14 * 60, (17 * 60) + 58, (20 * 60) + 58, 23 * 60 })
                {
                    // One minute of slack: an arrival is confirmed at a heartbeat.
                    AdvanceTo(loop, GameTime.At(day, minute / 60, minute % 60) + GameDuration.FromMinutes(1));
                    foreach (var (npc, home, place, arrive, leave) in expected)
                    {
                        var walk = routines[npc].Steps[(day - 1) * 2].TravelTime.Milliseconds / 60_000;
                        var state = State(loop, npc);
                        var at = state.PositionAt(loop.Simulation.Now);
                        if (minute >= arrive && minute < leave) Assert.That(at, Is.EqualTo(place), $"{npc} day {day} {minute}");
                        else if (minute + 1 < arrive - walk || minute >= leave + 60) Assert.That(at, Is.EqualTo(home), $"{npc} day {day} {minute}");
                        else Assert.That(state.Status, Is.EqualTo(NpcRoutineStatus.Moving), $"{npc} day {day} {minute}");
                    }
                }
            }
        }

        [Test]
        public void Walks_TakeTheRouteAtTheCommonPace_AndTheTwoOfficeWorkersNeverOverlap()
        {
            var loop = MainScenarioContent.CreateSessionDefinition().Loop;
            foreach (var npc in loop.Npcs.Where(n => People.Contains(n.Actor)))
            {
                var from = npc.InitialPosition;
                foreach (var step in npc.Steps)
                {
                    Assert.That(loop.City.TryFindWalkingRoute(from, step.Destination, out var route), Is.True);
                    Assert.That(step.TravelTime, Is.EqualTo(MainCityContent.NpcPace.WholeMinutes(route)));
                    from = step.Destination;
                }

                Console.WriteLine($"[PastFuture.Measure] {npc.Id} leaves {npc.Steps[0].NotBefore} walks {npc.Steps[0].TravelTime}");
            }

            var running = Running().ActiveLoop;
            var closest = double.MaxValue;
            foreach (var hour in new[] { 8, 18 })
            {
                AdvanceTo(running, GameTime.At(1, hour, 0));
                while (running.Simulation.Now < GameTime.At(1, hour + 1, 5))
                {
                    running.Simulation.Tick(5);
                    var now = running.Simulation.Now;
                    closest = Math.Min(closest, State(running, Lee).PositionAt(now).DistanceTo(State(running, Kim).PositionAt(now)));
                }
            }

            Assert.That(closest, Is.GreaterThan(1.5), "bodies are 0.7 m wide");
        }

        [Test]
        public void TheSameDay_WhereverThePlayerIs_AfterASaveMidWalk_AndInTheNextLoop()
        {
            var room = Running(new WorldPosition(0, 0.05f, 1));
            var avenue = Running(new WorldPosition(-304, 0.05f, -63));
            AdvanceTo(room.ActiveLoop, GameTime.At(1, 8, 30));
            AdvanceTo(avenue.ActiveLoop, GameTime.At(1, 8, 30));
            Assert.That(State(avenue.ActiveLoop, Lee).Status, Is.EqualTo(NpcRoutineStatus.Moving));
            var midWalk = Fingerprint(room.ActiveLoop, People);
            Assert.That(Fingerprint(avenue.ActiveLoop, People), Is.EqualTo(midWalk));

            var store = new FileSessionSaveStore(_folder, avenue.Id);
            var saves = new SessionSaveService(store, _codecs);
            Assert.That(saves.Save(avenue, SaveReasons.Manual).IsSaved, Is.True);
            var load = SessionSaveService.Load(store, MainScenarioContent.CreateSessionDefinition(), _codecs);
            Assert.That(load.Succeeded, Is.True, load.ToString());
            _sessions.Add(load.Session);
            var loaded = load.Session.ActiveLoop;
            Assert.That(Fingerprint(loaded, People), Is.EqualTo(midWalk));
            loaded.Simulation.SetTimeScale(1);
            AdvanceTo(room.ActiveLoop, GameTime.At(2, 9, 30));
            AdvanceTo(loaded, GameTime.At(2, 9, 30));
            Assert.That(Fingerprint(loaded, People), Is.EqualTo(Fingerprint(room.ActiveLoop, People)));

            Execute(avenue.ActiveLoop, avenue.ActiveLoop.Termination.Restart(Player));
            Assert.That(saves.AdvanceToNextLoop(avenue).Succeeded, Is.True);
            Choose(avenue.ActiveLoop);
            AdvanceTo(avenue.ActiveLoop, GameTime.At(1, 8, 30));
            Assert.That(Fingerprint(avenue.ActiveLoop, People), Is.EqualTo(midWalk), "the next loop repeats the day");
        }

        // --- The life definition ---------------------------------------------------------------------------------------

        [Test]
        public void DailyLife_MakesOneStepPerStayAndOneHome_AndRefusesDaysThatDoNotFit()
        {
            var city = MainCityContent.Create();
            var pace = MainCityContent.NpcPace;
            var home = WestCityContent.OhHome;
            NpcStay Stay(WorldPosition place, int from, int to) => new NpcStay("Stay", place, from, to);
            NpcDailyLife Life(int days, params NpcStay[] stays) => new NpcDailyLife("Life.Test", Oh, "Home", home, 1, days, stays);

            var life = Life(2, Stay(WestCityContent.OhOuting, 10 * 60, 11 * 60), Stay(WestCityContent.KangPost, 13 * 60, 14 * 60));
            var routine = life.Generate(city, pace);
            Assert.That((life.StaysOn(2).Count, life.StepOn(2, 1), routine.Steps.Count), Is.EqualTo((2, 4, 6)));
            Assert.That(routine.Steps.Select(s => s.Activity), Is.EqualTo(new[] { "Stay", "Stay", "Home", "Stay", "Stay", "Home" }));
            Assert.That(routine.Steps[1].NotBefore + routine.Steps[1].TravelTime, Is.EqualTo(GameTime.At(1, 13, 0)));
            Assert.That(routine.Steps[2].NotBefore, Is.EqualTo(GameTime.At(1, 14, 0)));
            Assert.That(routine.Steps[4].NotBefore + routine.Steps[4].TravelTime, Is.EqualTo(GameTime.At(2, 13, 0)));
            for (var i = 1; i < routine.Steps.Count; i++)
            {
                var previous = routine.Steps[i - 1];
                Assert.That(previous.NotBefore + previous.TravelTime + previous.ActivityTime, Is.LessThan(routine.Steps[i].NotBefore), "a spare minute before step " + i);
            }

            Assert.That(Failure(() => Life(1, Stay(WestCityContent.OhOuting, (7 * 60) + 30, 11 * 60)).Generate(city, pace)), Is.TypeOf<ArgumentException>(), "would leave before the loop begins");
            Assert.That(Failure(() => Life(1, Stay(WestCityContent.OhOuting, 10 * 60, 11 * 60), Stay(home, (11 * 60) + 5, 12 * 60)).Generate(city, pace)), Is.TypeOf<ArgumentException>(), "no time between stays");
            Assert.That(Failure(() => Life(2, Stay(WestCityContent.OhOuting, 60, 1439)).Generate(city, pace)), Is.InstanceOf<ArgumentException>(), "arrives before the loop begins");
            Assert.That(Failure(() => Life(2, Stay(WestCityContent.OhOuting, 8 * 60 + 30, 1439), Stay(home, 1439, 1439))), Is.TypeOf<ArgumentException>(), "an empty stay");
            Assert.That(Failure(() => Life(1, Stay(new WorldPosition(500, 0, 500), 10 * 60, 11 * 60)).Generate(city, pace)), Is.TypeOf<ArgumentException>(), "no route");
            Assert.That(Failure(() => Life(1)), Is.TypeOf<ArgumentException>(), "no stay");
            Assert.That(Failure(() => Life(0, Stay(home, 600, 700))), Is.TypeOf<ArgumentException>(), "no day");
            Assert.That(Failure(() => new NpcStay("", home, 600, 700)), Is.TypeOf<ArgumentException>());
        }
    }
}
