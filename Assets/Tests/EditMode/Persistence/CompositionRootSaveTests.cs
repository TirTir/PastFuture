using System;
using System.IO;
using NUnit.Framework;
using PastFuture.Application.Persistence;
using PastFuture.Bootstrap;
using PastFuture.Domain.Loops;

namespace PastFuture.Tests.EditMode.Persistence
{
    // The composition root's save folder, requests and transition saves (ADR-590), without scenes. Handover ID 없음.
    [Category("Persistence")]
    public sealed class CompositionRootSaveTests
    {
        private string _root;
        private CompositionRoot _composition;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "PastFutureSaveTests", Guid.NewGuid().ToString("N"));
            _composition = new CompositionRoot();
        }

        [TearDown]
        public void TearDown()
        {
            _composition.Dispose();
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, true);
            }
        }

        [Test]
        public void WithoutASaveFolder_RequestsAreRefused_AndTransitionsAreNotSaved()
        {
            Assert.That((_composition.IsSavingAvailable, _composition.RequestSave(), _composition.RequestLoad()), Is.EqualTo((false, false, false)));
            _composition.LoopTermination.Restart(_composition.Loop.Protagonist);
            _composition.Simulation.Tick(0);

            Assert.That(_composition.TryAdvanceLoop(), Is.True);
            Assert.That(_composition.LastStartedSave, Is.Null);
            Assert.That(Directory.Exists(_root), Is.False);
        }

        [Test]
        public void ASaveRequest_IsCarriedOutAtTheBoundary_AndALoadReplacesTheSession()
        {
            _composition.UseSaveDirectory(_root);
            var session = _composition.Session;
            var loop = _composition.Loop;
            _composition.Simulation.Tick(0.5);
            var savedNow = _composition.Simulation.Now;

            Assert.That(_composition.RequestSave(), Is.True);
            _composition.LoopTermination.Restart(loop.Protagonist);
            Assert.That(_composition.ProcessSaveRequest(), Is.Null, "A waiting Command: not a stable boundary yet; the request waits.");
            _composition.Simulation.Tick(0);
            Assume.That(loop.IsTerminationRequested, Is.True);
            var saved = _composition.ProcessSaveRequest();
            Assert.That(saved?.IsSaved, Is.True, saved?.ToString());

            Assert.That(_composition.RequestLoad(), Is.True);
            Assert.That(_composition.ProcessLoadRequest(), Is.True, _composition.LastLoad?.ToString());

            Assert.That(_composition.Session, Is.Not.SameAs(session));
            Assert.That((_composition.Session.Id, _composition.Loop.Id, _composition.Loop.ExecutionGeneration), Is.EqualTo((session.Id, LoopId.First, 2L)));
            Assert.That(loop.IsActive, Is.False, "The old runtime is closed.");
            Assert.That(_composition.Simulation, Is.SameAs(_composition.Loop.Simulation));
            Assert.That(_composition.Session.IsLoopEnding, Is.True, "The save was taken after the restart was confirmed.");
            Assert.That(_composition.Simulation.Now, Is.EqualTo(savedNow));

            // The ended loop goes on to the next one with both transition saves, following the loaded generation.
            Assert.That(_composition.TryAdvanceLoop(), Is.True, _composition.LastTransition?.ToString());
            Assert.That((_composition.LastEndedSave?.Commit.Generation, _composition.LastStartedSave?.Commit.Generation),
                Is.EqualTo(((long?)saved.Commit.Generation + 1, (long?)saved.Commit.Generation + 2)), _composition.LastSave?.ToString());
            Assert.That(_composition.Loop.Id, Is.EqualTo(new LoopId(2)));
            Assert.That(_composition.ProcessLoadRequest(), Is.False, "No request is left.");
        }
    
        // ADR-607: F5 stops the development fast-forward first, so a save never keeps its ×1200 scale.
        [Test]
        public void ASaveRequest_StopsTheFastForward_SoTheSavedClockKeepsItsNormalScale()
        {
            _composition.UseSaveDirectory(_root);
            var scale = _composition.Simulation.Clock.Scale;
            Assert.That(_composition.ToggleFastForward(), Is.True, _composition.FastForward.LastStopReason);
            _composition.FastForward.BeforeTick(_composition.Loop, 0.05);
            Assert.That(_composition.Simulation.Clock.Scale, Is.EqualTo(PastFuture.Application.Simulation.DebugFastForward.Scale));
            Assert.That(_composition.RequestSave(), Is.True);
            Assert.That((_composition.IsFastForwarding, _composition.Simulation.Clock.Scale), Is.EqualTo((false, scale)));
            _composition.Simulation.Tick(0);
            var saved = _composition.ProcessSaveRequest();
            Assert.That(saved?.IsSaved, Is.True, saved?.ToString());
            Assert.That(_composition.ToggleFastForward(), Is.True);
            Assert.That(_composition.ToggleFastForward(), Is.False, "F4 again stops it");
            Assert.That(_composition.Simulation.Clock.Scale, Is.EqualTo(scale));
        }
    }
}
