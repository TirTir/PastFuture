using System;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Content;
using PastFuture.Application.Loops;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Tests.Headless
{
    /// <summary>
    /// Death, restart and knowledge inheritance (ADR-585, ADR-586) run on plain .NET: Loop 001 ends in a death, Loop 002
    /// ends in a restart, and Loop 003 starts again at Day 1 07:00 with a fresh world and the knowledge of both. Detailed
    /// cases are in the EditMode LoopTransitionTests and KnowledgeInheritanceTests. Handover ID 없음.
    /// </summary>
    [Category("HeadlessSmoke")]
    public sealed class HeadlessLoopTransitionTests
    {
        private static readonly KnowledgeKey Fact = new KnowledgeKey("Test.Fact.Headless");

        [Test]
        public void DeathThenRestart_StartLoop003_WithAFreshWorldAndTheKnowledge_Headless()
        {
            var session = new SessionRuntime(new SessionId(new Guid("bbbbbbbb-0000-0000-0000-000000000006")), MainScenarioContent.CreateSessionDefinition());
            var first = session.StartFirstLoop();
            var protagonist = first.Protagonist;
            first.Abilities.Select(protagonist, new EntityId(109));
            first.Simulation.Tick(0);
            first.Simulation.Tick(0);
            first.Simulation.Tick(1.0);
            Learn(first, protagonist);
            first.Termination.DebugKill(protagonist);
            first.Simulation.Tick(0);

            Assert.That(first.Lifecycle, Is.EqualTo(LoopLifecycleState.TerminationRequested));
            Assert.That(session.AdvanceToNextLoop().Succeeded, Is.True);

            var second = session.ActiveLoop;
            Assert.That((second.Id, second.Lifecycle, second.Simulation.Now), Is.EqualTo((new LoopId(2), LoopLifecycleState.AwaitingAbilitySelection, GameTime.Start)));
            second.Abilities.Select(protagonist, new EntityId(101));
            second.Simulation.Tick(0);
            second.Simulation.Tick(0);
            Learn(second, protagonist);
            second.Termination.Restart(protagonist);
            second.Simulation.Tick(0);
            Assert.That(session.AdvanceToNextLoop().Succeeded, Is.True);

            var third = session.ActiveLoop;
            Assert.That((third.Id, third.World.Abilities.Selected, third.World.Health.DeathCount), Is.EqualTo((new LoopId(3), AbilityId.None, 0)));
            Assert.That(session.Archive.Select(r => (r.Reason, r.SelectedAbility)), Is.EqualTo(new[]
            {
                (LoopTerminationReason.PlayerDeath, new AbilityId("AB_009")),
                (LoopTerminationReason.VoluntaryRestart, new AbilityId("AB_001")),
            }));
            Assert.That(third.InheritedKnowledge.GetByKey(Fact).Select(r => r.OriginLoop), Is.EqualTo(new[] { new LoopId(1), new LoopId(2) }));
            Assert.That((first.IsActive, second.IsActive, third.IsActive), Is.EqualTo((false, false, true)));
        }

        private static void Learn(LoopRuntime loop, EntityId protagonist)
        {
            var result = loop.Simulation.Commit(loop.Simulation.BeginChange()
                .Add(KnowledgeOperations.Learn(protagonist, Fact, KnowledgeChannel.Observation, KnowledgeClassification.Historical))
                .Build());
            Assert.That(result.Violation, Is.EqualTo(WorldRuleViolation.None));
        }
    }
}
