using System;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Abilities;
using PastFuture.Application.Content;
using PastFuture.Application.Entities;
using PastFuture.Application.Loops;
using PastFuture.Application.Physics;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Physics;

namespace PastFuture.Tests.Headless
{
    /// <summary>
    /// AB_009 on plain .NET (ADR-583, ADR-584): choosing the pencil holder requests its one-time lift, the adapter's report
    /// completes it once, and telekinetic control of an item is approved and ended without possession. Detailed cases are
    /// in the EditMode TelekinesisTests and TelekinesisInitialEffectTests. Handover ID 없음.
    /// </summary>
    [Category("HeadlessSmoke")]
    public sealed class HeadlessTelekinesisTests
    {
        private sealed class Presentation : IEntityPresentation
        {
            public Presentation(EntityId id) => EntityId = id;

            public EntityId EntityId { get; }

            public string DebugName => EntityId.ToString();
        }

        [Test]
        public void PencilHolder_LiftsOnce_ThenTelekinesisControlsWithoutPossession_Headless()
        {
            var session = new SessionRuntime(new SessionId(new Guid("bbbbbbbb-0000-0000-0000-000000000005")), MainScenarioContent.CreateSessionDefinition());
            using (var loop = session.StartFirstLoop())
            {
                var registry = new EntityPresentationRegistry();
                var effects = new PhysicalEffectService(loop.Simulation, registry);
                var telekinesis = new TelekinesisService(loop.Simulation, registry);
                var pencilHolder = new EntityId(109);
                registry.TryBind(pencilHolder, new Presentation(pencilHolder), out var holderView);

                loop.Abilities.Select(loop.Protagonist, pencilHolder);
                loop.Simulation.Tick(0);
                loop.Simulation.Tick(0);
                var lift = effects.GetPending().Single();
                Assert.That((lift.Kind, lift.Target), Is.EqualTo((PhysicalEffectKind.TelekineticLift, pencilHolder)));

                effects.Complete(lift.Id, holderView, PhysicalEffectStatus.Applied);
                loop.Simulation.Tick(0);
                Assert.That(effects.GetPending(), Is.Empty);

                // Until M4 step 1 this test declared 0.4 kg itself; the initial world now declares the content's 0.3 kg (ADR-601).
                Assert.That(loop.World.Items.TryGetMass(pencilHolder, out var mass) && mass == ItemMass.FromKilograms(0.3), Is.True);
                telekinesis.Begin(loop.Protagonist, holderView, 3f);
                loop.Simulation.Tick(0);

                Assert.That(telekinesis.TryGetActive(loop.Protagonist, out var active), Is.True);
                Assert.That(loop.World.Items.GetHeldItems(loop.Protagonist), Is.Empty);
                telekinesis.End(loop.Protagonist, active.Id, AbilityActivationEndReason.Released);
                loop.Simulation.Tick(0);
                Assert.That(telekinesis.TryGetActive(loop.Protagonist, out _), Is.False);
                Assert.That(loop.World.Activations.GetUseCount(loop.Protagonist, TelekinesisAbility.Id), Is.EqualTo(1));
            }
        }
    }
}
