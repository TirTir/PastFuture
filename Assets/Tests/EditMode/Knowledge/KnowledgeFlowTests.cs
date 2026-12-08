using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Application.Knowledge;
using PastFuture.Application.Loops;
using PastFuture.Application.Persistence;
using PastFuture.Application.Prediction;
using PastFuture.Domain.Communication;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.Knowledge
{
    // ADR-594. Handover ID 없음. Same source runs in Unity NUnit 3 and headless NUnit 4.
    public sealed class KnowledgeFlowTests
    {
        private static readonly SessionId FixedSession = new SessionId(new Guid("44444444-0000-0000-0000-000000000001"));
        private static readonly EntityId A = NpcRoutineTestContent.FirstNpc;
        private static readonly EntityId B = NpcRoutineTestContent.SecondNpc;
        private static readonly EntityId Player = NpcRoutineTestContent.Player;
        private static readonly KnowledgeKey Arrival = ClaimOperations.ArrivalKey(A, 0);
        private readonly ScheduledEventPayloadCodecs _codec = ScheduledEventPayloadCodecs.CreateDefault();
        private string _folder;
        [SetUp] public void SetUp() => _folder = Path.Combine(Path.GetTempPath(), "PastFutureKnowledgeFlow", Guid.NewGuid().ToString("N"));
        [TearDown] public void TearDown() { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); }

        private static SessionRuntime Create(int seconds = 8)
        {
            var session = new SessionRuntime(FixedSession, NpcRoutineTestContent.CreateSession());
            session.StartFirstLoop().Simulation.SetTimeScale(1);
            session.ActiveLoop.Simulation.Tick(seconds);
            return session;
        }
        private static KnowledgeAgent Agent(SessionRuntime session, EntityId actor) => session.ActiveLoop.Knowledge.ForActor(actor);
        private static CommandReceipt Execute(SessionRuntime session, CommandSubmission submitted, bool success = true)
        {
            Assert.That(submitted.Status, Is.EqualTo(CommandSubmissionStatus.Queued));
            session.ActiveLoop.Simulation.Tick(0);
            Assert.That(session.ActiveLoop.Simulation.TryGetReceipt(submitted.Id, out var receipt), Is.True);
            if (success) Assert.That(receipt.Status, Is.EqualTo(CommandResultStatus.Completed), receipt.ToString());
            return receipt;
        }
        private static long Send(SessionRuntime session, EntityId from, EntityId to, KnowledgeKey key, long delay = 2500)
        {
            var sender = Agent(session, from);
            Execute(session, sender.Send(to, sender.Reader.GetClaims(key).Last(), new GameDuration(delay)));
            return Agent(session, to).Inbox.Messages.Last().Id;
        }
        private static void Read(SessionRuntime session, EntityId owner, long message)
        {
            var agent = Agent(session, owner);
            Execute(session, agent.Read(agent.Inbox.Messages.Single(m => m.Id == message)));
        }
        private byte[] World(SessionRuntime session) => SaveJson.ToBytes(WorldSnapshot.Capture(session.ActiveLoop.World, _codec));
        private byte[] Fingerprint(SessionRuntime session) => SaveJson.ToBytes(SessionSnapshots.Capture(session, _codec));
        private static Exception Failure(Action action) { try { action(); return null; } catch (Exception error) { return error; } }

        [Test]
        public void SelfArrival_WhenActuallyCompleted_IsKnownOnlyToTheActor()
        {
            using var session = Create();
            var known = Agent(session, A).Reader.GetClaims(Arrival).Single();
            Assert.That((known.Value, known.OccurrenceTime, known.Verification, known.Speaker), Is.EqualTo(("9,0,0", 7500L, KnowledgeVerification.DirectObservation, A)));
            Assert.That(Agent(session, B).Reader.Knows(Arrival), Is.False);
            Assert.That(Agent(session, Player).Reader.GetClaims(Arrival), Is.Empty);
            var data = SessionSnapshots.Capture(session, _codec).ActiveLoop.World;
            Assert.That(data.KnowledgeSources.Observations.Length, Is.EqualTo(2));
            Assert.That(data.KnowledgeSources.Claims.Single(c => c.Id == known.ClaimId).ObservationId, Is.GreaterThan(0));
        }

        [Test]
        public void Communication_WhenDeliveredButUnread_DoesNotGrantKnowledge()
        {
            using var session = Create();
            var id = Send(session, A, B, Arrival);
            var recipient = Agent(session, B);
            Assert.That(recipient.Inbox.Messages.Single().Status, Is.EqualTo(MessageStatus.Sent));
            var early = Execute(session, recipient.Read(recipient.Inbox.Messages.Single()), false);
            Assert.That(early.Violation, Is.EqualTo(WorldRuleViolation.MessageNotDelivered));
            session.ActiveLoop.Simulation.Tick(3);
            Assert.That(recipient.Inbox.Messages.Single().DeliveredAt.Value.Milliseconds, Is.EqualTo(10500));
            Assert.That(recipient.Reader.Knows(Arrival), Is.False);
            Assert.That(recipient.Reader.GetClaims(Arrival), Is.Empty);
            Read(session, B, id);
            var reported = recipient.Reader.GetClaims(Arrival).Single();
            Assert.That((reported.Value, reported.Verification, reported.Speaker, reported.OccurrenceTime), Is.EqualTo(("9,0,0", KnowledgeVerification.Reported, A, 7500L)));
            Assert.That(Agent(session, Player).Reader.Knows(Arrival), Is.False);
            var before = World(session);
            Read(session, B, id);
            Assert.That(World(session), Is.EqualTo(before), "Reading the same message must not create a second claim.");
        }

        [Test]
        public void ObserverQueries_WithAnotherActorsMessage_DoNotExposeBodyOrProvenance()
        {
            using var session = Create();
            Send(session, A, B, Arrival);
            var b = Agent(session, B);
            var player = Agent(session, Player);
            Assert.That(player.Inbox.Messages, Is.Empty);
            Assert.That(player.Read(b.Inbox.Messages.Single()).Rejection, Is.EqualTo(CommandRejection.InvalidPayload));
            Assert.That(typeof(MessageView).GetProperties().Select(p => p.Name), Does.Not.Contain("ClaimId"));
            Assert.That(typeof(MessageView).GetProperties().Select(p => p.Name), Does.Not.Contain("Value"));
            foreach (var hidden in new[] { "RootId", "ParentId", "ObservationId", "Source" })
                Assert.That(typeof(KnownClaimView).GetProperties().Select(p => p.Name), Does.Not.Contain(hidden));
            var receipt = Execute(session, session.ActiveLoop.Simulation.Submit(CommandSource.Player, Player, new ReadMessageCommand(b.Inbox.Messages.Single().Id)), false);
            Assert.That(receipt.Violation, Is.EqualTo(WorldRuleViolation.NotMessageRecipient));
        }

        [Test]
        public void Sending_WhenTheClaimIsUnknown_IsRejectedWithoutWorldChanges()
        {
            using var session = Create();
            var before = World(session);
            var claim = Agent(session, A).Reader.GetClaims(Arrival).Single();
            var receipt = Execute(session, session.ActiveLoop.Simulation.Submit(CommandSource.Npc, B, new SendClaimCommand(Player, claim.ClaimId, GameDuration.FromSeconds(1))), false);
            Assert.That(receipt.Violation, Is.EqualTo(WorldRuleViolation.ClaimNotKnown));
            Assert.That(Agent(session, B).Send(Player, claim, GameDuration.FromSeconds(1)).Rejection, Is.EqualTo(CommandRejection.InvalidPayload));
            Assert.That(World(session), Is.EqualTo(before));
        }

        [Test]
        public void Forwarding_WhenTheRootIsShared_PreservesBothAcquisitionsAndTheCommonSource()
        {
            using var session = Create();
            var toB = Send(session, A, B, Arrival);
            var direct = Send(session, A, Player, Arrival);
            session.ActiveLoop.Simulation.Tick(3);
            Read(session, B, toB); Read(session, Player, direct);
            var forwarded = Send(session, B, Player, Arrival, 1000);
            session.ActiveLoop.Simulation.Tick(1);
            Read(session, Player, forwarded);
            var claims = Agent(session, Player).Reader.GetClaims(Arrival);
            Assert.That(claims.Count, Is.EqualTo(2));
            Assert.That(claims.Select(c => c.Speaker), Is.EqualTo(new[] { A, B }));
            Assert.That(claims.Select(c => c.Verification), Is.All.EqualTo(KnowledgeVerification.Reported));
            var data = SessionSnapshots.Capture(session, _codec).ActiveLoop.World;
            var inheritedRoots = data.KnowledgeSources.Claims.Where(c => claims.Any(k => k.ClaimId == c.Id)).Select(c => c.RootId).Distinct();
            Assert.That(inheritedRoots.Count(), Is.EqualTo(1), "Two paths are not two independent observations.");
            Assert.That(session.ActiveLoop.World.Knowledge.TryGet(Player, Arrival, out var first), Is.True);
            Assert.That(first.ClaimId, Is.EqualTo(claims[0].ClaimId), "The legacy first-acquisition query remains stable.");
        }

        [Test]
        public void ConflictingStatements_WhenBothAreRead_AreRetainedWithoutChoosingTheTruth()
        {
            using var session = Create(0);
            var key = new KnowledgeKey("Test.Witness.Statement");
            Execute(session, Agent(session, A).Assert(key, "yes", KnowledgeTemporalScope.CurrentLoop, 0));
            Execute(session, Agent(session, B).Assert(key, "no", KnowledgeTemporalScope.CurrentLoop, 0));
            Assert.That(Agent(session, A).Reader.GetClaims(key).Single().Verification, Is.EqualTo(KnowledgeVerification.Unverified));
            var a = Send(session, A, Player, key, 1000); var b = Send(session, B, Player, key, 1000);
            session.ActiveLoop.Simulation.Tick(1);
            Read(session, Player, a); Read(session, Player, b);
            Assert.That(Agent(session, Player).Reader.GetClaims(key).Select(c => c.Value), Is.EqualTo(new[] { "yes", "no" }));
            Assert.That(Agent(session, Player).Reader.GetClaims(key).Select(c => c.Verification), Is.All.EqualTo(KnowledgeVerification.Reported));
        }

        [TestCase(KnowledgeTemporalScope.Historical, -1000000L, true)]
        [TestCase(KnowledgeTemporalScope.Predictive, 1000000L, true)]
        [TestCase(KnowledgeTemporalScope.CurrentLoop, -1L, false)]
        [TestCase(KnowledgeTemporalScope.Historical, 1L, false)]
        [TestCase(KnowledgeTemporalScope.CurrentLoop, 1000L, false)]
        public void Assertion_WithTemporalScope_ValidatesOccurrenceTime(KnowledgeTemporalScope scope, long time, bool valid)
        {
            using var session = Create(0);
            var key = new KnowledgeKey("Test.Temporal.Statement");
            var receipt = Execute(session, Agent(session, A).Assert(key, "statement", scope, time), valid);
            Assert.That(Agent(session, A).Reader.Knows(key), Is.EqualTo(valid));
            if (!valid) Assert.That(receipt.Violation, Is.EqualTo(WorldRuleViolation.InvalidClaim));
        }

        [TestCase(MessageStatus.Sent)]
        [TestCase(MessageStatus.Delivered)]
        [TestCase(MessageStatus.Read)]
        public void FileSaveLoad_AtEachCommunicationStage_ResumesWithoutDuplicateAcquisition(MessageStatus state)
        {
            using var session = Create();
            var id = Send(session, A, B, Arrival);
            if (state != MessageStatus.Sent) session.ActiveLoop.Simulation.Tick(3);
            if (state == MessageStatus.Read) Read(session, B, id);
            var store = new FileSessionSaveStore(_folder, FixedSession);
            Assert.That(store.Commit(SessionSnapshots.Capture(session, _codec), SaveReasons.Manual, 0).IsCommitted, Is.True);
            var read = store.LoadCurrent();
            Assert.That(read.Status, Is.EqualTo(SaveLoadStatus.Loaded));
            using var loaded = SessionSnapshots.Restore(read.Snapshot, session.Definition, _codec);
            Assert.That(World(loaded), Is.EqualTo(World(session)));
            Assert.That(Agent(loaded, B).Inbox.Messages.Single().Status, Is.EqualTo(state));
            Assert.That(Agent(loaded, B).Reader.Knows(Arrival), Is.EqualTo(state == MessageStatus.Read));
            session.ActiveLoop.Simulation.Tick(30); loaded.ActiveLoop.Simulation.Tick(30);
            Read(session, B, id); Read(loaded, B, id);
            Assert.That(World(loaded), Is.EqualTo(World(session)));
            Assert.That(Agent(loaded, B).Reader.GetClaims(Arrival).Count, Is.EqualTo(1));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void Delivery_AfterActorDeath_FailsOnlyWhenTheRecipientDied(bool recipient)
        {
            using var session = Create();
            Send(session, A, B, Arrival);
            Execute(session, session.ActiveLoop.Termination.DebugKill(recipient ? B : A));
            session.ActiveLoop.Simulation.Tick(3);
            Assert.That(Agent(session, B).Inbox.Messages.Single().Status, Is.EqualTo(recipient ? MessageStatus.Failed : MessageStatus.Delivered));
            if (recipient) Assert.That(Agent(session, B).Read(Agent(session, B).Inbox.Messages.Single()).Rejection, Is.EqualTo(CommandRejection.ActorDead));
            else { Read(session, B, 1); Assert.That(Agent(session, B).Reader.GetClaims(Arrival).Single().Speaker, Is.EqualTo(A)); }
            using var restored = SessionSnapshots.Restore(SessionSnapshots.Capture(session, _codec), session.Definition, _codec);
            Assert.That(World(restored), Is.EqualTo(World(session)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Transaction_WhenSendOrReadIsRolledBack_RestoresAllStoresAndAllocators(bool reading)
        {
            using var session = Create();
            var claim = Agent(session, A).Reader.GetClaims(Arrival).Single();
            if (reading) { Send(session, A, B, Arrival); session.ActiveLoop.Simulation.Tick(3); }
            var before = World(session);
            var simulation = session.ActiveLoop.Simulation;
            var change = simulation.BeginChange().Add(reading ? CommunicationOperations.Read(B, 1) : CommunicationOperations.Send(A, B, claim.ClaimId, GameDuration.FromSeconds(1)))
                .Add(KnowledgeOperations.Learn(new EntityId(900999), new KnowledgeKey("Test.Invalid"), KnowledgeChannel.Observation, KnowledgeClassification.LoopSpecific));
            Assert.That(simulation.Commit(change.Build()).Violation, Is.EqualTo(WorldRuleViolation.InvalidActor));
            Assert.That(World(session), Is.EqualTo(before));
        }

        [Test]
        public void Restart_AfterPlayerAcquisition_PreservesClaimValuesAndProvenanceOnlyInTheArchive()
        {
            using var session = Create();
            Send(session, A, Player, Arrival); session.ActiveLoop.Simulation.Tick(3); Read(session, Player, 1);
            var old = session.ActiveLoop;
            var oldClaim = Agent(session, A).Reader.GetClaims(Arrival).Single();
            Execute(session, old.Termination.Restart(Player));
            Assert.That(session.AdvanceToNextLoop().Succeeded, Is.True);
            var remembered = session.PersistentKnowledge.GetByKey(Arrival).Single();
            Assert.That(remembered.OriginLoop, Is.EqualTo(old.Id));
            Assert.That(remembered.Claims.Single().Claim.Value, Is.EqualTo("9,0,0"));
            Assert.That(remembered.Claims.Single().Chain.Count, Is.EqualTo(2));
            Assert.That(remembered.Claims.Single().Observation.Time.Milliseconds, Is.EqualTo(7500));
            Assert.That(Agent(session, Player).Reader.Knows(Arrival), Is.False);
            Assert.That(Agent(session, B).Reader.Knows(Arrival), Is.False);
            Assert.That(Agent(session, Player).Past.GetClaims(Arrival).Single().Value, Is.EqualTo("9,0,0"));
            Assert.That(Agent(session, Player).Past.GetClaims(Arrival).Single().IsCurrentConfirmation, Is.False);
            Assert.That(Agent(session, B).Past.Remembers(Arrival), Is.False);
            Assert.That(Agent(session, B).Past.GetClaims(Arrival), Is.Empty);
            Assert.That(Agent(session, B).Inbox.Messages, Is.Empty);
            Assert.That(Agent(session, A).Send(Player, oldClaim, GameDuration.FromSeconds(1)).Rejection, Is.EqualTo(CommandRejection.InvalidPayload));
            using var loaded = SessionSnapshots.Restore(SessionSnapshots.Capture(session, _codec), session.Definition, _codec);
            Assert.That(loaded.PersistentKnowledge.GetByKey(Arrival).Single().Claims.Single().Claim.Value, Is.EqualTo("9,0,0"));
            Assert.That(Agent(loaded, Player).Reader.Knows(Arrival), Is.False);
        }

        [Test]
        public void Loading_AfterCommunication_RejectsOldGenerationViewsAndServices()
        {
            using var session = Create();
            Send(session, A, B, Arrival); session.ActiveLoop.Simulation.Tick(3);
            var oldA = Agent(session, A); var oldB = Agent(session, B);
            var claim = oldA.Reader.GetClaims(Arrival).Single(); var message = oldB.Inbox.Messages.Single();
            using var loaded = SessionSnapshots.Restore(SessionSnapshots.Capture(session, _codec), session.Definition, _codec);
            Assert.That(Agent(loaded, A).Send(Player, claim, GameDuration.FromSeconds(1)).Rejection, Is.EqualTo(CommandRejection.InvalidPayload));
            Assert.That(Agent(loaded, B).Read(message).Rejection, Is.EqualTo(CommandRejection.InvalidPayload));
            session.Dispose();
            Assert.That(oldB.Read(message).Rejection, Is.EqualTo(CommandRejection.LoopNotActive));
            Read(loaded, B, message.Id);
            Assert.That(Agent(loaded, B).Reader.Knows(Arrival), Is.True);
        }

        [Test]
        public void Prediction_WithPendingDelivery_IsIsolatedAndDoesNotLeakUnreadKnowledge()
        {
            using var session = Create();
            Send(session, A, B, Arrival);
            var before = Fingerprint(session); var boundaries = session.ActiveLoop.Simulation.BoundaryCount;
            var result = new PredictionSandbox(_codec).Predict(session, GameDuration.FromSeconds(10));
            Assert.That(result.Status, Is.EqualTo(PredictionStatus.Completed), result.Fault);
            Assert.That(result.Observations, Is.Empty);
            Assert.That(Fingerprint(session), Is.EqualTo(before));
            Assert.That(Agent(session, B).Inbox.Messages.Single().Status, Is.EqualTo(MessageStatus.Sent));
            session.ActiveLoop.Simulation.Tick(10);
            Assert.That(result.Boundaries, Is.EqualTo(session.ActiveLoop.Simulation.BoundaryCount - boundaries));
            Assert.That(Agent(session, B).Inbox.Messages.Single().Status, Is.EqualTo(MessageStatus.Delivered));
            Assert.That(Agent(session, B).Reader.Knows(Arrival), Is.False);
        }

        [Test]
        public void FrameSplitting_WithObservationAndDelivery_ProducesTheSameWorld()
        {
            using var whole = Create(); using var split = Create();
            Send(whole, A, B, Arrival); Send(split, A, B, Arrival);
            whole.ActiveLoop.Simulation.Tick(12);
            for (var i = 0; i < 48; i++) split.ActiveLoop.Simulation.Tick(0.25);
            Read(whole, B, 1); Read(split, B, 1);
            Assert.That(World(split), Is.EqualTo(World(whole)));
        }

        [TestCase("root")]
        [TestCase("parent")]
        [TestCase("source")]
        [TestCase("sender")]
        [TestCase("readClaim")]
        [TestCase("verification")]
        [TestCase("allocator")]
        [TestCase("missingSources")]
        [TestCase("duplicateObservation")]
        [TestCase("recipient")]
        public void Restore_WithCorruptKnowledgeOrMessage_RejectsTheSnapshot(string corruption)
        {
            using var session = Create(); Send(session, A, B, Arrival); session.ActiveLoop.Simulation.Tick(3); Read(session, B, 1);
            var data = SessionSnapshots.Capture(session, _codec); var world = data.ActiveLoop.World;
            var reported = world.KnowledgeSources.Claims.Single(c => c.ParentId > 0);
            switch (corruption)
            {
                case "root": reported.RootId = reported.Id; break;
                case "parent": reported.ParentId = reported.Id; break;
                case "source": reported.Value = "tampered"; break;
                case "sender": world.Communication.Messages[0].Sender = Player.Value; break;
                case "readClaim": world.Communication.Messages[0].ReadClaimId = 999; break;
                case "verification": world.Knowledge.Records.Last().Verification = (int)KnowledgeVerification.DirectObservation; break;
                case "allocator": world.KnowledgeSources.NextClaimId = 1; break;
                case "missingSources": world.KnowledgeSources = null; break;
                case "duplicateObservation": world.KnowledgeSources.Observations = new[] { world.KnowledgeSources.Observations[0], world.KnowledgeSources.Observations[0] }; break;
                case "recipient": world.Communication.Messages[0].Recipient = Player.Value; break;
            }
            Assert.That(Failure(() => SessionSnapshots.Restore(data, session.Definition, _codec)), Is.TypeOf<SnapshotException>());
        }

        [TestCase("owner")]
        [TestCase("chain")]
        [TestCase("observation")]
        [TestCase("missingClaims")]
        [TestCase("session")]
        [TestCase("loop")]
        [TestCase("missingLoop")]
        public void Restore_WithCorruptInheritedProvenance_RejectsTheSession(string corruption)
        {
            using var session = Create(); Send(session, A, Player, Arrival); session.ActiveLoop.Simulation.Tick(3); Read(session, Player, 1);
            Execute(session, session.ActiveLoop.Termination.Restart(Player)); session.AdvanceToNextLoop();
            var data = SessionSnapshots.Capture(session, _codec); var knowledge = data.PersistentKnowledge.Single();
            switch (corruption)
            {
                case "owner": knowledge.Claims[0].Owner = B.Value; break;
                case "chain": knowledge.Claims[0].Chain[1].ParentId = 999; break;
                case "observation": knowledge.Claims[0].Observation.Value = "tampered"; break;
                case "missingClaims": knowledge.Claims = null; break;
                case "session": knowledge.OriginSession = Guid.NewGuid().ToString("D"); break;
                case "loop": knowledge.OriginLoop = data.ActiveLoop.Loop; break;
                case "missingLoop": data.ActiveLoop = null; break;
            }
            Assert.That(Failure(() => SessionSnapshots.Restore(data, session.Definition, _codec)), Is.TypeOf<SnapshotException>());
        }

        [Test]
        public void Restore_WithAnOrphanDeliveryEvent_RejectsTheWorld()
        {
            using var session = Create();
            var simulation = session.ActiveLoop.Simulation;
            simulation.Commit(simulation.BeginChange().Add(ScheduleOperations.Schedule(MessageDelivery.EventType, MessageDelivery.Occurrence(999),
                simulation.Now + GameDuration.FromSeconds(1), 0, new MessageDeliveryPayload(999))).Build());
            simulation.Tick(0);
            var data = SessionSnapshots.Capture(session, _codec);
            Assert.That(Failure(() => SessionSnapshots.Restore(data, session.Definition, _codec)), Is.TypeOf<SnapshotException>());
        }
    }
}
