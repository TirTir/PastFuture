using System;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Abilities;
using PastFuture.Application.Content;
using PastFuture.Application.Loops;
using PastFuture.Application.Persistence;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.World;

namespace PastFuture.Tests.EditMode.Abilities
{
    // M4 step 1 (ADR-601): the start-room objects' provisional masses are content, declared by the initial world, so the
    // objects are real items of the choice before any scene exists. The other eight abilities stay choosable in the
    // Domain; only the start-room view refuses them (Presentation). Same source in EditMode and headless. Handover ID 없음.
    [Category("Abilities")]
    public sealed class StartRoomContentTests
    {
        private static readonly long[] ExpectedGrams = { 300, 30, 2000, 500, 4000, 1500, 5, 3000, 300 };

        private LoopRuntime _loop;

        [TearDown]
        public void TearDown() => _loop?.Dispose();

        [Test]
        public void MainScenario_GivesTheNineObjects_TheirProvisionalMasses_InContentVersion3()
        {
            var abilities = MainScenarioContent.CreateAbilities();
            Assert.That(abilities.Select(a => a.SelectionItem.Value), Is.EqualTo(Enumerable.Range(101, 9).Select(i => (long)i)));
            Assert.That(abilities.Select(a => a.SelectionItemMass.HasValue ? a.SelectionItemMass.Value.Grams : 0L), Is.EqualTo(ExpectedGrams));
            Assert.That(MainScenarioContent.Version, Is.EqualTo(new ContentVersion("PastFuture.Main", 10)));
            Assert.That(abilities.All(a => a.SelectionItemMass.Value.Grams <= TelekinesisAbility.DefaultMaxMass.Grams), Is.True,
                "Every start-room object is light enough for telekinesis (5 kg).");
        }

        [Test]
        public void InitialWorld_DeclaresEveryOfferedObjectsMass_AndTheSnapshotKeepsThem()
        {
            _loop = Start(MainScenarioContent.CreateSessionDefinition());
            var world = _loop.World;
            for (var i = 0; i < 9; i++)
            {
                Assert.That(world.Items.TryGetMass(new EntityId(101 + i), out var mass), Is.True);
                Assert.That(mass.Grams, Is.EqualTo(ExpectedGrams[i]));
            }

            Assert.That(InitialWorldBuilder.Validate(world, MainScenarioContent.CreateSessionDefinition()), Is.Empty);

            var codecs = ScheduledEventPayloadCodecs.CreateDefault();
            var restored = WorldSnapshot.Restore(WorldSnapshot.Capture(world, codecs), codecs);
            Assert.That(restored.Items.TryGetMass(new EntityId(107), out var paper) && paper.Grams == 5, Is.True);
        }

        [Test]
        public void Validate_RefusesAWorldWhoseObjectMassDiffersFromItsDefinition()
        {
            _loop = Start(MainScenarioContent.CreateSessionDefinition());
            var heavier = Definition(a => a.Id == TelekinesisAbility.Id ? new ItemMass(301) : a.SelectionItemMass);
            var withoutMass = Definition(_ => null);

            Assert.That(InitialWorldBuilder.Validate(_loop.World, heavier), Has.Some.Contains("selection object Entity#109 of AB_009 has mass 0.3 kg, expected 0.301 kg"));
            Assert.That(InitialWorldBuilder.Validate(_loop.World, withoutMass).Count(p => p.Contains("expected unknown")), Is.EqualTo(9));
        }

        [Test]
        public void ObjectsWithoutAMassInTheirDefinition_StayUnweighed_AsBefore()
        {
            _loop = Start(Definition(_ => null));
            Assert.That(_loop.World.Items.TryGetMass(new EntityId(109), out _), Is.False);
            Assert.That(_loop.World.Items.TryGetPlacement(new EntityId(109), out var placement) && placement.Equals(ItemPlacement.InWorld), Is.True);
        }

        [Test]
        public void TheDomainStillAcceptsAnUnimplementedAbility_WithNoEffectDefined()
        {
            // The start room refuses AB_001~008 in this build in its view only (AbilityAvailability); the rule is unchanged.
            _loop = Start(MainScenarioContent.CreateSessionDefinition());
            _loop.Abilities.Select(_loop.Protagonist, new EntityId(104));
            _loop.Simulation.Tick(0);
            _loop.Simulation.Tick(0);

            Assert.That(_loop.World.Abilities.Selected, Is.EqualTo(new AbilityId("AB_004")));
            Assert.That(_loop.World.Abilities.Status, Is.EqualTo(AbilitySelectionStatus.Completed));
            Assert.That(_loop.World.Abilities.InitialEffectOutcome, Is.EqualTo(InitialAbilityEffectOutcome.NoEffectDefined));
        }

        private static LoopRuntime Start(SessionDefinition definition) =>
            new SessionRuntime(new SessionId(new Guid("60100000-0000-0000-0000-000000000001")), definition).StartFirstLoop();

        private static SessionDefinition Definition(Func<AbilityDefinition, ItemMass?> mass)
        {
            var abilities = MainScenarioContent.CreateAbilities()
                .Select(a => new AbilityDefinition(a.Id, a.SelectionItem, a.ItemName, a.AbilityName, mass(a)))
                .ToArray();
            return new SessionDefinition(
                MainScenarioContent.Version,
                new LoopDefinition(MainScenarioContent.LoopDefinitionId, MainScenarioContent.Protagonist, AbilitySelectionPolicy.ChooseOne, abilities, Array.Empty<ScheduledEventDefinition>()));
        }
    }
}
