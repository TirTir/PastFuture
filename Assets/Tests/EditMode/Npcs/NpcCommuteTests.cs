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
using PastFuture.Application.Streaming;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Facilities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.Npcs
{
    // ADR-630 (M6 step 4): NPCs walk the city's routes, the shed keeper's days come from a working life, and the simulation
    // LOD only decides presentation. Handover ID 없음 (16-6 has no original test ids). Same source is linked by headless.
    public sealed class NpcCommuteTests
    {
        private static readonly EntityId Player = MainScenarioContent.Protagonist;
        private static readonly EntityId Keeper = HarborShedContent.Keeper;
        private static readonly DistrictId A = new DistrictId("Test.A");

        private readonly ScheduledEventPayloadCodecs _codecs = ScheduledEventPayloadCodecs.CreateDefault();
        private readonly List<SessionRuntime> _sessions = new List<SessionRuntime>();
        private string _folder;
        private SessionDefinition _definition;

        private sealed class View : IEntityPresentation
        {
            public View(EntityId id) => EntityId = id;
            public EntityId EntityId { get; }
            public string DebugName => EntityId.ToString();
        }

        /// <summary>One running Main session with the player bound, so the player's pose can be moved.</summary>
        private sealed class Run
        {
            public SessionRuntime Session;
            public EntityPresentationRegistry Views;
            public EntityBinding Binding;
            public LoopRuntime Loop => Session.ActiveLoop;
        }

        [SetUp]
        public void SetUp()
        {
            _definition = MainScenarioContent.CreateSessionDefinition();
            _folder = Path.Combine(Path.GetTempPath(), "PastFutureNpcCommute", Guid.NewGuid().ToString("N"));
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var session in _sessions) session.Dispose();
            _sessions.Clear();
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        private Run Start()
        {
            var run = new Run { Session = SessionRuntime.CreateNew(_definition) };
            _sessions.Add(run.Session);
            run.Session.StartFirstLoop();
            Bind(run);
            run.Loop.Simulation.SetTimeScale(1);
            Execute(run, run.Loop.Abilities.Select(Player, new EntityId(109)));
            run.Loop.Simulation.Tick(0);
            Assert.That(run.Loop.Simulation.Clock.IsHeld, Is.False);
            return run;
        }

        private static void Bind(Run run)
        {
            run.Views = new EntityPresentationRegistry();
            Assert.That(run.Views.TryBind(Player, new View(Player), out run.Binding), Is.EqualTo(BindResult.Bound));
        }

        private static void Execute(Run run, CommandSubmission command)
        {
            Assert.That(command.IsAccepted, Is.True, command.ToString());
            run.Loop.Simulation.Tick(0);
            Assert.That(run.Loop.Simulation.TryGetReceipt(command.Id, out var receipt) && receipt.IsCompleted, Is.True, receipt?.ToString());
        }

        private static void Move(Run run, WorldPosition position)
        {
            var poses = run.Loop.PlayerPoses;
            Execute(run, poses.Observe(new PlayerPoseObservation(poses.Context, run.Binding, poses.IssueSequence(), PlayerPose.At(position)), run.Views));
        }

        private static void AdvanceTo(Run run, GameTime time, Action<Run> each = null)
        {
            var ms = time.Milliseconds - run.Loop.Simulation.Now.Milliseconds;
            Assert.That(ms, Is.GreaterThanOrEqualTo(0));
            while (ms > 0)
            {
                var step = Math.Min(ms, each == null ? 60_000 : 5_000);
                run.Loop.Simulation.Tick(step / 1000.0);
                ms -= step;
                each?.Invoke(run);
            }

            Assert.That(run.Loop.Simulation.Now, Is.EqualTo(time));
        }

        private static NpcState KeeperState(Run run)
        {
            Assert.That(run.Loop.World.Npcs.TryGet(Keeper, out var state), Is.True);
            return state;
        }

        private static WorldPosition KeeperAt(Run run) => KeeperState(run).PositionAt(run.Loop.Simulation.Now);

        private static Exception Failure(Func<object> create)
        {
            try { create(); return null; }
            catch (Exception e) { return e; }
        }

        // --- Walking along corners -------------------------------------------------------------------------------------

        [Test]
        public void Corners_KeepOnePaceOverEveryLeg_AndAStraightWalkIsUnchanged()
        {
            var start = GameTime.At(1, 8, 0);
            var end = start + GameDuration.FromSeconds(20);
            // 10 m east, then 10 m south: half the time is the corner.
            var walk = new NpcState(Keeper, "r", 2, 0, NpcRoutineStatus.Moving, new WorldPosition(0, 0, 0), new WorldPosition(10, 0, -10), start, end,
                new[] { new WorldPosition(10, 0, 0) });
            Assert.That(walk.PositionAt(start), Is.EqualTo(new WorldPosition(0, 0, 0)));
            Assert.That(walk.PositionAt(start + GameDuration.FromSeconds(5)), Is.EqualTo(new WorldPosition(5, 0, 0)));
            Assert.That(walk.PositionAt(start + GameDuration.FromSeconds(10)), Is.EqualTo(new WorldPosition(10, 0, 0)), "at the corner halfway");
            Assert.That(walk.PositionAt(start + GameDuration.FromSeconds(15)), Is.EqualTo(new WorldPosition(10, 0, -5)));
            Assert.That(walk.PositionAt(end), Is.EqualTo(new WorldPosition(10, 0, -10)));

            var straight = new NpcState(Keeper, "r", 2, 0, NpcRoutineStatus.Moving, new WorldPosition(0, 0, 0), new WorldPosition(10, 0, -10), start, end);
            Assert.That(straight.Via, Is.Empty);
            Assert.That(straight.PositionAt(start + GameDuration.FromSeconds(10)), Is.EqualTo(new WorldPosition(5, 0, -5)));

            Assert.That(Failure(() => new NpcState(Keeper, "r", 2, 0, NpcRoutineStatus.Acting, new WorldPosition(1, 0, 1), new WorldPosition(1, 0, 1), start, end,
                new[] { new WorldPosition(10, 0, 0) })), Is.TypeOf<ArgumentException>(), "only a walk has corners");
        }

        // --- Definition rules ------------------------------------------------------------------------------------------

        [Test]
        public void Definition_RejectsAWalkWithoutARoute_OrFasterThanThePace_AndAPaceWithoutACity()
        {
            // Two joined rooms and one closed room.
            var city = new CityDefinition("W", new[] { new DistrictDefinition(A, 1, "a", "a", DistrictAuthoring.Connected) }, new[]
            {
                new SiteDefinition("west", A, new WorldPosition(-10, -1, -5), new WorldPosition(0, 4, 5)),
                new SiteDefinition("east", A, new WorldPosition(0, -1, -5), new WorldPosition(10, 4, 5)),
                new SiteDefinition("closed", A, new WorldPosition(20, -1, -5), new WorldPosition(30, 4, 5)),
            }, new[] { new SitePortal("door", "west", "east", new WorldPosition(0, 0, 4)) });
            var pace = new NpcWalkingPace(1, 20, 2);
            LoopDefinition Loop(WorldPosition to, GameDuration travel, NpcWalkingPace p = null, CityDefinition c = null) =>
                new LoopDefinition("Test.Walk", new EntityId(900001), AbilitySelectionPolicy.NotOfferedTestOnly, null, null, new[] { new EntityId(900301) },
                    new[] { new NpcRoutineDefinition("Test.Walk.Npc", new EntityId(900301), new WorldPosition(-5, 0, 0),
                        new[] { new NpcRoutineStep("walk", GameTime.Start, to, travel, GameDuration.FromSeconds(10)) }) },
                    playerStart: PlayerPose.At(new WorldPosition(-5, 0, 0)), city: c ?? city, npcPace: p);

            // (-5,0,0) → door (0,0,4) → (5,0,0): 2 × √41 ≈ 12.81 m; at the 2 m/s maximum and 20x that is 128 s.
            Assert.That(Loop(new WorldPosition(5, 0, 0), GameDuration.FromSeconds(129), pace).NpcPace, Is.SameAs(pace));
            Assert.That(Failure(() => Loop(new WorldPosition(5, 0, 0), GameDuration.FromSeconds(120), pace)), Is.TypeOf<ArgumentException>(), "faster than the maximum");
            Assert.That(Loop(new WorldPosition(5, 0, 0), GameDuration.FromSeconds(1)).Npcs.Count, Is.EqualTo(1), "no pace: only the route is checked");
            Assert.That(Failure(() => Loop(new WorldPosition(25, 0, 0), GameDuration.FromHours(1))), Is.TypeOf<ArgumentException>(), "no route to the closed room");
            Assert.That(Failure(() => new LoopDefinition("Test.Walk", new EntityId(900001), AbilitySelectionPolicy.NotOfferedTestOnly, null, null, npcPace: pace)),
                Is.TypeOf<ArgumentException>(), "a pace needs a city");
            Assert.That(Failure(() => new NpcWalkingPace(2, 20, 1)), Is.TypeOf<ArgumentOutOfRangeException>(), "the maximum is not below the pace");
        }

        [Test]
        public void WorkLife_GivesTheSameDaysEveryTime_WalksAtThePace_AndRefusesPlacesWithoutARoute()
        {
            var city = MainCityContent.Create();
            var pace = MainCityContent.NpcPace;
            var life = HarborShedContent.Life;
            var first = life.Generate(city, pace);
            var again = life.Generate(city, pace);
            Assert.That(first.Steps.Count, Is.EqualTo(7 * NpcWorkLife.StepsPerDay));
            Assert.That(first.InitialPosition, Is.EqualTo(HarborShedContent.KeeperHome));
            for (var i = 0; i < first.Steps.Count; i++)
            {
                Assert.That((again.Steps[i].NotBefore, again.Steps[i].Destination, again.Steps[i].TravelTime, again.Steps[i].ActivityTime),
                    Is.EqualTo((first.Steps[i].NotBefore, first.Steps[i].Destination, first.Steps[i].TravelTime, first.Steps[i].ActivityTime)));
            }

            Assert.That(city.TryFindWalkingRoute(HarborShedContent.KeeperHome, HarborShedContent.DoorOutside, out var commute), Is.True);
            Assert.That(commute.Portals, Is.EqualTo(new[] { MainCityContent.LaneSouthDoor, MainCityContent.SquareEntrance }));
            var walk = first.Steps[life.OpenStepOn(3)];
            Assert.That(walk.Destination, Is.EqualTo(HarborShedContent.DoorOutside));
            Assert.That(walk.TravelTime.Milliseconds, Is.GreaterThanOrEqualTo(pace.Walking(commute).Milliseconds));
            Assert.That(walk.TravelTime.Milliseconds - pace.Walking(commute).Milliseconds, Is.LessThan(60_000), "rounded up to whole minutes");
            Assert.That(walk.NotBefore + walk.TravelTime, Is.EqualTo(GameTime.At(3, 7, 50)), "leaves so as to be at the door at 07:50");
            var close = first.Steps[life.CloseStepOn(3)];
            Assert.That(close.NotBefore + close.TravelTime, Is.EqualTo(GameTime.At(3, 19, 5)));
            Assert.That(first.Steps[life.CloseStepOn(3) + 1].Destination, Is.EqualTo(HarborShedContent.KeeperHome));

            var late = life.Generate(city, pace, GameDuration.FromMinutes(30));
            Assert.That(late.Steps[0].NotBefore, Is.EqualTo(first.Steps[0].NotBefore + GameDuration.FromMinutes(30)));
            Assert.That(late.Steps[1].NotBefore, Is.EqualTo(first.Steps[0].NotBefore + GameDuration.FromMinutes(30) + first.Steps[0].TravelTime + GameDuration.FromMinutes(1)));
            Assert.That(late.Steps[NpcWorkLife.StepsPerDay].NotBefore, Is.EqualTo(first.Steps[NpcWorkLife.StepsPerDay].NotBefore), "only Day 1 is late");

            var outside = new NpcWorkLife("x", Keeper, "X", new WorldPosition(500, 0, 500), HarborShedContent.DoorOutside, HarborShedContent.KeeperPost, 1, 1, 470, 1145);
            Assert.That(Failure(() => outside.Generate(city, pace)), Is.TypeOf<ArgumentException>(), "home outside every site");
            Assert.That(Failure(() => new NpcWorkLife("x", Keeper, "X", HarborShedContent.KeeperHome, HarborShedContent.DoorOutside, HarborShedContent.KeeperPost, 1, 1, 600, 601)),
                Is.TypeOf<ArgumentException>(), "closing before opening");
        }

        // --- The keeper's commute --------------------------------------------------------------------------------------

        [Test]
        public void Keeper_WalksFromTheLaneThroughBothDoorsToTheShed_InsideTheSitesAllTheWay_AndOpensAt0750()
        {
            var run = Start();
            var leaves = HarborShedContent.LeavesHomeOn(1);
            Assert.That(leaves, Is.LessThan(GameTime.At(1, 7, 50)));
            Assert.That(LocationQueries.TryLocateNpc(run.Loop, Keeper, out var home) && home.Site == MainCityContent.ResidentialLaneSite, Is.True, "lives in the lane");

            AdvanceTo(run, leaves + GameDuration.FromSeconds(5));
            var walk = KeeperState(run);
            Assert.That(walk.Status, Is.EqualTo(NpcRoutineStatus.Moving));
            Assert.That(walk.Via, Is.EqualTo(new[] { MainCityContent.LaneSouthDoorPosition, MainCityContent.SquareEntrancePosition }));

            var sites = new List<string>();
            var nearestToDoor = double.MaxValue;
            AdvanceTo(run, GameTime.At(1, 7, 51), r =>
            {
                var at = KeeperAt(r);
                Assert.That(r.Loop.Definition.City.TryLocate(at, out var where), Is.True, $"{at} at {r.Loop.Simulation.Now} is inside a site");
                if (sites.Count == 0 || sites[sites.Count - 1] != where.Site) sites.Add(where.Site);
                nearestToDoor = Math.Min(nearestToDoor, at.DistanceTo(MainCityContent.LaneSouthDoorPosition));
            });

            Assert.That(sites, Is.EqualTo(new[] { MainCityContent.ResidentialLaneSite, MainCityContent.HarborRoadSite, MainCityContent.HarborSquareSite }));
            Assert.That(nearestToDoor, Is.LessThan(0.6), "walked through the lane's south door, not through a wall");
            Assert.That(run.Loop.World.Facilities.TryGet(HarborShedContent.Facility, out var shed) && !shed.IsLocked, Is.True);
            Assert.That(shed.LockChangedAt.Milliseconds, Is.InRange(GameTime.At(1, 7, 50).Milliseconds, GameTime.At(1, 7, 50, 5).Milliseconds));

            AdvanceTo(run, GameTime.At(1, 19, 7));
            Assert.That(run.Loop.World.Facilities.TryGet(HarborShedContent.Facility, out var evening) && evening.IsLocked, Is.True, "locked at 19:05");
            AdvanceTo(run, GameTime.At(1, 20, 0));
            Assert.That(KeeperState(run).Status, Is.EqualTo(NpcRoutineStatus.Acting));
            Assert.That(KeeperAt(run), Is.EqualTo(HarborShedContent.KeeperHome), "home again by the same doors");
        }

        [Test]
        public void Keeper_MidWalk_IsKeptBySaveAndLoad_AndASavedWalkOfAnotherWayIsRefused()
        {
            var run = Start();
            AdvanceTo(run, HarborShedContent.LeavesHomeOn(1) + GameDuration.FromMinutes(10));
            for (var i = 0; i < 10 && !run.Session.IsAtSafePoint; i++) run.Loop.Simulation.Tick(1);
            Assert.That(run.Session.IsAtSafePoint, Is.True);
            var before = KeeperState(run);
            Assert.That(before.Status, Is.EqualTo(NpcRoutineStatus.Moving));
            var position = KeeperAt(run);

            var store = new FileSessionSaveStore(_folder, run.Session.Id);
            Assert.That(new SessionSaveService(store, _codecs).Save(run.Session, SaveReasons.Manual).IsSaved, Is.True);
            var load = SessionSaveService.Load(store, _definition, _codecs);
            Assert.That(load.Succeeded, Is.True, load.ToString());
            var loaded = new Run { Session = load.Session };
            _sessions.Add(loaded.Session);
            Assert.That(KeeperState(loaded).Via, Is.EqualTo(before.Via));
            Assert.That(KeeperAt(loaded), Is.EqualTo(position));
            loaded.Loop.Simulation.SetTimeScale(1);
            AdvanceTo(loaded, GameTime.At(1, 7, 51));
            Assert.That(loaded.Loop.World.Facilities.TryGet(HarborShedContent.Facility, out var shed) && !shed.IsLocked, Is.True, "the walk goes on after loading");

            var straight = SessionSnapshots.Capture(run.Session, _codecs);
            Array.Find(straight.ActiveLoop.World.Npcs, n => n.Actor == Keeper.Value).Via = Array.Empty<PositionData>();
            Assert.That(Failure(() => SessionSnapshots.Restore(straight, _definition, _codecs)), Is.Not.Null, "a straight walk through the walls");

            var acting = WorldSnapshot.Capture(run.Loop.World, _codecs);
            var npc = Array.Find(acting.Npcs, n => n.Actor == Keeper.Value);
            npc.Status = (int)NpcRoutineStatus.Acting;
            npc.Origin = npc.Destination;
            npc.EndsAt = npc.StartedAt + 60_000;
            Assert.That(Failure(() => WorldSnapshot.Restore(acting, _codecs)), Is.InstanceOf<SnapshotException>(), "corners without a walk");

            var missing = WorldSnapshot.Capture(run.Loop.World, _codecs);
            Array.Find(missing.Npcs, n => n.Actor == Keeper.Value).Via = null;
            Assert.That(Failure(() => WorldSnapshot.Restore(missing, _codecs)), Is.InstanceOf<SnapshotException>(), "the corners field is required");
        }

        // --- LOD -------------------------------------------------------------------------------------------------------

        [Test]
        public void Lod_IsDetailedOnlyInAnActiveRegion_AndFollowsTheWalkAcrossRegions()
        {
            var run = Start();
            var policy = new RegionStreamingPolicy(SliceRegions.Create());
            policy.Update(default, SliceRegions.Room, null, 0);
            Activate(policy);
            Activate(policy);
            Assert.That(policy.Get(SliceRegions.Lane).Status, Is.EqualTo(RegionStatus.Active));
            Assert.That(policy.Get(SliceRegions.Harbor).Status, Is.EqualTo(RegionStatus.Unloaded));
            Assert.That(NpcSimulationLod.For(run.Loop, policy, Keeper), Is.EqualTo(NpcSimulationLevel.Detailed), "at home in the active lane");

            var revision = run.Loop.World.Revision;
            Assert.That(NpcSimulationLod.For(run.Loop, policy, Keeper), Is.EqualTo(NpcSimulationLevel.Detailed));
            Assert.That(run.Loop.World.Revision, Is.EqualTo(revision), "asking changes nothing");

            AdvanceTo(run, GameTime.At(1, 7, 51));
            Assert.That(SliceRegions.At(KeeperAt(run)), Is.EqualTo(SliceRegions.Harbor));
            Assert.That(NpcSimulationLod.For(run.Loop, policy, Keeper), Is.EqualTo(NpcSimulationLevel.Logical), "walked out of the active regions");
            Assert.That(Failure(() => NpcSimulationLod.For(run.Loop, policy, Player)), Is.TypeOf<ArgumentException>(), "the player is not an NPC");
        }

        private static void Activate(RegionStreamingPolicy policy)
        {
            var request = policy.Next();
            Assert.That(request, Is.Not.Null);
            Assert.That(policy.Begin(request) && policy.Loaded(request) && policy.Binding(request) && policy.Complete(request), Is.True);
        }

        /// <summary>
        /// P0 "LOD 인계와 물리·관측 동일성": where the player stands decides which regions are loaded, so it decides every NPC's
        /// LOD. The world must not care: the same day with the player in the start room and in the harbor square gives the
        /// same NPC walks, arrivals and shed.
        /// </summary>
        [Test]
        public void SameDay_WithThePlayerInTheRoomOrInTheHarbor_GivesTheSameNpcsAndShed()
        {
            var inRoom = Start();
            var inHarbor = Start();
            Move(inHarbor, new WorldPosition(-6, 0.05f, -100));
            Move(inRoom, new WorldPosition(0, 0.05f, 1));
            foreach (var time in new[] { GameTime.At(1, 7, 40), GameTime.At(1, 7, 51), GameTime.At(1, 12, 0), GameTime.At(1, 19, 10), GameTime.At(1, 20, 0) })
            {
                AdvanceTo(inRoom, time);
                AdvanceTo(inHarbor, time);
                var a = inRoom.Loop.World.Npcs.GetAll().ToList();
                var b = inHarbor.Loop.World.Npcs.GetAll().ToList();
                Assert.That(b.Count, Is.EqualTo(a.Count));
                for (var i = 0; i < a.Count; i++)
                {
                    Assert.That((b[i].Actor, b[i].StepIndex, b[i].Status, b[i].StartedAt, b[i].EndsAt, b[i].Origin, b[i].Destination),
                        Is.EqualTo((a[i].Actor, a[i].StepIndex, a[i].Status, a[i].StartedAt, a[i].EndsAt, a[i].Origin, a[i].Destination)), $"{a[i].Actor} at {time}");
                    Assert.That(b[i].Via, Is.EqualTo(a[i].Via));
                }

                Assert.That(inRoom.Loop.World.Facilities.TryGet(HarborShedContent.Facility, out var x), Is.True);
                Assert.That(inHarbor.Loop.World.Facilities.TryGet(HarborShedContent.Facility, out var y), Is.True);
                Assert.That((y.Operating, y.IsLocked, y.IsDoorOpen, y.LockChangedAt, y.DoorChangedAt), Is.EqualTo((x.Operating, x.IsLocked, x.IsDoorOpen, x.LockChangedAt, x.DoorChangedAt)), time.ToString());
            }
        }
    }
}
