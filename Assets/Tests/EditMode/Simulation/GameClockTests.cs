using System;
using NUnit.Framework;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Tests.EditMode.Simulation
{
    // GameTime, GameClock and SimulationCoordinator (ADR-578). Handover ID 없음
    // (SIM_T001~025 exist only as a range; UNITY_T010 is the PlayMode GameClockPlayModeTests).
    [Category("Simulation")]
    public sealed class GameClockTests
    {
        private static readonly SessionId Session = new SessionId(new Guid("cccccccc-0000-0000-0000-000000000001"));

        [Test]
        public void GameTime_StartAndScheduledAccident_MatchTheLoopContract()
        {
            Assert.That(GameTime.Start.ToString(), Is.EqualTo("Day 1 07:00:00"));
            Assert.That(GameTime.At(1, 7, 0), Is.EqualTo(GameTime.Start));

            // Handover 1절: Day 2 19:00 is 36 hours (129,600,000 ms) after Day 1 07:00.
            var day2At1900 = GameTime.At(2, 19, 0);
            Assert.That(day2At1900.Milliseconds, Is.EqualTo(129_600_000));
            Assert.That(GameTime.Start + GameDuration.FromHours(36), Is.EqualTo(day2At1900));
            Assert.That((day2At1900.Day, day2At1900.Hour, day2At1900.Minute), Is.EqualTo((2, 19, 0)));
            Assert.That(GameTime.At(2, 0, 0).Milliseconds, Is.EqualTo(17 * GameTime.MillisecondsPerHour), "Midnight rolls the day.");
            Assert.That(GameTime.At(3, 7, 0).ToString(), Is.EqualTo("Day 3 07:00:00"), "Time continues after Day 2.");
            Assert.That(new GameTime(1_500).ToString(), Is.EqualTo("Day 1 07:00:01.500"));

            Assert.Throws<ArgumentOutOfRangeException>(() => GameTime.At(1, 6, 59), "Before the loop start.");
            Assert.Throws<ArgumentOutOfRangeException>(() => new GameTime(-1));
            Assert.Throws<ArgumentOutOfRangeException>(() => GameTime.Start.Since(day2At1900), "Durations are not negative.");
        }

        [Test]
        public void GameClock_At20x_ThreeRealMinutesAreOneGameHour()
        {
            var clock = new GameClock();
            Assert.That(clock.Scale, Is.EqualTo(20.0));

            Assert.That(clock.AccumulateRealTime(180.0), Is.EqualTo(GameTime.MillisecondsPerHour));
            var heartbeats = 0;
            while (clock.TryAdvanceHeartbeat())
            {
                heartbeats++;
            }

            Assert.That(heartbeats, Is.EqualTo(3600));
            Assert.That(clock.TickIndex, Is.EqualTo(3600));
            Assert.That(clock.CommittedTime, Is.EqualTo(GameTime.At(1, 8, 0)));
            Assert.That(clock.PendingTimeBudget, Is.EqualTo(0));
        }

        [TestCase(60)]
        [TestCase(30)]
        [TestCase(144)]
        public void GameClock_ManySmallFrames_DoNotDrift(int framesPerSecond)
        {
            var clock = new GameClock();
            var frames = framesPerSecond * 600; // 10 real minutes
            for (var i = 0; i < frames; i++)
            {
                clock.AccumulateRealTime(1.0 / framesPerSecond);
            }

            // 10 real minutes × 20 = 200 game minutes = 12,000,000 ms; the remainder keeps the error below 1 ms.
            var total = clock.PendingTimeBudget + clock.FractionalRemainder;
            Assert.That(total, Is.EqualTo(12_000_000.0).Within(1.0));
            Assert.That(clock.FractionalRemainder, Is.InRange(0.0, 1.0));
        }

        [Test]
        public void GameClock_Scale_IsAdjustable_AndInputsAreValidated()
        {
            var clock = new GameClock(5.0);
            Assert.That(clock.AccumulateRealTime(60.0), Is.EqualTo(300_000), "5×: 1 real minute = 5 game minutes.");
            clock.SetScale(30.0);
            Assert.That(clock.AccumulateRealTime(60.0), Is.EqualTo(1_800_000), "30×: 1 real minute = 30 game minutes.");

            Assert.Throws<ArgumentOutOfRangeException>(() => clock.SetScale(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => clock.SetScale(double.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => clock.AccumulateRealTime(-0.01));
            Assert.Throws<ArgumentOutOfRangeException>(() => clock.AccumulateRealTime(double.PositiveInfinity));
            Assert.That(clock.Scale, Is.EqualTo(30.0));
        }

        [Test]
        public void GameClock_PauseTokens_Nest_AndFreezeTime()
        {
            var clock = new GameClock();
            clock.AccumulateRealTime(0.075); // 1,500 ms
            var menu = clock.Pause("menu");
            var loading = clock.Pause("loading");

            Assert.That(clock.IsPaused, Is.True);
            Assert.That(clock.GetPauseReasons(), Is.EqualTo(new[] { "loading", "menu" }));
            Assert.That(clock.AccumulateRealTime(10.0), Is.EqualTo(0), "No budget accrues while paused.");
            Assert.That(clock.TryAdvanceHeartbeat(), Is.False, "Committed time is frozen while paused.");

            menu.Dispose();
            Assert.That(clock.IsPaused, Is.True, "Another pause is still held.");
            menu.Dispose();
            Assert.That(clock.PauseCount, Is.EqualTo(1), "Releasing twice does nothing.");

            loading.Dispose();
            Assert.That(clock.IsPaused, Is.False);
            Assert.That(clock.TryAdvanceHeartbeat(), Is.True, "Budget earned before the pause is kept.");
            Assert.That(clock.TryAdvanceHeartbeat(), Is.False);
            Assert.That(clock.PendingTimeBudget, Is.EqualTo(500));
            Assert.Throws<ArgumentException>(() => clock.Pause(""));
        }

        [Test]
        public void GameClock_HoldTokens_Nest_FreezeTime_AndAreSeparateFromPauses()
        {
            // ADR-581: a hold keeps the clock at the current instant; the coordinator still processes that instant.
            var clock = new GameClock();
            clock.AccumulateRealTime(0.075); // 1,500 ms
            var selection = clock.Hold("selection");
            var other = clock.Hold("other");

            Assert.That(clock.IsHeld, Is.True);
            Assert.That(clock.IsPaused, Is.False, "A hold is not a pause.");
            Assert.That(clock.GetHoldReasons(), Is.EqualTo(new[] { "other", "selection" }));
            Assert.That(clock.CanAdvanceHeartbeat, Is.False);
            Assert.That(clock.AccumulateRealTime(10.0), Is.EqualTo(0), "No budget accrues while held.");
            Assert.That(clock.TryAdvanceHeartbeat(), Is.False);

            selection.Dispose();
            selection.Dispose();
            Assert.That(clock.HoldCount, Is.EqualTo(1), "Releasing twice does nothing.");
            other.Dispose();

            Assert.That(clock.IsHeld, Is.False);
            Assert.That(clock.TryAdvanceHeartbeat(), Is.True, "Budget earned before the hold is kept.");
            Assert.That(clock.CommittedTime, Is.EqualTo(GameTime.Start.Add(GameDuration.FromSeconds(1))));
            Assert.Throws<ArgumentException>(() => clock.Hold(null));
        }

        [Test]
        public void Coordinator_Tick_ProcessesWholeHeartbeats_AndCarriesTheRest()
        {
            var simulation = NewCoordinator();

            Assert.That(simulation.Tick(0.04), Is.EqualTo(0), "800 game ms is less than one heartbeat.");
            Assert.That(simulation.Now, Is.EqualTo(GameTime.Start));
            Assert.That(simulation.Tick(0.02), Is.EqualTo(1));
            Assert.That(simulation.Now, Is.EqualTo(GameTime.At(1, 7, 0, 1)));
            Assert.That(simulation.Clock.PendingTimeBudget, Is.EqualTo(200));
        }

        [Test]
        public void Coordinator_BacklogBeyondTheCap_IsProcessedLater_NotSkipped()
        {
            var simulation = NewCoordinator(maxHeartbeatsPerTick: 10);

            Assert.That(simulation.Tick(1.0), Is.EqualTo(10), "20 game seconds earned, 10 allowed per tick.");
            Assert.That(simulation.Clock.PendingTimeBudget, Is.EqualTo(10_000));
            Assert.That(simulation.Tick(0), Is.EqualTo(10));
            Assert.That(simulation.Tick(0), Is.EqualTo(0));
            Assert.That(simulation.Now, Is.EqualTo(GameTime.At(1, 7, 0, 20)));
        }

        [Test]
        public void Coordinator_Commit_StampsTheCurrentGameTime()
        {
            var simulation = NewCoordinator();
            simulation.Tick(3.0); // 60 game seconds, all processed within the cap
            var item = new EntityId(20);

            var result = simulation.Commit(simulation.BeginChange()
                .Add(EntityOperations.Register(item, EntityKind.Item))
                .Add(ItemOperations.PlaceInWorld(item))
                .Build());

            Assert.That(result.IsCommitted, Is.True, result.ToString());
            Assert.That(simulation.Now, Is.EqualTo(GameTime.At(1, 7, 1)));
            Assert.That(result.Events, Has.All.Matches<WorldEvent>(e => e.Time == simulation.Now));
            Assert.That(simulation.World.LastCommitTime, Is.EqualTo(simulation.Now));
        }

        [Test]
        public void World_ChangeEarlierThanTheLastCommit_IsRefused()
        {
            var world = new RuntimeWorldState(Session, LoopId.First);
            var cup = new EntityId(20);
            var box = new EntityId(21);
            var later = GameTime.At(1, 8, 0);
            Assert.That(world.Commit(world.BeginChange(later).Add(EntityOperations.Register(cup, EntityKind.Item)).Build()).IsCommitted, Is.True);
            var revision = world.Revision;

            var late = world.Commit(world.BeginChange(GameTime.Start).Add(EntityOperations.Register(box, EntityKind.Item)).Build());

            Assert.That(late.Status, Is.EqualTo(WorldCommitStatus.TimeBehindWorld));
            Assert.That(world.Revision, Is.EqualTo(revision));
            Assert.That(world.Entities.Contains(box), Is.False);
            Assert.That(world.Commit(world.BeginChange(later).Add(EntityOperations.Register(box, EntityKind.Item)).Build()).IsCommitted,
                Is.True, "The same game time is allowed.");
        }

        private static SimulationCoordinator NewCoordinator(int maxHeartbeatsPerTick = SimulationCoordinator.DefaultMaxHeartbeatsPerTick) =>
            new SimulationCoordinator(new RuntimeWorldState(Session, LoopId.First), new GameClock(), maxHeartbeatsPerTick);
    }
}
