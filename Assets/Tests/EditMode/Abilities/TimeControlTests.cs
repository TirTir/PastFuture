using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using PastFuture.Application.Abilities;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Application.Entities;
using PastFuture.Application.Items;
using PastFuture.Application.Loops;
using PastFuture.Application.Persistence;
using PastFuture.Application.Prediction;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.Abilities
{
    // AB_001 rules, expiry and saves (ADR-613). The same source runs in Unity and headless; real bodies are tested in
    // PlayMode. SAVE_T007 "시간 조작 중 저장 → 활성 효과 복원" is the Handover ID; the other tests have none.
    public sealed class TimeControlTests
    {
        private static readonly EntityId Clock = new EntityId(101);
        private static readonly EntityId Book = new EntityId(104);
        private static readonly EntityId Paper = new EntityId(107);

        private readonly ScheduledEventPayloadCodecs _codec = ScheduledEventPayloadCodecs.CreateDefault();
        private readonly List<SessionRuntime> _sessions = new List<SessionRuntime>();
        private SessionRuntime _session;
        private EntityPresentationRegistry _registry;
        private EntityBinding _player;
        private EntityBinding _book;
        private EntityBinding _paper;
        private string _folder;

        private LoopRuntime Loop => _session.ActiveLoop;
        private RuntimeWorldState World => Loop.World;
        private TimeControlService Time => Loop.TimeControl;
        private long Uses => World.Activations.GetUseCount(Loop.Protagonist, TimeControlAbility.Id);
        private WorldPosition Feet => World.PlayerPose.Current.Pose.Position;

        [SetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "PastFutureTime", Guid.NewGuid().ToString("N"));
            _session = SessionRuntime.CreateNew(MainScenarioContent.CreateSessionDefinition());
            _sessions.Add(_session);
            _session.StartFirstLoop().Simulation.SetTimeScale(1);
            _registry = new EntityPresentationRegistry();
            _player = Bind(Loop.Protagonist);
            _book = Bind(Book);
            _paper = Bind(Paper);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var session in _sessions)
            {
                session.Dispose();
            }

            _sessions.Clear();
            if (Directory.Exists(_folder))
            {
                Directory.Delete(_folder, true);
            }
        }

        [Test]
        public void ChoosingTheClock_StopsItForAMoment_WithoutCountingAUse()
        {
            Choose();

            Assert.That(World.Abilities.InitialEffectOutcome, Is.EqualTo(InitialAbilityEffectOutcome.Applied));
            Assert.That((Time.Active.Item, Time.Active.IsInitial, Time.Active.Id, Uses), Is.EqualTo((Clock, true, 1L, 0L)));
            Assert.That(World.Activations.Active, Is.Empty);
            Assert.That(WorldSnapshot.Validate(World), Is.Empty);

            var early = Execute(Time.Release(Loop.Protagonist, 1));
            Assert.That(early.Violation, Is.EqualTo(WorldRuleViolation.NotActivationOwner), "The initial stop is not the player's to end.");
            Assert.That(Execute(Stop(_book)).Violation, Is.EqualTo(WorldRuleViolation.ActivationLimitReached));

            Advance(TimeControlAbility.InitialDuration);
            Assert.That(Time.Active, Is.Null);
            Assert.That(Uses, Is.Zero);
            Assert.That(World.Activations.RecentlyEnded, Is.Empty);
        }

        [Test]
        public void Stop_HoldsOneItem_WhileWorldTimeGoesOn()
        {
            Ready();
            var command = Stop(_book);
            Assert.That(Execute(command).IsCompleted, Is.True);
            var start = Loop.Simulation.Now;

            Assert.That((Time.Active.Item, Time.Active.IsInitial, Time.Active.IsFrozen, Uses), Is.EqualTo((Book, false, false, 1L)));
            var use = World.Activations.Active.Single();
            Assert.That((use.Ability, use.Target, use.StartCommand), Is.EqualTo((TimeControlAbility.Id, Book, command.Id)));
            Assert.That(Execute(Stop(_paper)).Violation, Is.EqualTo(WorldRuleViolation.ActivationLimitReached));

            Advance(GameDuration.FromSeconds(10));
            Assert.That(Loop.Simulation.Now, Is.EqualTo(start + GameDuration.FromSeconds(10)));
            Assert.That(Time.Remaining, Is.EqualTo(GameDuration.FromSeconds(50)));
            Assert.That(World.Health.GetInjuries(), Is.Empty);
            Assert.That(WorldSnapshot.Validate(World), Is.Empty);
        }

        [Test]
        public void Freeze_KeepsTheMotion_AndReleaseGivesItBackUnchanged()
        {
            Ready();
            Execute(Stop(_book));
            Freeze(_book, Moving);

            Assert.That(Time.Active.Frozen, Is.EqualTo(Moving));
            Assert.That(Spatial(Book), Is.EqualTo(new ItemSpatialPose(Moving.Position, Moving.Rotation, default, default, false)));
            Assert.That(World.Causality.TryGetByOccurrence(TimeStopSnapshots.TraceKey(Time.Active.Id), out _), Is.True);

            var release = Time.Release(Loop.Protagonist, Time.Active.Id);
            Assert.That(Execute(release).IsCompleted, Is.True);
            Assert.That(Time.Active, Is.Null);
            Assert.That(Spatial(Book), Is.EqualTo(Moving));
            var ended = World.Activations.RecentlyEnded.Single();
            Assert.That((ended.EndReason, ended.EndCommand), Is.EqualTo((AbilityActivationEndReason.Released, release.Id)));
            Assert.That(WorldSnapshot.Validate(World), Is.Empty);
        }

        [Test]
        public void Stop_EndsByItself_AtTheExactGameTime_NotAtTheNextWholeSecond()
        {
            Ready();
            // Commands run on whole heartbeats; begin between two of them, so that no heartbeat falls on the expiry.
            var start = Loop.Simulation.Now + new GameDuration(500);
            Assert.That(World.Commit(World.BeginChange(start)
                .Add(TimeControlOperations.Begin(Loop.Protagonist, Feet, Book, new CommandId(1))).Build()).IsCommitted, Is.True);
            var expiry = start + TimeControlAbility.Duration;
            Assert.That(Time.Active.ExpiresAt, Is.EqualTo(expiry));
            GameTime? endedAt = null;
            using (Loop.Simulation.SubscribeWorldEvents(e =>
                   {
                       if (e.Type == WorldEventType.TimeStopChanged) endedAt = e.Time;
                   }))
            {
                Advance(GameDuration.FromSeconds(62));
            }

            Assert.That(endedAt, Is.EqualTo(expiry));
            Assert.That(World.Activations.RecentlyEnded.Single().EndReason, Is.EqualTo(AbilityActivationEndReason.DurationElapsed));
            Assert.That(WorldSnapshot.Validate(World), Is.Empty);
        }

        [Test]
        public void PausedGameTime_DoesNotUseUpTheStop()
        {
            Ready();
            Execute(Stop(_book));
            var before = Time.Remaining;
            using (Loop.Simulation.Pause("Test.Notebook"))
            {
                Loop.Simulation.Tick(100);
            }

            Loop.Simulation.Tick(0);
            Assert.That(Time.Remaining, Is.EqualTo(before));
            Assert.That(Time.Active, Is.Not.Null);
        }

        [Test]
        public void PickingUpTheStoppedItem_EndsTheStop_AndDropsTheOldMotion()
        {
            Ready();
            var items = new ItemInteractionService(Loop.Simulation, _registry);
            Execute(Stop(_book));
            Freeze(_book, Moving);

            var pickUp = items.PickUp(new PickUpItemRequest(Loop.Protagonist, _book, 1f));
            Loop.Simulation.Tick(0);
            Assert.That(items.Refresh(pickUp).IsCompleted, Is.True);

            Assert.That(Time.Active, Is.Null);
            Assert.That(World.Activations.RecentlyEnded.Single().EndReason, Is.EqualTo(AbilityActivationEndReason.TargetPickedUp));
            Assert.That(Spatial(Book).Velocity, Is.EqualTo(default(WorldPosition)));
            Assert.That(Execute(Stop(_book)).Violation, Is.EqualTo(WorldRuleViolation.NotInWorld));
            Assert.That(WorldSnapshot.Validate(World), Is.Empty);
        }

        [TestCase(0)]
        [TestCase(107)]
        [TestCase(109)]
        public void WithoutTheClock_NothingIsStopped(int choice)
        {
            if (choice != 0)
            {
                Choose(choice);
            }

            Assert.That(Execute(Stop(_book)).Violation, Is.EqualTo(WorldRuleViolation.AbilityNotAvailable));
            Assert.That((Uses, World.TimeStops.NextId, Time.Active), Is.EqualTo((0L, 1L, (TimeStop)null)));
        }

        [TestCase("actorBinding")]
        [TestCase("targetBinding")]
        [TestCase("distance")]
        [TestCase("nan")]
        [TestCase("feet")]
        [TestCase("registry")]
        [TestCase("forSale")]
        [TestCase("notAnItem")]
        [TestCase("otherActor")]
        public void InvalidRequest_IsRejected_WithoutAUse(string field)
        {
            Ready();
            var actor = _player;
            var target = _book;
            var distance = 2f;
            var feet = Feet;
            var registry = _registry;
            switch (field)
            {
                case "actorBinding": _registry.Unbind(_player); break;
                case "targetBinding": _registry.Unbind(_book); break;
                case "distance": distance = TimeControlAbility.Range + 0.01f; break;
                case "nan": distance = float.NaN; break;
                case "feet": feet = new WorldPosition(1000, 0, 0); break;
                case "registry": registry = null; break;
                case "forSale": target = Bind(TestShopContent.Product); break;
                case "notAnItem": target = Bind(TestMysteryContent.Resident); break;
                case "otherActor": actor = Bind(TestMysteryContent.Resident); break;
            }

            Assert.That(Execute(Time.Stop(actor, feet, target, distance, registry)).IsCompleted, Is.False);
            Assert.That((Uses, Time.Active), Is.EqualTo((0L, (TimeStop)null)));
        }

        [Test]
        public void AQueuedRequest_IsNotAddedTwice_AndRangeIsInclusive()
        {
            Ready();
            var first = Time.Stop(_player, Feet, _book, TimeControlAbility.Range, _registry);
            var second = Stop(_paper);

            Assert.That((second.Status, second.Id), Is.EqualTo((CommandSubmissionStatus.AlreadyQueued, first.Id)));
            Assert.That(Execute(first).IsCompleted, Is.True);
            Assert.That((Uses, Time.Active.Item), Is.EqualTo((1L, Book)));
        }

        [TestCase("id")]
        [TestCase("item")]
        [TestCase("binding")]
        [TestCase("pose")]
        [TestCase("sleeping")]
        [TestCase("registry")]
        [TestCase("twice")]
        public void InvalidPhysicsReport_ChangesNothing(string field)
        {
            Ready();
            Execute(Stop(_book));
            var id = Time.Active.Id;
            var target = _book;
            var pose = Moving;
            var registry = _registry;
            switch (field)
            {
                case "id": id++; break;
                case "item": target = _paper; break;
                case "binding": _registry.Unbind(_book); break;
                case "pose": pose = null; break;
                case "sleeping": pose = new ItemSpatialPose(Moving.Position, Moving.Rotation, default, default, true); break;
                case "registry": registry = null; break;
                case "twice": Freeze(_book, Still); break;
            }

            var before = WorldBytes();
            Assert.That(Execute(Time.ReportFrozen(id, target, pose, registry)).IsCompleted, Is.False);
            Assert.That(WorldBytes(), Is.EqualTo(before));
        }

        [Test]
        public void ReleaseByAnotherActorOrOfAnOldStop_IsRejected()
        {
            Ready();
            Execute(Stop(_book));
            var id = Time.Active.Id;

            Assert.That(Execute(Time.Release(TestMysteryContent.Resident, id)).Violation, Is.EqualTo(WorldRuleViolation.NotActivationOwner));
            Assert.That(Execute(Time.Release(Loop.Protagonist, id - 1)).Violation, Is.EqualTo(WorldRuleViolation.UnknownActivation));
            Assert.That(Time.Active.Id, Is.EqualTo(id));
            Assert.That(Execute(Time.Release(Loop.Protagonist, id)).IsCompleted, Is.True);
            Assert.That(Execute(Time.Release(Loop.Protagonist, id)).Violation, Is.EqualTo(WorldRuleViolation.UnknownActivation));
        }

        [Test]
        public void TelekinesisCannotEndATimeStop()
        {
            Ready();
            Execute(Stop(_book));
            var activation = Time.Active.Activation;

            var result = World.Commit(World.BeginChange(Loop.Simulation.Now)
                .Add(TelekinesisOperations.End(activation, Loop.Protagonist, AbilityActivationEndReason.Released, CommandId.None)).Build());

            Assert.That(result.Violation, Is.EqualTo(WorldRuleViolation.UnknownActivation));
            Assert.That(WorldSnapshot.Validate(World), Is.Empty);
        }

        [Test]
        public void Reduced_SAVE_T007_SavingDuringAStop_RestoresTheRemainingTimeAndTheMotion()
        {
            Ready();
            Execute(Stop(_book));
            Freeze(_book, Moving);
            Advance(GameDuration.FromSeconds(25));
            var store = new FileSessionSaveStore(_folder, _session.Id);
            var save = new SessionSaveService(store, _codec).Save(_session, SaveReasons.Manual);
            Assert.That(save.IsSaved, Is.True, save.ToString());

            var loaded = SessionSaveService.Load(store, _session.Definition, _codec);
            Assert.That(loaded.Succeeded, Is.True, loaded.ToString());
            _sessions.Add(loaded.Session);
            _session = loaded.Session;

            Assert.That((Time.Active.Item, Time.Active.Frozen, Uses), Is.EqualTo((Book, Moving, 1L)));
            Assert.That(Time.Remaining, Is.EqualTo(GameDuration.FromSeconds(35)));
            Advance(GameDuration.FromSeconds(34));
            Assert.That(Time.Active, Is.Not.Null);
            Advance(GameDuration.FromSeconds(1));
            Assert.That(Time.Active, Is.Null);
            Assert.That(Spatial(Book), Is.EqualTo(Moving));
        }

        [Test]
        public void SaveBeforeThePhysicsReport_RestoresTheRequest()
        {
            Ready();
            Execute(Stop(_book));
            _session = Restore(Snapshot());

            Assert.That((Time.Active.Item, Time.Active.IsFrozen), Is.EqualTo((Book, false)));
            Freeze(_book, Moving);
            Assert.That(Time.Active.Frozen, Is.EqualTo(Moving));
        }

        [Test]
        public void NextLoop_StartsWithoutAStop_AndRefusesOldReports()
        {
            Ready();
            Execute(Stop(_book));
            var old = Time;
            var id = Time.Active.Id;
            Execute(Loop.Termination.Restart(Loop.Protagonist));
            Assert.That(_session.AdvanceToNextLoop().Succeeded, Is.True);

            Assert.That((World.TimeStops.Active, World.TimeStops.NextId, Uses), Is.EqualTo(((TimeStop)null, 1L, 0L)));
            Assert.That(old.ReportFrozen(id, _book, Moving, _registry).IsAccepted, Is.False);
            Choose();
            Assert.That((Time.Active.IsInitial, Time.Active.Id), Is.EqualTo((true, 1L)));
        }

        [Test]
        public void Prediction_ExpiresTheCopiedStop_AndSaysWhenTheResumedMotionIsNotCalculated()
        {
            Ready();
            Execute(Stop(_book));
            Freeze(_book, Still);
            var before = WorldBytes();
            Assert.That(Predict(), Is.EqualTo(PredictionStatus.Completed), "An object at rest stays where it is.");
            Assert.That(WorldBytes(), Is.EqualTo(before));

            Execute(Time.Release(Loop.Protagonist, Time.Active.Id));
            Execute(Stop(_book));
            Assert.That(Predict(), Is.EqualTo(PredictionStatus.PhysicsUnavailable), "Not frozen yet: its motion is unknown.");
            Freeze(_book, Moving);
            Assert.That(Predict(), Is.EqualTo(PredictionStatus.PhysicsUnavailable));
        }

        [TestCase("missing")]
        [TestCase("nextId")]
        [TestCase("id")]
        [TestCase("actor")]
        [TestCase("item")]
        [TestCase("initial")]
        [TestCase("activation")]
        [TestCase("startedAt")]
        [TestCase("expiresAt")]
        [TestCase("removed")]
        [TestCase("rotation")]
        [TestCase("velocityMissing")]
        [TestCase("moved")]
        [TestCase("spatialVelocity")]
        [TestCase("trace")]
        [TestCase("useCount")]
        [TestCase("held")]
        public void CorruptSnapshot_IsRejected(string field)
        {
            Ready();
            Execute(Stop(_book));
            Freeze(_book, Moving);
            var data = Snapshot();
            var world = data.ActiveLoop.World;
            var stop = world.TimeStops.Active;
            var item = world.Items.Single(i => i.Id == Book.Value);
            switch (field)
            {
                case "missing": world.TimeStops = null; break;
                case "nextId": world.TimeStops.NextId++; break;
                case "id": stop.Id++; break;
                case "actor": stop.Actor = TestMysteryContent.Resident.Value; break;
                case "item": stop.Item = Paper.Value; break;
                case "initial": stop.IsInitial = true; break;
                case "activation": stop.Activation++; break;
                case "startedAt": stop.StartedAt++; stop.ExpiresAt++; break;
                case "expiresAt": stop.ExpiresAt += 1000; break;
                case "removed": world.TimeStops.Active = null; break;
                case "rotation": stop.Frozen.Rotation.W = 5; break;
                case "velocityMissing": stop.Frozen.Velocity = null; break;
                case "moved": stop.Frozen.Position.X += 1; break;
                case "spatialVelocity": item.Spatial.Pose.Velocity.X = 1; break;
                case "trace": world.Causality.Nodes.Last().Rule = "Invented"; break;
                case "useCount": world.Activations.Usage.Single().Count++; break;
                case "held": item.Placement = (int)ItemPlacementKind.HeldBy; item.Holder = Loop.Protagonist.Value; break;
            }

            Assert.That(Failure(() => Restore(data)), Is.InstanceOf<SnapshotException>(), field);
        }

        [Test]
        public void EndReasonOfAnotherAbility_OrAnImpossibleEndTime_IsRejected()
        {
            Ready();
            Execute(Stop(_book));
            Execute(Time.Release(Loop.Protagonist, Time.Active.Id));
            foreach (var reason in new[] { AbilityActivationEndReason.DurationElapsed, AbilityActivationEndReason.OutOfRange, AbilityActivationEndReason.InstantUse })
            {
                var data = Snapshot();
                data.ActiveLoop.World.Activations.RecentlyEnded.Single().EndReason = (int)reason;
                Assert.That(Failure(() => Restore(data)), Is.InstanceOf<SnapshotException>(), reason.ToString());
            }
        }

        [Test]
        public void StrictJson_RequiresTheTimeStopStore()
        {
            Ready();
            var json = Encoding.UTF8.GetString(SaveJson.ToBytes(Snapshot()));
            var changed = json.Replace("\"TimeStops\"", "\"RemovedTimeStops\"");
            Assert.That(changed, Is.Not.EqualTo(json));
            Assert.That(Failure(() => SaveJson.FromBytes<SessionSnapshotData>(Encoding.UTF8.GetBytes(changed))), Is.TypeOf<SaveFormatException>());
        }

        private static Exception Failure(Action action)
        {
            try { action(); return null; }
            catch (Exception error) { return error; }
        }

        private static ItemSpatialPose Moving => new ItemSpatialPose(
            new WorldPosition(0.5f, 1.2f, 1f), WorldRotation.Identity, new WorldPosition(1, -3, 0.5f), new WorldPosition(0, 2, 0), false);

        private static ItemSpatialPose Still => ItemSpatialPose.At(new WorldPosition(0.5f, 1.2f, 1f));

        private sealed class View : IEntityPresentation
        {
            public View(EntityId id) => EntityId = id;

            public EntityId EntityId { get; }

            public string DebugName => "Time control test";
        }

        private EntityBinding Bind(EntityId id)
        {
            _registry.TryBind(id, new View(id), out var binding);
            return binding;
        }

        private CommandReceipt Execute(CommandSubmission command)
        {
            Assert.That(command.IsAccepted, Is.True, command.ToString());
            Loop.Simulation.Tick(0);
            Assert.That(Loop.Simulation.TryGetReceipt(command.Id, out var receipt), Is.True);
            return receipt;
        }

        private void Choose(long item = 101)
        {
            Assert.That(Execute(Loop.Abilities.Select(Loop.Protagonist, new EntityId(item))).IsCompleted, Is.True);
            Loop.Simulation.Tick(0);
            Assert.That(World.Abilities.Status, Is.EqualTo(AbilitySelectionStatus.Completed));
        }

        /// <summary>The clock is chosen and its initial stop is over.</summary>
        private void Ready()
        {
            Choose();
            Advance(TimeControlAbility.InitialDuration);
            Assert.That(Time.Active, Is.Null);
        }

        private CommandSubmission Stop(EntityBinding target) => Time.Stop(_player, Feet, target, 2f, _registry);

        private void Freeze(EntityBinding target, ItemSpatialPose pose) =>
            Assert.That(Execute(Time.ReportFrozen(Time.Active.Id, target, pose, _registry)).IsCompleted, Is.True);

        private void Advance(GameDuration duration)
        {
            for (var left = duration.Milliseconds; left > 0; left -= 1000)
            {
                Loop.Simulation.Tick(Math.Min(left, 1000) / 1000.0);
            }
        }

        private ItemSpatialPose Spatial(EntityId item)
        {
            Assert.That(World.Items.TryGetSpatial(item, out var state), Is.True);
            return state.Pose;
        }

        private SessionSnapshotData Snapshot() => SessionSnapshots.Capture(_session, _codec);

        private byte[] WorldBytes() => SaveJson.ToBytes(Snapshot().ActiveLoop.World);

        private SessionRuntime Restore(SessionSnapshotData data)
        {
            var session = SessionSnapshots.Restore(data, _session.Definition, _codec);
            _sessions.Add(session);
            return session;
        }

        private PredictionStatus Predict() => new PredictionSandbox(_codec).Predict(_session, GameDuration.FromSeconds(90)).Status;
    }
}
