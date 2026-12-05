using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Application.Entities;
using PastFuture.Application.Items;
using PastFuture.Application.Loops;
using PastFuture.Application.Physics;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Tests.EditMode.Loops
{
    // Death, restart and the transition to the next loop (ADR-585). LOOP_T011/T012/T018/T024/T027/T033/T034/T035/
    // T040/T043/T056 are Handover IDs; LOOP_T055 is covered in a reduced form (named so); the others have no Handover ID.
    [Category("Loops")]
    public sealed class LoopTransitionTests
    {
        private static readonly SessionId FixedSession = new SessionId(new Guid("55555555-0000-0000-0000-000000000001"));
        private static readonly EntityId Player = new EntityId(900001);
        private static readonly EntityId Npc = new EntityId(900002);
        private static readonly EntityId Box = new EntityId(900301);
        private static readonly GameTime AccidentTime = GameTime.Start + new GameDuration(10_500);

        [Test]
        public void LOOP_T011_ScheduledAccidentDeath_IsRecorded_TheWorldStops_ThenTheNextLoopStarts()
        {
            var session = new SessionRuntime(FixedSession, TestDefinition(Accident(Player)));
            var loop = session.StartFirstLoop();
            var events = new List<WorldEvent>();
            loop.Simulation.SubscribeWorldEvents(events.Add);

            loop.Simulation.Tick(1.0);

            var termination = loop.World.LoopState.Termination;
            Assert.That(termination, Is.Not.Null, "The accident did not end the loop.");
            Assert.That((termination.Reason, termination.EffectiveTime, termination.Cause.Kind), Is.EqualTo((LoopTerminationReason.PlayerDeath, AccidentTime, CauseKind.ScheduledEvent)));
            Assert.That(termination.Death.CauseKey, Is.EqualTo(TestFatalAccident.CauseKey));
            Assert.That(loop.World.Health.IsDead(Player), Is.True);
            Assert.That(loop.Lifecycle, Is.EqualTo(LoopLifecycleState.TerminationRequested));
            Assert.That(events.Select(e => (e.Type, e.Subject, e.Time)),
                Is.EqualTo(new[] { (WorldEventType.ActorDied, Player, AccidentTime), (WorldEventType.LoopTerminationRequested, Player, AccidentTime) }));

            // The world is final: time does not go past the death and nothing more is processed (16-15).
            var now = loop.Simulation.Now;
            var sequence = loop.Simulation.ExecutionSequence;
            Assert.That(now, Is.LessThanOrEqualTo(AccidentTime));
            Assert.That(loop.Simulation.Tick(1.0), Is.EqualTo(0));
            Assert.That((loop.Simulation.Now, loop.Simulation.ExecutionSequence), Is.EqualTo((now, sequence)));
            Assert.That(loop.Termination.Restart(Player).Rejection, Is.EqualTo(CommandRejection.LoopTerminated));
            Assert.That(session.IsLoopEnding, Is.True);

            var result = session.AdvanceToNextLoop();

            Assert.That(result.Succeeded, Is.True, result.ToString());
            var next = session.ActiveLoop;
            Assert.That(next, Is.SameAs(result.Activated));
            Assert.That((next.Id, next.World.Loop, next.Simulation.Now, next.Lifecycle), Is.EqualTo((new LoopId(2), new LoopId(2), GameTime.Start, LoopLifecycleState.Running)));
            Assert.That(next.World.Health.IsDead(Player), Is.False, "The protagonist starts alive again.");
            Assert.That(session.NextLoopSequence, Is.EqualTo(3));
            var record = session.Archive.Single();
            Assert.That((record.Loop, record.Reason, record.FinalTime, record.FinalRevision, record.StartTime),
                Is.EqualTo((new LoopId(1), LoopTerminationReason.PlayerDeath, AccidentTime, loop.World.Revision, GameTime.Start)));
            Assert.That((record.Death.Actor, record.Death.CauseKey, record.Death.Time), Is.EqualTo((Player, TestFatalAccident.CauseKey, AccidentTime)));
            Assert.That((loop.Lifecycle, loop.IsActive), Is.EqualTo((LoopLifecycleState.Archived, false)));
            Assert.That(session.LastTransition.Phase, Is.EqualTo(LoopTransitionPhase.Activated));
        }

        [Test]
        public void LOOP_T012_DeathFromAnotherCause_RecordsThatCause()
        {
            var session = new SessionRuntime(FixedSession, TestDefinition(Accident(Player)));
            var loop = session.StartFirstLoop();

            var kill = loop.Termination.DebugKill(Player);
            loop.Simulation.Tick(0);

            Assert.That(Receipt(loop, kill).IsCompleted, Is.True);
            session.AdvanceToNextLoop();
            var death = session.Archive.Single().Death;
            Assert.That((death.CauseKey, death.Cause, death.Time), Is.EqualTo((DebugDeathCommand.DefaultCauseKey, CauseRef.FromCommand(kill.Id), GameTime.Start)),
                "The actual cause is recorded, not the scheduled accident that never came.");
            Assert.That(loop.World.Schedule.TryGetByOccurrence(TestFatalAccident.EventType, ScheduledEventDefinition.InitialOccurrence, out var accident)
                        && accident.Status == ScheduledEventStatus.Scheduled, Is.True);
        }

        [Test]
        public void DebugDeath_IsOnlyForTheDebugSource_AndADeathIsConfirmedOnce()
        {
            var session = new SessionRuntime(FixedSession, TestDefinition());
            var loop = session.StartFirstLoop();

            var fromPlayer = loop.Simulation.Submit(CommandSource.Player, Player, new DebugDeathCommand(Npc));
            var npc = loop.Termination.DebugKill(Npc);
            var again = loop.Termination.DebugKill(Npc);
            var box = loop.Termination.DebugKill(new EntityId(123456));
            loop.Simulation.Tick(0);

            Assert.That(Receipt(loop, fromPlayer).Rejection, Is.EqualTo(CommandRejection.SourceNotAllowed));
            Assert.That(Receipt(loop, npc).IsCompleted, Is.True);
            Assert.That(Receipt(loop, again).Violation, Is.EqualTo(WorldRuleViolation.ActorAlreadyDead));
            Assert.That(Receipt(loop, box).Violation, Is.EqualTo(WorldRuleViolation.InvalidActor));
            Assert.That(loop.IsTerminationRequested, Is.False, "Another actor's death does not end the loop.");
        }

        [Test]
        public void RestartRequest_IsCheckedAgainstTheLatestState()
        {
            var session = new SessionRuntime(FixedSession, TestDefinition());
            var loop = session.StartFirstLoop();

            var byNpc = loop.Simulation.Submit(CommandSource.Npc, Npc, new RestartLoopCommand());
            var byPlayer = loop.Termination.Restart(Player);
            loop.Simulation.Tick(0);

            Assert.That(Receipt(loop, byNpc).Violation, Is.EqualTo(WorldRuleViolation.NotProtagonist));
            Assert.That(Receipt(loop, byPlayer).IsCompleted, Is.True);
            var termination = loop.World.LoopState.Termination;
            Assert.That((termination.Reason, termination.Cause), Is.EqualTo((LoopTerminationReason.VoluntaryRestart, CauseRef.FromCommand(byPlayer.Id))));
            Assert.That(termination.Death, Is.Null);
        }

        [Test]
        public void LOOP_T018_ConfirmedRestart_StartsANewLoop_WithAFreshWorldAndANewChoice()
        {
            var session = new SessionRuntime(FixedSession, MainScenarioContent.CreateSessionDefinition());
            var loop = session.StartFirstLoop();
            var protagonist = loop.Protagonist;
            loop.Abilities.Select(protagonist, new EntityId(101));
            loop.Simulation.Tick(0);
            loop.Simulation.Tick(0);
            loop.Simulation.Tick(30.0);
            Assume.That(loop.Lifecycle, Is.EqualTo(LoopLifecycleState.Running));
            var restartTime = loop.Simulation.Now;

            loop.Termination.Restart(protagonist);
            loop.Simulation.Tick(0);
            var result = session.AdvanceToNextLoop();

            Assert.That(result.Succeeded, Is.True, result.ToString());
            var next = session.ActiveLoop;
            Assert.That((next.Id, next.Lifecycle, next.Simulation.Now), Is.EqualTo((new LoopId(2), LoopLifecycleState.AwaitingAbilitySelection, GameTime.Start)),
                "A new loop chooses its ability again at Day 1 07:00 (Handover 1절).");
            Assert.That(next.World.Abilities.Selected, Is.EqualTo(AbilityId.None));
            Assert.That(next.Abilities.IsHoldingTime, Is.True);
            var record = session.Archive.Single();
            Assert.That((record.Reason, record.SelectedAbility, record.FinalTime),
                Is.EqualTo((LoopTerminationReason.VoluntaryRestart, new AbilityId("AB_001"), restartTime)));
            Assert.That(record.Death, Is.Null);
            Assert.That(next.Abilities.Select(protagonist, new EntityId(109)).IsAccepted, Is.True);
        }

        [Test]
        public void LOOP_T024_ItemsAndAbilityEffects_OfALoop_AreNotCarriedIntoTheNext()
        {
            var session = new SessionRuntime(FixedSession, MainScenarioContent.CreateSessionDefinition());
            var loop = session.StartFirstLoop();
            var protagonist = loop.Protagonist;
            loop.Abilities.Select(protagonist, new EntityId(109));
            loop.Simulation.Tick(0);
            loop.Simulation.Tick(0);
            Assert.That(Commit(loop, ItemOperations.PickUp(new EntityId(103), protagonist)), Is.EqualTo(WorldRuleViolation.None));
            Assume.That(loop.World.PhysicalEffects.Count, Is.EqualTo(1));

            loop.Termination.Restart(protagonist);
            loop.Simulation.Tick(0);
            session.AdvanceToNextLoop();

            var world = session.ActiveLoop.World;
            Assert.That(world.Items.GetHeldItems(protagonist), Is.Empty, "Held objects are actual possessions; they stay with the old loop.");
            Assert.That(world.Items.TryGetPlacement(new EntityId(103), out var placement) && placement.Equals(ItemPlacement.InWorld), Is.True);
            Assert.That((world.PhysicalEffects.Count, world.Activations.Active.Count, world.Abilities.Selected), Is.EqualTo((0, 0, AbilityId.None)));
            Assert.That(loop.World.Items.GetHeldItems(protagonist), Is.EqualTo(new[] { new EntityId(103) }), "The old world is kept as it ended.");
        }

        [Test]
        public void LOOP_T027_ActorKilledInALoop_IsAliveInTheNext_AndCannotActWhileDead()
        {
            var session = new SessionRuntime(FixedSession, TestDefinition());
            var loop = session.StartFirstLoop();
            loop.Termination.DebugKill(Npc);
            loop.Simulation.Tick(0);
            Assume.That(loop.World.Health.IsDead(Npc), Is.True);

            Assert.That(loop.Simulation.Submit(CommandSource.Npc, Npc, new RestartLoopCommand()).Rejection, Is.EqualTo(CommandRejection.ActorDead),
                "16-2 실제 사망 이후 정상 행동 불가");
            Assert.That(loop.Lifecycle, Is.EqualTo(LoopLifecycleState.Running));

            loop.Termination.DebugKill(Player);
            loop.Simulation.Tick(0);
            session.AdvanceToNextLoop();

            var world = session.ActiveLoop.World;
            Assert.That((world.Health.IsDead(Npc), world.Health.DeathCount), Is.EqualTo((false, 0)));
            Assert.That(world.Entities.TryGetKind(Npc, out var kind) && kind == EntityKind.Actor, Is.True);
        }

        [Test]
        public void DeathAndRestart_AtTheSameInstant_TheDeathTakesPrecedence()
        {
            var session = new SessionRuntime(FixedSession, TestDefinition());
            var loop = session.StartFirstLoop();
            var restart = loop.Termination.Restart(Player);
            var kill = loop.Termination.DebugKill(Player);
            loop.Simulation.Tick(0);

            Assert.That(Receipt(loop, restart).IsCompleted, Is.True);
            Assert.That(Receipt(loop, kill).IsCompleted, Is.True);
            var termination = loop.World.LoopState.Termination;
            Assert.That((termination.Reason, termination.Cause, termination.SupersededRestart),
                Is.EqualTo((LoopTerminationReason.PlayerDeath, CauseRef.FromCommand(kill.Id), (CauseRef?)CauseRef.FromCommand(restart.Id))));

            var other = new SessionRuntime(FixedSession, TestDefinition());
            var otherLoop = other.StartFirstLoop();
            var killFirst = otherLoop.Termination.DebugKill(Player);
            var restartAfter = otherLoop.Simulation.Submit(CommandSource.Player, Player, new RestartLoopCommand());
            otherLoop.Simulation.Tick(0);

            Assert.That(Receipt(otherLoop, killFirst).IsCompleted, Is.True);
            Assert.That(Receipt(otherLoop, restartAfter).Rejection, Is.EqualTo(CommandRejection.LoopTerminated));
            Assert.That(otherLoop.World.LoopState.Termination.Reason, Is.EqualTo(LoopTerminationReason.PlayerDeath));
        }

        [Test]
        public void LOOP_T033_RepeatedEndRequests_StartExactlyOneNewLoop()
        {
            var session = new SessionRuntime(FixedSession, TestDefinition());
            var loop = session.StartFirstLoop();
            var first = loop.Termination.Restart(Player);
            var second = loop.Termination.Restart(Player);
            loop.Simulation.Tick(0);
            var late = loop.Termination.DebugKill(Player);

            Assert.That(Receipt(loop, first).IsCompleted, Is.True);
            Assert.That(Receipt(loop, second).Rejection, Is.EqualTo(CommandRejection.LoopTerminated));
            Assert.That(late.IsAccepted && loop.Simulation.IsPending(late.Id), Is.True, "Queued, but the final world runs nothing more.");

            session.AdvanceToNextLoop();

            Assert.That(Receipt(loop, late).Rejection, Is.EqualTo(CommandRejection.LoopNotActive));
            Assert.That(session.ActiveLoop.Id, Is.EqualTo(new LoopId(2)));
            Assert.That(session.Archive.Count, Is.EqualTo(1));
            Assert.That(session.IsLoopEnding, Is.False);
            Assert.Throws<InvalidOperationException>(() => session.AdvanceToNextLoop());
            Assert.That((session.ActiveLoop.Id, session.Archive.Count, session.NextLoopSequence), Is.EqualTo((new LoopId(2), 1, 3)));
        }

        [Test]
        public void LOOP_T034_FailedNewWorld_KeepsEverything_AndTheSameTransitionIsRetried()
        {
            var factory = new TestWorldFactory();
            var session = new SessionRuntime(FixedSession, TestDefinition(), factory);
            var loop = session.StartFirstLoop();
            Assert.That(Commit(loop, KnowledgeOperationsLearn(Player, "Test.Fact.Kept")), Is.EqualTo(WorldRuleViolation.None));
            loop.Termination.Restart(Player);
            loop.Simulation.Tick(0);
            factory.Failures = 1;

            var failed = session.AdvanceToNextLoop();

            Assert.That(failed.Succeeded, Is.False);
            Assert.That(failed.Error.Message, Does.Contain("Test: no world"));
            Assert.That(session.ActiveLoop, Is.SameAs(loop));
            Assert.That((loop.Lifecycle, loop.IsActive), Is.EqualTo((LoopLifecycleState.TransitionFaulted, false)));
            Assert.That((session.Archive.Count, session.PersistentKnowledge.Count, session.NextLoopSequence), Is.EqualTo((0, 0, 2)),
                "Nothing of the session changes before a valid new world exists (16-15).");
            var pending = session.PendingTransition;
            Assert.That((pending.TransitionId, pending.TargetLoop, pending.Attempts, pending.IsFaulted, pending.Phase),
                Is.EqualTo((1L, new LoopId(2), 1, true, LoopTransitionPhase.Projected)));
            Assert.That(loop.World.Knowledge.Count, Is.EqualTo(1), "The old world is untouched.");

            var retried = session.AdvanceToNextLoop();

            Assert.That(retried.Succeeded, Is.True, retried.ToString());
            Assert.That((retried.Transition.TransitionId, retried.Transition.TargetLoop, retried.Transition.Attempts), Is.EqualTo((1L, new LoopId(2), 2)));
            Assert.That((session.Archive.Count, session.Archive[0].TransitionId, session.PersistentKnowledge.Count), Is.EqualTo((1, 1L, 1)));
            Assert.That(session.PendingTransition, Is.Null);
        }

        [Test]
        public void LOOP_T035_InvalidNewWorld_IsNeverActivated()
        {
            var factory = new TestWorldFactory();
            var session = new SessionRuntime(FixedSession, TestDefinition(), factory);
            var loop = session.StartFirstLoop();
            loop.Termination.DebugKill(Player);
            loop.Simulation.Tick(0);
            factory.Corrupt = world => world.Commit(world.BeginChange(GameTime.Start).Add(EntityOperations.Register(new EntityId(900999), EntityKind.Actor)).Build());

            var failed = session.AdvanceToNextLoop();

            Assert.That(failed.Succeeded, Is.False);
            Assert.That(failed.Error.Message, Does.Contain("invalid"));
            Assert.That((session.ActiveLoop, session.Archive.Count), Is.EqualTo((loop, 0)));
            Assert.That(session.PendingTransition.Phase, Is.EqualTo(LoopTransitionPhase.Prepared), "Built but not validated.");

            factory.Corrupt = null;
            Assert.That(session.AdvanceToNextLoop().Succeeded, Is.True);
            Assert.That(session.ActiveLoop.World.Entities.Contains(new EntityId(900999)), Is.False);
        }

        [Test]
        public void LOOP_T040_LOOP_T043_OldLoopServicesAndBindings_ChangeNothingInTheNewLoop()
        {
            var session = new SessionRuntime(FixedSession, TestDefinition());
            var loop = session.StartFirstLoop();
            var registry = new EntityPresentationRegistry();
            var oldItems = new ItemInteractionService(loop.Simulation, registry);
            var oldPhysics = new PhysicsObservationProcessor(loop.Simulation, registry);
            registry.TryBind(Box, new FakePresentation(Box), out var oldBinding);
            Assume.That(oldItems.RegisterWorldItem(Box), Is.True);
            loop.Termination.DebugKill(Player);
            loop.Simulation.Tick(0);

            session.AdvanceToNextLoop();
            var next = session.ActiveLoop;
            registry.UnbindAll();
            var newItems = new ItemInteractionService(next.Simulation, registry);
            registry.TryBind(Box, new FakePresentation(Box), out var newBinding);
            newItems.RegisterWorldItem(Box);
            var revision = next.World.Revision;

            // LOOP_T043: a Command through the old loop, or with a reference from before, changes nothing.
            var throughOld = oldItems.PickUp(new PickUpItemRequest(Player, newBinding, 1f));
            var oldReference = newItems.PickUp(new PickUpItemRequest(Player, oldBinding, 1f));
            var direct = loop.Simulation.Submit(CommandSource.Player, Player, new RestartLoopCommand());
            // LOOP_T040: callbacks of the old scene (its physics reporters) change nothing either.
            var oldCallback = oldPhysics.Submit(new PhysicsObservation(PhysicsObservationType.CameToRest, newBinding, default, 0, 10, new WorldPosition(1f, 0f, 1f), 0f));
            var staleCallback = oldPhysics.Submit(new PhysicsObservation(PhysicsObservationType.CameToRest, oldBinding, default, 0, 11, new WorldPosition(1f, 0f, 1f), 0f));
            next.Simulation.Tick(0);

            Assert.That(throughOld.IsCompleted || throughOld.IsPending, Is.False, throughOld.ToString());
            Assert.That(oldReference.Status, Is.EqualTo(ItemInteractionStatus.StaleBinding));
            Assert.That(direct.Rejection, Is.EqualTo(CommandRejection.LoopNotActive));
            Assert.That(oldCallback, Is.Not.EqualTo(PhysicsObservationStatus.Accepted));
            Assert.That(staleCallback, Is.EqualTo(PhysicsObservationStatus.StaleBinding));
            Assert.That(next.World.Revision, Is.EqualTo(revision));
            Assert.That(next.World.Items.GetRestingPositionOrNull(Box), Is.Null);
            Assert.That(next.World.Items.GetHeldItems(Player), Is.Empty);
            Assert.Throws<InvalidOperationException>(() => loop.Simulation.Commit(loop.Simulation.BeginChange().Build()));
            Assert.That(loop.Simulation.Tick(1.0), Is.EqualTo(0));
        }

        [Test]
        public void LOOP_T055_Reduced_LOOP_T056_HundredTransitions_LeaveNothingBehind_AndNeverRepeatAnId()
        {
            var session = new SessionRuntime(FixedSession, TestDefinition());
            var loops = new List<LoopRuntime> { session.StartFirstLoop() };
            for (var i = 0; i < 100; i++)
            {
                var loop = session.ActiveLoop;
                loop.Simulation.SubscribeWorldEvents(_ => { });
                if (i % 2 == 0)
                {
                    loop.Termination.Restart(Player);
                }
                else
                {
                    loop.Termination.DebugKill(Player);
                }

                loop.Simulation.Tick(0);
                Assert.That(session.AdvanceToNextLoop().Succeeded, Is.True);
                loops.Add(session.ActiveLoop);
            }

            Assert.That(session.ActiveLoop.Id, Is.EqualTo(new LoopId(101)));
            Assert.That(session.Archive.Select(r => r.Loop.Sequence), Is.EqualTo(Enumerable.Range(1, 100)));
            Assert.That(session.Archive.Select(r => r.TransitionId), Is.EqualTo(Enumerable.Range(1, 100).Select(n => (long)n)));
            Assert.That(loops.Select(l => l.Id).Distinct().Count(), Is.EqualTo(101));
            foreach (var old in loops.Take(100))
            {
                // Reduced LOOP_T055: registrations, subscriptions and holds of every replaced loop are released.
                Assert.That((old.IsActive, old.Simulation.RegistrationCount, old.Simulation.SubscriberCount, old.Simulation.Clock.HoldCount, old.Simulation.PendingCommandCount),
                    Is.EqualTo((false, 0, 0, 0, 0)), old.ToString());
                Assert.That(old.Lifecycle, Is.EqualTo(LoopLifecycleState.Archived));
            }

            Assert.That(session.ActiveLoop.Simulation.RegistrationCount, Is.GreaterThan(0));
        }

        [Test]
        public void InitialWorld_HasTheLoopState_LivingInitialActors_AndNothingLearned()
        {
            var definition = TestDefinition();
            var world = InitialWorldBuilder.Build(FixedSession, LoopId.First, definition);

            Assert.That((world.LoopState.Protagonist, world.LoopState.IsTerminationRequested), Is.EqualTo((Player, false)));
            Assert.That(world.Entities.TryGetKind(Npc, out var kind) && kind == EntityKind.Actor, Is.True);
            Assert.That((world.Health.DeathCount, world.Knowledge.Count), Is.EqualTo((0, 0)));
            Assert.That(world.Commit(world.BeginChange(GameTime.Start).Add(LoopOperations.Initialize(Player)).Build()).Violation,
                Is.EqualTo(WorldRuleViolation.LoopStateAlreadyInitialized));

            var killed = InitialWorldBuilder.Build(FixedSession, LoopId.First, definition);
            killed.Commit(killed.BeginChange(GameTime.Start).Add(Domain.Health.HealthOperations.ConfirmDeath(Npc, "Test.Death", CauseRef.FromCommand(new CommandId(1)))).Build());
            Assert.That(InitialWorldBuilder.Validate(killed, definition), Has.Some.Contains("deaths or knowledge"));
            Assert.Throws<ArgumentException>(() => new LoopDefinition("Loop.Test", Player, AbilitySelectionPolicy.NotOfferedTestOnly, null, null, new[] { Player }));
        }

        private static SessionDefinition TestDefinition(params ScheduledEventDefinition[] events) =>
            new SessionDefinition(
                new ContentVersion("PastFuture.Test.Loops", 1),
                new LoopDefinition("Loop.Test.Transitions", Player, AbilitySelectionPolicy.NotOfferedTestOnly, null, events, new[] { Npc }));

        private static ScheduledEventDefinition Accident(EntityId victim) =>
            new ScheduledEventDefinition(TestFatalAccident.EventType, AccidentTime, 0, new TestFatalAccidentPayload(victim));

        private static WorldOperation KnowledgeOperationsLearn(EntityId owner, string key) =>
            Domain.Knowledge.KnowledgeOperations.Learn(owner, new Domain.Knowledge.KnowledgeKey(key), Domain.Knowledge.KnowledgeChannel.Observation, Domain.Knowledge.KnowledgeClassification.LoopSpecific);

        private static WorldRuleViolation Commit(LoopRuntime loop, WorldOperation operation) =>
            loop.Simulation.Commit(loop.Simulation.BeginChange().Add(operation).Build()).Violation;

        private static CommandReceipt Receipt(LoopRuntime loop, CommandSubmission submission)
        {
            Assert.That(loop.Simulation.TryGetReceipt(submission.Id, out var receipt), Is.True, $"{submission} has no receipt.");
            return receipt;
        }

        private sealed class TestWorldFactory : ILoopWorldFactory
        {
            public int Failures { get; set; }

            public Action<RuntimeWorldState> Corrupt { get; set; }

            public RuntimeWorldState Build(SessionId session, LoopId loop, SessionDefinition definition)
            {
                if (Failures > 0)
                {
                    Failures--;
                    throw new InvalidOperationException("Test: no world");
                }

                var world = InitialWorldBuilder.Build(session, loop, definition);
                Corrupt?.Invoke(world);
                return world;
            }
        }

        private sealed class FakePresentation : IEntityPresentation
        {
            public FakePresentation(EntityId id) => EntityId = id;

            public EntityId EntityId { get; }

            public string DebugName => EntityId.ToString();
        }
    }
}
