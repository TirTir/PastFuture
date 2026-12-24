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
using PastFuture.Application.Prediction;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Facilities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Player;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.World
{
    // ADR-629 (M6 step 3): a facility's business, lock and access are separate. Handover ID 없음 (16-11 has no original
    // test ids). Same source is linked by Unity and headless.
    public sealed class FacilityTests
    {
        private static readonly EntityId Player = MainScenarioContent.Protagonist;
        private static readonly EntityId Shed = HarborShedContent.Facility;
        private static readonly EntityId Keeper = HarborShedContent.Keeper;

        /// <summary>Outside the shed door in the square, within hand reach.</summary>
        private static readonly WorldPosition AtDoorOutside = new WorldPosition(8.8f, 0.05f, -108);

        /// <summary>Inside the shed, within hand reach of the door.</summary>
        private static readonly WorldPosition AtDoorInside = new WorldPosition(11.2f, 0.05f, -108);

        private readonly ScheduledEventPayloadCodecs _codecs = ScheduledEventPayloadCodecs.CreateDefault();
        private string _folder;
        private SessionRuntime _session;
        private SessionSaveService _saves;
        private EntityPresentationRegistry _views;
        private EntityBinding _binding;
        private SessionDefinition _definition;
        private LoopRuntime Loop => _session.ActiveLoop;

        private sealed class View : IEntityPresentation
        {
            public View(EntityId id) => EntityId = id;
            public EntityId EntityId { get; }
            public string DebugName => EntityId.ToString();
        }

        [SetUp]
        public void SetUp() => Begin(MainScenarioContent.CreateSessionDefinition());

        [TearDown]
        public void TearDown()
        {
            _session?.Dispose();
            if (_folder != null && Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        private void Begin(SessionDefinition definition)
        {
            _session?.Dispose();
            if (_folder != null && Directory.Exists(_folder)) Directory.Delete(_folder, true);
            _definition = definition;
            _folder = Path.Combine(Path.GetTempPath(), "PastFutureFacility", Guid.NewGuid().ToString("N"));
            _session = SessionRuntime.CreateNew(definition);
            _session.StartFirstLoop();
            _saves = new SessionSaveService(new FileSessionSaveStore(_folder, _session.Id), _codecs);
            Bind();
        }

        private void Bind()
        {
            _views = new EntityPresentationRegistry();
            Assert.That(_views.TryBind(Player, new View(Player), out _binding), Is.EqualTo(BindResult.Bound));
        }

        /// <summary>Chooses an ability so the clock runs, at scale 1.</summary>
        private void StartTime()
        {
            Loop.Simulation.SetTimeScale(1);
            Execute(Loop.Abilities.Select(Player, new EntityId(109)));
            Loop.Simulation.Tick(0); // releases the selection hold
            Assert.That(Loop.Simulation.Clock.IsHeld, Is.False);
        }

        private void AdvanceTo(GameTime time)
        {
            var ms = time.Milliseconds - Loop.Simulation.Now.Milliseconds;
            Assert.That(ms, Is.GreaterThanOrEqualTo(0));
            while (ms > 0)
            {
                var step = Math.Min(ms, 60_000); // one Tick advances at most 60 s
                Loop.Simulation.Tick(step / 1000.0);
                ms -= step;
            }

            Assert.That(Loop.Simulation.Now, Is.EqualTo(time));
        }

        private CommandReceipt Run(CommandSubmission command)
        {
            Assert.That(command.IsAccepted, Is.True, command.ToString());
            Loop.Simulation.Tick(0);
            Assert.That(Loop.Simulation.TryGetReceipt(command.Id, out var receipt), Is.True);
            return receipt;
        }

        private void Execute(CommandSubmission command)
        {
            var receipt = Run(command);
            Assert.That(receipt.IsCompleted, Is.True, receipt.ToString());
        }

        private void Move(WorldPosition position)
        {
            var poses = Loop.PlayerPoses;
            Execute(poses.Observe(new PlayerPoseObservation(poses.Context, _binding, poses.IssueSequence(), PlayerPose.At(position)), _views));
        }

        private CommandReceipt Door() => Run(Loop.Facilities.WorkDoor(Player, Shed));

        private FacilityState State
        {
            get
            {
                Assert.That(Loop.World.Facilities.TryGet(Shed, out var state), Is.True);
                return state;
            }
        }

        private (FacilityOperatingStatus, bool, bool) Parts => (State.Operating, State.IsLocked, State.IsDoorOpen);

        private void Reload()
        {
            var store = new FileSessionSaveStore(_folder, _session.Id);
            var load = SessionSaveService.Load(store, _definition, _codecs);
            Assert.That(load.Succeeded, Is.True, load.ToString());
            _session.Dispose();
            _session = load.Session;
            _saves = SessionSaveService.Continue(store, _codecs, load);
            Bind();
        }

        /// <summary>
        /// An NPC's arrival is committed at a heartbeat after its travel ends (ADR-593), and the keeper works the lock in that
        /// same heartbeat.
        /// </summary>
        private void AssertAtFirstHeartbeat(GameTime changedAt, GameTime arrival)
        {
            // Each step of a routine starts at the heartbeat after the previous one ends, so the day drifts by a few seconds.
            Assert.That(Loop.World.Npcs.TryGet(Keeper, out var keeper) && keeper.Status == NpcRoutineStatus.Acting, Is.True);
            Assert.That(changedAt, Is.EqualTo(keeper.StartedAt), "worked in the heartbeat the keeper got to the door");
            Assert.That(changedAt.Milliseconds, Is.InRange(arrival.Milliseconds, arrival.Milliseconds + 5000));
        }

        private void Settle()
        {
            for (var i = 0; i < 10 && !_session.IsAtSafePoint; i++) Loop.Simulation.Tick(1);
            Assert.That(_session.IsAtSafePoint, Is.True);
        }

        private static Exception Failure(Func<object> create)
        {
            try { create(); return null; }
            catch (Exception e) { return e; }
        }

        /// <summary>A small loop with the city, the shed and a keeper who leaves home late on Day 1.</summary>
        private static SessionDefinition LateKeeperSession(GameDuration late)
        {
            var routine = HarborShedContent.CreateKeeperRoutine(late);
            return new SessionDefinition(new ContentVersion("Test.Facility.Late", 1),
                new LoopDefinition("Test.Facility.Late", Player, AbilitySelectionPolicy.ChooseOne, MainScenarioContent.CreateAbilities(), null,
                    new[] { Keeper }, new[] { routine }, playerStart: PlayerPose.At(new WorldPosition(0, 0.05f, -100)),
                    city: MainCityContent.Create(), facilities: new[] { HarborShedContent.Create() }));
        }

        // --- Content and the initial world -----------------------------------------------------------------------------

        [Test]
        public void Content_IsATestShedOfTheHarbor_ThatStartsClosedLockedAndShut_WithEveryOpeningScheduled()
        {
            Assert.That(EntityIdRanges.Classify(Shed), Is.EqualTo(EntityIdRange.TestFixture));
            Assert.That(EntityIdRanges.Classify(Keeper), Is.EqualTo(EntityIdRange.TestFixture));
            var definition = Loop.Definition.FindFacility(Shed);
            Assert.That(definition, Is.Not.Null);
            Assert.That(Loop.Definition.Facilities.Count, Is.EqualTo(4), "ADR-644: and three shops");
            Assert.That(definition.Site, Is.EqualTo(MainCityContent.HarborShedSite));
            Assert.That(Loop.Definition.City.FindSite(definition.Site).District, Is.EqualTo(MainCityContent.Harbor));
            var portal = Loop.Definition.City.Portals.Single(p => p.Id == definition.Entrance.Portal);
            Assert.That(portal.Joins(MainCityContent.HarborSquareSite) && portal.Joins(MainCityContent.HarborShedSite), Is.True);
            Assert.That(Loop.World.Entities.TryGetKind(Shed, out var kind) && kind == EntityKind.Facility, Is.True);

            Assert.That(Parts, Is.EqualTo((FacilityOperatingStatus.Closed, true, false)));
            Assert.That((State.OperatingChanges, State.LockChanges, State.DoorChanges), Is.EqualTo((0L, 0L, 0L)));
            Assert.That(definition.Transitions.Count, Is.EqualTo(14), "Days 1~7, one opening and one closing each");
            foreach (var transition in definition.Transitions)
            {
                Assert.That(Loop.World.Schedule.TryGetByOccurrence(transition.EventType, transition.Occurrence, out var scheduled), Is.True, transition.Occurrence);
                Assert.That(scheduled.ScheduledTime, Is.EqualTo(transition.Time));
                Assert.That(scheduled.Status, Is.EqualTo(ScheduledEventStatus.Scheduled));
            }

            Assert.That(definition.OpensOn(1), Is.EqualTo(GameTime.At(1, 8, 0)));
            Assert.That(definition.ClosesOn(7), Is.EqualTo(GameTime.At(7, 19, 0)));
            Assert.That(Loop.Facilities.AccessFor(Shed, Player), Is.EqualTo(FacilityAccess.NotAllowed));
            Assert.That(Loop.Facilities.AccessFor(Shed, Keeper), Is.EqualTo(FacilityAccess.Allowed), "the keeper may be inside while it is closed");
            Assert.That(WorldSnapshot.Validate(Loop.World), Is.Empty);
        }

        // --- The three parts move separately -----------------------------------------------------------------------------

        [Test]
        public void Day_TheKeeperUnlocksBeforeOpening_TheHoursOpenAndCloseExactly_AndTheKeeperLocksAfterClosing()
        {
            StartTime();
            AdvanceTo(GameTime.At(1, 7, 49));
            Assert.That(Parts, Is.EqualTo((FacilityOperatingStatus.Closed, true, false)), "the keeper is still on the way");

            AdvanceTo(GameTime.At(1, 7, 51));
            Assert.That(Parts, Is.EqualTo((FacilityOperatingStatus.Closed, false, true)), "unlocked and open, but not yet in business");
            AssertAtFirstHeartbeat(State.LockChangedAt, HarborShedContent.ArrivesToUnlockOn(1));
            Assert.That(Loop.Facilities.AccessFor(Shed, Player), Is.EqualTo(FacilityAccess.NotAllowed), "an open door does not allow entering");

            AdvanceTo(GameTime.At(1, 7, 59, 59));
            Assert.That(State.Operating, Is.EqualTo(FacilityOperatingStatus.Closed));
            AdvanceTo(GameTime.At(1, 8, 0));
            Assert.That(State.Operating, Is.EqualTo(FacilityOperatingStatus.Open));
            Assert.That(State.OperatingChangedAt, Is.EqualTo(GameTime.At(1, 8, 0)));
            Assert.That(Loop.Facilities.AccessFor(Shed, Player), Is.EqualTo(FacilityAccess.Allowed));
            var lockChanges = State.LockChanges;

            AdvanceTo(GameTime.At(1, 19, 0));
            Assert.That(Parts, Is.EqualTo((FacilityOperatingStatus.Closed, false, true)), "closed for business at 19:00, the door still open");
            Assert.That(State.OperatingChangedAt, Is.EqualTo(GameTime.At(1, 19, 0)));
            Assert.That(State.LockChanges, Is.EqualTo(lockChanges), "the hours never move the lock");
            Assert.That(Loop.Facilities.AccessFor(Shed, Player), Is.EqualTo(FacilityAccess.NotAllowed));

            AdvanceTo(GameTime.At(1, 19, 6));
            Assert.That(Parts, Is.EqualTo((FacilityOperatingStatus.Closed, true, false)));
            AssertAtFirstHeartbeat(State.LockChangedAt, HarborShedContent.ArrivesToLockOn(1));
            Assert.That((State.OperatingChanges, State.LockChanges, State.DoorChanges), Is.EqualTo((2L, 2L, 2L)));
            Assert.That(WorldSnapshot.Validate(Loop.World), Is.Empty);
        }

        [Test]
        public void LateKeeper_LeavesTheOpenFacilityLocked_UntilReallyAtTheDoor()
        {
            Begin(LateKeeperSession(GameDuration.FromMinutes(30)));
            StartTime();
            AdvanceTo(GameTime.At(1, 8, 10));
            Assert.That(Parts, Is.EqualTo((FacilityOperatingStatus.Open, true, false)), "in business by the hours, still locked");
            Assert.That(Loop.Facilities.AccessFor(Shed, Player), Is.EqualTo(FacilityAccess.Allowed), "allowed, but the door does not open");
            Move(AtDoorOutside);
            var refused = Door();
            Assert.That(refused.IsCompleted, Is.False);
            Assert.That(refused.Violation, Is.EqualTo(WorldRuleViolation.FacilityLocked));
            Assert.That(State.LockChanges, Is.Zero);

            AdvanceTo(GameTime.At(1, 8, 21));
            Assert.That(Parts, Is.EqualTo((FacilityOperatingStatus.Open, false, true)));
            AssertAtFirstHeartbeat(State.LockChangedAt, GameTime.At(1, 8, 20));
        }

        [Test]
        public void DeadKeeper_NeverUnlocks_ButTheHoursStillOpen()
        {
            StartTime();
            var kill = Loop.World.BeginChange(Loop.Simulation.Now).Add(Domain.Health.HealthOperations.ConfirmDeath(Keeper, "Test.Facility", default)).Build();
            Assert.That(Loop.World.Commit(kill).IsCommitted, Is.True);
            AdvanceTo(GameTime.At(1, 8, 1));
            Assert.That(Parts, Is.EqualTo((FacilityOperatingStatus.Open, true, false)));
        }

        // --- The door by hand ------------------------------------------------------------------------------------------

        [Test]
        public void Door_RefusesFromOutsideWhileLocked_TogglesWhileUnlocked_AndNeedsHandReach()
        {
            StartTime();
            Move(AtDoorOutside);
            var revision = Loop.World.Revision;
            var locked = Door();
            Assert.That(locked.Violation, Is.EqualTo(WorldRuleViolation.FacilityLocked));
            Assert.That(Loop.World.Revision, Is.EqualTo(revision), "a refused try changes nothing");

            AdvanceTo(GameTime.At(1, 8, 5));
            Assert.That(State.IsDoorOpen, Is.True);
            Assert.That(Door().IsCompleted, Is.True);
            Assert.That((State.IsLocked, State.IsDoorOpen), Is.EqualTo((false, false)), "closed, not locked");
            Assert.That(Door().IsCompleted, Is.True);
            Assert.That(State.IsDoorOpen, Is.True);
            Assert.That(State.Operating, Is.EqualTo(FacilityOperatingStatus.Open), "the door does not move the business");

            Move(new WorldPosition(6, 0.05f, -108));
            Assert.That(Loop.Facilities.IsWithinHandReach(Shed), Is.False);
            Assert.That(Door().Violation, Is.EqualTo(WorldRuleViolation.FacilityOutOfReach));
            Assert.That(WorldSnapshot.Validate(Loop.World), Is.Empty);
        }

        [Test]
        public void InsideAfterClosing_IsNotAllowed_AndTheLockedDoorTurnsFromInside()
        {
            StartTime();
            AdvanceTo(GameTime.At(1, 18, 59));
            Move(AtDoorInside);
            Assert.That(Loop.Facilities.IsProtagonistInside(Shed), Is.True);
            Assert.That(Loop.Facilities.UnauthorizedPresence, Is.EqualTo(EntityId.None), "inside during business");
            AdvanceTo(GameTime.At(1, 19, 1));
            Assert.That(Loop.Facilities.UnauthorizedPresence, Is.EqualTo(Shed), "inside after closing, the door still open");

            AdvanceTo(GameTime.At(1, 19, 6));
            Assert.That((State.IsLocked, State.IsDoorOpen), Is.EqualTo((true, false)), "the keeper locked it with the protagonist inside");
            var changes = State.LockChanges;
            Assert.That(Door().IsCompleted, Is.True);
            Assert.That((State.IsLocked, State.IsDoorOpen), Is.EqualTo((false, true)));
            Assert.That(State.LockChanges, Is.EqualTo(changes + 1));
            Loop.Simulation.Tick(0.5);
            Assert.That((State.IsLocked, State.IsDoorOpen), Is.EqualTo((false, true)), "the keeper, still at the door, locked once and does not lock again");
            Assert.That(State.Operating, Is.EqualTo(FacilityOperatingStatus.Closed));
            Assert.That(Loop.Facilities.AccessFor(Shed, Player), Is.EqualTo(FacilityAccess.NotAllowed), "unlocking it does not allow being there");

            Move(new WorldPosition(5, 0.05f, -108));
            Assert.That(Loop.Facilities.UnauthorizedPresence, Is.EqualTo(EntityId.None), "outside again");
            AdvanceTo(GameTime.At(2, 7, 52));
            Assert.That(State.IsLocked, Is.False, "nobody locked it again; the keeper's unlock finds nothing to do");
            Assert.That(WorldSnapshot.Validate(Loop.World), Is.Empty);
        }

        // --- Saving, loading, the next loop and prediction --------------------------------------------------------------

        [Test]
        public void FileLoad_RestoresEachPart_AndTheRulesGoOnAfterIt()
        {
            StartTime();
            AdvanceTo(GameTime.At(1, 7, 55));
            Move(AtDoorOutside);
            Assert.That(Door().IsCompleted, Is.True); // close the door the keeper opened
            var before = State;
            Assert.That(_saves.Save(_session, SaveReasons.Manual).IsSaved, Is.True);

            Reload();
            var after = State;
            Assert.That((after.Operating, after.IsLocked, after.IsDoorOpen), Is.EqualTo((before.Operating, before.IsLocked, before.IsDoorOpen)));
            Assert.That((after.OperatingChanges, after.LockChanges, after.DoorChanges), Is.EqualTo((before.OperatingChanges, before.LockChanges, before.DoorChanges)));
            Assert.That((after.LockChangedAt, after.DoorChangedAt), Is.EqualTo((before.LockChangedAt, before.DoorChangedAt)));

            AdvanceTo(GameTime.At(1, 8, 0));
            Assert.That(State.Operating, Is.EqualTo(FacilityOperatingStatus.Open), "the scheduled opening still runs after the load");
            AdvanceTo(GameTime.At(1, 19, 6));
            Assert.That((State.IsLocked, State.IsDoorOpen), Is.EqualTo((true, false)));
            Assert.That(_saves.Save(_session, SaveReasons.Manual).IsSaved, Is.True);
            Reload();
            Assert.That(Parts, Is.EqualTo((FacilityOperatingStatus.Closed, true, false)));
        }

        private static FacilityData ShedOf(FacilityStoreData data) => Array.Find(data.Facilities, f => f.Id == Shed.Value);

        [Test]
        public void Snapshot_RefusesALockThatDoesNotMatchItsChanges_AndAHourStateTheScheduleDidNotProduce()
        {
            StartTime();
            AdvanceTo(GameTime.At(1, 7, 55));
            var data = WorldSnapshot.Capture(Loop.World, _codecs);
            Assert.That(data.Facilities.Facilities.Length, Is.EqualTo(4));

            var lockData = WorldSnapshot.Capture(Loop.World, _codecs);
            ShedOf(lockData.Facilities).IsLocked = true;
            ShedOf(lockData.Facilities).IsDoorOpen = false;
            ShedOf(lockData.Facilities).DoorChanges = 2;
            Assert.That(Failure(() => WorldSnapshot.Restore(lockData, _codecs)), Is.InstanceOf<SnapshotException>(), "locked after one unlock");

            var missing = WorldSnapshot.Capture(Loop.World, _codecs);
            missing.Facilities.Facilities = Array.Empty<FacilityData>();
            Assert.That(Failure(() => WorldSnapshot.Restore(missing, _codecs)), Is.InstanceOf<SnapshotException>(), "a facility entity without state");

            var openEarly = WorldSnapshot.Capture(Loop.World, _codecs);
            ShedOf(openEarly.Facilities).Operating = (int)FacilityOperatingStatus.Open;
            ShedOf(openEarly.Facilities).OperatingChanges = 1;
            ShedOf(openEarly.Facilities).OperatingChangedAt = GameTime.At(1, 7, 30).Milliseconds;
            var world = WorldSnapshot.Restore(openEarly, _codecs); // structurally fine
            Assert.That(world.Facilities.TryGet(Shed, out var early) && early.Operating == FacilityOperatingStatus.Open, Is.True);

            Assert.That(_saves.Save(_session, SaveReasons.Manual).IsSaved, Is.True);
            var store = new FileSessionSaveStore(_folder, _session.Id);
            var session = SessionSnapshots.Capture(_session, _codecs);
            ShedOf(session.ActiveLoop.World.Facilities).Operating = (int)FacilityOperatingStatus.Open;
            ShedOf(session.ActiveLoop.World.Facilities).OperatingChanges = 1;
            ShedOf(session.ActiveLoop.World.Facilities).OperatingChangedAt = GameTime.At(1, 7, 30).Milliseconds;
            Assert.That(Failure(() => SessionSnapshots.Restore(session, _definition, _codecs)), Is.Not.Null, "open before the opening ran");
            Assert.That(store, Is.Not.Null);
        }

        [Test]
        public void NextLoop_RestoresTheShedClosedLockedAndShut_WithTheOpeningsScheduledAgain()
        {
            StartTime();
            AdvanceTo(GameTime.At(1, 8, 1));
            Assert.That(Parts, Is.EqualTo((FacilityOperatingStatus.Open, false, true)));
            Execute(Loop.Termination.Restart(Player));
            Assert.That(_saves.AdvanceToNextLoop(_session).Succeeded, Is.True);
            Assert.That(Parts, Is.EqualTo((FacilityOperatingStatus.Closed, true, false)));
            Assert.That((State.OperatingChanges, State.LockChanges, State.DoorChanges), Is.EqualTo((0L, 0L, 0L)));
            var opening = Loop.Definition.FindFacility(Shed).Transitions[0];
            Assert.That(Loop.World.Schedule.TryGetByOccurrence(opening.EventType, opening.Occurrence, out var scheduled)
                && scheduled.Status == ScheduledEventStatus.Scheduled, Is.True);
        }

        [Test]
        public void Prediction_RunsAcrossTheUnlockAndTheOpening_WithoutChangingTheActualShed()
        {
            StartTime();
            AdvanceTo(GameTime.At(1, 7, 44, 30));
            Settle();
            var revision = Loop.World.Revision;
            var sandbox = new PredictionSandbox(_codecs);
            var result = sandbox.Predict(_session, GameDuration.FromMinutes(10));
            Assert.That(result.Status, Is.EqualTo(PredictionStatus.Completed), result.ToString());
            Assert.That(Loop.World.Revision, Is.EqualTo(revision));
            Assert.That(Parts, Is.EqualTo((FacilityOperatingStatus.Closed, true, false)));
            AdvanceTo(GameTime.At(1, 7, 51));
            Assert.That(State.IsLocked, Is.False);
        }

        // --- Definition rules ------------------------------------------------------------------------------------------

        [Test]
        public void Definition_RejectsInvalidFacilities()
        {
            var entrance = new FacilityEntranceDefinition(MainCityContent.ShedDoor, HarborShedContent.DoorCentre, HarborShedContent.DoorSize);
            FacilityDefinition Facility(string site = MainCityContent.HarborShedSite, int unlock = 0, int @lock = 2, FacilityEntranceDefinition door = null) =>
                new FacilityDefinition(Shed, "t", site, door ?? entrance, 1, 1, 480, 1140, Keeper, new[] { unlock }, new[] { @lock });
            LoopDefinition Loop(FacilityDefinition facility, NpcRoutineDefinition routine = null, bool city = true, EntityId? extraActor = null) =>
                new LoopDefinition("Test.Facility", Player, AbilitySelectionPolicy.ChooseOne, MainScenarioContent.CreateAbilities(), null,
                    routine == null ? Array.Empty<EntityId>() : new[] { routine.Actor }, routine == null ? null : new[] { routine },
                    playerStart: PlayerPose.At(new WorldPosition(0, 0.05f, -100)), city: city ? MainCityContent.Create() : null, facilities: new[] { facility });
            var keeper = HarborShedContent.CreateKeeperRoutine();

            Assert.That(Loop(Facility(), keeper).Facilities.Count, Is.EqualTo(1));
            Assert.That(Failure(() => Loop(Facility())), Is.TypeOf<ArgumentException>(), "no keeper routine");
            Assert.That(Failure(() => Loop(Facility(unlock: 99), keeper)), Is.TypeOf<ArgumentException>(), "unlock step out of range");
            Assert.That(Failure(() => Loop(Facility(site: MainCityContent.HarborRoadSite), keeper)), Is.TypeOf<ArgumentException>(), "door portal not of the site");
            Assert.That(Failure(() => Loop(Facility(site: "Site.Unknown"), keeper)), Is.TypeOf<ArgumentException>(), "unknown site");
            Assert.That(Failure(() => Loop(Facility(door: new FacilityEntranceDefinition("Portal.Unknown", HarborShedContent.DoorCentre, HarborShedContent.DoorSize)), keeper)),
                Is.TypeOf<ArgumentException>(), "unknown portal");
            Assert.That(Loop(Facility(site: "Site.Unknown"), keeper, city: false).City, Is.Null, "without a city only the keeper is checked");
            Assert.That(Failure(() => Facility(unlock: 2, @lock: 2)), Is.TypeOf<ArgumentException>(), "one step both unlocks and locks");
            Assert.That(Failure(() => new FacilityDefinition(Shed, "t", MainCityContent.HarborShedSite, entrance, 1, 1, 600, 600, Keeper, new[] { 0 }, new[] { 2 })),
                Is.TypeOf<ArgumentException>(), "empty hours");
            Assert.That(Failure(() => new FacilityDefinition(Shed, "t", MainCityContent.HarborShedSite, entrance, 2, 1, 480, 1140, Keeper, new[] { 0 }, new[] { 2 })),
                Is.TypeOf<ArgumentException>(), "days out of order");
            Assert.That(Failure(() => new FacilityDefinition(Shed, "t", MainCityContent.HarborShedSite, entrance, 1, 1, 480, 1140, Shed, new[] { 0 }, new[] { 2 })),
                Is.TypeOf<ArgumentException>(), "keeper is the facility");
            var clash = new FacilityDefinition(new EntityId(109), "t", MainCityContent.HarborShedSite, entrance, 1, 1, 480, 1140, Keeper, new[] { 0 }, new[] { 2 });
            Assert.That(Failure(() => Loop(clash, keeper)), Is.TypeOf<ArgumentException>(), "an id already used by an item");
            Assert.That(Failure(() => new FacilityEntranceDefinition("", HarborShedContent.DoorCentre, HarborShedContent.DoorSize)), Is.TypeOf<ArgumentException>());
            var state = Failure(() => FacilityOperations.WorkDoor(Player, Facility(), MainCityContent.Create().FindSite(MainCityContent.HarborSquareSite)));
            Assert.That(state, Is.TypeOf<ArgumentException>(), "the inside must be the facility's own site");
        }
    }
}
