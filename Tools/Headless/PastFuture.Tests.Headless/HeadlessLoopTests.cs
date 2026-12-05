using System;
using NUnit.Framework;
using PastFuture.Application.Content;
using PastFuture.Application.Loops;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Time;

namespace PastFuture.Tests.Headless
{
    /// <summary>
    /// Session, Loop 001 and the ability choice (ADR-581, ADR-582) run on plain .NET: the loop starts at Day 1 07:00 with
    /// time held, one object is chosen, its initial effect completes, and time flows. Detailed cases are in the EditMode
    /// SessionLoopTests and AbilitySelectionTests. Handover ID 없음.
    /// </summary>
    [Category("HeadlessSmoke")]
    public sealed class HeadlessLoopTests
    {
        [Test]
        public void Loop001_ChoosesOneAbility_ThenTimeFlows_Headless()
        {
            var session = new SessionRuntime(new SessionId(new Guid("bbbbbbbb-0000-0000-0000-000000000004")), MainScenarioContent.CreateSessionDefinition());
            using (var loop = session.StartFirstLoop())
            {
                Assert.That(loop.Lifecycle, Is.EqualTo(LoopLifecycleState.AwaitingAbilitySelection));
                loop.Simulation.Tick(10.0);
                Assert.That(loop.Simulation.Now, Is.EqualTo(GameTime.Start), "Held at 07:00 during the choice.");

                loop.Abilities.Select(loop.Protagonist, new EntityId(109));
                loop.Simulation.Tick(0);
                loop.Simulation.Tick(0);

                Assert.That(loop.World.Abilities.Selected, Is.EqualTo(new AbilityId("AB_009")));
                Assert.That(loop.World.Abilities.Status, Is.EqualTo(AbilitySelectionStatus.Completed));
                Assert.That(loop.Lifecycle, Is.EqualTo(LoopLifecycleState.Running));

                loop.Simulation.Tick(1.0);
                Assert.That(loop.Simulation.Now, Is.EqualTo(GameTime.Start.Add(GameDuration.FromSeconds(20))));
            }
        }
    }
}
