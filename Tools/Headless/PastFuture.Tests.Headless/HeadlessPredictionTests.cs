using System;
using NUnit.Framework;
using PastFuture.Application.Content;
using PastFuture.Application.Loops;
using PastFuture.Application.Persistence;
using PastFuture.Application.Prediction;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Tests.Headless
{
    /// <summary>
    /// The AB_007 prediction sandbox on plain .NET (ADR-591): a predicted death stays in the sandbox, and the main
    /// scenario's open physical effect stays open in both worlds. Detailed cases are in the EditMode
    /// PredictionSandboxTests. Handover ID 없음.
    /// </summary>
    [Category("HeadlessSmoke")]
    public sealed class HeadlessPredictionTests
    {
        [Test]
        public void APredictedDeath_StaysInTheSandbox_Headless()
        {
            var codec = ScheduledEventPayloadCodecs.CreateDefault();
            var npc = new EntityId(900002);
            var accident = new ScheduledEventDefinition(
                TestFatalAccident.EventType, GameTime.Start + GameDuration.FromSeconds(42), 0, new TestFatalAccidentPayload(npc), "npc");
            var definition = new SessionDefinition(
                new ContentVersion("PastFuture.Test.HeadlessPrediction", 1),
                new LoopDefinition("Loop.Test.HeadlessPrediction", new EntityId(900001), AbilitySelectionPolicy.NotOfferedTestOnly, null, new[] { accident }, new[] { npc }));
            var session = new SessionRuntime(new SessionId(new Guid("cccccccc-0000-0000-0000-000000000008")), definition);
            var loop = session.StartFirstLoop();
            var revision = loop.World.Revision;

            var result = new PredictionSandbox(codec).Predict(session, GameDuration.FromMinutes(1));

            Assert.That(result.Status, Is.EqualTo(PredictionStatus.Completed), result.ToString());
            Assert.That(result.Observations, Is.EqualTo(new[] { new PredictedObservation(PredictedObservationKind.ActorDeath, accident.Time, npc, TestFatalAccident.CauseKey) }));
            Assert.That((loop.World.Revision, loop.Simulation.Now, loop.World.Health.IsDead(npc)), Is.EqualTo((revision, GameTime.Start, false)));

            var main = new SessionRuntime(new SessionId(new Guid("cccccccc-0000-0000-0000-000000000009")), MainScenarioContent.CreateSessionDefinition());
            var mainLoop = main.StartFirstLoop();
            mainLoop.Abilities.Select(mainLoop.Protagonist, new EntityId(109));
            mainLoop.Simulation.Tick(0);
            mainLoop.Simulation.Tick(0);
            var mainRevision = mainLoop.World.Revision;

            var foreseen = new PredictionSandbox(codec).Predict(main, GameDuration.FromMinutes(1));

            // No physics in the sandbox: the pencil holder's lift stays requested there as in the actual world (NoPhysics).
            Assert.That((foreseen.Status, foreseen.Observations.Count), Is.EqualTo((PredictionStatus.Completed, 0)), foreseen.ToString());
            Assert.That(foreseen.Assumptions, Does.Contain(PredictionAssumptions.NoPhysics));
            Assert.That((mainLoop.World.Revision, mainLoop.World.PhysicalEffects.Count), Is.EqualTo((mainRevision, 1)));
        }
    }
}
