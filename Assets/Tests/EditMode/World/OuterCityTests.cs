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
    // ADR-646 (M7 step 3-4): the east of the harbor, the mountains, the outskirts and the days of two people. Handover ID 없음.
    // Same source is linked by Unity and headless.
    public sealed class OuterCityTests
    {
        private static readonly EntityId Player = MainScenarioContent.Protagonist;
        private static readonly EntityId Taesan = OuterCityContent.BaekTaesan, Dohyeon = OuterCityContent.BaekDohyeon;
        private static readonly EntityId[] People = { Taesan, Dohyeon };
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
        public void SetUp() => _folder = Path.Combine(Path.GetTempPath(), "PastFutureOuterCity", Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            foreach (var session in _sessions) session.Dispose();
            _sessions.Clear();
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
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

        private static double Distance(WorldPosition a, WorldPosition b) => Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Z - b.Z) * (a.Z - b.Z)));

        private static bool IsNew(string site) => site.StartsWith("Site.Mountain.") || (site.StartsWith("Site.Outskirts.") && site != FormalMeetingsContent.StationSite && site != FormalAccidentContent.HouseSite) || site == OuterCityContent.QuayStreetSite
            || site == OuterCityContent.ShippingSite || site == OuterCityContent.DohyeonHomeSite;

        // --- Places ----------------------------------------------------------------------------------------------------

        [Test]
        public void Routes_FromTheStartRoom_ReachEveryNewPlace_OnFoot()
        {
            var city = MainCityContent.Create();
            foreach (var (name, place, site, district, least, most) in new[]
                     {
                         ("shipping", OuterCityContent.ShippingPost, OuterCityContent.ShippingSite, MainCityContent.Harbor, 155.0, 180.0),
                         ("quay", OuterCityContent.Quay, OuterCityContent.QuayStreetSite, MainCityContent.Harbor, 160.0, 185.0),
                         ("lodge", new WorldPosition(-299, 0, 251), OuterCityContent.MountainSite, MainCityContent.NorthernMountains, 570.0, 610.0),
                         ("shut facility", OuterCityContent.ShutFacilityGate, OuterCityContent.MountainSite, MainCityContent.NorthernMountains, 570.0, 610.0),
                         ("station", OuterCityContent.StationFront, OuterCityContent.OutskirtsStreetSite, MainCityContent.Outskirts, 800.0, 850.0),
                     })
            {
                Assert.That(city.TryLocate(place, out var at) && at.Site == site && at.District == district, Is.True, name);
                Assert.That(city.TryFindWalkingRoute(Start, place, out var route), Is.True, name);
                Console.WriteLine($"[PastFuture.Measure] room to {name}: {route.Metres:F0} m, {route.EstimateGameDuration(3, 20).Milliseconds / 60_000.0:F0} game minutes");
                Assert.That(route.Metres, Is.InRange(least, most), name);
            }
        }

        [Test]
        public void TheNewRoads_AreDeadEnds_AndEveryoneKeepsTheirRoutes()
        {
            var city = MainCityContent.Create();
            var sites = city.Sites.Where(s => !IsNew(s.Id)).ToList();
            Assert.That(sites.Count, Is.EqualTo(49), "three of them of ADR-647, one each of ADR-648, ADR-649, ADR-650 and ADR-653");
            foreach (var way in new[] { OuterCityContent.StopEast, OuterCityContent.MountainRoadSouth, OuterCityContent.OldTownWest })
            {
                var cut = new CityDefinition(city.WorldId, city.Districts, city.Sites, city.Portals.Where(p => p.Id != way));
                var end = way == OuterCityContent.StopEast ? OuterCityContent.Quay : way == OuterCityContent.MountainRoadSouth ? OuterCityContent.Trail : OuterCityContent.StationFront;
                Assert.That(cut.TryFindWalkingRoute(Start, end, out _), Is.False, way + " is the only way");
            }

            var districts = city.Districts.Select(d => sites.Any(s => s.District == d.Id) ? d : new DistrictDefinition(d.Id, d.Number, d.Name, d.EnglishName, DistrictAuthoring.Unauthored));
            var before = new CityDefinition(city.WorldId, districts, sites, city.Portals.Where(p => sites.Count(s => p.Joins(s.Id)) == 2));
            var others = MainScenarioContent.CreateSessionDefinition().Loop.Npcs.Where(n => !People.Contains(n.Actor) && n.Actor != FormalMeetingsContent.HanJaewook && n.Actor != FormalMeetingsContent.Reporter && n.Actor != FormalContactsContent.YoonHaewon && n.Actor != FormalAccidentContent.ParkJinsu).ToList();
            Assert.That(others.Count, Is.EqualTo(15));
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
            Assert.That(People, Is.EqualTo(new[] { MainScenarioCast.BaekTaesan.Entity, MainScenarioCast.BaekDohyeon.Entity }));
            var loop = MainScenarioContent.CreateSessionDefinition().Loop;
            Assert.That(loop.InitialActors.Skip(15).Take(2), Is.EqualTo(People));
            var npcs = loop.Npcs.Where(n => People.Contains(n.Actor)).ToList();
            Assert.That(npcs.Count, Is.EqualTo(2));
            Assert.That(npcs.SelectMany(n => n.Steps).Select(s => s.Activity).Distinct(),
                Is.EquivalentTo(new[] { "Trail.Walk", "Lodge.Rest", "Forest.Work", "Home", "Shipping.Work", "Quay.Outing", "Mansion.Visit" }));
            foreach (var npc in npcs)
            {
                Assert.That(npc.Social, Is.Null, npc.Id);
                Assert.That(loop.Investigation.Memories.Any(m => m.Npc == npc.Actor) || loop.Investigation.Afterimages.Any(a => a.Npc == npc.Actor), Is.False, npc.Id);
            }

            // Ids of places say nothing about who lives there or what happened there.
            var ids = loop.City.Sites.Where(s => IsNew(s.Id)).Select(s => s.Id).Concat(loop.City.Portals.Where(p => IsNew(p.SiteA) || IsNew(p.SiteB)).Where(p => p.Id != FormalMeetingsContent.StationDoor && p.Id != FormalAccidentContent.HouseDoor).Select(p => p.Id)).ToList();
            Assert.That(ids.Count, Is.EqualTo(20), "a room and its entrance of ADR-652");
            foreach (var word in new[] { "Park", "Jinsu", "Child", "Orphan", "Crime", "Victim", "Baek" })
                Assert.That(ids.Where(id => id.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0), Is.Empty, word);
        }

        [Test]
        public void EveryDay_FollowsTheSameHours()
        {
            var loop = Running().ActiveLoop;
            void Expect(int day, int hour, int minute, WorldPosition taesan, WorldPosition dohyeon)
            {
                AdvanceTo(loop, GameTime.At(day, hour, minute));
                Assert.That(At(loop, Taesan), Is.EqualTo(taesan), $"5 on day {day} {hour}:{minute:00}");
                Assert.That(At(loop, Dohyeon), Is.EqualTo(dohyeon), $"11 on day {day} {hour}:{minute:00}");
            }

            for (var day = 1; day <= 7; day++)
            {
                // ADR-647: the family meeting on the morning of Day 2.
                Expect(day, 7, 20, OuterCityContent.Lodge, OuterCityContent.DohyeonHome);
                AdvanceTo(loop, GameTime.At(day, 8, 2));
                Assert.That(At(loop, Taesan), Is.EqualTo(OuterCityContent.Trail));
                if (day == 2) Assert.That(At(loop, Dohyeon), Is.EqualTo(FormalMeetingsContent.MansionSecondGuest));
                else Assert.That(State(loop, Dohyeon).Status, Is.EqualTo(NpcRoutineStatus.Moving), "on the way for over two hours");
                AdvanceTo(loop, GameTime.At(day, 9, 58));
                Assert.That(At(loop, Taesan), Is.EqualTo(OuterCityContent.Trail));
                if (day != 2) Expect(day, 10, 17, OuterCityContent.Lodge, OuterCityContent.ShippingPost);
                Expect(day, 13, 2, OuterCityContent.Forest, OuterCityContent.ShippingPost);
                Expect(day, 15, 58, OuterCityContent.Forest, OuterCityContent.ShippingPost);
                Expect(day, 16, 12, OuterCityContent.Lodge, OuterCityContent.ShippingPost);
                Expect(day, 18, 12, OuterCityContent.Lodge, OuterCityContent.Quay);
                Expect(day, 19, 58, OuterCityContent.Lodge, OuterCityContent.Quay);
                Expect(day, 22, 23, OuterCityContent.Lodge, OuterCityContent.DohyeonHome);
            }
        }

        [Test]
        public void At19OnDay2_BothAreFarFromTheCrosswalk()
        {
            var loop = Running().ActiveLoop;
            for (var time = GameTime.At(2, 18, 0); time <= GameTime.At(2, 20, 0); time += GameDuration.FromMinutes(5))
            {
                AdvanceTo(loop, time);
                foreach (var person in People) Assert.That(Distance(At(loop, person), WestCityContent.Crosswalk), Is.GreaterThan(250), person + " " + time);
            }
        }

        [Test]
        public void TheTwo_NeverStandOrWalkInsideAnybody()
        {
            var loop = Running().ActiveLoop;
            var everyone = loop.Definition.Npcs.Select(n => n.Actor).ToList();
            var close = new SortedSet<string>();
            for (var time = GameTime.At(1, 7, 30); time <= GameTime.At(2, 22, 30); time += GameDuration.FromSeconds(15))
            {
                AdvanceTo(loop, time);
                foreach (var person in People)
                    foreach (var other in everyone)
                        if (other != person && Distance(At(loop, person), At(loop, other)) < 0.7) close.Add($"{person} {other} {time}");
            }

            Assert.That(close, Is.Empty, string.Join("\n", close.Take(20)));
        }

        [Test]
        public void TheSameDays_WhereverThePlayerIs_AfterASaveMidWalk_AndInTheNextLoop()
        {
            var room = Running(new WorldPosition(0, 0.05f, 1));
            var quay = Running(new WorldPosition(30, 0.05f, -121));
            var time = GameTime.At(1, 9, 30) + GameDuration.FromSeconds(30);
            AdvanceTo(room.ActiveLoop, time);
            AdvanceTo(quay.ActiveLoop, time);
            Assert.That(State(quay.ActiveLoop, Dohyeon).Status, Is.EqualTo(NpcRoutineStatus.Moving));
            var midWalk = Fingerprint(room.ActiveLoop, People);
            Assert.That(Fingerprint(quay.ActiveLoop, People), Is.EqualTo(midWalk));

            var store = new FileSessionSaveStore(_folder, quay.Id);
            var saves = new SessionSaveService(store, _codecs);
            Assert.That(saves.Save(quay, SaveReasons.Manual).IsSaved, Is.True);
            var load = SessionSaveService.Load(store, MainScenarioContent.CreateSessionDefinition(), _codecs);
            Assert.That(load.Succeeded, Is.True, load.ToString());
            _sessions.Add(load.Session);
            var loaded = load.Session.ActiveLoop;
            loaded.Simulation.SetTimeScale(1);
            Assert.That(Fingerprint(loaded, People), Is.EqualTo(midWalk));
            AdvanceTo(room.ActiveLoop, GameTime.At(2, 13, 30));
            AdvanceTo(loaded, GameTime.At(2, 13, 30));
            Assert.That(Fingerprint(loaded, People), Is.EqualTo(Fingerprint(room.ActiveLoop, People)), "Day 2 after a load in Day 1");

            Execute(quay.ActiveLoop, quay.ActiveLoop.Termination.Restart(Player));
            Assert.That(saves.AdvanceToNextLoop(quay).Succeeded, Is.True);
            Choose(quay.ActiveLoop);
            AdvanceTo(quay.ActiveLoop, time);
            Assert.That(Fingerprint(quay.ActiveLoop, People), Is.EqualTo(midWalk), "the next loop repeats the day");
        }
    }
}
