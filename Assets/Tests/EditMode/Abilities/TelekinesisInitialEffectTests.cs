using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Abilities;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Application.Entities;
using PastFuture.Application.Loops;
using PastFuture.Application.Physics;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Physics;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Tests.EditMode.Abilities
{
    // AB_009's initial effect and the one-time physical effects that carry it (ADR-584). Handover ID 없음.
    [Category("Abilities")]
    public sealed class TelekinesisInitialEffectTests
    {
        private static readonly EntityId PencilHolder = new EntityId(109);
        private static readonly EntityId Clock = new EntityId(101);

        private LoopRuntime _loop;
        private EntityPresentationRegistry _registry;
        private PhysicalEffectService _effects;
        private List<WorldEvent> _events;

        private RuntimeWorldState World => _loop.World;

        [SetUp]
        public void SetUp()
        {
            _loop = new SessionRuntime(new SessionId(new Guid("77777777-0000-0000-0000-000000000001")), MainScenarioContent.CreateSessionDefinition())
                .StartFirstLoop();
            _registry = new EntityPresentationRegistry();
            _effects = new PhysicalEffectService(_loop.Simulation, _registry);
            _events = new List<WorldEvent>();
            _loop.Simulation.SubscribeWorldEvents(_events.Add);
        }

        [TearDown]
        public void TearDown() => _loop.Dispose();

        [Test]
        public void ChoosingThePencilHolder_RequestsOneLiftOfIt_WithTheCompletion()
        {
            var choice = _loop.Abilities.Select(_loop.Protagonist, PencilHolder);
            _loop.Simulation.Tick(0);
            var revision = World.Revision;
            _loop.Simulation.Tick(0);

            Assert.That(World.Revision, Is.EqualTo(revision + 1), "The request and the completion are one transaction.");
            Assert.That(World.Abilities.InitialEffectOutcome, Is.EqualTo(InitialAbilityEffectOutcome.Applied));
            var request = World.PhysicalEffects.GetPending().Single();
            Assert.That((request.Id, request.Kind, request.Target, request.OccurrenceKey, request.RequestTime, request.Status),
                Is.EqualTo((1L, PhysicalEffectKind.TelekineticLift, PencilHolder, TelekinesisAbility.InitialEffectOccurrence, GameTime.Start, PhysicalEffectStatus.Requested)));
            Assert.That(_events.Skip(1).Select(e => (e.Type, e.Subject)),
                Is.EqualTo(new[] { (WorldEventType.PhysicalEffectRequested, PencilHolder), (WorldEventType.AbilityInitialEffectCompleted, PencilHolder) }));
            Assert.That(World.Activations.GetUseCount(_loop.Protagonist, TelekinesisAbility.Id), Is.EqualTo(0),
                "The initial effect is not a use of the ability (16-9).");
            Assert.That(World.Items.TryGetPlacement(PencilHolder, out var placement) && placement.Equals(ItemPlacement.InWorld), Is.True,
                "The Domain approved a lift; moving the object is the adapter's work.");
            Assert.That(choice.IsAccepted, Is.True);
        }

        [Test]
        public void OtherChoices_RequestNoPhysicalEffect()
        {
            _loop.Abilities.Select(_loop.Protagonist, new EntityId(105));
            _loop.Simulation.Tick(0);
            _loop.Simulation.Tick(0);

            Assert.That(World.Abilities.InitialEffectOutcome, Is.EqualTo(InitialAbilityEffectOutcome.Applied), "The room light flickers (ADR-618).");
            Assert.That(World.PhysicalEffects.Count, Is.EqualTo(0));
        }

        [Test]
        public void PhysicalEffect_IsCompletedOnce_ByTheCurrentViewOfItsTarget()
        {
            _loop.Abilities.Select(_loop.Protagonist, PencilHolder);
            _loop.Simulation.Tick(0);
            _loop.Simulation.Tick(0);
            var request = _effects.GetPending().Single();
            _registry.TryBind(PencilHolder, new FakePresentation(PencilHolder), out var old);
            _registry.Unbind(old);
            _registry.TryBind(PencilHolder, new FakePresentation(PencilHolder), out var current);
            _registry.TryBind(Clock, new FakePresentation(Clock), out var clock);

            var stale = _effects.Complete(request.Id, old, PhysicalEffectStatus.Applied);
            var wrongTarget = _effects.Complete(request.Id, clock, PhysicalEffectStatus.Applied);
            var unknown = _effects.Complete(99, current, PhysicalEffectStatus.Applied);
            _loop.Simulation.Tick(0);

            Assert.That(Receipt(stale).Rejection, Is.EqualTo(CommandRejection.StaleBinding));
            Assert.That(Receipt(wrongTarget).Rejection, Is.EqualTo(CommandRejection.StaleBinding));
            Assert.That(Receipt(unknown).Violation, Is.EqualTo(WorldRuleViolation.UnknownPhysicalEffect));
            Assert.That(_effects.GetPending().Count, Is.EqualTo(1));

            var applied = _effects.Complete(request.Id, current, PhysicalEffectStatus.Applied);
            var again = _effects.Complete(request.Id, current, PhysicalEffectStatus.TargetUnavailable);
            _loop.Simulation.Tick(0);

            Assert.That(Receipt(applied).IsCompleted, Is.True);
            Assert.That(Receipt(applied).Phase, Is.EqualTo(SimulationPhase.ActionsAndObservations), "An adapter report runs in phase 1.");
            Assert.That(Receipt(again).Violation, Is.EqualTo(WorldRuleViolation.PhysicalEffectNotPending), "Never completed twice.");
            Assert.That(_effects.TryGet(request.Id, out var done) && done.Status == PhysicalEffectStatus.Applied, Is.True);
            Assert.That(done.CompletedTime, Is.EqualTo(GameTime.Start));
            Assert.That(_effects.GetPending(), Is.Empty);
            Assert.That(_events.Last().Type, Is.EqualTo(WorldEventType.PhysicalEffectCompleted));
        }

        [Test]
        public void PhysicalEffectRequests_AreOncePerOccurrence_AndOnlyForItemsLyingInTheWorld()
        {
            Assert.That(Commit(PhysicalEffectOperations.Request(PhysicalEffectKind.TelekineticLift, Clock, "Test.Lift")), Is.EqualTo(WorldRuleViolation.None));
            Assert.That(Commit(PhysicalEffectOperations.Request(PhysicalEffectKind.TelekineticLift, PencilHolder, "Test.Lift")),
                Is.EqualTo(WorldRuleViolation.DuplicateOccurrence));
            Assert.That(Commit(PhysicalEffectOperations.Request(PhysicalEffectKind.TelekineticLift, new EntityId(999), "Test.Other")),
                Is.EqualTo(WorldRuleViolation.UnknownItem));
            Assert.That(Commit(ItemOperations.PickUp(PencilHolder, _loop.Protagonist)), Is.EqualTo(WorldRuleViolation.None));
            Assert.That(Commit(PhysicalEffectOperations.Request(PhysicalEffectKind.TelekineticLift, PencilHolder, "Test.Held")),
                Is.EqualTo(WorldRuleViolation.NotInWorld));

            Assert.That(World.PhysicalEffects.Count, Is.EqualTo(1));
            Assert.That(World.PhysicalEffects.NextRequestId, Is.EqualTo(2L), "Refused requests take no id.");
            Assert.That(World.PhysicalEffects.TryGetByOccurrence("Test.Held", out _), Is.False);
            Assert.Throws<ArgumentOutOfRangeException>(() => PhysicalEffectOperations.Complete(1, PhysicalEffectStatus.Requested));
            Assert.Throws<ArgumentException>(() => PhysicalEffectOperations.Request(PhysicalEffectKind.TelekineticLift, Clock, ""));
        }

        private WorldRuleViolation Commit(WorldOperation operation) =>
            _loop.Simulation.Commit(_loop.Simulation.BeginChange().Add(operation).Build()).Violation;

        private CommandReceipt Receipt(CommandSubmission submission)
        {
            Assert.That(_loop.Simulation.TryGetReceipt(submission.Id, out var receipt), Is.True, $"{submission} has no receipt.");
            return receipt;
        }

        private sealed class FakePresentation : IEntityPresentation
        {
            public FakePresentation(EntityId id) => EntityId = id;

            public EntityId EntityId { get; }

            public string DebugName => EntityId.ToString();
        }
    }
}
