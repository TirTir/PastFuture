using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Abilities;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Application.Loops;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Tests.EditMode.Abilities
{
    // The start-room choice and its initial effect (ADR-582). LOOP_T004~T007 are Handover IDs; the other tests have no
    // Handover ID. Since AB_009 has its real initial effect (ADR-584), tests that plug in their own effect use the
    // monitor (AB_005) in a loop without devices, where it has none (ADR-618).
    [Category("Abilities")]
    public sealed class AbilitySelectionTests
    {
        private static readonly EntityId Monitor = new EntityId(105);
        private static readonly EntityId Paper = new EntityId(107);
        private static readonly EntityId PencilHolder = new EntityId(109);
        private static readonly AbilityId Telekinesis = new AbilityId("AB_009");
        private static readonly AbilityId Technokinesis = new AbilityId("AB_005");

        private LoopRuntime _loop;
        private List<WorldEvent> _events;

        private EntityId Player => _loop.Protagonist;

        [SetUp]
        public void SetUp()
        {
            _loop = new SessionRuntime(new SessionId(new Guid("55555555-0000-0000-0000-000000000001")), MainScenarioContent.CreateSessionDefinition())
                .StartFirstLoop();
            _events = new List<WorldEvent>();
            _loop.Simulation.SubscribeWorldEvents(_events.Add);
        }

        [TearDown]
        public void TearDown() => _loop.Dispose();

        [Test]
        public void LOOP_T004_StartRoom_OffersTheNineObjectsOfGdd51()
        {
            var expected = new[]
            {
                ("AB_001", 101L, "시계", "시간 조작"), ("AB_002", 102L, "안경", "투시"), ("AB_003", 103L, "거울", "과거 관찰"),
                ("AB_004", 104L, "책", "기억 탐색"), ("AB_005", 105L, "모니터", "전자기기 제어"), ("AB_006", 106L, "커튼", "투명화"),
                ("AB_007", 107L, "종이", "미래 예지"), ("AB_008", 108L, "선풍기", "바람 조작"), ("AB_009", 109L, "연필꽂이", "염력"),
            };
            Assert.That(_loop.Abilities.Definitions.Select(d => (d.Id.Value, d.SelectionItem.Value, d.ItemName, d.AbilityName)), Is.EqualTo(expected));

            var store = _loop.World.Abilities;
            Assert.That(store.Status, Is.EqualTo(AbilitySelectionStatus.AwaitingSelection));
            Assert.That(store.Selector, Is.EqualTo(MainScenarioContent.Protagonist));
            Assert.That(store.Options.Select(o => (o.Ability.Value, o.SelectionItem.Value)), Is.EqualTo(expected.Select(e => (e.Item1, e.Item2))));
            foreach (var option in store.Options)
            {
                Assert.That(EntityIdRanges.Classify(option.SelectionItem), Is.EqualTo(EntityIdRange.ContentFixed));
                Assert.That(_loop.World.Entities.TryGetKind(option.SelectionItem, out var kind) && kind == EntityKind.Item, Is.True);
                Assert.That(_loop.World.Items.TryGetPlacement(option.SelectionItem, out var placement) && placement.Kind == ItemPlacementKind.InWorld, Is.True);
            }

            // ADR-605: plus the test-mystery resident, investigator and documents (TestFixture ids), which are not choices either.
            Assert.That(_loop.World.Entities.Count, Is.EqualTo(66), "The four records of ADR-654, the four records of ADR-653, the five records of ADR-652, the two records of ADR-651, the two records of ADR-650, the protagonist, the person and the car of ADR-649, the person of ADR-648, the two people of ADR-647, the two people of ADR-646, the two people of ADR-645, the four people of ADR-643, the three keepers and three shops of ADR-644, nine objects, the phone and travel notebook (ADR-642), five test-mystery, three test-shop, six test-device, two test-shed (keeper, facility), one test-police (officer) and one test-bus fixtures; the bed is not a choice.");
            Assert.That(store.Options.Any(o => EntityIdRanges.Classify(o.SelectionItem) == EntityIdRange.TestFixture), Is.False);
            Assert.That(store.Selected.IsValid, Is.False);
        }

        [Test]
        public void LOOP_T005_ChoosingOneObject_RegistersOneAbility_ThenItsInitialEffect_ThenFreePlay()
        {
            var submission = _loop.Abilities.Select(Player, PencilHolder);
            Assert.That(submission.Status, Is.EqualTo(CommandSubmissionStatus.Queued));

            _loop.Simulation.Tick(0);

            Assert.That(_loop.Simulation.TryGetReceipt(submission.Id, out var receipt) && receipt.IsCompleted, Is.True);
            var store = _loop.World.Abilities;
            Assert.That(store.Status, Is.EqualTo(AbilitySelectionStatus.ApplyingInitialEffect), "The choice and the effect's registration are one commit.");
            Assert.That(store.Selected, Is.EqualTo(Telekinesis));
            Assert.That(store.SelectedItem, Is.EqualTo(PencilHolder));
            Assert.That(store.SelectionCommand, Is.EqualTo(submission.Id));
            Assert.That(store.SelectionTime, Is.EqualTo(GameTime.Start));
            Assert.That(_loop.Lifecycle, Is.EqualTo(LoopLifecycleState.ApplyingInitialAbilityEffect));
            Assert.That(_loop.Simulation.Clock.IsHeld, Is.True, "Still 07:00 until the initial effect is done.");
            Assert.That(_events.Select(e => (e.Type, e.Subject, e.Related, e.Command)),
                Is.EqualTo(new[] { (WorldEventType.AbilitySelected, PencilHolder, Player, submission.Id) }));

            _loop.Simulation.Tick(0);

            Assert.That(store.Status, Is.EqualTo(AbilitySelectionStatus.Completed));
            Assert.That(store.InitialEffectOutcome, Is.EqualTo(InitialAbilityEffectOutcome.Applied), "AB_009's lift was approved (ADR-584).");
            Assert.That(_loop.World.PhysicalEffects.GetPending().Select(r => r.Target), Is.EqualTo(new[] { PencilHolder }));
            Assert.That(store.InitialEffectTime, Is.EqualTo(GameTime.Start));
            Assert.That(_loop.Lifecycle, Is.EqualTo(LoopLifecycleState.Running));
            Assert.That(_loop.Abilities.IsHoldingTime, Is.False);
            Assert.That(_events.Last().Type, Is.EqualTo(WorldEventType.AbilityInitialEffectCompleted));

            _loop.Simulation.Tick(1.0);

            Assert.That(_loop.Simulation.Now, Is.EqualTo(GameTime.Start.Add(GameDuration.FromSeconds(20))), "Free play: time flows at 20×.");
        }

        [Test]
        public void LOOP_T006_TwoObjectsChosenInTheSameBoundary_OnlyTheFirstIsConfirmed()
        {
            var first = _loop.Abilities.Select(Player, Monitor);
            var second = _loop.Abilities.Select(Player, Paper);

            _loop.Simulation.Tick(0);

            Assert.That(_loop.Simulation.TryGetReceipt(first.Id, out var firstReceipt) && firstReceipt.IsCompleted, Is.True);
            Assert.That(_loop.Simulation.TryGetReceipt(second.Id, out var secondReceipt), Is.True);
            Assert.That((secondReceipt.Status, secondReceipt.Rejection, secondReceipt.Violation),
                Is.EqualTo((CommandResultStatus.Rejected, CommandRejection.RuleViolation, WorldRuleViolation.AbilityAlreadySelected)));
            Assert.That(_loop.World.Abilities.Selected, Is.EqualTo(Technokinesis));
            Assert.That(_events.Count(e => e.Type == WorldEventType.AbilitySelected), Is.EqualTo(1));
        }

        [Test]
        public void LOOP_T007_RepeatedChoice_NeverRepeatsTheInitialEffect()
        {
            UseLoopWithoutDevices();
            var effect = new CountingEffect();
            _loop.Abilities.RegisterInitialEffect(Technokinesis, effect);
            var submission = _loop.Abilities.Select(Player, Monitor);
            _loop.Simulation.Tick(0);
            _loop.Simulation.Tick(0);
            Assert.That(effect.Runs, Is.EqualTo(1));
            Assert.That(_loop.World.Abilities.InitialEffectOutcome, Is.EqualTo(InitialAbilityEffectOutcome.Applied));

            Assert.That(_loop.Simulation.Submit(submission.Id, CommandSource.Player, Player, new SelectAbilityCommand(Monitor)).Status,
                Is.EqualTo(CommandSubmissionStatus.AlreadyProcessed), "Resubmitting the same request does not run it again.");
            var again = _loop.Abilities.Select(Player, Monitor);
            var other = _loop.Abilities.Select(Player, PencilHolder);
            for (var i = 0; i < 3; i++)
            {
                _loop.Simulation.Tick(0.5);
            }

            Assert.That(Violation(again), Is.EqualTo(WorldRuleViolation.AbilityAlreadySelected));
            Assert.That(Violation(other), Is.EqualTo(WorldRuleViolation.AbilityAlreadySelected));
            Assert.That(effect.Runs, Is.EqualTo(1));
            Assert.That(_events.Count(e => e.Type == WorldEventType.AbilityInitialEffectCompleted), Is.EqualTo(1));
            Assert.That(_loop.World.Abilities.Selected, Is.EqualTo(Technokinesis));
        }

        [Test]
        public void Choice_IsOnlyForTheSelector_AndOnlyAnOfferedObject()
        {
            var stranger = new EntityId(2); // NPC_002, an actor of this loop since ADR-648
            Assert.That(_loop.Definition.InitialActors, Has.Member(stranger));

            var byStranger = _loop.Abilities.Select(stranger, Monitor);
            var notAnObject = _loop.Abilities.Select(Player, new EntityId(110));
            var byNobody = _loop.Abilities.Select(new EntityId(4), Monitor); // NPC_004 is never an actor
            var byAnItem = _loop.Abilities.Select(Paper, Monitor);

            Assert.That(byNobody.Rejection, Is.EqualTo(CommandRejection.UnknownActor), "Unknown actors are refused at submission.");
            Assert.That(byAnItem.Rejection, Is.EqualTo(CommandRejection.UnknownActor), "An item is not an actor.");

            _loop.Simulation.Tick(0);

            Assert.That(Violation(byStranger), Is.EqualTo(WorldRuleViolation.NotAbilitySelector));
            Assert.That(Violation(notAnObject), Is.EqualTo(WorldRuleViolation.NotASelectionItem));
            Assert.That(_loop.World.Abilities.Status, Is.EqualTo(AbilitySelectionStatus.AwaitingSelection));
            Assert.That(_loop.Simulation.Clock.IsHeld, Is.True);
        }

        [Test]
        public void Choice_IsNotOpen_InALoopThatOffersNone()
        {
            var definition = new SessionDefinition(
                new ContentVersion("PastFuture.Test.Fixture", 1),
                new LoopDefinition("Loop.Test.Fixture", new EntityId(900_001), AbilitySelectionPolicy.NotOfferedTestOnly, null, null));
            using (var loop = new SessionRuntime(new SessionId(new Guid("55555555-0000-0000-0000-000000000002")), definition).StartFirstLoop())
            {
                var submission = loop.Abilities.Select(loop.Protagonist, Monitor);
                loop.Simulation.Tick(0);

                Assert.That(loop.Simulation.TryGetReceipt(submission.Id, out var receipt), Is.True);
                Assert.That(receipt.Violation, Is.EqualTo(WorldRuleViolation.AbilitySelectionNotOpen));
            }
        }

        [Test]
        public void InitialEffect_CommitsWithItsCompletion_OrRecordsTheRefusedAttempt()
        {
            UseLoopWithoutDevices();
            var revisionBefore = _loop.World.Revision;
            _loop.Abilities.RegisterInitialEffect(Technokinesis, new DelegateEffect(c => c.Change.Add(EntityOperations.Register(new EntityId(500), EntityKind.Item))));
            _loop.Abilities.Select(Player, Monitor);
            _loop.Simulation.Tick(0);
            _loop.Simulation.Tick(0);

            Assert.That(_loop.World.Entities.Contains(new EntityId(500)), Is.True);
            Assert.That(_loop.World.Revision, Is.EqualTo(revisionBefore + 2), "Choice, then effect + completion in one transaction.");
            Assert.That(_loop.World.Abilities.InitialEffectOutcome, Is.EqualTo(InitialAbilityEffectOutcome.Applied));

            using (var refused = NewLoop("55555555-0000-0000-0000-000000000003"))
            {
                refused.Abilities.RegisterInitialEffect(Technokinesis, new DelegateEffect(c => c.Change
                    .Add(EntityOperations.Register(new EntityId(501), EntityKind.Item))
                    .Add(ItemOperations.PickUp(new EntityId(999), c.Selector))));
                refused.Abilities.Select(refused.Protagonist, Monitor);
                refused.Simulation.Tick(0);
                refused.Simulation.Tick(0);

                Assert.That(refused.World.Abilities.Status, Is.EqualTo(AbilitySelectionStatus.Completed));
                Assert.That(refused.World.Abilities.InitialEffectOutcome, Is.EqualTo(InitialAbilityEffectOutcome.EffectRejected));
                Assert.That(refused.World.Abilities.InitialEffectViolation, Is.EqualTo(WorldRuleViolation.UnknownItem));
                Assert.That(refused.World.Entities.Contains(new EntityId(501)), Is.False, "A refused effect leaves nothing behind.");
                Assert.That(refused.Lifecycle, Is.EqualTo(LoopLifecycleState.Running));
            }
        }

        [Test]
        public void ThrowingInitialEffect_IsRecorded_ReportedAtTheEndOfTheTick_AndTheLoopStillRuns()
        {
            UseLoopWithoutDevices();
            _loop.Abilities.RegisterInitialEffect(Technokinesis, new DelegateEffect(c => throw new InvalidOperationException("boom")));
            _loop.Abilities.Select(Player, Monitor);
            _loop.Simulation.Tick(0);

            var error = Assert.Throws<AggregateException>(() => _loop.Simulation.Tick(0));

            Assert.That(error.InnerExceptions.Single().Message, Is.EqualTo("boom"));
            Assert.That(_loop.World.Abilities.InitialEffectOutcome, Is.EqualTo(InitialAbilityEffectOutcome.HandlerFault));
            Assert.That(_loop.Lifecycle, Is.EqualTo(LoopLifecycleState.Running));
            Assert.That(_loop.Simulation.Clock.IsHeld, Is.False);
            Assert.DoesNotThrow(() => _loop.Simulation.Tick(0.1));
        }

        [Test]
        public void InitialEffects_AreRegisteredOncePerDefinedAbility()
        {
            UseLoopWithoutDevices();
            Assert.Throws<ArgumentException>(() => _loop.Abilities.RegisterInitialEffect(new AbilityId("AB_010"), new CountingEffect()));
            Assert.Throws<InvalidOperationException>(() => _loop.Abilities.RegisterInitialEffect(Telekinesis, new CountingEffect()),
                "The loop registers AB_009's own effect (ADR-584).");
            _loop.Abilities.RegisterInitialEffect(Technokinesis, new CountingEffect());
            Assert.Throws<InvalidOperationException>(() => _loop.Abilities.RegisterInitialEffect(Technokinesis, new CountingEffect()));
        }

        [Test]
        public void SelectionOperations_RefuseASecondPreparation_AndAnEffectThatIsNotPending()
        {
            var world = _loop.World;
            Assert.That(Apply(world, AbilitySelectionOperations.OfferNothing(Player)), Is.EqualTo(WorldRuleViolation.AbilitySelectionAlreadyPrepared));
            Assert.That(Apply(world, AbilitySelectionOperations.CompleteInitialEffect(Telekinesis, InitialAbilityEffectOutcome.Applied)),
                Is.EqualTo(WorldRuleViolation.InitialEffectNotPending));
            Assert.That(world.Abilities.Status, Is.EqualTo(AbilitySelectionStatus.AwaitingSelection));
        }

        private void UseLoopWithoutDevices()
        {
            _loop.Dispose();
            _loop = NewLoop("55555555-0000-0000-0000-000000000004");
            _loop.Simulation.SubscribeWorldEvents(_events.Add);
        }

        private static LoopRuntime NewLoop(string guid) =>
            new SessionRuntime(new SessionId(new Guid(guid)), new SessionDefinition(new ContentVersion("PastFuture.Test.OwnEffects", 1),
                new LoopDefinition("Loop.Test.OwnEffects", MainScenarioContent.Protagonist, AbilitySelectionPolicy.ChooseOne, MainScenarioContent.CreateAbilities(), null))).StartFirstLoop();

        private WorldRuleViolation Violation(CommandSubmission submission)
        {
            Assert.That(_loop.Simulation.TryGetReceipt(submission.Id, out var receipt), Is.True, $"{submission} has no receipt.");
            return receipt.Violation;
        }

        private static WorldRuleViolation Apply(RuntimeWorldState world, WorldOperation operation) =>
            world.Commit(world.BeginChange(world.LastCommitTime).Add(operation).Build()).Violation;

        private sealed class CountingEffect : IInitialAbilityEffectHandler
        {
            public int Runs { get; private set; }

            public void Plan(InitialAbilityEffectContext context) => Runs++;
        }

        private sealed class DelegateEffect : IInitialAbilityEffectHandler
        {
            private readonly Action<InitialAbilityEffectContext> _plan;

            public DelegateEffect(Action<InitialAbilityEffectContext> plan) => _plan = plan;

            public void Plan(InitialAbilityEffectContext context) => _plan(context);
        }
    }
}
