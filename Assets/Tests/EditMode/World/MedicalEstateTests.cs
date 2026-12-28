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
    // ADR-645 (M7 step 3-3): the medical and estate districts and the days of two people, one of which differs by day. Handover ID 없음.
    // Same source is linked by Unity and headless.
    public sealed class MedicalEstateTests
    {
        private static readonly EntityId Player = MainScenarioContent.Protagonist;
        private static readonly EntityId Jeongheon = MedicalEstateContent.BaekJeongheon, Seojin = MedicalEstateContent.BaekSeojin;
        private static readonly EntityId[] People = { Jeongheon, Seojin };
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
        public void SetUp() => _folder = Path.Combine(Path.GetTempPath(), "PastFutureMedicalEstate", Guid.NewGuid().ToString("N"));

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

        private static WorldPosition At(LoopRuntime loop, EntityId npc) => State(loop, npc).PositionAt(loop.Simulation.Now);

        // --- Places ----------------------------------------------------------------------------------------------------

        [Test]
        public void Routes_FromTheStartRoom_ReachEveryNewPlace_OnFoot()
        {
            var city = MainCityContent.Create();
            foreach (var (name, place, site, district, least, most) in new[]
                     {
                         ("foundation", MedicalEstateContent.FoundationPost, MedicalEstateContent.FoundationSite, MainCityContent.Medical, 340.0, 390.0),
                         ("hospital", new WorldPosition(-325, 0, 45), MedicalEstateContent.MedicalStreetSite, MainCityContent.Medical, 350.0, 400.0),
                         ("wildlife", MedicalEstateContent.WildlifePost, MedicalEstateContent.WildlifeSite, MainCityContent.BaekrimEstate, 520.0, 560.0),
                         ("mansion gate", new WorldPosition(-503, 0, 8), MedicalEstateContent.StreetSite, MainCityContent.BaekrimEstate, 500.0, 540.0),
                     })
            {
                Assert.That(city.TryLocate(place, out var at) && at.Site == site && at.District == district, Is.True, name);
                Assert.That(city.TryFindWalkingRoute(Start, place, out var route), Is.True, name);
                Console.WriteLine($"[PastFuture.Measure] room to {name}: {route.Metres:F0} m, {route.EstimateGameDuration(3, 20).Milliseconds / 60_000.0:F0} game minutes");
                Assert.That(route.Metres, Is.InRange(least, most), name);
            }

            Assert.That(city.TryFindWalkingRoute(MedicalEstateContent.WildlifePost, OldTownCoastContent.BookshopLife.Post, out var south), Is.True);
            Assert.That(south.Metres, Is.LessThan(100), "the estate street opens to the old town");
            Assert.That(city.TryFindWalkingRoute(MedicalEstateContent.Mansion, MedicalEstateContent.FoundationPost, out var work), Is.True);
            Assert.That(work.Metres, Is.LessThan(250), "within an hour on foot (ADR-643)");
        }

        [Test]
        public void Everyone_HadTheSameRoutesBeforeThisStep()
        {
            var city = MainCityContent.Create();
            bool New(string id) => id.StartsWith("Site.Medical.") || id.StartsWith("Site.Estate.") || id.StartsWith("Site.Mountain.") || id.StartsWith("Site.Outskirts.") || id == OuterCityContent.QuayStreetSite || id == OuterCityContent.ShippingSite;
            var sites = city.Sites.Where(s => !New(s.Id)).ToList();
            Assert.That(sites.Count, Is.EqualTo(36), "two of them of ADR-647, one of ADR-648");
            var districts = city.Districts.Select(d => sites.Any(s => s.District == d.Id) ? d : new DistrictDefinition(d.Id, d.Number, d.Name, d.EnglishName, DistrictAuthoring.Unauthored));
            var before = new CityDefinition(city.WorldId, districts, sites, city.Portals.Where(p => sites.Count(s => p.Joins(s.Id)) == 2));
            var others = MainScenarioContent.CreateSessionDefinition().Loop.Npcs.Where(n => !People.Contains(n.Actor) && n.Actor != OuterCityContent.BaekTaesan && n.Actor != FormalMeetingsContent.HanJaewook && n.Actor != FormalMeetingsContent.Reporter && n.Actor != FormalContactsContent.YoonHaewon && n.Actor != OuterCityContent.BaekDohyeon).ToList();
            Assert.That(others.Count, Is.EqualTo(13));
            foreach (var npc in others)
            {
                var from = npc.InitialPosition;
                foreach (var step in npc.Steps)
                {
                    Assert.That(before.TryFindWalkingRoute(from, step.Destination, out var was), Is.True);
                    Assert.That(city.TryFindWalkingRoute(from, step.Destination, out var now), Is.True);
                    Assert.That(now.Waypoints, Is.EqualTo(was.Waypoints), npc.Id);
                    from = step.Destination;
                }
            }
        }

        // --- People ----------------------------------------------------------------------------------------------------

        [Test]
        public void Content_NamesOnlyWhatAnybodyCouldSee()
        {
            Assert.That(People, Is.EqualTo(new[] { MainScenarioCast.BaekJeongheon.Entity, MainScenarioCast.BaekSeojin.Entity }));
            var loop = MainScenarioContent.CreateSessionDefinition().Loop;
            Assert.That(loop.InitialActors.Skip(13).Take(2), Is.EqualTo(People));
            foreach (var later in new[] { MainScenarioCast.ParkJinsu })
                Assert.That(loop.InitialActors, Has.None.EqualTo(later.Entity), later.ContentId);
            var npcs = loop.Npcs.Where(n => People.Contains(n.Actor)).ToList();
            Assert.That(npcs.Count, Is.EqualTo(2));
            Assert.That(npcs.SelectMany(n => n.Steps).Select(s => s.Activity).Distinct(), Is.EquivalentTo(new[] { "Foundation.Work", "Home", "Wildlife.Work", "Mansion.Visit" }));
            foreach (var npc in npcs)
            {
                Assert.That(npc.Social, Is.Null, npc.Id);
                Assert.That(loop.Investigation.Memories.Any(m => m.Npc == npc.Actor) || loop.Investigation.Afterimages.Any(a => a.Npc == npc.Actor), Is.False, npc.Id);
            }
        }

        [Test]
        public void EachDay_FollowsItsOwnHours()
        {
            var loop = Running().ActiveLoop;
            var office = MedicalEstateContent.FoundationPost;
            var mansion = MedicalEstateContent.Mansion;
            void Expect(int day, int hour, int minute, WorldPosition jeongheon, WorldPosition seojin)
            {
                AdvanceTo(loop, GameTime.At(day, hour, minute));
                Assert.That(At(loop, Jeongheon), Is.EqualTo(jeongheon), $"3 on day {day} {hour}:{minute:00}");
                Assert.That(At(loop, Seojin), Is.EqualTo(seojin), $"6 on day {day} {hour}:{minute:00}");
            }

            Expect(1, 8, 0, mansion, MedicalEstateContent.SeojinHome);
            Expect(1, 9, 2, office, MedicalEstateContent.WildlifePost);
            Expect(1, 16, 0, office, MedicalEstateContent.WildlifePost);
            Expect(1, 17, 2, mansion, MedicalEstateContent.MansionGuest);
            Expect(1, 17, 58, mansion, MedicalEstateContent.MansionGuest);
            Expect(1, 18, 30, mansion, MedicalEstateContent.SeojinHome);
            Expect(2, 8, 45, mansion, MedicalEstateContent.MansionGuest); // the family meeting, ADR-647
            AdvanceTo(loop, GameTime.At(2, 9, 10));
            Assert.That(State(loop, Jeongheon).Status, Is.EqualTo(NpcRoutineStatus.Moving), "sets out at 09:00");
            Expect(2, 9, 58, office, MedicalEstateContent.WildlifePost);
            Expect(2, 17, 58, office, MedicalEstateContent.WildlifePost);
            Expect(2, 19, 0, mansion, MedicalEstateContent.SeojinHome);
            for (var day = 3; day <= 7; day++)
            {
                Expect(day, 9, 2, office, MedicalEstateContent.WildlifePost);
                Expect(day, 17, 0, office, MedicalEstateContent.WildlifePost);
                Expect(day, 19, 0, mansion, MedicalEstateContent.SeojinHome);
            }
        }

        [Test]
        public void TheTwo_NeverWalkInsideEachOther()
        {
            var loop = Running().ActiveLoop;
            for (var time = GameTime.At(1, 16, 30); time <= GameTime.At(1, 18, 30); time += GameDuration.FromSeconds(30))
            {
                AdvanceTo(loop, time);
                WorldPosition a = At(loop, Jeongheon), b = At(loop, Seojin);
                Assert.That(Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Z - b.Z) * (a.Z - b.Z))), Is.GreaterThan(1.0), time.ToString());
            }
        }

        [Test]
        public void TheSameDays_WhereverThePlayerIs_AfterASaveMidWalk_AndInTheNextLoop()
        {
            var room = Running(new WorldPosition(0, 0.05f, 1));
            var street = Running(new WorldPosition(-501, 0.05f, 15));
            var time = GameTime.At(1, 8, 30) + GameDuration.FromSeconds(30);
            AdvanceTo(room.ActiveLoop, time);
            AdvanceTo(street.ActiveLoop, time);
            Assert.That(State(street.ActiveLoop, Jeongheon).Status, Is.EqualTo(NpcRoutineStatus.Moving));
            var midWalk = Fingerprint(room.ActiveLoop, People);
            Assert.That(Fingerprint(street.ActiveLoop, People), Is.EqualTo(midWalk));

            var store = new FileSessionSaveStore(_folder, street.Id);
            var saves = new SessionSaveService(store, _codecs);
            Assert.That(saves.Save(street, SaveReasons.Manual).IsSaved, Is.True);
            var load = SessionSaveService.Load(store, MainScenarioContent.CreateSessionDefinition(), _codecs);
            Assert.That(load.Succeeded, Is.True, load.ToString());
            _sessions.Add(load.Session);
            var loaded = load.Session.ActiveLoop;
            loaded.Simulation.SetTimeScale(1);
            Assert.That(Fingerprint(loaded, People), Is.EqualTo(midWalk));
            AdvanceTo(room.ActiveLoop, GameTime.At(2, 9, 30));
            AdvanceTo(loaded, GameTime.At(2, 9, 30));
            Assert.That(Fingerprint(loaded, People), Is.EqualTo(Fingerprint(room.ActiveLoop, People)), "Day 2 after a load in Day 1");

            Execute(street.ActiveLoop, street.ActiveLoop.Termination.Restart(Player));
            Assert.That(saves.AdvanceToNextLoop(street).Succeeded, Is.True);
            Choose(street.ActiveLoop);
            AdvanceTo(street.ActiveLoop, time);
            Assert.That(Fingerprint(street.ActiveLoop, People), Is.EqualTo(midWalk), "the next loop repeats the day");
        }

        [Test]
        public void DailyLife_TakesOtherStaysForSingleDays_AndRefusesBadOnes()
        {
            var home = WestCityContent.OhHome;
            NpcStay Stay(int from, int to) => new NpcStay("Stay", WestCityContent.OhOuting, from * 60, to * 60);
            NpcDailyLife Life(Dictionary<int, NpcStay[]> other) => new NpcDailyLife("Life.Test", Player, "Home", home, 1, 3, new[] { Stay(10, 11) }, other);

            var life = Life(new Dictionary<int, NpcStay[]> { [2] = new[] { Stay(12, 13), new NpcStay("Late", home, 15 * 60, 16 * 60) } });
            var routine = life.Generate(MainCityContent.Create(), MainCityContent.NpcPace);
            Assert.That(routine.Steps.Select(s => s.Activity), Is.EqualTo(new[] { "Stay", "Home", "Stay", "Late", "Home", "Stay", "Home" }));
            Assert.That((life.StepOn(1, 0), life.StepOn(2, 0), life.StepOn(2, 2), life.StepOn(3, 0), life.StepOn(3, 1)), Is.EqualTo((0, 2, 4, 5, 6)));
            Assert.That(routine.Steps[2].NotBefore + routine.Steps[2].TravelTime, Is.EqualTo(GameTime.At(2, 12, 0)));
            Assert.That(routine.Steps[5].NotBefore + routine.Steps[5].TravelTime, Is.EqualTo(GameTime.At(3, 10, 0)));
            for (var i = 1; i < routine.Steps.Count; i++)
                Assert.That(routine.Steps[i - 1].NotBefore + routine.Steps[i - 1].TravelTime + routine.Steps[i - 1].ActivityTime, Is.LessThan(routine.Steps[i].NotBefore), "before step " + i);

            // The night before lasts until a minute before the next walk, whether that day begins later (above) or earlier.
            var early = Life(new Dictionary<int, NpcStay[]> { [2] = new[] { Stay(9, 10) } }).Generate(MainCityContent.Create(), MainCityContent.NpcPace);
            foreach (var steps in new[] { routine.Steps, early.Steps })
                for (var i = 1; i < steps.Count; i++)
                    if (steps[i - 1].Activity == "Home")
                        Assert.That(steps[i - 1].NotBefore + steps[i - 1].TravelTime + steps[i - 1].ActivityTime + GameDuration.FromSeconds(60), Is.EqualTo(steps[i].NotBefore), "the night before step " + i);

            Assert.That(Failure(() => Life(new Dictionary<int, NpcStay[]> { [4] = new[] { Stay(10, 11) } })), Is.TypeOf<ArgumentException>(), "no such day");
            Assert.That(Failure(() => Life(new Dictionary<int, NpcStay[]> { [2] = new NpcStay[0] })), Is.TypeOf<ArgumentException>(), "an empty day");
            Assert.That(Failure(() => Life(new Dictionary<int, NpcStay[]> { [2] = new NpcStay[] { null } })), Is.TypeOf<ArgumentException>());
        }
    }
}
