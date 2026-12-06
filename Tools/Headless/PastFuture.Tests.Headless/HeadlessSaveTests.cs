using System;
using System.IO;
using NUnit.Framework;
using PastFuture.Application.Content;
using PastFuture.Application.Loops;
using PastFuture.Application.Persistence;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Time;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.Headless
{
    /// <summary>
    /// Save and load on plain .NET (ADR-588~ADR-590): a session is saved to files, loaded by a fresh store, played on,
    /// ended and resumed from the save taken after its end. Detailed cases are in the EditMode SessionSaveTests and
    /// SaveStoreTests. Handover ID 없음.
    /// </summary>
    [Category("HeadlessSmoke")]
    public sealed class HeadlessSaveTests
    {
        private string _root;

        [SetUp]
        public void SetUp() => _root = Path.Combine(Path.GetTempPath(), "PastFutureHeadlessSave", Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, true);
            }
        }

        [Test]
        public void SaveLoadAndResumeATransition_Headless()
        {
            var id = new SessionId(new Guid("bbbbbbbb-0000-0000-0000-000000000007"));
            var codec = ScheduledEventPayloadCodecs.CreateDefault();
            var session = new SessionRuntime(id, MainScenarioContent.CreateSessionDefinition());
            var loop = session.StartFirstLoop();
            loop.Abilities.Select(loop.Protagonist, new EntityId(109));
            loop.Simulation.Tick(0);
            loop.Simulation.Tick(0);
            loop.Simulation.Tick(1.0);
            var saver = new SessionSaveService(new FileSessionSaveStore(_root, id), codec);
            Assert.That(saver.Save(session, SaveReasons.Manual).IsSaved, Is.True, saver.LastAttempt.ToString());

            var load = SessionSaveService.Load(new FileSessionSaveStore(_root, id), MainScenarioContent.CreateSessionDefinition(), codec);
            Assert.That(load.Succeeded, Is.True, load.ToString());
            var loaded = load.Session;
            Assert.That((loaded.ActiveLoop.Simulation.Now, loaded.ActiveLoop.World.Revision, loaded.ActiveLoop.ExecutionGeneration),
                Is.EqualTo((loop.Simulation.Now, loop.World.Revision, 2L)));
            Assert.That(loaded.ActiveLoop.World.PhysicalEffects.Count, Is.EqualTo(1));

            var resumedSaver = new SessionSaveService(new FileSessionSaveStore(_root, id), codec, load.Read.Generation);
            loaded.ActiveLoop.Termination.DebugKill(loaded.ActiveLoop.Protagonist);
            loaded.ActiveLoop.Simulation.Tick(0);
            var target = loaded.PrepareTransition().TargetLoop;
            Assert.That(resumedSaver.Save(loaded, SaveReasons.LoopEnded).IsSaved, Is.True, resumedSaver.LastAttempt.ToString());

            var resumed = SessionSaveService.Load(new FileSessionSaveStore(_root, id), MainScenarioContent.CreateSessionDefinition(), codec).Session;
            Assert.That(resumed.IsLoopEnding, Is.True);
            Assert.That(resumed.AdvanceToNextLoop().Succeeded, Is.True);
            Assert.That((resumed.ActiveLoop.Id, resumed.ActiveLoop.Simulation.Now, resumed.Archive.Count), Is.EqualTo((target, GameTime.Start, 1)));
        }
    }
}
