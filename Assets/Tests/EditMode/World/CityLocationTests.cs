using System;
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
using PastFuture.Application.Streaming;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.World
{
    // ADR-627 (M6 step 1). Handover ID 없음. Same source is linked by Unity and headless.
    public sealed class CityLocationTests
    {
        private static readonly EntityId Player = MainScenarioContent.Protagonist;
        private static readonly DistrictId A = new DistrictId("Test.A"), B = new DistrictId("Test.B");
        private readonly ScheduledEventPayloadCodecs _codecs = ScheduledEventPayloadCodecs.CreateDefault();
        private string _folder;
        private SessionRuntime _session;
        private SessionSaveService _saves;
        private EntityPresentationRegistry _views;
        private EntityBinding _binding;
        private LoopRuntime Loop => _session.ActiveLoop;

        private sealed class View : IEntityPresentation
        {
            public View(EntityId id) => EntityId = id;
            public EntityId EntityId { get; }
            public string DebugName => EntityId.ToString();
        }

        [SetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "PastFutureCity", Guid.NewGuid().ToString("N"));
            _session = SessionRuntime.CreateNew(MainScenarioContent.CreateSessionDefinition());
            _session.StartFirstLoop();
            _saves = new SessionSaveService(new FileSessionSaveStore(_folder, _session.Id), _codecs);
            Bind();
        }

        [TearDown]
        public void TearDown()
        {
            _session?.Dispose();
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        private void Bind()
        {
            _views = new EntityPresentationRegistry();
            Assert.That(_views.TryBind(Player, new View(Player), out _binding), Is.EqualTo(BindResult.Bound));
        }

        private void Execute(CommandSubmission command)
        {
            Assert.That(command.IsAccepted, Is.True, command.ToString());
            Loop.Simulation.Tick(0);
            Assert.That(Loop.Simulation.TryGetReceipt(command.Id, out var receipt) && receipt.IsCompleted, Is.True, receipt?.ToString());
        }

        private void Move(WorldPosition position)
        {
            var poses = Loop.PlayerPoses;
            Execute(poses.Observe(new PlayerPoseObservation(poses.Context, _binding, poses.IssueSequence(), PlayerPose.At(position)), _views));
        }

        private void Reload()
        {
            var store = new FileSessionSaveStore(_folder, _session.Id);
            var load = SessionSaveService.Load(store, MainScenarioContent.CreateSessionDefinition(), _codecs);
            Assert.That(load.Succeeded, Is.True, load.ToString());
            _session.Dispose();
            _session = load.Session;
            _saves = SessionSaveService.Continue(store, _codecs, load);
            Bind();
        }

        private static LocationRef Locate(WorldPosition p)
        {
            Assert.That(MainCityContent.Create().TryLocate(p, out var location), Is.True, p.ToString());
            return location;
        }

        private static SiteDefinition Site(string id, DistrictId district, float x0, float x1) =>
            new SiteDefinition(id, district, new WorldPosition(x0, 0, 0), new WorldPosition(x1, 1, 1));

        private static DistrictDefinition District(DistrictId id, int number, DistrictAuthoring authoring = DistrictAuthoring.Connected) =>
            new DistrictDefinition(id, number, id.Value, id.Value, authoring);

        private static Exception Failure(Func<object> create)
        {
            try { create(); return null; }
            catch (Exception e) { return e; }
        }

        // --- Content: GDD 7.3 -----------------------------------------------------------------------------------------

        [Test]
        public void MainCity_HasTheNineGddDistrictsInNumberOrder_AndAllHavePlaces()
        {
            var city = MainCityContent.Create();
            Assert.That(city.WorldId, Is.EqualTo(MainCityContent.WorldId));
            Assert.That(city.Districts.Select(d => d.Number), Is.EqualTo(Enumerable.Range(1, 9)));
            Assert.That(city.Districts.Select(d => d.Name), Is.EqualTo(new[]
                { "중심 시가지", "주거지역", "구시가지", "의료 구역", "항구", "백림 가문 거주지역", "북쪽 산악 지역", "해안 지역", "도시 외곽" }));
            Assert.That(city.Districts.Select(d => d.EnglishName), Is.EqualTo(new[]
                { "Central District", "Residential District", "Old Town", "Medical District", "Harbor District", "Baekrim Estate", "Northern Mountains", "Seaside", "Outskirts" }));
            Assert.That(city.Districts.Select(d => d.Id.Value), Is.EqualTo(Enumerable.Range(1, 9).Select(n => $"District.{n:00}")));
            Assert.That(city.Districts.Select(d => d.Authoring), Is.All.EqualTo(DistrictAuthoring.Connected), "since ADR-646");
            Assert.That(city.FindDistrict(new DistrictId("District.10")), Is.Null);
        }

        [Test]
        public void MainCity_SitesBelongToCentralResidentialAndHarbor_WithinTheRegionBoxesButWithTheirOwnIds()
        {
            var city = MainCityContent.Create();
            // The formal places (ADR-643) are checked in WestCityTests.
            var tests = city.Sites.Where(s => s.Id.StartsWith("Site.Test.")).ToList();
            Assert.That(tests.Select(s => s.Id), Is.EqualTo(new[]
                { MainCityContent.CentralStopSite, MainCityContent.HarborBusRoadSite, MainCityContent.HarborCellSite, MainCityContent.HarborRoadSite, MainCityContent.HarborShedSite,
                    MainCityContent.HarborSquareSite, MainCityContent.HarborStopSite, MainCityContent.ResidentialLaneSite,
                    MainCityContent.StartRoomSite }));
            Assert.That(tests.Select(s => s.District), Is.EqualTo(new[]
                { MainCityContent.Central, MainCityContent.Harbor, MainCityContent.Harbor, MainCityContent.Harbor, MainCityContent.Harbor, MainCityContent.Harbor, MainCityContent.Harbor,
                    MainCityContent.Residential, MainCityContent.Residential }));
            var regions = SliceRegions.Create();
            Assert.That(regions.Select(r => r.Id), Is.EqualTo(new[] { SliceRegions.Room, SliceRegions.Lane, SliceRegions.Harbor, SliceRegions.BusRoad, SliceRegions.Central, SliceRegions.WestRoad, SliceRegions.Avenue,
                SliceRegions.NorthAlley, SliceRegions.OldTownRoad, SliceRegions.OldTown, SliceRegions.Coast,
                SliceRegions.EstateRoad, SliceRegions.Medical, SliceRegions.Estate,
                SliceRegions.HarborEast, SliceRegions.MountainRoad, SliceRegions.Mountain, SliceRegions.OutskirtsRoad, SliceRegions.Outskirts }));
            var room = city.FindSite(MainCityContent.StartRoomSite);
            var lane = city.FindSite(MainCityContent.ResidentialLaneSite);
            var road = city.FindSite(MainCityContent.HarborRoadSite);
            var square = city.FindSite(MainCityContent.HarborSquareSite);
            var shed = city.FindSite(MainCityContent.HarborShedSite);
            var cell = city.FindSite(MainCityContent.HarborCellSite);
            Assert.That((room.Min, room.Max), Is.EqualTo((regions[0].Min, regions[0].Max)));
            Assert.That((lane.Min, lane.Max), Is.EqualTo((regions[1].Min, regions[1].Max)));
            // One harbor region box holds the four harbor sites exactly (ADR-629 widened it east to the shed, ADR-633 west to the cell).
            Assert.That(regions[2].Min, Is.EqualTo(new WorldPosition(cell.Min.X, square.Min.Y, square.Min.Z)));
            Assert.That(cell.Max.X, Is.EqualTo(square.Min.X));
            Assert.That(cell.Min.Z > square.Min.Z && cell.Max.Z < square.Max.Z, Is.True);
            Assert.That(regions[2].Max, Is.EqualTo(new WorldPosition(shed.Max.X, road.Max.Y, road.Max.Z)));
            Assert.That(shed.Min.X, Is.EqualTo(square.Max.X));
            Assert.That(shed.Min.Z > square.Min.Z && shed.Max.Z < square.Max.Z, Is.True);
            Assert.That(road.Min.Z, Is.EqualTo(square.Max.Z));
            Assert.That(road.Max.Z, Is.EqualTo(lane.Min.Z));
            // ADR-634: one region holds the harbor stop and the road, one the stop square of 01; all share faces, none overlap.
            var stop = city.FindSite(MainCityContent.HarborStopSite);
            var busRoad = city.FindSite(MainCityContent.HarborBusRoadSite);
            var central = city.FindSite(MainCityContent.CentralStopSite);
            Assert.That((regions[3].Min, regions[3].Max), Is.EqualTo((busRoad.Min, stop.Max)));
            Assert.That((regions[4].Min, regions[4].Max), Is.EqualTo((central.Min, central.Max)));
            Assert.That((stop.Max.Z, stop.Min.X, busRoad.Min.X), Is.EqualTo((square.Min.Z, busRoad.Max.X, central.Max.X)));
            foreach (var site in city.Sites) Assert.That(regions.Select(r => r.Id), Has.None.EqualTo(site.Id));
            Assert.That(city.FindSite("Site.Unknown"), Is.Null);
        }

        [Test]
        public void MainCity_Locate_UsesHalfOpenBoxes_AndTheSameRoomLaneSplitAsTheRegions()
        {
            var cases = new[]
            {
                (new WorldPosition(0, 0.05f, -0.6f), MainCityContent.StartRoomSite),
                (new WorldPosition(0, 0, -2.2f), MainCityContent.StartRoomSite),
                (new WorldPosition(0, 0, -2.21f), MainCityContent.ResidentialLaneSite),
                (new WorldPosition(-3, 0, -36), MainCityContent.ResidentialLaneSite),
                (new WorldPosition(2.9f, 3.9f, -10), MainCityContent.ResidentialLaneSite),
                (new WorldPosition(0, 0, -36.01f), MainCityContent.HarborRoadSite),
                (new WorldPosition(0, 0, -96), MainCityContent.HarborRoadSite),
                (new WorldPosition(0, 0, -96.01f), MainCityContent.HarborSquareSite),
                (new WorldPosition(-10, 0, -116), MainCityContent.HarborSquareSite),
                (new WorldPosition(9.99f, 0, -108), MainCityContent.HarborSquareSite),
                (new WorldPosition(10, 0, -108), MainCityContent.HarborShedSite),
                (new WorldPosition(16.19f, 0, -104.01f), MainCityContent.HarborShedSite),
                (new WorldPosition(-10, 0, -102), MainCityContent.HarborSquareSite),
                (new WorldPosition(-10.01f, 0, -102), MainCityContent.HarborCellSite),
                (new WorldPosition(-14.2f, 0, -104), MainCityContent.HarborCellSite),
                (new WorldPosition(0, 0, -116.01f), MainCityContent.HarborStopSite),
                (new WorldPosition(-10, 0, -118), MainCityContent.HarborStopSite),
                (new WorldPosition(-10.01f, 0, -118), MainCityContent.HarborBusRoadSite),
                (new WorldPosition(-294, 0, -126), MainCityContent.HarborBusRoadSite),
                (new WorldPosition(-294.01f, 0, -118), MainCityContent.CentralStopSite),
                (new WorldPosition(-314, 0, -106.01f), MainCityContent.CentralStopSite),
            };
            foreach (var (p, site) in cases)
            {
                var location = Locate(p);
                Assert.That(location.Site, Is.EqualTo(site), p.ToString());
                var harbor = site == MainCityContent.HarborRoadSite || site == MainCityContent.HarborSquareSite || site == MainCityContent.HarborShedSite
                    || site == MainCityContent.HarborCellSite;
                var busRoad = site == MainCityContent.HarborStopSite || site == MainCityContent.HarborBusRoadSite;
                var central = site == MainCityContent.CentralStopSite;
                Assert.That(location.District, Is.EqualTo(central ? MainCityContent.Central : harbor || busRoad ? MainCityContent.Harbor : MainCityContent.Residential));
                Assert.That(location.WorldId, Is.EqualTo(MainCityContent.WorldId));
                Assert.That(location.Position, Is.EqualTo(p));
                Assert.That(SliceRegions.At(p), Is.EqualTo(central ? SliceRegions.Central : busRoad ? SliceRegions.BusRoad : harbor ? SliceRegions.Harbor : site == MainCityContent.StartRoomSite ? SliceRegions.Room : SliceRegions.Lane));
            }

            var city = MainCityContent.Create();
            foreach (var outside in new[]
                     {
                         new WorldPosition(0, 0, 2.2f), new WorldPosition(2.7f, 0, 0), new WorldPosition(3, 0, -10), new WorldPosition(-3.01f, 0, -11.5f),
                         new WorldPosition(5, 0, -50), new WorldPosition(0, 0, -126.01f), new WorldPosition(62, 0, -118), new WorldPosition(-100, 0, -116), new WorldPosition(-314.01f, 0, -118), new WorldPosition(10, 0, -100), new WorldPosition(10, 0, -104), new WorldPosition(16.2f, 0, -108), new WorldPosition(-14.21f, 0, -102), new WorldPosition(-12, 0, -99.99f), new WorldPosition(0, 4, -10), new WorldPosition(0, -1.01f, 0),
                         new WorldPosition(500, 0, 500),
                     })
            {
                Assert.That(city.TryLocate(outside, out var none), Is.False, outside.ToString());
                Assert.That(none, Is.EqualTo(default(LocationRef)));
            }
        }

        [Test]
        public void MainContent_EveryAuthoredStartPositionIsInsideASite_InContentVersion38()
        {
            var loop = MainScenarioContent.CreateSessionDefinition().Loop;
            Assert.That(loop.City, Is.Not.Null);
            Assert.That(MainScenarioContent.Version.Version, Is.EqualTo(38));
            Assert.That(Locate(loop.PlayerStart.Position).Site, Is.EqualTo(MainCityContent.StartRoomSite));
            foreach (var item in loop.SpatialItems)
            {
                var site = Locate(item.Initial.Position).Site;
                var expected = item.Item.Value >= 101 && item.Item.Value <= 111 ? MainCityContent.StartRoomSite
                    : item.Item == FormalRecordsContent.ResidentList ? FormalRecordsContent.ArchiveSite : item.Item == FormalRecordsContent.OperatingCosts ? MedicalEstateContent.FoundationSite
                    : item.Item == FirstCluesContent.StaffList ? OldTownCoastContent.BookshopSite : item.Item == FirstCluesContent.FirstResidentList ? OldTownCoastContent.RestaurantSite
                    : item.Item == MountainCluesContent.Newspaper ? OldTownCoastContent.StreetSite : item.Item == MountainCluesContent.GroupPhoto || item.Item == MountainCluesContent.Boat ? MountainCluesContent.FacilitySite
                    : item.Item == MountainCluesContent.HuntingRecord || item.Item == MountainCluesContent.HuntingPhoto ? OuterCityContent.LodgeSite
                    : item.Item == OldCaseCluesContent.DeathRecord ? OldCaseCluesContent.HospitalSite : item.Item == OldCaseCluesContent.Letters ? OldTownCoastContent.JeongHomeSite
                    : item.Item == OldCaseCluesContent.InquiryReport ? WestCityContent.PoliceSite : item.Item == OldCaseCluesContent.StaffStatement ? OldTownCoastContent.RestaurantSite
                    : item.Item == FamilyBusinessContent.Ledger ? MedicalEstateContent.MansionSite : item.Item == FamilyBusinessContent.FreightRecord ? OuterCityContent.ShippingSite
                    : item.Item == FamilyBusinessContent.FoundationReport || item.Item == FamilyBusinessContent.InquiryNotes ? MedicalEstateContent.WildlifeSite : MainCityContent.ResidentialLaneSite;
                Assert.That(site, Is.EqualTo(expected), item.Item.ToString());
            }

            Assert.That(loop.Npcs, Is.Not.Empty);
            foreach (var npc in loop.Npcs)
            {
                Locate(npc.InitialPosition);
                foreach (var step in npc.Steps) Locate(step.Destination);
            }
        }

        // --- Definition rules ------------------------------------------------------------------------------------------

        [Test]
        public void CityDefinition_RejectsInvalidStructure_ButAllowsSitesSharingAFace()
        {
            var ok = new CityDefinition("W", new[] { District(A, 1), District(B, 2, DistrictAuthoring.Unauthored) },
                new[] { Site("s1", A, 0, 1), Site("s2", A, 1, 2) });
            Assert.That(ok.TryLocate(new WorldPosition(1, 0.5f, 0.5f), out var face) && face.Site == "s2", Is.True);

            Assert.That(Failure(() => new CityDefinition("W", new[] { District(A, 1), District(A, 2) }, new[] { Site("s", A, 0, 1) })), Is.TypeOf<ArgumentException>(), "duplicate id");
            Assert.That(Failure(() => new CityDefinition("W", new[] { District(A, 1), District(B, 1, DistrictAuthoring.Unauthored) }, new[] { Site("s", A, 0, 1) })), Is.TypeOf<ArgumentException>(), "duplicate number");
            Assert.That(Failure(() => new CityDefinition("W", new[] { District(A, 1) }, new[] { Site("s", A, 0, 1), Site("s", A, 2, 3) })), Is.TypeOf<ArgumentException>(), "duplicate site");
            Assert.That(Failure(() => new CityDefinition("W", new[] { District(A, 1) }, new[] { Site("s", A, 0, 1), Site("t", B, 2, 3) })), Is.TypeOf<ArgumentException>(), "unknown district");
            Assert.That(Failure(() => new CityDefinition("W", new[] { District(A, 1), District(B, 2, DistrictAuthoring.Unauthored) }, new[] { Site("s", A, 0, 1), Site("t", B, 2, 3) })), Is.TypeOf<ArgumentException>(), "unauthored with site");
            Assert.That(Failure(() => new CityDefinition("W", new[] { District(A, 1) }, new[] { Site("s", A, 0, 1.5f), Site("t", A, 1, 2) })), Is.TypeOf<ArgumentException>(), "overlap");
            Assert.That(Failure(() => new CityDefinition("W", new[] { District(A, 1), District(B, 2) }, new[] { Site("s", A, 0, 1) })), Is.TypeOf<ArgumentException>(), "connected without site");
            Assert.That(Failure(() => new CityDefinition("W", Array.Empty<DistrictDefinition>(), Array.Empty<SiteDefinition>())), Is.TypeOf<ArgumentException>(), "no districts");
            Assert.That(Failure(() => new CityDefinition(" ", new[] { District(A, 1) }, new[] { Site("s", A, 0, 1) })), Is.TypeOf<ArgumentException>(), "world id");
            Assert.That(Failure(() => new SiteDefinition("s", A, new WorldPosition(0, 0, 0), new WorldPosition(1, 0, 1))), Is.TypeOf<ArgumentException>(), "flat box");
            Assert.That(Failure(() => new SiteDefinition("s", default, new WorldPosition(0, 0, 0), new WorldPosition(1, 1, 1))), Is.TypeOf<ArgumentException>(), "no district");
            Assert.That(Failure(() => new DistrictDefinition(A, 0, "a", "a", DistrictAuthoring.Connected)), Is.TypeOf<ArgumentOutOfRangeException>(), "number");
            Assert.That(Failure(() => new DistrictDefinition(A, 1, "", "a", DistrictAuthoring.Connected)), Is.TypeOf<ArgumentException>(), "name");
            Assert.That(Failure(() => new DistrictId(" ")), Is.TypeOf<ArgumentException>(), "id");
        }

        [Test]
        public void LoopDefinition_RejectsACityThatLeavesAnAuthoredStartOutsideEverySite()
        {
            var city = new CityDefinition("W", new[] { District(A, 1) }, new[] { new SiteDefinition("s", A, new WorldPosition(-5, -1, -5), new WorldPosition(5, 4, 5)) });
            var inside = PlayerPose.At(new WorldPosition(0, 0, 0));
            var outside = PlayerPose.At(new WorldPosition(9, 0, 0));
            LoopDefinition Loop(PlayerPose start, NpcRoutineDefinition npc = null) =>
                new LoopDefinition("Test.City", new EntityId(900001), AbilitySelectionPolicy.NotOfferedTestOnly, null, null,
                    npc == null ? null : new[] { npc.Actor }, npc == null ? null : new[] { npc }, playerStart: start, city: city);
            NpcRoutineDefinition Npc(WorldPosition at, WorldPosition to) => new NpcRoutineDefinition("Test.City.Npc", new EntityId(900301), at,
                new[] { new NpcRoutineStep("walk", GameTime.Start, to, GameDuration.FromSeconds(10), GameDuration.FromSeconds(10)) });

            Assert.That(Loop(inside).City, Is.SameAs(city));
            Assert.That(Loop(inside, Npc(new WorldPosition(1, 0, 1), new WorldPosition(2, 0, 2))).Npcs.Count, Is.EqualTo(1));
            Assert.That(Failure(() => Loop(outside)), Is.TypeOf<ArgumentException>(), "player");
            Assert.That(Failure(() => Loop(null)), Is.TypeOf<ArgumentException>(), "no player");
            Assert.That(Failure(() => Loop(inside, Npc(new WorldPosition(9, 0, 0), new WorldPosition(2, 0, 2)))), Is.TypeOf<ArgumentException>(), "npc start");
            Assert.That(Failure(() => Loop(inside, Npc(new WorldPosition(1, 0, 1), new WorldPosition(2, 0, 9)))), Is.TypeOf<ArgumentException>(), "npc destination");
            Assert.That(new LoopDefinition("Test.NoCity", new EntityId(900001), AbilitySelectionPolicy.NotOfferedTestOnly, null, null, playerStart: outside).City, Is.Null);
        }

        // --- Queries over the running world ----------------------------------------------------------------------------

        [Test]
        public void Queries_FollowTheCommittedPlayerPose_AndAnswerFalseWithoutACity()
        {
            Assert.That(LocationQueries.TryLocatePlayer(Loop, out var start), Is.True);
            Assert.That((start.District, start.Site), Is.EqualTo((MainCityContent.Residential, MainCityContent.StartRoomSite)));
            var revision = Loop.World.Revision;
            Assert.That(LocationQueries.TryLocatePlayer(Loop, out _), Is.True);
            Assert.That(Loop.World.Revision, Is.EqualTo(revision), "a query writes nothing");

            Move(new WorldPosition(0, 0.05f, -12));
            Assert.That(LocationQueries.TryLocatePlayer(Loop, out var lane) && lane.Site == MainCityContent.ResidentialLaneSite, Is.True);
            Assert.That(lane.Position, Is.EqualTo(new WorldPosition(0, 0.05f, -12)));

            Move(new WorldPosition(0, 0.05f, -40));
            Assert.That(LocationQueries.TryLocatePlayer(Loop, out var road) && road.District == MainCityContent.Harbor, Is.True);
            Assert.That(road.Site, Is.EqualTo(MainCityContent.HarborRoadSite));

            Move(new WorldPosition(0, 0.05f, -130));
            Assert.That(LocationQueries.TryLocatePlayer(Loop, out var none), Is.False, "outside every authored site");
            Assert.That(none, Is.EqualTo(default(LocationRef)));

            using var noCity = SessionRuntime.CreateNew(NpcRoutineTestContent.CreateSession());
            noCity.StartFirstLoop();
            Assert.That(noCity.ActiveLoop.Definition.City, Is.Null);
            Assert.That(LocationQueries.TryLocatePlayer(noCity.ActiveLoop, out _), Is.False);
            Assert.That(LocationQueries.TryLocateNpc(Loop, new EntityId(999999), out _), Is.False, "unknown NPC");
        }

        [Test]
        public void Queries_LocateNpcsAtTheCurrentTime_InTheSameSiteAsTheirRegion()
        {
            Loop.Simulation.SetTimeScale(1);
            Execute(Loop.Abilities.Select(Player, new EntityId(109)));
            Loop.Simulation.Tick(0);
            Assert.That(Loop.Simulation.Clock.IsHeld, Is.False);
            var resident = TestMysteryContent.Resident;
            var walking = TestMysteryContent.LeavesHome + GameDuration.FromSeconds(30);
            foreach (var time in new[] { GameTime.Start, GameTime.At(1, 7, 5), walking, GameTime.At(1, 7, 20), GameTime.At(1, 7, 50) })
            {
                var seconds = (time.Milliseconds - Loop.Simulation.Now.Milliseconds) / 1000.0;
                while (seconds > 0) { var step = Math.Min(seconds, 60); Loop.Simulation.Tick(step); seconds -= step; } // one heartbeat advances at most 60 s
                Assert.That(Loop.Simulation.Now, Is.EqualTo(time));
                Assert.That(Loop.World.Npcs.TryGet(resident, out var npc), Is.True);
                if (time.Equals(walking))
                {
                    // Halfway from home to the bench: the answer is the position now, not where the walk began.
                    Assert.That(npc.Status, Is.EqualTo(NpcRoutineStatus.Moving));
                    Assert.That(LocationQueries.TryLocateNpc(Loop, resident, out var mid), Is.True);
                    Assert.That(mid.Position.Z, Is.GreaterThan(TestMysteryContent.Home.Z + 1).And.LessThan(TestMysteryContent.BenchSpot.Z - 1));
                }
                Assert.That(LocationQueries.TryLocateNpc(Loop, resident, out var at), Is.True, Loop.Simulation.Now.ToString());
                var p = npc.PositionAt(Loop.Simulation.Now);
                Assert.That(at.Position, Is.EqualTo(p));
                Assert.That(at.District, Is.EqualTo(MainCityContent.Residential));
                Assert.That(SliceRegions.At(p), Is.EqualTo(at.Site == MainCityContent.StartRoomSite ? SliceRegions.Room : SliceRegions.Lane));
            }

            foreach (var npc in Loop.World.Npcs.GetAll())
                Assert.That(LocationQueries.TryLocateNpc(Loop, npc.Actor, out _), Is.True, npc.Actor.ToString());
        }

        [Test]
        public void Queries_GiveTheSameAnswerAfterAFileLoad_AndTheStartRoomInTheNextLoop()
        {
            Loop.Simulation.SetTimeScale(1);
            Execute(Loop.Abilities.Select(Player, new EntityId(109)));
            Loop.Simulation.Tick(0);
            Assert.That(Loop.Simulation.Clock.IsHeld, Is.False);
            Move(new WorldPosition(1, 0.05f, -20));
            Loop.Simulation.Tick(60);
            Loop.Simulation.Tick(60);
            Assert.That(Loop.Simulation.Now, Is.EqualTo(GameTime.At(1, 7, 2)));
            Assert.That(LocationQueries.TryLocatePlayer(Loop, out var before), Is.True);
            Assert.That(LocationQueries.TryLocateNpc(Loop, TestMysteryContent.Resident, out var npcBefore), Is.True);
            Assert.That(_saves.Save(_session, SaveReasons.Manual).IsSaved, Is.True);

            Reload();
            Assert.That(LocationQueries.TryLocatePlayer(Loop, out var after), Is.True);
            Assert.That(after, Is.EqualTo(before));
            Assert.That(LocationQueries.TryLocateNpc(Loop, TestMysteryContent.Resident, out var npcAfter), Is.True);
            Assert.That(npcAfter, Is.EqualTo(npcBefore));

            Execute(Loop.Termination.Restart(Player));
            Assert.That(_saves.AdvanceToNextLoop(_session).Succeeded, Is.True);
            Assert.That(LocationQueries.TryLocatePlayer(Loop, out var next), Is.True);
            Assert.That(next.Site, Is.EqualTo(MainCityContent.StartRoomSite));
            Assert.That(next.Position, Is.EqualTo(MainScenarioContent.CreateSessionDefinition().Loop.PlayerStart.Position));
        }
    }
}
