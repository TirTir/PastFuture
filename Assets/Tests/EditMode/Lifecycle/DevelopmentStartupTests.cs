using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Content;
using PastFuture.Bootstrap;
using PastFuture.Domain.Time;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Presentation.Debugging;
using PastFuture.Presentation.Player;

namespace PastFuture.Tests.EditMode.Lifecycle
{
    // ADR-598: the scene Play starts in picks the test-fixture definition and loop clock scale; the overlay text reads
    // the active loop. Without scenes. Handover ID 없음.
    public sealed class DevelopmentStartupTests
    {
        private string _folder;
        private CompositionRoot _root;

        [TearDown]
        public void TearDown()
        {
            _root?.Dispose();
            if (_folder != null && Directory.Exists(_folder))
            {
                Directory.Delete(_folder, true);
            }
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("M1_TestRoom")]
        [TestCase("startroom")]
        [TestCase("bootstrap")]
        [TestCase("InitTestScene638000000000000000")]
        [TestCase("m3_causalchain")]
        public void OtherScenes_StartTheM1TestRoom_AtTheDefaultClockScale(string scene)
        {
            var startup = DevelopmentContent.StartupFor(scene);
            Assert.That(startup.Definition.Content, Is.EqualTo(DevelopmentContent.TestRoomVersion));
            Assert.That(startup.ClockScale.HasValue, Is.False);

            _root = new CompositionRoot(startup);
            Assert.That(_root.Simulation.Clock.Scale, Is.EqualTo(GameClock.DefaultScale));
            Assert.That(_root.World.Npcs.Count, Is.Zero);
        }

        [Test]
        public void Bootstrap_StartsTheMainScenario_AndLoadsTheStartRoomNext()
        {
            var startup = DevelopmentContent.StartupFor("Bootstrap");
            Assert.That(startup.Definition.Content, Is.EqualTo(MainScenarioContent.Version));
            Assert.That(startup.FirstScene, Is.EqualTo("StartRoom"));
            Assert.That(startup.ClockScale.HasValue, Is.False, "The main scenario runs at the default 20x.");

            var inRoom = DevelopmentContent.StartupFor("StartRoom");
            Assert.That(inRoom.Definition.Content, Is.EqualTo(MainScenarioContent.Version));
            Assert.That(inRoom.FirstScene, Is.Null, "Play started in the start room stays there.");
            Assert.That(DevelopmentContent.StartupFor("M1_TestRoom").FirstScene, Is.Null);
            Assert.That(DevelopmentContent.StartupFor(DevelopmentContent.CausalChainSceneName).FirstScene, Is.Null);
        }

        [Test]
        public void MainScenarioRoot_HoldsTimeAt0700_UntilTheProtagonistChooses()
        {
            _root = new CompositionRoot(DevelopmentContent.StartupFor("StartRoom"));
            Assert.That(_root.Loop.Protagonist, Is.EqualTo(new EntityId(1)));
            Assert.That(_root.Loop.Lifecycle, Is.EqualTo(LoopLifecycleState.AwaitingAbilitySelection));
            Assert.That(_root.Simulation.Clock.Scale, Is.EqualTo(GameClock.DefaultScale));

            _root.Simulation.Tick(5);
            Assert.That(_root.Simulation.Now, Is.EqualTo(LoopDefinition.StartTime), "Time is held while the choice is open.");

            _root.Loop.Abilities.Select(_root.Loop.Protagonist, new EntityId(109));
            _root.Simulation.Tick(0);
            _root.Simulation.Tick(0);
            Assert.That(_root.Loop.Lifecycle, Is.EqualTo(LoopLifecycleState.Running));
            Assert.That(_root.Telekinesis.IsAvailableTo(_root.Loop.Protagonist), Is.True);
            Assert.That(_root.PhysicalEffects.GetPending().Count, Is.EqualTo(1), "The pencil holder's lift waits for its view.");
        }

        [Test]
        public void StartRoom_LetsOnlyTheImplementedAbilitiesBeChosenInThisBuild()
        {
            var playable = MainScenarioContent.CreateAbilities().Where(a => AbilityAvailability.IsPlayable(a.Id)).Select(a => a.Id.Value);
            Assert.That(playable, Is.EqualTo(new[] { "AB_001", "AB_002", "AB_003", "AB_004", "AB_005", "AB_006", "AB_007", "AB_008", "AB_009" }));
        }

        [Test]
        public void ParameterlessRoot_IsTheM1TestRoom_AsBefore()
        {
            _root = new CompositionRoot();
            Assert.That(_root.Session.Definition.Content, Is.EqualTo(DevelopmentContent.TestRoomVersion));
            Assert.That(_root.Simulation.Clock.Scale, Is.EqualTo(GameClock.DefaultScale));
        }

        [Test]
        public void CausalChainScene_StartsThePlayFixture_AtClockScaleOne()
        {
            var startup = DevelopmentContent.StartupFor(DevelopmentContent.CausalChainSceneName);
            Assert.That(DevelopmentContent.CausalChainSceneName, Is.EqualTo("M3_CausalChain"));
            Assert.That(startup.Definition.Content, Is.EqualTo(CausalChainPlayContent.Version));
            Assert.That(startup.ClockScale, Is.EqualTo(1.0));

            _root = new CompositionRoot(startup);
            Assert.That(_root.Simulation.Clock.Scale, Is.EqualTo(1.0));
            Assert.That(_root.World.Npcs.Count, Is.EqualTo(3), "Sender, recipient and the step 8 bystander (ADR-600).");
            Assert.That(_root.World.FallingHazards.Count, Is.EqualTo(1));
            Assert.That(_root.Loop.Definition.Perception, Is.Not.Null);
            Assert.That(_root.Loop.Protagonist, Is.EqualTo(DevelopmentContent.TestRoomPlayer), "The scene's player rig is the same TestFixture entity.");

            _root.Simulation.Tick(2);
            Assert.That(_root.Simulation.Now.Milliseconds, Is.EqualTo(2000), "One real second is one game second.");
        }

        [Test]
        public void CausalChainScene_EveryNewLoopStartsAtClockScaleOne()
        {
            _root = new CompositionRoot(DevelopmentContent.StartupFor(DevelopmentContent.CausalChainSceneName));
            _root.Simulation.SetTimeScale(20);
            _root.LoopTermination.Restart(_root.Loop.Protagonist);
            _root.Simulation.Tick(0);

            Assert.That(_root.TryAdvanceLoop(), Is.True, _root.LastTransition?.ToString());
            Assert.That(_root.Loop.Id.Sequence, Is.EqualTo(2));
            Assert.That(_root.Simulation.Clock.Scale, Is.EqualTo(1.0));
            Assert.That(_root.World.FallingHazards.Count, Is.EqualTo(1));
        }

        [Test]
        public void CausalChainScene_ALoadedLoopKeepsItsSavedClockScale()
        {
            _folder = Path.Combine(Path.GetTempPath(), "PastFutureStartup", Guid.NewGuid().ToString("N"));
            _root = new CompositionRoot(DevelopmentContent.StartupFor(DevelopmentContent.CausalChainSceneName));
            _root.UseSaveDirectory(_folder);
            _root.Simulation.SetTimeScale(3);
            _root.Simulation.Tick(1);
            Assert.That(_root.RequestSave(), Is.True);
            Assert.That(_root.ProcessSaveRequest().IsSaved, Is.True);

            Assert.That(_root.RequestLoad(), Is.True);
            Assert.That(_root.ProcessLoadRequest(), Is.True, _root.LastLoad?.ToString());
            Assert.That(_root.Simulation.Clock.Scale, Is.EqualTo(3.0));
            Assert.That(_root.Simulation.Now.Milliseconds, Is.EqualTo(3000));
        }

        [Test]
        public void DebugReport_DescribesClockHazardNpcsAppointmentAndTrace_WithoutChangingTheWorld()
        {
            _root = new CompositionRoot(DevelopmentContent.StartupFor(DevelopmentContent.CausalChainSceneName));
            _root.Simulation.Tick(1);
            var revision = _root.World.Revision;

            var text = DebugWorldReport.Describe(_root.Loop);
            Assert.That(text, Does.Contain("Day 1 07:00:01"));
            Assert.That(text, Does.Contain("x1"));
            Assert.That(text, Does.Contain("Hazard 900401: Armed"));
            Assert.That(text, Does.Contain("NPC 900301"));
            Assert.That(text, Does.Contain("NPC 900302"));
            Assert.That(text, Does.Contain("Appointment " + CausalChainPlayContent.AppointmentId + ": Scheduled"));
            Assert.That(text, Does.Contain("Trace nodes: 0"));
            Assert.That(_root.World.Revision, Is.EqualTo(revision));
            Assert.That(DebugWorldReport.OrderedTrace(_root.Loop).Any(), Is.False);
        }
    }
}
