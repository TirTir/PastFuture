using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Abilities;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Application.Entities;
using PastFuture.Application.Items;
using PastFuture.Application.Loops;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Tests.EditMode.Abilities
{
    // AB_009 telekinesis: approval of control in the Domain, possession kept apart, limits, release (ADR-583).
    // Handover ID 없음 (UNITY_T035 is the PlayMode test in the test room).
    [Category("Abilities")]
    public sealed class TelekinesisTests
    {
        private static readonly EntityId Player = new EntityId(1);
        private static readonly EntityId Stranger = new EntityId(2);
        private static readonly EntityId Cup = new EntityId(20);
        private static readonly EntityId Box = new EntityId(21);
        private static readonly EntityId Crate = new EntityId(22);
        private static readonly EntityId Unweighed = new EntityId(23);
        private static readonly EntityId FiveKilograms = new EntityId(24);

        private LoopRuntime _loop;
        private EntityPresentationRegistry _registry;
        private ItemInteractionService _items;
        private TelekinesisService _telekinesis;
        private List<WorldEvent> _events;
        private readonly Dictionary<EntityId, EntityBinding> _bindings = new Dictionary<EntityId, EntityBinding>();

        private RuntimeWorldState World => _loop.World;

        [SetUp]
        public void SetUp()
        {
            _loop = new SessionRuntime(new SessionId(new Guid("66666666-0000-0000-0000-000000000001")), PreselectedDefinition()).StartFirstLoop();
            _registry = new EntityPresentationRegistry();
            _items = new ItemInteractionService(_loop.Simulation, _registry);
            _telekinesis = new TelekinesisService(_loop.Simulation, _registry);
            Assert.That(_loop.Simulation.Commit(_loop.Simulation.BeginChange().Add(EntityOperations.Register(Stranger, EntityKind.Actor)).Build()).IsCommitted, Is.True);
            AddItem(Cup, ItemMass.FromKilograms(0.3));
            AddItem(Box, ItemMass.FromKilograms(1.5));
            AddItem(Crate, ItemMass.FromKilograms(20));
            AddItem(Unweighed, null);
            AddItem(FiveKilograms, ItemMass.FromKilograms(5));
            _events = new List<WorldEvent>();
            _loop.Simulation.SubscribeWorldEvents(_events.Add);
        }

        [TearDown]
        public void TearDown() => _loop.Dispose();

        [Test]
        public void Telekinesis_ControlsAnItemInTheWorld_WithoutTakingPossession()
        {
            Assert.That(_loop.Simulation.Commit(_loop.Simulation.BeginChange().Add(ItemOperations.RecordResting(Box, new WorldPosition(1, 0, 1))).Build()).IsCommitted, Is.True);

            var begin = Begin(Box, 3f);

            Assert.That(Receipt(begin).IsCompleted, Is.True, Receipt(begin).ToString());
            Assert.That(_telekinesis.TryGetActive(Player, out var active), Is.True);
            Assert.That((active.Id, active.Ability, active.Actor, active.Target, active.StartTime, active.StartCommand),
                Is.EqualTo((1L, TelekinesisAbility.Id, Player, Box, GameTime.Start, begin.Id)));
            Assert.That(World.Items.TryGetPlacement(Box, out var placement) && placement.Equals(ItemPlacement.InWorld), Is.True, "Control is not possession.");
            Assert.That(World.Items.GetHeldItems(Player), Is.Empty);
            Assert.That(World.Items.TryGetRestingPosition(Box, out _), Is.False, "Lifted: no longer lying where it rested.");
            Assert.That(World.Activations.GetUseCount(Player, TelekinesisAbility.Id), Is.EqualTo(1));
            Assert.That(_events.Where(e => e.Command.IsValid).Select(e => (e.Type, e.Subject, e.Related, e.Command)),
                Is.EqualTo(new[] { (WorldEventType.AbilityActivationStarted, Box, Player, begin.Id) }), "Direct set-up commits carry no Command.");

            var end = _telekinesis.End(Player, active.Id, AbilityActivationEndReason.Released);
            _loop.Simulation.Tick(0);

            Assert.That(Receipt(end).IsCompleted, Is.True);
            Assert.That(_telekinesis.TryGetActive(Player, out _), Is.False);
            Assert.That(World.Activations.TryGetEnded(active.Id, out var ended), Is.True);
            Assert.That((ended.Status, ended.EndReason, ended.EndCommand, ended.EndTime),
                Is.EqualTo((AbilityActivationStatus.Ended, AbilityActivationEndReason.Released, end.Id, GameTime.Start)));
            Assert.That(_events.Last().Type, Is.EqualTo(WorldEventType.AbilityActivationEnded));
            Assert.That(World.Items.TryGetPlacement(Box, out placement) && placement.Equals(ItemPlacement.InWorld), Is.True);
        }

        [Test]
        public void Telekinesis_RefusesHeavy_Unweighed_Held_AndAlreadyControlledItems_AndASecondTarget()
        {
            Assert.That(Violation(Begin(Crate, 2f)), Is.EqualTo(WorldRuleViolation.TooHeavy), "20 kg is over the 5 kg limit.");
            Assert.That(Violation(Begin(Unweighed, 2f)), Is.EqualTo(WorldRuleViolation.ItemMassUnknown));

            var pickUp = _items.PickUp(new PickUpItemRequest(Player, _bindings[Cup], 1f));
            _loop.Simulation.Tick(0);
            Assert.That(_items.Refresh(pickUp).IsCompleted, Is.True);
            Assert.That(Violation(Begin(Cup, 1f)), Is.EqualTo(WorldRuleViolation.NotInWorld), "A held item is not under telekinesis.");

            Assert.That(Receipt(Begin(FiveKilograms, 2f)).IsCompleted, Is.True, "The limit itself is allowed.");
            Assert.That(Violation(Begin(FiveKilograms, 2f)), Is.EqualTo(WorldRuleViolation.AlreadyControlled));
            Assert.That(Violation(Begin(Box, 2f)), Is.EqualTo(WorldRuleViolation.ActivationLimitReached), "One target at a time.");

            Assert.That(World.Activations.Active.Select(a => a.Target), Is.EqualTo(new[] { FiveKilograms }));
            Assert.That(World.Activations.GetUseCount(Player, TelekinesisAbility.Id), Is.EqualTo(1), "Refused attempts are not uses.");
            Assert.That(World.Activations.NextActivationId, Is.EqualTo(2L));
        }

        [Test]
        public void Telekinesis_IsOnlyForTheActorWhoHasIt_AndOnlyAfterItsInitialEffect()
        {
            Assert.That(Violation(Begin(Box, 2f, Stranger)), Is.EqualTo(WorldRuleViolation.NotAbilityOwner));

            using (var main = new SessionRuntime(new SessionId(new Guid("66666666-0000-0000-0000-000000000002")), MainScenarioContent.CreateSessionDefinition()).StartFirstLoop())
            {
                var registry = new EntityPresentationRegistry();
                var telekinesis = new TelekinesisService(main.Simulation, registry);
                registry.TryBind(new EntityId(109), new FakePresentation(new EntityId(109)), out var pencilHolder);

                var beforeChoice = telekinesis.Begin(main.Protagonist, pencilHolder, 1f);
                main.Simulation.Tick(0);
                Assert.That(Rejection(main, beforeChoice), Is.EqualTo(WorldRuleViolation.AbilityNotAvailable), "Nothing chosen yet.");

                // Same boundary as the choice: the choice commits first, the initial effect runs at the next boundary.
                main.Abilities.Select(main.Protagonist, new EntityId(109));
                var duringEffect = telekinesis.Begin(main.Protagonist, pencilHolder, 1f);
                main.Simulation.Tick(0);
                Assert.That(main.World.Abilities.Status, Is.EqualTo(AbilitySelectionStatus.ApplyingInitialEffect));
                Assert.That(Rejection(main, duringEffect), Is.EqualTo(WorldRuleViolation.AbilityNotAvailable), "Not before the initial effect.");

                main.Simulation.Tick(0);
                Assert.That(telekinesis.IsAvailableTo(main.Protagonist), Is.True, "The initial effect has completed.");

                var afterEffect = telekinesis.Begin(main.Protagonist, pencilHolder, 1f);
                main.Simulation.Tick(0);
                // Until M4 step 1 the start-room objects had no mass (ItemMassUnknown); the initial world now declares
                // the provisional masses (ADR-601), so the 0.3 kg pencil holder can be moved.
                Assert.That(Rejection(main, afterEffect), Is.EqualTo(WorldRuleViolation.None),
                    "Available now; the pencil holder's mass is declared by the initial world.");
                Assert.That(main.World.Activations.Active.Select(a => a.Target), Is.EqualTo(new[] { new EntityId(109) }));
            }

            using (var other = new SessionRuntime(new SessionId(new Guid("66666666-0000-0000-0000-000000000003")), MainScenarioContent.CreateSessionDefinition()).StartFirstLoop())
            {
                var registry = new EntityPresentationRegistry();
                var telekinesis = new TelekinesisService(other.Simulation, registry);
                registry.TryBind(new EntityId(109), new FakePresentation(new EntityId(109)), out var pencilHolder);
                other.Abilities.Select(other.Protagonist, new EntityId(101));
                other.Simulation.Tick(0);
                other.Simulation.Tick(0);

                var withClock = telekinesis.Begin(other.Protagonist, pencilHolder, 1f);
                other.Simulation.Tick(0);
                Assert.That(Rejection(other, withClock), Is.EqualTo(WorldRuleViolation.AbilityNotAvailable), "The loop's ability is AB_001.");
                Assert.That(telekinesis.IsAvailableTo(other.Protagonist), Is.False);
            }
        }

        [Test]
        public void RangeAndBinding_AreCheckedWhenTheCommandRuns()
        {
            Assert.That(Receipt(Begin(Box, 8.01f)).Rejection, Is.EqualTo(CommandRejection.OutOfReach));
            Assert.That(Receipt(Begin(Box, float.NaN)).Rejection, Is.EqualTo(CommandRejection.InvalidPayload));

            var old = _bindings[Box];
            var submission = _telekinesis.Begin(Player, old, 2f);
            _registry.Unbind(old);
            _registry.TryBind(Box, new FakePresentation(Box), out _);
            _loop.Simulation.Tick(0);
            Assert.That(Receipt(submission).Rejection, Is.EqualTo(CommandRejection.StaleBinding), "The view changed before the Command ran.");
            Assert.That(World.Activations.Active, Is.Empty);

            _registry.TryGetPresentation(Box, out var current);
            _registry.TryGetBinding(current, out var fresh);
            _bindings[Box] = fresh;
            Assert.That(Receipt(Begin(Box, 8f)).IsCompleted, Is.True, "The range itself is allowed.");
        }

        [Test]
        public void PickingUpAControlledItem_EndsTheControl_InTheSameTransaction()
        {
            Assume.That(Receipt(Begin(Box, 1.5f)).IsCompleted, Is.True);
            _events.Clear();

            var pickUp = _items.PickUp(new PickUpItemRequest(Player, _bindings[Box], 1.5f));
            _loop.Simulation.Tick(0);

            Assert.That(_items.Refresh(pickUp).IsCompleted, Is.True);
            Assert.That(World.Activations.Active, Is.Empty);
            Assert.That(World.Activations.TryGetEnded(1, out var ended) && ended.EndReason == AbilityActivationEndReason.TargetPickedUp, Is.True);
            Assert.That(World.Items.GetHeldItems(Player), Is.EqualTo(new[] { Box }));
            Assert.That(_events.Select(e => e.Type), Is.EqualTo(new[] { WorldEventType.AbilityActivationEnded, WorldEventType.ItemPickedUp }));
            Assert.That(_events.Select(e => e.TransactionId).Distinct().Count(), Is.EqualTo(1));
        }

        [Test]
        public void ControlledItem_IsNotResting_UntilTheControlEnds()
        {
            Assume.That(Receipt(Begin(Box, 1.5f)).IsCompleted, Is.True);
            var rest = _loop.Simulation.BeginChange().Add(ItemOperations.RecordResting(Box, new WorldPosition(0f, 1.6f, 2f))).Build();
            Assert.That(_loop.Simulation.Commit(rest).Violation, Is.EqualTo(WorldRuleViolation.ItemUnderTelekinesis));

            _telekinesis.End(Player, 1, AbilityActivationEndReason.OutOfRange);
            _loop.Simulation.Tick(0);

            Assert.That(World.Activations.TryGetEnded(1, out var ended) && ended.EndReason == AbilityActivationEndReason.OutOfRange, Is.True);
            var landed = _loop.Simulation.BeginChange().Add(ItemOperations.RecordResting(Box, new WorldPosition(0f, 0.15f, 2f))).Build();
            Assert.That(_loop.Simulation.Commit(landed).IsCommitted, Is.True);
        }

        [Test]
        public void Ending_IsOnlyForTheOwner_OfAnActiveActivation_WithAnAdapterReason()
        {
            Assume.That(Receipt(Begin(Box, 1.5f)).IsCompleted, Is.True);

            var unknown = _telekinesis.End(Player, 99, AbilityActivationEndReason.Released);
            var byStranger = _telekinesis.End(Stranger, 1, AbilityActivationEndReason.Released);
            var domainReason = _telekinesis.End(Player, 1, AbilityActivationEndReason.TargetPickedUp);
            _loop.Simulation.Tick(0);

            Assert.That(Receipt(unknown).Violation, Is.EqualTo(WorldRuleViolation.UnknownActivation));
            Assert.That(Receipt(byStranger).Violation, Is.EqualTo(WorldRuleViolation.NotActivationOwner));
            Assert.That(Receipt(domainReason).Rejection, Is.EqualTo(CommandRejection.InvalidPayload), "Only the Domain ends a control for a pick-up.");
            Assert.That(World.Activations.Active.Count, Is.EqualTo(1));
            Assert.Throws<ArgumentOutOfRangeException>(() => TelekinesisOperations.End(1, Player, AbilityActivationEndReason.None, default));
        }

        [Test]
        public void UseHistory_IsBounded_AndCountsEveryUse()
        {
            for (var i = 0; i < AbilityActivationStore.HistoryLimit + 8; i++)
            {
                Assume.That(Receipt(Begin(Box, 1.5f)).IsCompleted, Is.True);
                _telekinesis.TryGetActive(Player, out var active);
                _telekinesis.End(Player, active.Id, AbilityActivationEndReason.Released);
                _loop.Simulation.Tick(0);
            }

            Assert.That(World.Activations.RecentlyEnded.Count, Is.EqualTo(AbilityActivationStore.HistoryLimit));
            Assert.That(World.Activations.RecentlyEnded.First().Id, Is.EqualTo(9L));
            Assert.That(World.Activations.GetUseCount(Player, TelekinesisAbility.Id), Is.EqualTo(AbilityActivationStore.HistoryLimit + 8));
        }

        [Test]
        public void RefusedChange_LeavesNoActivationBehind()
        {
            var change = _loop.Simulation.BeginChange()
                .Add(TelekinesisOperations.Begin(TelekinesisAbility.Id, Player, Box, TelekinesisAbility.DefaultMaxMass, 1, default))
                .Add(ItemOperations.PickUp(new EntityId(999), Player))
                .Build();

            Assert.That(_loop.Simulation.Commit(change).Violation, Is.EqualTo(WorldRuleViolation.UnknownItem));
            Assert.That(World.Activations.Active, Is.Empty);
            Assert.That(World.Activations.NextActivationId, Is.EqualTo(1L));
            Assert.That(World.Activations.GetUseCount(Player, TelekinesisAbility.Id), Is.EqualTo(0));
        }

        [Test]
        public void ItemMass_IsWholeGrams_AndDeclaredOnce()
        {
            Assert.That(ItemMass.FromKilograms(1.5).Grams, Is.EqualTo(1500));
            Assert.That(ItemMass.FromKilograms(0.0001).Grams, Is.EqualTo(1), "At least one gram.");
            Assert.Throws<ArgumentOutOfRangeException>(() => ItemMass.FromKilograms(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => ItemMass.FromKilograms(double.NaN));

            var revision = World.Revision;
            Assert.That(_items.RegisterWorldItem(Box, ItemMass.FromKilograms(1.5)), Is.False, "A scene reload declares the same mass again.");
            Assert.That(World.Revision, Is.EqualTo(revision));
            var conflict = _loop.Simulation.BeginChange().Add(ItemOperations.DeclareMass(Box, ItemMass.FromKilograms(2))).Build();
            Assert.That(_loop.Simulation.Commit(conflict).Violation, Is.EqualTo(WorldRuleViolation.ItemMassConflict));
            Assert.That(World.Items.TryGetMass(Box, out var mass) && mass.Grams == 1500, Is.True);
        }

        [Test]
        public void PreselectedTestLoop_StartsWithTheAbility_WithoutAChoice_AndRunsAtOnce()
        {
            var store = World.Abilities;
            Assert.That((store.Status, store.Selected, store.SelectedItem, store.InitialEffectOutcome),
                Is.EqualTo((AbilitySelectionStatus.Completed, TelekinesisAbility.Id, EntityId.None, InitialAbilityEffectOutcome.SkippedTestOnly)));
            Assert.That(store.Options, Is.Empty);
            Assert.That(_loop.Lifecycle, Is.EqualTo(LoopLifecycleState.Running));
            Assert.That(_loop.Simulation.Clock.IsHeld, Is.False);
            Assert.That(World.PhysicalEffects.Count, Is.EqualTo(0), "No initial effect in a preselected test loop.");

            var fresh = InitialWorldBuilder.Build(new SessionId(new Guid("66666666-0000-0000-0000-000000000004")), LoopId.First, PreselectedDefinition());
            Assert.That(InitialWorldBuilder.Validate(fresh, PreselectedDefinition()), Is.Empty);
            Assert.That(fresh.Entities.Count, Is.EqualTo(1), "The selection object is not placed.");

            var choice = _loop.Abilities.Select(Player, new EntityId(109));
            _loop.Simulation.Tick(0);
            Assert.That(Receipt(choice).Violation, Is.EqualTo(WorldRuleViolation.AbilityAlreadySelected));

            Assert.Throws<ArgumentException>(() => new LoopDefinition("Loop.Test.Bad", Player, AbilitySelectionPolicy.PreselectedTestOnly, null, null));
            Assert.Throws<ArgumentException>(() => new LoopDefinition(
                "Loop.Test.Bad", Player, AbilitySelectionPolicy.PreselectedTestOnly, MainScenarioContent.CreateAbilities().Take(2), null));
        }

        internal static SessionDefinition PreselectedDefinition() =>
            new SessionDefinition(
                new ContentVersion("PastFuture.Test.Telekinesis", 1),
                new LoopDefinition(
                    "Loop.Test.Telekinesis",
                    Player,
                    AbilitySelectionPolicy.PreselectedTestOnly,
                    MainScenarioContent.CreateAbilities().Where(a => a.Id == TelekinesisAbility.Id),
                    null));

        private void AddItem(EntityId item, ItemMass? mass)
        {
            Assert.That(_items.RegisterWorldItem(item, mass), Is.True);
            _registry.TryBind(item, new FakePresentation(item), out var binding);
            _bindings[item] = binding;
        }

        private CommandSubmission Begin(EntityId item, float distance, EntityId? actor = null)
        {
            var submission = _telekinesis.Begin(actor ?? Player, _bindings[item], distance);
            Assert.That(submission.IsAccepted, Is.True, submission.ToString());
            _loop.Simulation.Tick(0);
            return submission;
        }

        private CommandReceipt Receipt(CommandSubmission submission)
        {
            Assert.That(_loop.Simulation.TryGetReceipt(submission.Id, out var receipt), Is.True, $"{submission} has no receipt.");
            return receipt;
        }

        private WorldRuleViolation Violation(CommandSubmission submission)
        {
            var receipt = Receipt(submission);
            Assert.That(receipt.Rejection, Is.EqualTo(CommandRejection.RuleViolation), receipt.ToString());
            return receipt.Violation;
        }

        private static WorldRuleViolation Rejection(LoopRuntime loop, CommandSubmission submission)
        {
            Assert.That(loop.Simulation.TryGetReceipt(submission.Id, out var receipt), Is.True);
            return receipt.Violation;
        }

        private sealed class FakePresentation : IEntityPresentation
        {
            public FakePresentation(EntityId id) => EntityId = id;

            public EntityId EntityId { get; }

            public string DebugName => EntityId.ToString();
        }
    }
}
