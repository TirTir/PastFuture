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
using PastFuture.Domain.Facilities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.World
{
    // ADR-644 (M7 step 3-2): the old town, the coast, the north alley and three shops with their keepers. Handover ID 없음.
    // Same source is linked by Unity and headless.
    public sealed class OldTownCoastTests
    {
        private static readonly EntityId Player = MainScenarioContent.Protagonist;
        private static readonly EntityId[] People = { OldTownCoastContent.JeongMisuk, OldTownCoastContent.ChoiEunju, OldTownCoastContent.JangHyeonwoo };
        private static readonly EntityId[] Shops = { OldTownCoastContent.Bookshop, OldTownCoastContent.Restaurant, OldTownCoastContent.Cafe };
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
        public void SetUp() => _folder = Path.Combine(Path.GetTempPath(), "PastFutureOldTown", Guid.NewGuid().ToString("N"));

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

        private static (FacilityOperatingStatus, bool, bool) Parts(LoopRuntime loop, EntityId shop)
        {
            Assert.That(loop.World.Facilities.TryGet(shop, out var s), Is.True);
            return (s.Operating, s.IsLocked, s.IsDoorOpen);
        }

        private static string ShopsNow(LoopRuntime loop) => string.Join("\n", Shops.Select(id => $"{id} {Parts(loop, id)}"));

        // --- Places ----------------------------------------------------------------------------------------------------

        [Test]
        public void Routes_FromTheStartRoom_ReachEveryNewPlace_OnFoot()
        {
            var city = MainCityContent.Create();
            foreach (var (name, place, site, district, least, most) in new[]
                     {
                         ("alley", OldTownCoastContent.NorthHouse, OldTownCoastContent.AlleyNorthSite, MainCityContent.Residential, 100.0, 130.0),
                         ("bookshop", OldTownCoastContent.BookshopLife.Post, OldTownCoastContent.BookshopSite, MainCityContent.OldTown, 580.0, 640.0),
                         ("restaurant", OldTownCoastContent.RestaurantLife.Post, OldTownCoastContent.RestaurantSite, MainCityContent.OldTown, 580.0, 640.0),
                         ("cafe", OldTownCoastContent.CafeLife.Post, OldTownCoastContent.CafeSite, MainCityContent.Seaside, 560.0, 640.0),
                         ("beach", OldTownCoastContent.Beach, OldTownCoastContent.SandSite, MainCityContent.Seaside, 560.0, 640.0),
                     })
            {
                Assert.That(city.TryLocate(place, out var at) && at.Site == site && at.District == district, Is.True, name);
                Assert.That(city.TryFindWalkingRoute(Start, place, out var route), Is.True, name);
                Console.WriteLine($"[PastFuture.Measure] room to {name}: {route.Metres:F0} m, {route.EstimateGameDuration(3, 20).Milliseconds / 60_000.0:F0} game minutes");
                Assert.That(route.Metres, Is.InRange(least, most), name);
            }

            Assert.That(city.TryLocate(new WorldPosition(-310, 0, -286), out _), Is.False, "the water is no place");
        }

        [Test]
        public void EveryoneBeforeThisStep_KeepsTheirRoutes()
        {
            var city = MainCityContent.Create();
            bool New(string id) => id.StartsWith("Site.OldTown.") || id.StartsWith("Site.Seaside.") || id.StartsWith("Site.Residential.NorthAlley.") || id.StartsWith("Site.Medical.") || id.StartsWith("Site.Estate.") || id.StartsWith("Site.Mountain.") || id.StartsWith("Site.Outskirts.") || id == OuterCityContent.QuayStreetSite || id == OuterCityContent.ShippingSite;
            var sites = city.Sites.Where(s => !New(s.Id)).ToList();
            Assert.That(sites.Count, Is.EqualTo(18));
            var districts = city.Districts.Select(d => sites.Any(s => s.District == d.Id) ? d : new DistrictDefinition(d.Id, d.Number, d.Name, d.EnglishName, DistrictAuthoring.Unauthored));
            var before = new CityDefinition(city.WorldId, districts, sites, city.Portals.Where(p => sites.Count(s => p.Joins(s.Id)) == 2));
            var old = MainScenarioContent.CreateSessionDefinition().Loop.Npcs.Where(n => !People.Contains(n.Actor) && n.Actor != MedicalEstateContent.BaekJeongheon && n.Actor != MedicalEstateContent.BaekSeojin && n.Actor != OuterCityContent.BaekTaesan && n.Actor != OuterCityContent.BaekDohyeon).ToList();
            Assert.That(old.Count, Is.EqualTo(10));
            foreach (var npc in old)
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

        // --- Shops and keepers -----------------------------------------------------------------------------------------

        [Test]
        public void Content_UsesFormalIds_AndGivesNobodyASecretOrAName()
        {
            Assert.That(People, Is.EqualTo(new[] { MainScenarioCast.JeongMisuk.Entity, MainScenarioCast.ChoiEunju.Entity, MainScenarioCast.JangHyeonwoo.Entity }));
            var loop = MainScenarioContent.CreateSessionDefinition().Loop;
            Assert.That(loop.InitialActors, Has.None.EqualTo(MainScenarioCast.YoonHaewon.Entity), "postponed to step 4");
            Assert.That(loop.InitialActors, Has.None.EqualTo(MainScenarioCast.HanJaewook.Entity), "postponed to step 4");
            Assert.That(loop.InitialActors.Skip(10).Take(3), Is.EqualTo(People));
            foreach (var npc in loop.Npcs.Where(n => People.Contains(n.Actor)))
            {
                Assert.That(npc.Social, Is.Null, npc.Id);
                Assert.That(npc.Steps.Count, Is.EqualTo(28), npc.Id);
                Assert.That(loop.Investigation.Memories.Any(m => m.Npc == npc.Actor) || loop.Investigation.Afterimages.Any(a => a.Npc == npc.Actor), Is.False, npc.Id);
            }

            var shops = Shops.Select(loop.FindFacility).ToList();
            Assert.That(shops.Select(s => EntityIdRanges.Classify(s.Id)), Is.All.EqualTo(EntityIdRange.ContentFixed));
            Assert.That(shops.Select(s => s.Name), Is.EqualTo(new[] { "서점", "식당", "카페" }));
            Assert.That(shops.Select(s => s.Keeper), Is.EqualTo(new[] { OldTownCoastContent.JangHyeonwoo, OldTownCoastContent.JeongMisuk, OldTownCoastContent.ChoiEunju }));
            foreach (var shop in shops)
            {
                var portal = loop.City.Portals.Single(p => p.Id == shop.Entrance.Portal);
                Assert.That(portal.Position.Z, Is.EqualTo(shop.Entrance.Centre.Z));
                Assert.That(shop.Entrance.Size.Z, Is.GreaterThan(shop.Entrance.Size.X), "a door in a wall along z");
            }
        }

        [Test]
        public void Shops_OpenAndCloseWithTheirKeepers_EveryDay()
        {
            var loop = Running().ActiveLoop;
            var open = FacilityOperatingStatus.Open;
            var closed = FacilityOperatingStatus.Closed;
            foreach (var shop in Shops) Assert.That(Parts(loop, shop), Is.EqualTo((closed, true, false)));
            for (var day = 1; day <= 7; day++)
            {
                AdvanceTo(loop, GameTime.At(day, 8, 48));
                foreach (var shop in Shops) Assert.That(Parts(loop, shop), Is.EqualTo((closed, true, false)), $"day {day} before anyone comes");
                AdvanceTo(loop, GameTime.At(day, 8, 52));
                Assert.That(Parts(loop, OldTownCoastContent.Cafe), Is.EqualTo((closed, false, true)), $"day {day} the café is being prepared");
                AdvanceTo(loop, GameTime.At(day, 9, 5));
                Assert.That(Parts(loop, OldTownCoastContent.Cafe), Is.EqualTo((open, false, true)), $"day {day}");
                Assert.That(Parts(loop, OldTownCoastContent.Restaurant), Is.EqualTo((closed, false, true)), $"day {day} the restaurant is being prepared");
                Assert.That(Parts(loop, OldTownCoastContent.Bookshop), Is.EqualTo((closed, true, false)), $"day {day}");
                AdvanceTo(loop, GameTime.At(day, 12, 0));
                foreach (var shop in Shops) Assert.That(Parts(loop, shop), Is.EqualTo((open, false, true)), $"day {day} noon");
                foreach (var life in OldTownCoastContent.CreateLives()) Assert.That(State(loop, life.Actor).PositionAt(loop.Simulation.Now), Is.EqualTo(life.Post), life.Id);
                AdvanceTo(loop, GameTime.At(day, 19, 8));
                Assert.That(Parts(loop, OldTownCoastContent.Bookshop), Is.EqualTo((closed, true, false)), $"day {day}");
                Assert.That(Parts(loop, OldTownCoastContent.Restaurant), Is.EqualTo((open, false, true)), $"day {day}");
                AdvanceTo(loop, GameTime.At(day, 20, 30));
                foreach (var shop in Shops) Assert.That(Parts(loop, shop), Is.EqualTo((closed, true, false)), $"day {day} night");
                foreach (var life in OldTownCoastContent.CreateLives()) Assert.That(State(loop, life.Actor).PositionAt(loop.Simulation.Now), Is.EqualTo(life.Home), life.Id);
            }
        }

        [Test]
        public void BeingInAShopOutsideItsHours_IsNoCrime_AndAnInsideDoorAlwaysOpens()
        {
            var session = Running(new WorldPosition(-493, 0.05f, -126));
            var loop = session.ActiveLoop;
            Assert.That(loop.Facilities.UnauthorizedPresence, Is.EqualTo(OldTownCoastContent.Restaurant));
            AdvanceTo(loop, GameTime.At(1, 7, 30));
            Assert.That(loop.World.Crime.Crimes, Is.Empty, "only the test shed is watched");

            var locked = Running(new WorldPosition(-496, 0.05f, -124.5f)).ActiveLoop;
            Execute(locked, locked.Facilities.WorkDoor(Player, OldTownCoastContent.Restaurant));
            Assert.That(Parts(locked, OldTownCoastContent.Restaurant), Is.EqualTo((FacilityOperatingStatus.Closed, false, true)), "unlocked from the inside");
        }

        [Test]
        public void TheSameDay_WhereverThePlayerIs_AfterASaveMidWalk_AndInTheNextLoop()
        {
            var room = Running(new WorldPosition(0, 0.05f, 1));
            var street = Running(new WorldPosition(-501, 0.05f, -114));
            var time = GameTime.At(1, 8, 54) + GameDuration.FromSeconds(30);
            AdvanceTo(room.ActiveLoop, time);
            AdvanceTo(street.ActiveLoop, time);
            Assert.That(State(street.ActiveLoop, OldTownCoastContent.JeongMisuk).Status, Is.EqualTo(NpcRoutineStatus.Moving));
            var midWalk = Fingerprint(room.ActiveLoop, People) + ShopsNow(room.ActiveLoop);
            Assert.That(Fingerprint(street.ActiveLoop, People) + ShopsNow(street.ActiveLoop), Is.EqualTo(midWalk));

            var store = new FileSessionSaveStore(_folder, street.Id);
            var saves = new SessionSaveService(store, _codecs);
            Assert.That(saves.Save(street, SaveReasons.Manual).IsSaved, Is.True);
            var load = SessionSaveService.Load(store, MainScenarioContent.CreateSessionDefinition(), _codecs);
            Assert.That(load.Succeeded, Is.True, load.ToString());
            _sessions.Add(load.Session);
            var loaded = load.Session.ActiveLoop;
            loaded.Simulation.SetTimeScale(1);
            Assert.That(Fingerprint(loaded, People) + ShopsNow(loaded), Is.EqualTo(midWalk));
            AdvanceTo(room.ActiveLoop, GameTime.At(2, 9, 30));
            AdvanceTo(loaded, GameTime.At(2, 9, 30));
            Assert.That(Fingerprint(loaded, People) + ShopsNow(loaded), Is.EqualTo(Fingerprint(room.ActiveLoop, People) + ShopsNow(room.ActiveLoop)));

            Execute(street.ActiveLoop, street.ActiveLoop.Termination.Restart(Player));
            Assert.That(saves.AdvanceToNextLoop(street).Succeeded, Is.True);
            Choose(street.ActiveLoop);
            AdvanceTo(street.ActiveLoop, time);
            Assert.That(Fingerprint(street.ActiveLoop, People) + ShopsNow(street.ActiveLoop), Is.EqualTo(midWalk), "the next loop repeats the day");
        }
    }
}
