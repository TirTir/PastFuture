using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Application.Entities;
using PastFuture.Application.Loops;
using PastFuture.Application.Persistence;
using PastFuture.Application.Player;
using PastFuture.Application.Prediction;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Investigation;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Perception;
using PastFuture.Domain.Player;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.Prediction
{
    // ADR-609. Shared unchanged with headless. Only the named LOOP_T050 / SAVE_T019 / T_015 have Handover IDs.
    [Category("Prediction")]
    public sealed class ProtagonistPredictionTests
    {
        private static readonly EntityId Player = new EntityId(900001), Npc = new EntityId(900002);
        private static readonly KnowledgeKey Sighting = new KnowledgeKey("Test.Prediction.VisibleArrival");
        private static readonly KnowledgeKey LaterSighting = new KnowledgeKey("Test.Prediction.LaterArrival");
        private const string VisibleText = "테스트 주민이 앞에 서 있었다.";
        private readonly ScheduledEventPayloadCodecs _codec = ScheduledEventPayloadCodecs.CreateDefault();
        private readonly List<SessionRuntime> _sessions = new List<SessionRuntime>();
        private string _folder;

        [SetUp] public void SetUp() => _folder = Path.Combine(Path.GetTempPath(), "PastFutureObserverPrediction", Guid.NewGuid().ToString("N"));

        [TearDown] public void TearDown()
        {
            foreach (var session in _sessions) session.Dispose();
            _sessions.Clear();
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        [Test]
        public void LOOP_T050_AnUnobservedNpcDeath_StaysPrivateAndLeavesTheActualWorldUntouched()
        {
            var session = Start(EmptyDefinition(Accident(Npc, 2500)));
            var actualEvents = new List<WorldEvent>();
            using (session.ActiveLoop.Simulation.SubscribeWorldEvents(actualEvents.Add))
            {
                var before = Fingerprint(session);
                var predictor = new PredictionSandbox(_codec);
                var raw = predictor.Predict(session, GameDuration.FromSeconds(10));
                var result = predictor.PredictForProtagonist(session, GameDuration.FromSeconds(10));
                Assert.That(raw.Observations.Single().Subject, Is.EqualTo(Npc), "The private accident really happened in the sandbox.");
                Assert.That(raw.Observations.Single().CauseKey, Is.Not.Empty);
                Assert.That(result.Status, Is.EqualTo(PredictionStatus.Completed));
                Assert.That(result.Fragments, Is.Empty);
                Assert.That(Fingerprint(session), Is.EqualTo(before));
                Assert.That(actualEvents, Is.Empty);
                Assert.That(session.ActiveLoop.World.Health.IsDead(Npc), Is.False);
            }
        }

        [Test]
        public void OwnDeath_IsOneUnverifiedFragment_WithoutTheCauseOrDuplicateLoopEnd()
        {
            var session = Start(EmptyDefinition(Accident(Player, 2500), Accident(Npc, 1500)));
            var before = Fingerprint(session);
            var result = Predict(session);
            Assert.That(result.Status, Is.EqualTo(PredictionStatus.LoopEnded));
            var fragment = result.Fragments.Single();
            Assert.That(fragment.Kind, Is.EqualTo(PredictedKnowledgeFragmentKind.OwnDeath));
            Assert.That(fragment.Time, Is.EqualTo(new GameTime(2500)));
            Assert.That(fragment.Key.IsValid, Is.False);
            Assert.That(fragment.Value, Is.Null);
            AssertPredictive(fragment);
            Assert.That(Fingerprint(session), Is.EqualTo(before));
        }

        [Test]
        public void ANewDirectExperience_MatchesTheActualObserversView_WithoutConfirmingItHere()
        {
            var session = Start(VisibleDefinition());
            var loop = session.ActiveLoop;
            var before = Fingerprint(session);
            var result = Predict(session);
            var fragment = result.Fragments.Single();
            Assert.That(fragment.Kind, Is.EqualTo(PredictedKnowledgeFragmentKind.DirectExperience));
            Assert.That(fragment.Key, Is.EqualTo(Sighting));
            Assert.That(fragment.Value, Is.EqualTo(VisibleText));
            AssertPredictive(fragment);
            Assert.That(Fingerprint(session), Is.EqualTo(before));
            Assert.That(loop.Knowledge.ForActor(Player).Reader.GetAll(), Is.Empty);

            RunTo(loop, new GameTime(10000));
            var actual = loop.Knowledge.ForActor(Player).Reader.GetClaims(Sighting).Single();
            Assert.That(actual.Verification, Is.EqualTo(KnowledgeVerification.DirectObservation));
            Assert.That((fragment.Value, fragment.Time.Milliseconds), Is.EqualTo((actual.Value, actual.OccurrenceTime)));
            Assert.That(result.Fragments.Count, Is.EqualTo(1), "Old returned values do not change when reality advances.");
        }

        [TestCase(1)]
        [TestCase(2)]
        public void DistanceOrOcclusion_PreventsFragments_EvenThoughTheNpcExperiencesItsArrival(int hidden)
        {
            var session = Start(VisibleDefinition(hidden));
            var before = Fingerprint(session);
            var result = Predict(session);
            Assert.That(result.Status, Is.EqualTo(PredictionStatus.Completed));
            Assert.That(result.Fragments, Is.Empty);
            Assert.That(Fingerprint(session), Is.EqualTo(before));
            RunTo(session.ActiveLoop, new GameTime(10000));
            Assert.That(session.ActiveLoop.Knowledge.ForActor(Npc).Reader.GetAll().Count, Is.GreaterThan(0));
            Assert.That(session.ActiveLoop.Knowledge.ForActor(Player).Reader.GetAll(), Is.Empty);
        }

        [Test]
        public void AnExperienceAlreadyKnownAtTheSource_IsNotReturnedAgain()
        {
            var session = Start(VisibleDefinition(twoStops: true));
            RunTo(session.ActiveLoop, new GameTime(5000));
            Assert.That(session.ActiveLoop.Knowledge.ForActor(Player).Reader.GetClaims(Sighting).Count, Is.EqualTo(1));
            var before = Fingerprint(session);
            var result = Predict(session);
            Assert.That(result.Fragments.Single().Key, Is.EqualTo(LaterSighting));
            Assert.That(Fingerprint(session), Is.EqualTo(before));
        }

        [Test]
        public void DeliveredButUnreadPrivateBody_AndAnUnverifiedAssertion_AreNotFragments()
        {
            var session = Start(EmptyDefinition());
            var loop = session.ActiveLoop;
            var sender = loop.Knowledge.ForActor(Npc);
            var player = loop.Knowledge.ForActor(Player);
            var secret = new KnowledgeKey("Test.Prediction.Private");
            Execute(loop, sender.Assert(secret, "PRIVATE_BODY", KnowledgeTemporalScope.CurrentLoop, 0));
            Execute(loop, player.Assert(new KnowledgeKey("Test.Prediction.Guess"), "UNVERIFIED", KnowledgeTemporalScope.CurrentLoop, 0));
            Execute(loop, sender.Send(Player, sender.Reader.GetClaims(secret).Single(), GameDuration.FromSeconds(2)));
            var before = Fingerprint(session);
            var result = Predict(session);
            Assert.That(result.Fragments, Is.Empty);
            Assert.That(Fingerprint(session), Is.EqualTo(before));
            RunTo(loop, new GameTime(10000));
            Assert.That(player.Inbox.Messages.Count, Is.EqualTo(1), "Delivery was real, but no read occurred.");
            Assert.That(player.Reader.GetClaims(secret), Is.Empty);
        }

        [Test]
        public void MainScenario_UsesTheSameRoutineAndSighting_WithoutImportingMoneyNotesOrKnowledge()
        {
            var session = Start(MainScenarioContent.CreateSessionDefinition());
            var loop = session.ActiveLoop;
            // Logical fixture choice only: AB_004 has no initial physical request; this does not expose it in the UI.
            Execute(loop, loop.Abilities.Select(loop.Protagonist, new EntityId(104)));
            MoveMainPlayer(loop, new WorldPosition(0, 0, -10));
            RunTo(loop, GameTime.At(1, 7, 2));
            var before = Fingerprint(session);
            var result = new PredictionSandbox(_codec).PredictForProtagonist(session, PredictionSandbox.MaxHorizon);
            var fragment = result.Fragments.Single();
            Assert.That(fragment.Key, Is.EqualTo(TestMysteryContent.SightingKey));
            Assert.That(fragment.Value, Is.EqualTo(TestMysteryContent.SightingText));
            Assert.That(fragment.Time, Is.EqualTo(GameTime.At(1, 7, 11, 1)), "The phase-5 departure decision runs as a Command at the next boundary.");
            Assert.That(Fingerprint(session), Is.EqualTo(before));
            using (var journal = session.OpenJournal(loop.Protagonist))
            {
                Assert.That(journal.Current, Is.Empty);
                Assert.That(journal.Evidence, Is.Empty);
            }
            Assert.That(Predict(session).Fragments, Is.Empty, "A 10-second horizon cannot reveal a later sighting.");
            RunTo(loop, GameTime.At(1, 7, 12));
            Assert.That(fragment.Time.Milliseconds,
                Is.EqualTo(loop.Knowledge.ForActor(loop.Protagonist).Reader.GetClaims(TestMysteryContent.SightingKey).Single().OccurrenceTime));
        }

        [Test]
        public void PartialBudget_KeepsTheObservedFragmentAndTheIncompleteStatus()
        {
            var session = Start(VisibleDefinition());
            var result = new PredictionSandbox(_codec, 5).PredictForProtagonist(session, GameDuration.FromMinutes(1));
            Assert.That(result.Status, Is.EqualTo(PredictionStatus.BudgetExceeded));
            Assert.That(result.Boundaries, Is.EqualTo(5));
            Assert.That(result.ReachedTime, Is.LessThan(result.Source.Time + result.Horizon));
            Assert.That(result.Fragments.Single().Value, Is.EqualTo(VisibleText));
        }

        [Test]
        public void AFaultAfterAnAllowedExperience_RemovesAllFragmentsAndPrivateExceptionText()
        {
            var broken = new ScheduledEventDefinition(TestFatalAccident.EventType, new GameTime(5000), 0, null, "PRIVATE_BROKEN_EVENT");
            var session = Start(VisibleDefinition(events: new[] { broken }));
            var before = Fingerprint(session);
            var raw = new PredictionSandbox(_codec).Predict(session, GameDuration.FromSeconds(10));
            Assert.That(raw.Status, Is.EqualTo(PredictionStatus.Faulted));
            Assert.That(raw.Fault, Is.Not.Empty);
            var result = Predict(session);
            Assert.That(result.Status, Is.EqualTo(PredictionStatus.Faulted));
            Assert.That(result.ReachedTime, Is.GreaterThan(new GameTime(2000)), "The permitted experience preceded the fault.");
            Assert.That(result.Fragments, Is.Empty);
            Assert.That(result.ToString(), Does.Not.Contain(nameof(TestFatalAccidentPayload)));
            Assert.That(result.ToString(), Does.Not.Contain("PRIVATE"));
            Assert.That(Fingerprint(session), Is.EqualTo(before));
        }

        [Test]
        public void PhysicsUnavailable_RemainsExplicitAndDoesNotTurnIntoASafetyStatement()
        {
            var session = Start(CausalChainTestContent.CreateSession());
            var before = Fingerprint(session);
            var result = Predict(session);
            Assert.That(result.Status, Is.EqualTo(PredictionStatus.PhysicsUnavailable));
            Assert.That(result.Assumptions, Does.Contain(PredictionAssumptions.NoPhysics));
            Assert.That(result.Fragments, Is.Empty);
            Assert.That(Fingerprint(session), Is.EqualTo(before));
        }

        [Test]
        public void TheChoiceHold_IsPreservedAndProducesNoFragments()
        {
            var session = Start(MainScenarioContent.CreateSessionDefinition());
            var before = Fingerprint(session);
            var result = Predict(session);
            Assert.That(result.Status, Is.EqualTo(PredictionStatus.TimeHeld));
            Assert.That(result.ReachedTime, Is.EqualTo(GameTime.Start));
            Assert.That(result.Fragments, Is.Empty);
            Assert.That(Fingerprint(session), Is.EqualTo(before));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void NoActiveLoop_PendingCommand_AndEndedLoop_AreRefused(int state)
        {
            var session = new SessionRuntime(new SessionId(Guid.NewGuid()), EmptyDefinition());
            _sessions.Add(session);
            var expected = PredictionRefusal.NoActiveLoop;
            if (state != 0)
            {
                var loop = session.StartFirstLoop();
                loop.Simulation.SetTimeScale(1);
                loop.Termination.DebugKill(state == 1 ? Npc : Player);
                expected = PredictionRefusal.NotAtSafePoint;
                if (state == 2) { loop.Simulation.Tick(0); expected = PredictionRefusal.LoopEnded; }
            }
            var result = Predict(session);
            Assert.That((result.Status, result.Refusal, result.Id), Is.EqualTo((PredictionStatus.Refused, expected, 0L)));
            Assert.That(result.Fragments, Is.Empty);
        }

        [TestCase(0)]
        [TestCase(1500)]
        [TestCase(601000)]
        public void InvalidHorizons_AreRefusedBeforeRunning(long milliseconds)
        {
            var session = Start(EmptyDefinition());
            var before = Fingerprint(session);
            Assert.That(Failure(() => new PredictionSandbox(_codec).PredictForProtagonist(session, new GameDuration(milliseconds))), Is.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(Fingerprint(session), Is.EqualTo(before));
        }

        [Test]
        public void NullSession_AndNullFreshnessLoop_AreRejected()
        {
            Assert.That(Failure(() => new PredictionSandbox(_codec).PredictForProtagonist(null, GameDuration.FromSeconds(10))), Is.TypeOf<ArgumentNullException>());
            Assert.That(Failure(() => Predict(Start(EmptyDefinition())).CheckFreshness(null)), Is.TypeOf<ArgumentNullException>());
        }

        [Test]
        public void T_015_TimeOrWorldChanges_InvalidateThePreviousPredictionWithoutChangingItsValues()
        {
            var session = Start(EmptyDefinition());
            var loop = session.ActiveLoop;
            var result = Predict(session);
            Assert.That(result.CheckFreshness(loop), Is.EqualTo(PredictionFreshness.Current));
            loop.Simulation.Tick(1);
            Assert.That(result.CheckFreshness(loop), Is.EqualTo(PredictionFreshness.TimeMoved));
            result = Predict(session);
            Execute(loop, loop.Termination.DebugKill(Npc));
            Assert.That(result.CheckFreshness(loop), Is.EqualTo(PredictionFreshness.WorldChanged));
            Assert.That(result.Fragments, Is.Empty);
        }

        [Test]
        public void T_015_FileLoadNextLoopAndOtherSession_InvalidateTheSource()
        {
            var session = Start(EmptyDefinition());
            var result = Predict(session);
            var store = new FileSessionSaveStore(_folder, session.Id);
            Assert.That(new SessionSaveService(store, _codec).Save(session, SaveReasons.Manual).IsSaved, Is.True);
            var load = SessionSaveService.Load(store, session.Definition, _codec);
            Assert.That(load.Succeeded, Is.True, load.ToString());
            _sessions.Add(load.Session);
            Assert.That(result.CheckFreshness(load.Session.ActiveLoop), Is.EqualTo(PredictionFreshness.OtherExecutionGeneration));
            Execute(session.ActiveLoop, session.ActiveLoop.Termination.Restart(Player));
            Assert.That(session.AdvanceToNextLoop().Succeeded, Is.True);
            Assert.That(result.CheckFreshness(session.ActiveLoop), Is.EqualTo(PredictionFreshness.OtherLoop));
            Assert.That(result.CheckFreshness(Start(EmptyDefinition()).ActiveLoop), Is.EqualTo(PredictionFreshness.OtherSession));
        }

        [Test]
        public void SAVE_T019_PredictedKnowledgeAndDeath_AreAbsentFromTheActualFileSnapshot()
        {
            var session = Start(VisibleDefinition(events: new[] { Accident(Player, 5000) }));
            var before = Fingerprint(session);
            var result = Predict(session);
            Assert.That(result.Fragments.Count, Is.EqualTo(2));
            var store = new FileSessionSaveStore(_folder, session.Id);
            Assert.That(new SessionSaveService(store, _codec).Save(session, SaveReasons.Manual).IsSaved, Is.True);
            var load = SessionSaveService.Load(store, session.Definition, _codec);
            Assert.That(load.Succeeded, Is.True, load.ToString());
            _sessions.Add(load.Session);
            Assert.That(Fingerprint(session), Is.EqualTo(before));
            Assert.That(load.Session.ActiveLoop.Knowledge.ForActor(Player).Reader.GetAll(), Is.Empty);
            Assert.That(load.Session.ActiveLoop.World.Health.IsDead(Player), Is.False);
            Assert.That(load.Read.Snapshot.ActiveLoop.World.Deaths, Is.Empty);
        }

        [Test]
        public void ResultCollectionsAndFragments_AreImmutableAndExposeOnlyValues()
        {
            var result = Predict(Start(VisibleDefinition()));
            var fragment = result.Fragments.Single();
            Assert.That(Failure(() => ((IList<PredictedKnowledgeFragment>)result.Fragments).Clear()), Is.TypeOf<NotSupportedException>());
            Assert.That(Failure(() => ((IList<string>)result.Assumptions)[0] = "MUTATED"), Is.TypeOf<NotSupportedException>());
            foreach (var type in new[] { typeof(ProtagonistPredictionResult), typeof(PredictedKnowledgeFragment) })
            {
                Assert.That(type.IsSealed, Is.True);
                Assert.That(type.GetConstructors(), Is.Empty, "Only the observer boundary constructs these values.");
                foreach (var property in type.GetProperties())
                {
                    Assert.That(property.SetMethod, Is.Null, property.Name);
                    Assert.That(property.PropertyType == typeof(PredictionResult) || property.PropertyType == typeof(KnownClaimView)
                        || property.PropertyType == typeof(ObserverKnowledgeReader) || property.PropertyType == typeof(LoopRuntime)
                        || property.PropertyType == typeof(RuntimeWorldState), Is.False, property.Name);
                    Assert.That(new[] { "Fault", "CauseKey", "ClaimId", "ObservationId", "Speaker", "Target" }, Does.Not.Contain(property.Name));
                }
            }
            Assert.That(result.Fragments.Single(), Is.SameAs(fragment));
        }

        [Test]
        public void RepeatedRunsShareTheEngineAndIdSequence_WithoutChangingEarlierResultsOrTheActualWorld()
        {
            var session = Start(VisibleDefinition());
            var before = Fingerprint(session);
            var predictor = new PredictionSandbox(_codec);
            var first = predictor.PredictForProtagonist(session, GameDuration.FromSeconds(10));
            var raw = predictor.Predict(session, GameDuration.FromSeconds(10));
            var next = predictor.PredictForProtagonist(session, GameDuration.FromSeconds(10));
            Assert.That(new[] { first.Id, raw.Id, next.Id }, Is.EqualTo(new long[] { 1, 2, 3 }));
            Assert.That((next.Status, next.ReachedTime, next.Boundaries), Is.EqualTo((raw.Status, raw.ReachedTime, raw.Boundaries)));
            Assert.That(next.Fragments.Single().Value, Is.EqualTo(first.Fragments.Single().Value));
            Assert.That(next.Fragments.Single(), Is.Not.SameAs(first.Fragments.Single()));
            Assert.That(next.Assumptions, Is.EqualTo(PredictionAssumptions.All));
            Assert.That(Fingerprint(session), Is.EqualTo(before));
        }

        private static Exception Failure(Action action)
        {
            try { action(); return null; }
            catch (Exception e) { return e; }
        }

        private SessionRuntime Start(SessionDefinition definition)
        {
            var session = SessionRuntime.CreateNew(definition);
            _sessions.Add(session);
            session.StartFirstLoop().Simulation.SetTimeScale(1);
            return session;
        }

        private ProtagonistPredictionResult Predict(SessionRuntime session) =>
            new PredictionSandbox(_codec).PredictForProtagonist(session, GameDuration.FromSeconds(10));

        private static SessionDefinition EmptyDefinition(params ScheduledEventDefinition[] events) => new SessionDefinition(
            new ContentVersion("PastFuture.Test.ObserverPrediction", 1),
            new LoopDefinition("Loop.Test.ObserverPrediction", Player, AbilitySelectionPolicy.NotOfferedTestOnly,
                null, events, new[] { Npc }));

        private static SessionDefinition VisibleDefinition(int hidden = 0, ScheduledEventDefinition[] events = null, bool twoStops = false)
        {
            var destination = new WorldPosition(0, 0, hidden == 1 ? 50 : 5);
            var walls = hidden == 2 ? new[] { new OccluderBox(new WorldPosition(-2, 0, 2), new WorldPosition(2, 3, 3)) } : Array.Empty<OccluderBox>();
            var steps = new List<NpcRoutineStep>
            {
                new NpcRoutineStep("Test.Prediction.Wait", new GameTime(1000), destination, GameDuration.FromSeconds(1),
                    twoStops ? GameDuration.FromSeconds(1) : GameDuration.FromMinutes(1)),
            };
            var profile = new PerceptionProfile(15, 1.6f, 1, walls, 0);
            var sightings = new List<SightingDefinition> { new SightingDefinition(Npc, 0, Sighting, VisibleText, profile) };
            if (twoStops)
            {
                steps.Add(new NpcRoutineStep("Test.Prediction.Return", new GameTime(6000), destination, GameDuration.FromSeconds(1), GameDuration.FromMinutes(1)));
                sightings.Add(new SightingDefinition(Npc, 1, LaterSighting, "테스트 주민이 다시 도착했다.", profile));
            }
            var routine = new NpcRoutineDefinition("Test.Prediction.Arrival", Npc, destination, steps);
            return new SessionDefinition(new ContentVersion("PastFuture.Test.ObserverPrediction.Visible", 1),
                new LoopDefinition("Loop.Test.ObserverPrediction.Visible", Player, AbilitySelectionPolicy.NotOfferedTestOnly,
                    null, events, new[] { Npc }, new[] { routine }, playerStart: PlayerPose.At(new WorldPosition(0, 0, 0)),
                    investigation: new InvestigationDefinition(null, null, sightings)));
        }

        private static ScheduledEventDefinition Accident(EntityId victim, long time) =>
            new ScheduledEventDefinition(TestFatalAccident.EventType, new GameTime(time), 0, new TestFatalAccidentPayload(victim), "Test.Prediction.Death." + victim);

        private static void RunTo(LoopRuntime loop, GameTime target)
        {
            for (var i = 0; loop.Simulation.Now < target && !loop.Simulation.IsFinal && i < 1000; i++)
                loop.Simulation.Tick(Math.Min(30, (target - loop.Simulation.Now).Milliseconds / 1000.0));
            Assert.That(loop.Simulation.Now, Is.EqualTo(target));
        }

        private static void Execute(LoopRuntime loop, CommandSubmission command)
        {
            Assert.That(command.IsAccepted, Is.True, command.ToString());
            loop.Simulation.Tick(0);
            Assert.That(loop.Simulation.TryGetReceipt(command.Id, out var receipt), Is.True);
            Assert.That(receipt.IsCompleted, Is.True, receipt.ToString());
        }

        private static void AssertPredictive(PredictedKnowledgeFragment fragment)
        {
            Assert.That(fragment.Classification, Is.EqualTo(KnowledgeClassification.Predictive));
            Assert.That(fragment.Scope, Is.EqualTo(KnowledgeTemporalScope.Predictive));
            Assert.That(fragment.Verification, Is.EqualTo(KnowledgeVerification.Unverified));
        }

        private sealed class View : IEntityPresentation
        {
            public EntityId EntityId => MainScenarioContent.Protagonist;
            public string DebugName => "Test observer";
        }

        private static void MoveMainPlayer(LoopRuntime loop, WorldPosition position)
        {
            var registry = new EntityPresentationRegistry();
            Assert.That(registry.TryBind(loop.Protagonist, new View(), out var binding), Is.EqualTo(BindResult.Bound));
            Execute(loop, loop.PlayerPoses.Observe(new PlayerPoseObservation(loop.PlayerPoses.Context, binding,
                loop.PlayerPoses.IssueSequence(), PlayerPose.At(position)), registry));
        }

        private string Fingerprint(SessionRuntime session)
        {
            var loop = session.ActiveLoop;
            var simulation = loop.Simulation;
            var clock = simulation.Clock;
            return string.Join("|", Convert.ToBase64String(SaveJson.ToBytes(SessionSnapshots.Capture(session, _codec))),
                clock.CommittedTime, clock.PendingTimeBudget, clock.FractionalRemainder, clock.TickIndex, clock.HoldCount, clock.PauseCount,
                simulation.ExecutionSequence, simulation.BoundaryCount, simulation.ReceiptCount, simulation.SubscriberCount,
                simulation.RegistrationCount, simulation.PendingCommandCount, simulation.LastIssuedCommandId, simulation.LastCommandSequence,
                simulation.UndeliveredEventCount, loop.World.Ids.NextValue, loop.World.LastEventSequence,
                session.NextLoopSequence, session.NextTransitionId, session.Archive.Count);
        }
    }
}
