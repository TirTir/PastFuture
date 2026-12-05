using System;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Application.Loops;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Tests.EditMode.Loops
{
    // Session, Loop 001, the initial world and the time hold (ADR-581). LOOP_T001/T003/T010 are Handover IDs; the other
    // tests have no Handover ID.
    [Category("Loops")]
    public sealed class SessionLoopTests
    {
        private static readonly SessionId FixedSession = new SessionId(new Guid("44444444-0000-0000-0000-000000000001"));

        [Test]
        public void LOOP_T001_NewSessions_HaveUniqueSessionIds_CarriedByTheirWorlds()
        {
            var first = SessionRuntime.CreateNew(MainScenarioContent.CreateSessionDefinition());
            var second = SessionRuntime.CreateNew(MainScenarioContent.CreateSessionDefinition());

            Assert.That(first.Id.IsValid, Is.True);
            Assert.That(second.Id.IsValid, Is.True);
            Assert.That(first.Id, Is.Not.EqualTo(second.Id));
            Assert.That(first.StartFirstLoop().World.Session, Is.EqualTo(first.Id));
            Assert.Throws<ArgumentException>(() => new SessionRuntime(SessionId.None, MainScenarioContent.CreateSessionDefinition()));
        }

        [Test]
        public void LOOP_T003_FirstLoop_IsLoop001_AndStartsAtDay1_0700()
        {
            var session = new SessionRuntime(FixedSession, MainScenarioContent.CreateSessionDefinition());
            Assert.That(session.ActiveLoop, Is.Null);
            Assert.That(session.NextLoopSequence, Is.EqualTo(1));

            var loop = session.StartFirstLoop();

            Assert.That(session.ActiveLoop, Is.SameAs(loop));
            Assert.That(loop.Id, Is.EqualTo(LoopId.First));
            Assert.That(session.NextLoopSequence, Is.EqualTo(2));
            Assert.That(loop.World.Loop, Is.EqualTo(LoopId.First));
            Assert.That(loop.World.Content, Is.EqualTo(MainScenarioContent.Version));
            Assert.That(loop.Simulation.Now, Is.EqualTo(GameTime.Start));
            Assert.That((loop.Simulation.Now.Day, loop.Simulation.Now.Hour, loop.Simulation.Now.Minute), Is.EqualTo((1, 7, 0)));
            Assert.That(loop.World.LastCommitTime, Is.EqualTo(GameTime.Start));
            Assert.That(LoopDefinition.ScheduledAccidentTime - LoopDefinition.StartTime, Is.EqualTo(new GameDuration(129_600_000)),
                "Day 2 19:00 is 36 hours after the start (Handover 1절).");
            Assert.That(loop.Lifecycle, Is.EqualTo(LoopLifecycleState.AwaitingAbilitySelection));

            Assert.Throws<InvalidOperationException>(() => session.StartFirstLoop(), "Later loops come through a transition (step 6).");
            Assert.That(session.NextLoopSequence, Is.EqualTo(2));
        }

        [Test]
        public void LOOP_T010_SameDefinition_BuildsTheSameInitialWorld()
        {
            var definition = DefinitionWithEvents();
            var first = InitialWorldBuilder.Build(FixedSession, LoopId.First, definition);
            var second = InitialWorldBuilder.Build(new SessionId(new Guid("44444444-0000-0000-0000-000000000002")), LoopId.First, definition);

            Assert.That(Describe(second, definition), Is.EqualTo(Describe(first, definition)));
            Assert.That(InitialWorldBuilder.Validate(first, definition), Is.Empty);

            // Rebuilt from new definition objects as well: the content, not object identity, decides.
            var rebuilt = InitialWorldBuilder.Build(FixedSession, LoopId.First, DefinitionWithEvents());
            Assert.That(Describe(rebuilt, definition), Is.EqualTo(Describe(first, definition)));
        }

        [Test]
        public void InitialWorld_HoldsTheDefinedState_AndValidateNoticesAnyChange()
        {
            var definition = DefinitionWithEvents();
            var world = InitialWorldBuilder.Build(FixedSession, LoopId.First, definition);

            Assert.That(world.Revision, Is.EqualTo(1), "One system change set.");
            Assert.That(world.Entities.TryGetKind(MainScenarioContent.Protagonist, out var kind) && kind == EntityKind.Actor, Is.True);
            Assert.That(world.Schedule.TryGetByOccurrence("Test.First", ScheduledEventDefinition.InitialOccurrence, out var first), Is.True);
            Assert.That((first.ScheduledTime, first.Priority, first.Status), Is.EqualTo((GameTime.Start.Add(new GameDuration(1)), 0, ScheduledEventStatus.Scheduled)));
            Assert.That(world.Schedule.TryGetByOccurrence("Test.Second", ScheduledEventDefinition.InitialOccurrence, out var second), Is.True);
            Assert.That((second.ScheduledTime, second.Priority, second.Status), Is.EqualTo((GameTime.Start.Add(GameDuration.FromSeconds(2)), 3, ScheduledEventStatus.Scheduled)));

            var change = world.BeginChange(GameTime.Start).Add(ItemOperations.PickUp(new EntityId(109), MainScenarioContent.Protagonist)).Build();
            Assert.That(world.Commit(change).IsCommitted, Is.True);

            Assert.That(InitialWorldBuilder.Validate(world, definition), Is.Not.Empty, "A changed world is no longer the initial state.");
        }

        [Test]
        public void InitialEvents_MustBeLaterThanTheStart_AndDefinedOnce()
        {
            Assert.Throws<ArgumentException>(() => LoopWithEvents(new ScheduledEventDefinition("Test.AtStart", GameTime.Start)),
                "07:00:00.000 is the lifecycle's, not the schedule's (ADR-581).");
            Assert.Throws<ArgumentException>(() => LoopWithEvents(
                new ScheduledEventDefinition("Test.Same", GameTime.At(1, 8, 0)),
                new ScheduledEventDefinition("Test.Same", GameTime.At(1, 9, 0))));
            Assert.DoesNotThrow(() => LoopWithEvents(
                new ScheduledEventDefinition("Test.Same", GameTime.At(1, 8, 0)),
                new ScheduledEventDefinition("Test.Same", GameTime.At(1, 9, 0), occurrenceIdentity: "second")));
        }

        [Test]
        public void InvalidCandidateWorld_IsNeverActivated()
        {
            // A dynamic-range object id: the allocator has not handed it out, so the initial change set is refused.
            var abilities = new[] { new AbilityDefinition(new AbilityId("AB_009"), new EntityId(EntityIdRanges.DynamicMin + 5), "연필꽂이", "염력") };
            var definition = new SessionDefinition(
                MainScenarioContent.Version,
                new LoopDefinition("Loop.Test.Broken", MainScenarioContent.Protagonist, AbilitySelectionPolicy.ChooseOne, abilities, null));
            var session = new SessionRuntime(FixedSession, definition);

            Assert.Throws<InvalidOperationException>(() => session.StartFirstLoop());

            Assert.That(session.ActiveLoop, Is.Null);
            Assert.That(session.NextLoopSequence, Is.EqualTo(1), "A refused candidate uses up no loop sequence.");
        }

        [Test]
        public void TestFixtureLoop_WithoutAChoice_RunsAtOnce_AndTimeFlows()
        {
            var definition = new SessionDefinition(
                new ContentVersion("PastFuture.Test.Fixture", 1),
                new LoopDefinition("Loop.Test.Fixture", new EntityId(900_001), AbilitySelectionPolicy.NotOfferedTestOnly, null, null));
            var loop = new SessionRuntime(FixedSession, definition).StartFirstLoop();

            Assert.That(loop.Lifecycle, Is.EqualTo(LoopLifecycleState.Running));
            Assert.That(loop.World.Abilities.Status, Is.EqualTo(AbilitySelectionStatus.NotOffered));
            Assert.That(loop.Simulation.Clock.IsHeld, Is.False);

            loop.Simulation.Tick(1.0);

            Assert.That(loop.Simulation.Now, Is.EqualTo(GameTime.Start.Add(GameDuration.FromSeconds(20))), "20× default.");
            Assert.Throws<ArgumentException>(() => new LoopDefinition(
                "Loop.Test.Bad", new EntityId(900_001), AbilitySelectionPolicy.NotOfferedTestOnly, MainScenarioContent.CreateAbilities(), null));
        }

        [Test]
        public void LoopWithAChoice_HoldsTimeAt0700_ButStillProcessesCommandsThere()
        {
            var loop = new SessionRuntime(FixedSession, MainScenarioContent.CreateSessionDefinition()).StartFirstLoop();
            var simulation = loop.Simulation;

            Assert.That(simulation.Clock.IsHeld, Is.True);
            Assert.That(simulation.Clock.GetHoldReasons(), Is.EqualTo(new[] { "Loop.AbilitySelection" }));
            Assert.That(simulation.Clock.IsPaused, Is.False, "A hold is not a pause.");

            for (var i = 0; i < 10; i++)
            {
                Assert.That(simulation.Tick(5.0), Is.EqualTo(0));
            }

            Assert.That(simulation.Now, Is.EqualTo(GameTime.Start));
            Assert.That(simulation.Clock.PendingTimeBudget, Is.EqualTo(0), "No budget accrues while held.");

            // A Command still runs, at 07:00 (a pause would stop it).
            simulation.RegisterHandler(RegisterCommand.TypeName, new RegisterHandler());
            var submission = simulation.Submit(CommandSource.Player, loop.Protagonist, new RegisterCommand(500));
            Assert.That(submission.Status, Is.EqualTo(CommandSubmissionStatus.Queued));

            simulation.Tick(5.0);

            Assert.That(simulation.TryGetReceipt(submission.Id, out var receipt) && receipt.IsCompleted, Is.True);
            Assert.That(receipt.ProcessedTime, Is.EqualTo(GameTime.Start));
            Assert.That(loop.World.Entities.Contains(new EntityId(500)), Is.True);
            Assert.That(simulation.Now, Is.EqualTo(GameTime.Start));

            using (simulation.Pause("Test.Menu"))
            {
                var paused = simulation.Submit(CommandSource.Player, loop.Protagonist, new RegisterCommand(501));
                simulation.Tick(5.0);
                Assert.That(simulation.IsPending(paused.Id), Is.True, "A pause stops processing; a hold does not.");
            }
        }

        private sealed class RegisterCommand : ICommandPayload, IEquatable<RegisterCommand>
        {
            public const string TypeName = "Test.Register";

            public RegisterCommand(long entity) => Entity = entity;

            public string CommandType => TypeName;

            public long Entity { get; }

            public bool Equals(RegisterCommand other) => other != null && other.Entity == Entity;

            public override bool Equals(object obj) => Equals(obj as RegisterCommand);

            public override int GetHashCode() => Entity.GetHashCode();
        }

        private sealed class RegisterHandler : ICommandHandler
        {
            public CommandHandlerResult Handle(CommandContext context)
            {
                var command = (RegisterCommand)context.Command.Payload;
                var change = context.BeginChange().Add(EntityOperations.Register(new EntityId(command.Entity), EntityKind.Item)).Build();
                return CommandHandlerResult.FromCommit(context.Commit(change));
            }
        }

        private static SessionDefinition DefinitionWithEvents() =>
            new SessionDefinition(MainScenarioContent.Version, LoopWithEvents(
                new ScheduledEventDefinition("Test.Second", GameTime.Start.Add(GameDuration.FromSeconds(2)), priority: 3),
                new ScheduledEventDefinition("Test.First", GameTime.Start.Add(new GameDuration(1)))));

        private static LoopDefinition LoopWithEvents(params ScheduledEventDefinition[] events) =>
            new LoopDefinition("Loop.Test.Events", MainScenarioContent.Protagonist, AbilitySelectionPolicy.ChooseOne, MainScenarioContent.CreateAbilities(), events);

        /// <summary>Everything the initial world defines, in a comparable form. Session id is deliberately left out.</summary>
        private static string Describe(RuntimeWorldState world, SessionDefinition definition)
        {
            var lines = new System.Collections.Generic.List<string>
            {
                $"loop {world.Loop} content {world.Content} r{world.Revision} txn {world.LastTransactionId} t {world.LastCommitTime} next id {world.Ids.NextValue}",
                $"entities {world.Entities.Count}",
            };
            var ids = new System.Collections.Generic.List<EntityId> { definition.Loop.Protagonist };
            ids.AddRange(definition.Loop.Abilities.Select(a => a.SelectionItem));
            foreach (var id in ids)
            {
                world.Entities.TryGetKind(id, out var kind);
                var placed = world.Items.TryGetPlacement(id, out var placement) ? $"{placement.Kind} {placement.Holder}" : "-";
                lines.Add($"{id} {kind} {placed}");
            }

            lines.Add($"selection {world.Abilities.Status} by {world.Abilities.Selector}: {string.Join(",", world.Abilities.Options)}");
            lines.AddRange(world.Schedule.GetAll().OrderBy(e => e.Id.Value).Select(e =>
                $"{e.Id} {e.EventType}/{e.OccurrenceIdentity} @{e.ScheduledTime} p{e.Priority} v{e.ScheduleVersion} {e.Status}"));
            lines.Add($"schedule next id {world.Schedule.NextIdValue} entry {world.Schedule.NextEntrySequence} queue {world.Schedule.QueueLength}");
            return string.Join("\n", lines);
        }
    }
}
