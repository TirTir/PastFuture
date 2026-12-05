using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Commands;
using PastFuture.Application.Entities;
using PastFuture.Application.Items;
using PastFuture.Application.Physics;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
using PastFuture.Tests.EditMode.Items;

namespace PastFuture.Tests.EditMode.Simulation
{
    // Command queue, receipts, phases and world event delivery (ADR-579; faults collected per Tick, ADR-580). Handover ID 없음
    // (EVT_T001~026 and SIM_T001~025 exist only as ranges).
    [Category("Simulation")]
    public sealed class CommandPipelineTests
    {
        private static readonly EntityId Actor = new EntityId(10);
        private static readonly EntityId OtherActor = new EntityId(11);
        private static readonly EntityId Cup = new EntityId(20); // items from ItemPlacementTests.CreateWorld
        private static readonly EntityId Box = new EntityId(21);

        private RuntimeWorldState _world;
        private SimulationCoordinator _simulation;
        private EntityPresentationRegistry _registry;
        private List<string> _log;

        [SetUp]
        public void SetUp()
        {
            _world = ItemPlacementTests.CreateWorld();
            _simulation = new SimulationCoordinator(_world, new GameClock());
            _registry = new EntityPresentationRegistry();
            _log = new List<string>();
            _simulation.RegisterHandler(TestCommand.TypeName, new TestHandler(_log));
        }

        [Test]
        public void Command_RunsAtTheNextBoundary_AndLeavesAReceiptLinkedToItsTransaction()
        {
            var events = new List<WorldEvent>();
            _simulation.SubscribeWorldEvents(events.Add);
            var cause = CauseRef.FromWorldEvent(_world.LastEventSequence);

            var submission = _simulation.Submit(CommandSource.Debug, Actor, new TestCommand("a", register: 50), new[] { cause });

            Assert.That(submission.Status, Is.EqualTo(CommandSubmissionStatus.Queued));
            Assert.That(_simulation.PendingCommandCount, Is.EqualTo(1));
            Assert.That(_world.Entities.TryGetKind(new EntityId(50), out _), Is.False, "Accepted into the queue is not done.");
            Assert.That(_simulation.TryGetReceipt(submission.Id, out _), Is.False);

            Assert.That(_simulation.Tick(0), Is.EqualTo(0), "A frame pass is not a heartbeat.");

            Assert.That(_simulation.TryGetReceipt(submission.Id, out var receipt), Is.True);
            Assert.That(receipt.Status, Is.EqualTo(CommandResultStatus.Completed), receipt.ToString());
            Assert.That(receipt.Phase, Is.EqualTo(SimulationPhase.Commands));
            Assert.That(receipt.ExecutionSequence, Is.EqualTo(1));
            Assert.That(receipt.ProcessedTime, Is.EqualTo(GameTime.Start));
            Assert.That(receipt.TransactionId, Is.EqualTo(_world.LastTransactionId));
            Assert.That(receipt.CommitStatus, Is.EqualTo(WorldCommitStatus.Committed));
            Assert.That(receipt.Command.Causes, Is.EqualTo(new[] { cause }));
            Assert.That(_world.Entities.TryGetKind(new EntityId(50), out _), Is.True);
            Assert.That(_simulation.PendingCommandCount, Is.EqualTo(0));

            Assert.That(events.Select(e => (e.Type, e.Subject, e.Command)),
                Is.EqualTo(new[] { (WorldEventType.EntityRegistered, new EntityId(50), submission.Id) }),
                "The fact is delivered after the boundary and names its Command.");
            Assert.That(_simulation.UndeliveredEventCount, Is.EqualTo(0));
        }

        [Test]
        public void SameId_SameRequest_RunsOnce_OtherRequestConflicts()
        {
            var id = _simulation.IssueCommandId();
            var payload = new TestCommand("a", register: 50);

            Assert.That(_simulation.Submit(id, CommandSource.Debug, Actor, payload).Status, Is.EqualTo(CommandSubmissionStatus.Queued));
            Assert.That(_simulation.Submit(id, CommandSource.Debug, Actor, new TestCommand("a", register: 50)).Status,
                Is.EqualTo(CommandSubmissionStatus.AlreadyQueued));
            Assert.That(_simulation.Submit(id, CommandSource.Debug, Actor, new TestCommand("b")).Status,
                Is.EqualTo(CommandSubmissionStatus.IdConflict));
            Assert.That(_simulation.Submit(id, CommandSource.Debug, OtherActor, payload).Status,
                Is.EqualTo(CommandSubmissionStatus.IdConflict), "Another actor is another request.");

            _simulation.Tick(0);
            var revision = _world.Revision;

            Assert.That(_simulation.Submit(id, CommandSource.Debug, Actor, payload).Status, Is.EqualTo(CommandSubmissionStatus.AlreadyProcessed));
            Assert.That(_simulation.Submit(id, CommandSource.Debug, Actor, new TestCommand("b")).Status, Is.EqualTo(CommandSubmissionStatus.IdConflict));
            _simulation.Tick(0);

            Assert.That(_log, Is.EqualTo(new[] { "a" }), "The duplicate must not run again.");
            Assert.That(_world.Revision, Is.EqualTo(revision));
            Assert.That(_simulation.ReceiptCount, Is.EqualTo(1));
        }

        [Test]
        public void MalformedOrUnknownSubmissions_AreRefused_AndQueueNothing()
        {
            var issued = _simulation.IssueCommandId();

            Assert.That(_simulation.Submit(issued, CommandSource.Debug, Actor, null).Rejection, Is.EqualTo(CommandRejection.Malformed));
            Assert.That(_simulation.Submit(issued, (CommandSource)99, Actor, new TestCommand("a")).Rejection, Is.EqualTo(CommandRejection.Malformed));
            Assert.That(_simulation.Submit(new CommandId(issued.Value + 1), CommandSource.Debug, Actor, new TestCommand("a")).Rejection,
                Is.EqualTo(CommandRejection.InvalidCommandId), "Only issued IDs are valid.");
            Assert.That(_simulation.Submit(CommandId.None, CommandSource.Debug, Actor, new TestCommand("a")).Rejection,
                Is.EqualTo(CommandRejection.InvalidCommandId));
            Assert.That(_simulation.Submit(issued, CommandSource.Debug, Actor, new UnhandledCommand()).Rejection,
                Is.EqualTo(CommandRejection.UnknownCommandType));
            Assert.That(_simulation.PendingCommandCount, Is.EqualTo(0));
            Assert.That(_simulation.ReceiptCount, Is.EqualTo(0));

            Assert.Throws<InvalidOperationException>(() => _simulation.RegisterHandler(TestCommand.TypeName, new TestHandler(_log)));
        }

        [Test]
        public void PlayerAndNpcCommands_NeedAnActorOfTheWorld_OtherSourcesMayNameNone()
        {
            // ADR-581. Actor and OtherActor are registered actors of the fixture world; Cup is an item; 12 is unknown.
            var unknown = new EntityId(12);

            Assert.That(_simulation.Submit(CommandSource.Player, unknown, new TestCommand("a")).Rejection, Is.EqualTo(CommandRejection.UnknownActor));
            Assert.That(_simulation.Submit(CommandSource.Npc, EntityId.None, new TestCommand("b")).Rejection, Is.EqualTo(CommandRejection.UnknownActor));
            Assert.That(_simulation.Submit(CommandSource.Player, Cup, new TestCommand("c")).Rejection, Is.EqualTo(CommandRejection.UnknownActor),
                "An item is not an actor.");
            Assert.That(_simulation.Submit(CommandSource.Debug, unknown, new TestCommand("d")).Rejection, Is.EqualTo(CommandRejection.UnknownActor),
                "A named actor must exist whatever the source.");
            Assert.That(_simulation.PendingCommandCount, Is.EqualTo(0));

            Assert.That(_simulation.Submit(CommandSource.System, EntityId.None, new TestCommand("system")).Status, Is.EqualTo(CommandSubmissionStatus.Queued));
            Assert.That(_simulation.Submit(CommandSource.Player, Actor, new TestCommand("player")).Status, Is.EqualTo(CommandSubmissionStatus.Queued));
            Assert.That(_simulation.Submit(CommandSource.Npc, OtherActor, new TestCommand("npc")).Status, Is.EqualTo(CommandSubmissionStatus.Queued));

            _simulation.Tick(0);

            Assert.That(_log, Is.EqualTo(new[] { "system", "player", "npc" }));
        }

        [Test]
        public void Boundary_RunsPhysicsCommandsInPhase1_ThenOthersInAcceptanceOrder()
        {
            _simulation.RegisterHandler(TestObservation.TypeName, new TestHandler(_log));
            var first = _simulation.Submit(CommandSource.Player, Actor, new TestCommand("player-1"));
            var second = _simulation.Submit(CommandSource.Npc, OtherActor, new TestCommand("npc-2"));
            var physics = _simulation.Submit(CommandSource.PhysicsAdapter, EntityId.None, new TestObservation("physics-3"));

            _simulation.Tick(0);

            Assert.That(_log, Is.EqualTo(new[] { "physics-3", "player-1", "npc-2" }));
            Assert.That(Receipt(physics).Phase, Is.EqualTo(SimulationPhase.ActionsAndObservations));
            Assert.That(Receipt(physics).ExecutionSequence, Is.EqualTo(1));
            Assert.That(Receipt(first).ExecutionSequence, Is.EqualTo(2));
            Assert.That(Receipt(second).ExecutionSequence, Is.EqualTo(3));
            Assert.That(Receipt(first).Command.SequenceNumber, Is.LessThan(Receipt(second).Command.SequenceNumber));
        }

        [Test]
        public void WorkCreatedDuringABoundary_WaitsForTheNextBoundary()
        {
            // A handler submits a follow-up, and a subscriber submits a reaction: neither runs in the same boundary.
            _simulation.RegisterHandler(FollowUpCommand.TypeName, new FollowUpHandler(_simulation, _log));
            _simulation.SubscribeWorldEvents(e =>
            {
                if (e.Type == WorldEventType.EntityRegistered)
                {
                    _simulation.Submit(CommandSource.System, EntityId.None, new TestCommand("reaction"));
                }
            });
            _simulation.Submit(CommandSource.Debug, Actor, new FollowUpCommand());

            _simulation.Tick(0);
            Assert.That(_log, Is.EqualTo(new[] { "follow-up" }));
            Assert.That(_simulation.PendingCommandCount, Is.EqualTo(2));

            _simulation.Tick(0); // a frame pass does not run work the simulation created (ADR-580)
            Assert.That(_log, Is.EqualTo(new[] { "follow-up" }));
            Assert.That(_simulation.BoundaryCount, Is.EqualTo(1));

            _simulation.Tick(0.05); // 20× → one heartbeat, which runs both
            Assert.That(_log, Is.EqualTo(new[] { "follow-up", "child", "reaction" }));
            Assert.That(_simulation.PendingCommandCount, Is.EqualTo(0));
            Assert.That(_simulation.BoundaryCount, Is.EqualTo(2), "Frame pass, heartbeat.");
        }

        [Test]
        public void CommandSubmittedAtAHeartbeat_RunsAtTheNextHeartbeatTime()
        {
            CommandSubmission reaction = default;
            var submitted = false;
            _simulation.SubscribeWorldEvents(e =>
            {
                if (!submitted)
                {
                    submitted = true;
                    reaction = _simulation.Submit(CommandSource.System, EntityId.None, new TestCommand("reaction"));
                }
            });
            var trigger = _simulation.Submit(CommandSource.Debug, Actor, new TestCommand("trigger", register: 50));

            _simulation.Tick(0.05); // frame pass at 07:00:00 commits; heartbeat to 07:00:01 runs the reaction
            Assert.That(Receipt(trigger).ProcessedTime, Is.EqualTo(GameTime.Start));
            Assert.That(Receipt(reaction).ProcessedTime, Is.EqualTo(new GameTime(1000)));
            Assert.That(Receipt(reaction).Command.RequestedTime, Is.EqualTo(GameTime.Start));
        }

        [Test]
        public void PausedClock_KeepsCommandsQueued_UntilReleased()
        {
            var pause = _simulation.Pause("Test menu");
            var submission = _simulation.Submit(CommandSource.Player, Actor, new TestCommand("a"));

            _simulation.Tick(1.0);
            Assert.That(_simulation.IsPending(submission.Id), Is.True);
            Assert.That(_log, Is.Empty);

            pause.Dispose();
            _simulation.Tick(0);
            Assert.That(Receipt(submission).IsCompleted, Is.True);
        }

        [Test]
        public void HandlerFault_IsRecorded_ChangesNothing_AndTheRestStillRun()
        {
            var faulty = _simulation.Submit(CommandSource.Debug, Actor, new TestCommand("boom", register: 50, throwAfterCommitPlan: true));
            var after = _simulation.Submit(CommandSource.Debug, Actor, new TestCommand("after", register: 51));
            var revision = _world.Revision;

            var error = Assert.Throws<AggregateException>(() => _simulation.Tick(0), "Faults are thrown when the Tick ends.");

            Assert.That(error.InnerExceptions.Single(), Is.InstanceOf<InvalidOperationException>());
            Assert.That(Receipt(faulty).Status, Is.EqualTo(CommandResultStatus.Faulted));
            Assert.That(_world.Entities.TryGetKind(new EntityId(50), out _), Is.False);
            Assert.That(Receipt(after).IsCompleted, Is.True, "The rest of the boundary still runs.");
            Assert.That(_world.Revision, Is.EqualTo(revision + 1), "Only the healthy Command changed the world.");
            Assert.DoesNotThrow(() => _simulation.Tick(0), "Faults are reported once.");
        }

        [Test]
        public void DirectCommits_AreRefused_InsideHandlersAndSubscribers()
        {
            _simulation.RegisterHandler(DirectCommitCommand.TypeName, new DirectCommitHandler(_simulation));
            var direct = _simulation.Submit(CommandSource.Debug, Actor, new DirectCommitCommand());

            var handlerError = Assert.Throws<AggregateException>(() => _simulation.Tick(0), "A handler commits through its context.");
            Assert.That(handlerError.InnerExceptions.Single(), Is.InstanceOf<InvalidOperationException>());
            Assert.That(Receipt(direct).Status, Is.EqualTo(CommandResultStatus.Faulted));

            _simulation.SubscribeWorldEvents(e =>
                _simulation.Commit(_simulation.BeginChange().Add(EntityOperations.Register(new EntityId(60), EntityKind.Actor)).Build()));
            _simulation.Submit(CommandSource.Debug, Actor, new TestCommand("a", register: 50));
            var revision = _world.Revision;

            var error = Assert.Throws<AggregateException>(() => _simulation.Tick(0));
            Assert.That(error.InnerExceptions.Single(), Is.InstanceOf<InvalidOperationException>());
            Assert.That(_world.Revision, Is.EqualTo(revision + 1), "Only the Command's own change was committed.");
            Assert.That(_world.Entities.TryGetKind(new EntityId(60), out _), Is.False);
        }

        [Test]
        public void ItemPickUp_IsRevalidatedAtProcessing()
        {
            var items = new ItemInteractionService(_simulation, _registry);
            _registry.TryBind(Cup, new FakePresentation(Cup), out var cup);
            _registry.TryBind(Box, new FakePresentation(Box), out var box);

            // Two actors ask for the same cup in one boundary: the first in acceptance order gets it.
            var first = items.PickUp(new PickUpItemRequest(Actor, cup, 1f));
            var second = items.PickUp(new PickUpItemRequest(OtherActor, cup, 1f));
            // The box view is replaced (scene reload) after the request was accepted.
            var stale = items.PickUp(new PickUpItemRequest(OtherActor, box, 1f));
            _registry.Unbind(box);
            _registry.TryBind(Box, new FakePresentation(Box), out _);
            Assert.That(new[] { first, second, stale }.All(r => r.IsPending), Is.True);

            _simulation.Tick(0);

            Assert.That(items.Refresh(first).Status, Is.EqualTo(ItemInteractionStatus.Completed));
            Assert.That(items.Refresh(second).Status, Is.EqualTo(ItemInteractionStatus.RuleRejected));
            Assert.That(items.Refresh(second).Violation, Is.EqualTo(WorldRuleViolation.AlreadyHeld));
            Assert.That(items.Refresh(stale).Status, Is.EqualTo(ItemInteractionStatus.StaleBinding));
            Assert.That(items.GetHeldItems(Actor), Is.EqualTo(new[] { Cup }));
            Assert.That(items.GetHeldItems(OtherActor), Is.Empty);
        }

        [Test]
        public void RestObservation_IsRevalidatedAtProcessing()
        {
            var items = new ItemInteractionService(_simulation, _registry);
            var physics = new PhysicsObservationProcessor(_simulation, _registry);
            _registry.TryBind(Box, new FakePresentation(Box), out var box);
            var here = new WorldPosition(1f, 0.15f, 2f);

            // Same boundary: the physics report (phase 1) runs before the player's pick-up (phase 2).
            Assert.That(physics.Submit(Rest(box, here, 1)), Is.EqualTo(PhysicsObservationStatus.Accepted));
            var firstRest = physics.LastRestCommand;
            var pickUp = items.PickUp(new PickUpItemRequest(Actor, box, 1f));
            Assert.That(_simulation.TryGetReceipt(firstRest, out _), Is.False, "Accepted, not yet applied.");
            _simulation.Tick(0);
            Assert.That(Receipt(firstRest).Phase, Is.EqualTo(SimulationPhase.ActionsAndObservations));
            Assert.That(Receipt(firstRest).IsCompleted, Is.True);
            Assert.That(items.Refresh(pickUp).IsCompleted, Is.True);
            Assert.That(_world.Items.TryGetRestingPosition(Box, out _), Is.False, "Picking up clears the resting position.");

            // A rest for a held item is refused before queueing.
            Assert.That(physics.Submit(Rest(box, here, 2)), Is.EqualTo(PhysicsObservationStatus.RuleRejected));
            Assert.That(physics.LastRestCommand, Is.EqualTo(firstRest));

            // Queued while the box lay there, but the box was taken (a system change) before the boundary.
            items.Drop(new DropItemRequest(Actor, Box));
            _simulation.Tick(0);
            physics.Submit(Rest(box, here, 3));
            var lateRest = physics.LastRestCommand;
            _simulation.Commit(_simulation.BeginChange().Add(ItemOperations.PickUp(Box, OtherActor)).Build());
            var revision = _world.Revision;
            _simulation.Tick(0);
            Assert.That(Receipt(lateRest).Rejection, Is.EqualTo(CommandRejection.RuleViolation));
            Assert.That(Receipt(lateRest).Violation, Is.EqualTo(WorldRuleViolation.NotInWorld));
            Assert.That(_world.Revision, Is.EqualTo(revision), "A rejected Command does not raise the revision.");

            // Queued, then the view was replaced before the boundary.
            _simulation.Commit(_simulation.BeginChange().Add(ItemOperations.Drop(Box, OtherActor)).Build());
            physics.Submit(Rest(box, here, 4));
            var staleRest = physics.LastRestCommand;
            _registry.Unbind(box);
            _simulation.Tick(0);
            Assert.That(Receipt(staleRest).Rejection, Is.EqualTo(CommandRejection.StaleBinding));
            Assert.That(_world.Items.TryGetRestingPosition(Box, out _), Is.False);
        }

        [Test]
        public void TickFromInsideAHandler_IsRefused()
        {
            _simulation.RegisterHandler(ReentrantCommand.TypeName, new ReentrantHandler(_simulation));
            var reentrant = _simulation.Submit(CommandSource.Debug, Actor, new ReentrantCommand());

            var error = Assert.Throws<AggregateException>(() => _simulation.Tick(0));
            Assert.That(error.InnerExceptions.Single(), Is.InstanceOf<InvalidOperationException>());
            Assert.That(Receipt(reentrant).Status, Is.EqualTo(CommandResultStatus.Faulted));
        }

        private static PhysicsObservation Rest(EntityBinding source, WorldPosition position, long step) =>
            new PhysicsObservation(PhysicsObservationType.CameToRest, source, default, 0, step, position, 0f);

        private CommandReceipt Receipt(CommandSubmission submission) => Receipt(submission.Id);

        private CommandReceipt Receipt(CommandId id)
        {
            Assert.That(_simulation.TryGetReceipt(id, out var receipt), Is.True, $"No receipt for {id}.");
            return receipt;
        }

        private sealed class FakePresentation : IEntityPresentation
        {
            public FakePresentation(EntityId id) => EntityId = id;

            public EntityId EntityId { get; }

            public string DebugName => EntityId.ToString();
        }

        /// <summary>Logs its tag; optionally registers an actor entity, optionally throws after planning that commit.</summary>
        private sealed class TestCommand : ICommandPayload, IEquatable<TestCommand>
        {
            public const string TypeName = "Test.Command";

            public TestCommand(string tag, long register = 0, bool throwAfterCommitPlan = false)
            {
                Tag = tag;
                Register = register;
                ThrowAfterCommitPlan = throwAfterCommitPlan;
            }

            public string CommandType => TypeName;

            public string Tag { get; }

            public long Register { get; }

            public bool ThrowAfterCommitPlan { get; }

            public bool Equals(TestCommand other) =>
                other != null && Tag == other.Tag && Register == other.Register && ThrowAfterCommitPlan == other.ThrowAfterCommitPlan;

            public override bool Equals(object obj) => Equals(obj as TestCommand);

            public override int GetHashCode() => Tag.GetHashCode() ^ Register.GetHashCode();
        }

        private sealed class TestObservation : ICommandPayload
        {
            public const string TypeName = "Test.Observation";

            public TestObservation(string tag) => Tag = tag;

            public string CommandType => TypeName;

            public string Tag { get; }
        }

        private sealed class UnhandledCommand : ICommandPayload
        {
            public string CommandType => "Test.Unhandled";
        }

        private sealed class TestHandler : ICommandHandler
        {
            private readonly List<string> _log;

            public TestHandler(List<string> log) => _log = log;

            public CommandHandlerResult Handle(CommandContext context)
            {
                if (context.Command.Payload is TestObservation observation)
                {
                    _log.Add(observation.Tag);
                    return CommandHandlerResult.Completed();
                }

                var command = (TestCommand)context.Command.Payload;
                _log.Add(command.Tag);
                if (command.Register == 0)
                {
                    return CommandHandlerResult.Completed();
                }

                var change = context.BeginChange().Add(EntityOperations.Register(new EntityId(command.Register), EntityKind.Actor)).Build();
                if (command.ThrowAfterCommitPlan)
                {
                    throw new InvalidOperationException("Handler failure for the test.");
                }

                return CommandHandlerResult.FromCommit(context.Commit(change));
            }
        }

        private sealed class FollowUpCommand : ICommandPayload
        {
            public const string TypeName = "Test.FollowUp";

            public string CommandType => TypeName;
        }

        private sealed class FollowUpHandler : ICommandHandler
        {
            private readonly SimulationCoordinator _simulation;
            private readonly List<string> _log;

            public FollowUpHandler(SimulationCoordinator simulation, List<string> log)
            {
                _simulation = simulation;
                _log = log;
            }

            public CommandHandlerResult Handle(CommandContext context)
            {
                _log.Add("follow-up");
                _simulation.Submit(CommandSource.System, EntityId.None, new TestCommand("child"), new[] { CauseRef.FromCommand(context.Command.Id) });
                var change = context.BeginChange().Add(EntityOperations.Register(new EntityId(70), EntityKind.Actor)).Build();
                return CommandHandlerResult.FromCommit(context.Commit(change));
            }
        }

        private sealed class DirectCommitCommand : ICommandPayload
        {
            public const string TypeName = "Test.DirectCommit";

            public string CommandType => TypeName;
        }

        private sealed class DirectCommitHandler : ICommandHandler
        {
            private readonly SimulationCoordinator _simulation;

            public DirectCommitHandler(SimulationCoordinator simulation) => _simulation = simulation;

            public CommandHandlerResult Handle(CommandContext context) =>
                CommandHandlerResult.FromCommit(_simulation.Commit(_simulation.BeginChange().Add(EntityOperations.Register(new EntityId(61), EntityKind.Actor)).Build()));
        }

        private sealed class ReentrantCommand : ICommandPayload
        {
            public const string TypeName = "Test.Reentrant";

            public string CommandType => TypeName;
        }

        private sealed class ReentrantHandler : ICommandHandler
        {
            private readonly SimulationCoordinator _simulation;

            public ReentrantHandler(SimulationCoordinator simulation) => _simulation = simulation;

            public CommandHandlerResult Handle(CommandContext context)
            {
                _simulation.Tick(1.0);
                return CommandHandlerResult.Completed();
            }
        }
    }
}
