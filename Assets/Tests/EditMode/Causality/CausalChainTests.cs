using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Application.Entities;
using PastFuture.Application.Loops;
using PastFuture.Application.Medical;
using PastFuture.Application.Npcs;
using PastFuture.Application.Persistence;
using PastFuture.Application.Physics;
using PastFuture.Application.Prediction;
using PastFuture.Domain.Appointments;
using PastFuture.Domain.Causality;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Communication;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Health;
using PastFuture.Domain.Items;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Medical;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Physics;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.Causality
{
    // ADR-597. Pot injury -> care/schedule delay -> appointment -> handoff/read, compared with avoidance.
    // Shared unchanged with headless. Handover ID 없음 (fixture timings are provisional).
    public sealed class CausalChainTests
    {
        private static readonly EntityId Sender = CausalChainTestContent.Sender, Recipient = CausalChainTestContent.Recipient,
            Pot = CausalChainTestContent.Pot, Player = CausalChainTestContent.Player;
        private const string Id = CausalChainTestContent.AppointmentId;
        private readonly ScheduledEventPayloadCodecs _codec = ScheduledEventPayloadCodecs.CreateDefault();

        private sealed class View : IEntityPresentation
        {
            public View(EntityId entity) => EntityId = entity;
            public EntityId EntityId { get; }
            public string DebugName => EntityId.ToString();
        }

        private SessionRuntime _session;
        private EntityPresentationRegistry _registry;
        private EntityBinding _pot, _sender, _recipient;
        private string _folder;
        private LoopRuntime Loop => _session.ActiveLoop;

        [SetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "PastFutureCausalChain", Guid.NewGuid().ToString("N"));
            Start(CausalChainTestContent.CreateSession());
        }

        [TearDown]
        public void TearDown()
        {
            _session?.Dispose();
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        private void Start(SessionDefinition definition)
        {
            _session?.Dispose();
            _session = SessionRuntime.CreateNew(definition);
            _session.StartFirstLoop().Simulation.SetTimeScale(1);
            Bind();
        }

        private void Bind()
        {
            _registry = new EntityPresentationRegistry();
            _pot = Bind(Pot); _sender = Bind(Sender); _recipient = Bind(Recipient);
        }

        private EntityBinding Bind(EntityId id)
        {
            Assert.That(_registry.TryBind(id, new View(id), out var binding), Is.EqualTo(BindResult.Bound));
            return binding;
        }

        private static void RunTo(LoopRuntime loop, long milliseconds)
        {
            var guard = 0;
            while (loop.Simulation.Now.Milliseconds < milliseconds && !loop.Simulation.IsFinal)
            {
                var remaining = (milliseconds - loop.Simulation.Now.Milliseconds) / 1000.0;
                loop.Simulation.Tick(Math.Min(remaining, 30));
                Assert.That(++guard, Is.LessThan(10000), "Clock did not advance.");
            }
        }

        private void RunTo(long milliseconds) => RunTo(Loop, milliseconds);

        /// <summary>Advances heartbeat by heartbeat until no phase-5 Command waits for its next boundary (a save point).</summary>
        private void Settle()
        {
            for (var i = 0; i < 10 && !_session.IsAtSafePoint; i++) Loop.Simulation.Tick(1);
            Assert.That(_session.IsAtSafePoint, Is.True);
        }

        private FallingHazardState Hazard { get { Assert.That(Loop.FallingHazards.TryGet(Pot, out var s), Is.True); return s; } }

        /// <summary>The pot falls at 5 s; a real contact reported by the physics adapter injures the sender.</summary>
        private void InjureSender()
        {
            RunTo(5000);
            var state = Hazard;
            var observation = new FallingHazardObservation(Loop.FallingHazards.Context, _pot, _sender, state.Sequence + 1,
                new HazardBodyState(new WorldPosition(0, 1, 0), BodyRotation.Identity, new WorldPosition(0, -7, 0), new WorldPosition(0, 0, 0)),
                false, 7, state.ReleaseEvent);
            var submitted = Loop.FallingHazards.Observe(observation, _registry);
            Assert.That(submitted.IsAccepted, Is.True, submitted.ToString());
            Loop.Simulation.Tick(0);
            Assert.That(Loop.Simulation.TryGetReceipt(submitted.Id, out var receipt) && receipt.IsCompleted, Is.True, receipt?.ToString());
            Assert.That(Loop.World.Health.IsIncapacitated(Sender), Is.True);
        }

        private AppointmentState Appointment(LoopRuntime loop = null)
        {
            Assert.That((loop ?? Loop).World.Appointments.TryGet(Id, out var state), Is.True);
            return state;
        }

        private CareCase Care => Loop.World.Care.GetCases().Single();
        private NpcState Npc(EntityId actor) => Loop.World.Npcs.GetAll().Single(n => n.Actor == actor);
        private string[] Kinds() => Loop.World.Causality.Nodes.Select(n => n.Kind).ToArray();
        private CausalTraceNode Node(string kind) => Loop.World.Causality.Nodes.Single(n => n.Kind == kind);
        private byte[] Bytes(SessionRuntime session = null) => SaveJson.ToBytes(SessionSnapshots.Capture(session ?? _session, _codec));
        private byte[] WorldBytes(LoopRuntime loop) => SaveJson.ToBytes(WorldSnapshot.Capture(loop.World, _codec));

        /// <summary>World JSON without the per-session id, to compare two independently started sessions.</summary>
        private string WorldText(LoopRuntime loop)
        {
            var data = WorldSnapshot.Capture(loop.World, _codec);
            data.Session = "compared";
            return Encoding.UTF8.GetString(SaveJson.ToBytes(data));
        }

        private static Exception Failure(Action action)
        {
            try { action(); return null; }
            catch (Exception exception) { return exception; }
        }

        private static void AssertChain(LoopRuntime loop, params string[] kinds)
        {
            // Each listed fact has exactly the previous listed fact as its cause.
            var nodes = loop.World.Causality.Nodes;
            for (var i = 0; i < kinds.Length; i++)
            {
                var node = nodes.Single(n => n.Kind == kinds[i]);
                if (i == 0) Assert.That(node.ParentIds, Is.Empty, kinds[i]);
                else
                {
                    var parent = nodes.Single(n => n.Kind == kinds[i - 1]);
                    Assert.That(node.ParentIds.ToArray(), Is.EqualTo(new[] { parent.Id }), kinds[i]);
                    Assert.That(node.Time, Is.GreaterThanOrEqualTo(parent.Time), kinds[i]);
                    Assert.That(node.ExecutionSequence, Is.GreaterThanOrEqualTo(parent.ExecutionSequence), kinds[i]);
                }
            }
        }

        // ---- Avoidance vs. injury ----

        [Test]
        public void Avoidance_OriginalRoutine_HoldsTheAppointment_ThenSendsDeliversAndReadsTheClaim()
        {
            RunTo(120000);

            var state = Appointment();
            Assert.That(state.Status, Is.EqualTo(AppointmentStatus.Held));
            Assert.That(state.HeldAt, Is.EqualTo(CausalChainTestContent.OpensAt));
            Assert.That(state.MessageId, Is.GreaterThan(0));
            Assert.That(state.ReadClaimId, Is.GreaterThan(0));
            Assert.That(Loop.World.Knowledge.GetKnowledgeOf(Recipient).Any(k => k.ClaimId == state.ReadClaimId), Is.True);
            Assert.That(Loop.Knowledge.ForActor(Recipient).Reader.GetClaims(CausalChainTestContent.Information), Is.Not.Empty);
            Assert.That(Loop.World.Health.InjuryCount, Is.Zero);
            Assert.That(Loop.World.Care.GetCases(), Is.Empty);
            Assert.That(Kinds(), Is.EqualTo(new[] { "AppointmentHeld", "AppointmentSent", "AppointmentRead" }));
            AssertChain(Loop, "AppointmentHeld", "AppointmentSent", "AppointmentRead");
            var message = Loop.World.Communication.ForObserver(Recipient).Messages.Single();
            Assert.That(message.Status, Is.EqualTo(MessageStatus.Read));
        }

        [Test]
        public void Injury_WithoutIntervention_RequestsTransportsTreatsAndResumes_ThenMissesTheAppointmentWithoutTransfer()
        {
            InjureSender();
            Assert.That(Care.Status, Is.EqualTo(CareStatus.NeedsRequest), "Discovered in phase 3; the request is a later phase-5 decision.");
            RunTo(7000);
            Assert.That(Care.Status, Is.EqualTo(CareStatus.Waiting));
            var requestedAt = Care.ChangedAt;
            Assert.That(Npc(Sender).Status, Is.EqualTo(NpcRoutineStatus.Interrupted), "Waiting for care keeps the routine suspended.");

            RunTo(requestedAt.Milliseconds + CausalChainTestContent.Wait.Milliseconds);
            Assert.That(Care.Status, Is.EqualTo(CareStatus.Transporting));
            var transportAt = Care.ChangedAt;
            Assert.That(Npc(Sender).Status, Is.EqualTo(NpcRoutineStatus.Transporting));
            RunTo(transportAt.Milliseconds + CausalChainTestContent.Transport.Milliseconds / 2);
            var midway = Npc(Sender).PositionAt(Loop.Simulation.Now);
            Assert.That(midway.X, Is.GreaterThan(1f).And.LessThan(CausalChainTestContent.Hospital.X), "Transport is a timed logical move, not a teleport.");

            RunTo(transportAt.Milliseconds + CausalChainTestContent.Transport.Milliseconds);
            Assert.That(Care.Status, Is.EqualTo(CareStatus.Treating));
            Assert.That(Npc(Sender).PositionAt(Loop.Simulation.Now), Is.EqualTo(CausalChainTestContent.Hospital));
            Assert.That(Loop.World.Health.IsIncapacitated(Sender), Is.True, "Treatment start alone heals nothing.");
            var treatingAt = Care.ChangedAt;

            RunTo(treatingAt.Milliseconds + CausalChainTestContent.Treatment.Milliseconds);
            Assert.That(Care.Status, Is.EqualTo(CareStatus.Completed));
            Assert.That(Loop.World.Health.IsIncapacitated(Sender), Is.False);
            Assert.That(Loop.World.Health.GetInjuries().Single().Actor, Is.EqualTo(Sender), "The injury history is kept.");
            Assert.That(Loop.World.Care.TryGetOverride(Sender, out var schedule), Is.True);
            Assert.That(schedule.Step, Is.EqualTo(0));

            RunTo(300000);
            var state = Appointment();
            Assert.That(state.Status, Is.EqualTo(AppointmentStatus.Missed));
            Assert.That(state.ResolvedAt, Is.EqualTo(CausalChainTestContent.DefaultClosesAt));
            Assert.That(state.MessageId, Is.Zero);
            Assert.That(Loop.World.Communication.ForObserver(Recipient).Messages, Is.Empty);
            Assert.That(Loop.Knowledge.ForActor(Recipient).Reader.GetClaims(CausalChainTestContent.Information), Is.Empty);
            AssertChain(Loop, "CareInjury", "CareRequested", "CareTransport", "CareTreating", "CareCompleted", "CareResumed", "AppointmentMissed");
            Assert.That(Npc(Sender).Status, Is.EqualTo(NpcRoutineStatus.Completed), "The resumed routine is still walked after the deadline.");
            Assert.That(Npc(Sender).Origin, Is.EqualTo(CausalChainTestContent.Meeting));
        }

        [Test]
        public void Injury_WithALaterDeadline_ResumedSenderArrivesLateAndStillHandsOver()
        {
            Start(CausalChainTestContent.CreateSession(new GameTime(300000)));
            InjureSender();
            RunTo(320000);

            var state = Appointment();
            Assert.That(state.Status, Is.EqualTo(AppointmentStatus.Held));
            Assert.That(state.HeldAt.Value.Milliseconds, Is.GreaterThan(240000).And.LessThanOrEqualTo(300000));
            Assert.That(state.ReadClaimId, Is.GreaterThan(0));
            AssertChain(Loop, "CareInjury", "CareRequested", "CareTransport", "CareTreating", "CareCompleted", "CareResumed",
                "AppointmentHeld", "AppointmentSent", "AppointmentRead");
        }

        [Test]
        public void ResumedArrival_AtTheExactDeadline_IsHeld_AndOneMillisecondLater_IsMissed()
        {
            Start(CausalChainTestContent.CreateSession(new GameTime(300000)));
            InjureSender();
            RunTo(320000);
            var arrival = Appointment().HeldAt.Value;

            Start(CausalChainTestContent.CreateSession(arrival));
            InjureSender();
            RunTo(320000);
            Assert.That(Appointment().Status, Is.EqualTo(AppointmentStatus.Held));

            Start(CausalChainTestContent.CreateSession(new GameTime(arrival.Milliseconds - 1)));
            InjureSender();
            RunTo(320000);
            Assert.That(Appointment().Status, Is.EqualTo(AppointmentStatus.Missed));
        }

        [Test]
        public void InjuredSender_WithoutACareProfile_StaysDisabledAndMisses()
        {
            Start(CausalChainTestContent.CreateSession(withCare: false));
            InjureSender();
            RunTo(300000);
            Assert.That(Loop.World.Care.GetCases(), Is.Empty);
            Assert.That(Loop.World.Health.IsIncapacitated(Sender), Is.True);
            Assert.That(Appointment().Status, Is.EqualTo(AppointmentStatus.Missed));
            Assert.That(Kinds(), Is.EqualTo(new[] { "AppointmentMissed" }));
            Assert.That(Node("AppointmentMissed").ParentIds, Is.Empty, "No invented treatment cause.");
        }

        [Test]
        public void RepeatedContacts_CreateOneCareCase()
        {
            InjureSender();
            for (var i = 0; i < 3; i++)
            {
                var state = Hazard;
                var submitted = Loop.FallingHazards.Observe(new FallingHazardObservation(Loop.FallingHazards.Context, _pot, _sender, state.Sequence + 1,
                    new HazardBodyState(new WorldPosition(0, 0.5f, 0), BodyRotation.Identity, new WorldPosition(0, -5, 0), new WorldPosition(0, 0, 0)),
                    false, 5, state.ReleaseEvent), _registry);
                Assert.That(submitted.IsAccepted, Is.True);
                Loop.Simulation.Tick(0);
            }
            RunTo(30000);
            Assert.That(Loop.World.Care.GetCases().Count, Is.EqualTo(1));
            Assert.That(Loop.World.Causality.Nodes.Count(n => n.Kind == "CareInjury"), Is.EqualTo(1));
        }

        // ---- Command exceptions and rechecks ----

        [Test]
        public void InjuredNpc_CanSubmitOnlyItsCareRequest()
        {
            InjureSender();
            var routine = Loop.Simulation.Submit(CommandSource.Npc, Sender, new NpcBeginStepCommand(0));
            Assert.That(routine.Rejection, Is.EqualTo(CommandRejection.ActorIncapacitated));
            var otherKey = CareCase.KeyOf(Recipient, Pot);
            var forged = Loop.Care.Request(Recipient, otherKey);
            Loop.Simulation.Tick(0);
            Assert.That(Loop.Simulation.TryGetReceipt(forged.Id, out var receipt), Is.True);
            Assert.That(receipt.IsCompleted, Is.False, "A healthy NPC without a profile cannot request care.");
            Assert.That(Loop.World.Care.GetCases().Single().Actor, Is.EqualTo(Sender));
        }

        [Test]
        public void PlayerSource_CannotRequestCareOrShareAppointmentClaims()
        {
            InjureSender();
            var before = Care;
            var care = Loop.Simulation.Submit(CommandSource.Player, Player, new CareRequestCommand(before.Key));
            Assert.That(care.IsAccepted, Is.True, care.ToString());
            Assert.That(Receipt(care).Rejection, Is.EqualTo(CommandRejection.SourceNotAllowed));
            var share = Loop.Simulation.Submit(CommandSource.Player, Player,
                new PastFuture.Application.Appointments.AppointmentShareCommand(Id, 1));
            Assert.That(share.IsAccepted, Is.True, share.ToString());
            Assert.That(Receipt(share).Rejection, Is.EqualTo(CommandRejection.SourceNotAllowed));
            Assert.That(Loop.World.Care.GetCases().Single().Actor, Is.EqualTo(Sender));
        }

        private CommandReceipt Receipt(CommandSubmission submission)
        {
            Loop.Simulation.Tick(0);
            Assert.That(Loop.Simulation.TryGetReceipt(submission.Id, out var receipt), Is.True);
            return receipt;
        }

        [Test]
        public void SenderDeath_DuringTransport_AbortsCareWithoutRecoveryOrResumption()
        {
            InjureSender();
            RunTo(20000);
            Assert.That(Care.Status, Is.EqualTo(CareStatus.Transporting));
            var committed = Loop.Simulation.Commit(Loop.World.BeginChange(Loop.Simulation.Now)
                .Add(HealthOperations.ConfirmDeath(Sender, "Test.Death", CauseRef.FromCommand(new CommandId(1)))).Build());
            Assert.That(committed.IsCommitted, Is.True, committed.ToString());
            RunTo(300000);

            Assert.That(Care.Status, Is.EqualTo(CareStatus.Aborted));
            Assert.That(Loop.World.Health.GetRecoveries(), Is.Empty);
            Assert.That(Loop.World.Care.GetOverrides(), Is.Empty);
            Assert.That(Npc(Sender).Status, Is.EqualTo(NpcRoutineStatus.Interrupted));
            Assert.That(Kinds(), Does.Not.Contain("CareTreating").And.Not.Contain("CareCompleted"));
            Assert.That(Node("CareAborted").ParentIds.ToArray(), Is.EqualTo(new[] { Node("CareTransport").Id }));
            Assert.That(Appointment().Status, Is.EqualTo(AppointmentStatus.Missed));
            Assert.That(WorldSnapshot.Validate(Loop.World), Is.Empty);
        }

        [Test]
        public void RecipientDeath_BeforeTheWindow_MissesWithoutAnyTransfer()
        {
            RunTo(50000);
            Assert.That(Loop.Simulation.Commit(Loop.World.BeginChange(Loop.Simulation.Now)
                .Add(HealthOperations.ConfirmDeath(Recipient, "Test.Death", CauseRef.FromCommand(new CommandId(1)))).Build()).IsCommitted, Is.True);
            RunTo(300000);
            Assert.That(Appointment().Status, Is.EqualTo(AppointmentStatus.Missed));
            Assert.That(Appointment().MessageId, Is.Zero);
        }

        // ---- Knowledge / relationship boundaries ----

        [Test]
        public void MissedAppointment_DoesNotRevealTheSendersInjuryOrHospitalToTheRecipient()
        {
            InjureSender();
            RunTo(300000);
            var recipient = Loop.Knowledge.ForActor(Recipient);
            Assert.That(recipient.Inbox.Messages, Is.Empty);
            Assert.That(Loop.World.Knowledge.GetKnowledgeOf(Recipient).Where(k => k.Key.Value.Contains(Sender.Value.ToString())), Is.Empty);
            var view = Loop.World.Appointments.ForParticipant(Recipient).Single();
            Assert.That(view.Status, Is.EqualTo(AppointmentStatus.Missed));
            Assert.That(view.ReadClaimId, Is.Zero);
            Assert.That(typeof(ParticipantAppointmentView).GetProperties().Select(p => p.Name),
                Does.Not.Contain("SenderPosition").And.Not.Contain("RecipientPosition"));
        }

        [Test]
        public void UnwitnessedAvoidance_ChangesNoTrustRumourOrKnowledgeAboutThePlayer()
        {
            RunTo(120000);
            Assert.That(Loop.World.NpcSocial.MindsForValidation(), Is.Empty);
            foreach (var actor in new[] { Sender, Recipient })
                Assert.That(Loop.World.Knowledge.GetKnowledgeOf(actor).Where(k => k.Key.Value.Contains(Player.Value.ToString())), Is.Empty);
        }

        [Test]
        public void UnrelatedPlayerAction_DoesNotChangeTheAppointmentOrTrace()
        {
            var baseline = new List<string>();
            RunTo(120000);
            baseline.AddRange(Kinds());
            var held = Appointment().HeldAt;

            Start(CausalChainTestContent.CreateSession());
            RunTo(6000);
            // The pot missed everyone and came to rest; the player later picks it up. Nothing links this to the meeting.
            var hazard = Hazard;
            var settled = Loop.FallingHazards.Observe(new FallingHazardObservation(Loop.FallingHazards.Context, _pot, default, hazard.Sequence + 1,
                new HazardBodyState(new WorldPosition(0, 0.2f, 0), BodyRotation.Identity, new WorldPosition(0, 0, 0), new WorldPosition(0, 0, 0)),
                true, 0, hazard.ReleaseEvent), _registry);
            Assert.That(Receipt(settled).IsCompleted, Is.True);
            RunTo(50000);
            var picked = Loop.Simulation.Commit(Loop.World.BeginChange(Loop.Simulation.Now)
                .Add(ItemOperations.PickUp(Pot, Player)).Build());
            Assert.That(picked.IsCommitted, Is.True, picked.ToString());
            RunTo(120000);
            Assert.That(Kinds(), Is.EqualTo(baseline));
            Assert.That(Appointment().HeldAt, Is.EqualTo(held));
        }

        // ---- Frame split, save/load, loop, prediction ----

        [Test]
        public void FrameSplitting_DoesNotChangeTheCareAndAppointmentResult()
        {
            InjureSender();
            RunTo(300000);
            var whole = WorldText(Loop);

            Start(CausalChainTestContent.CreateSession());
            InjureSender();
            while (Loop.Simulation.Now.Milliseconds < 300000) Loop.Simulation.Tick(0.37);
            RunTo(300000);
            Assert.That(WorldText(Loop), Is.EqualTo(whole));
        }

        [TestCase(false, 5000)]   // injury committed, care not yet requested
        [TestCase(false, 6000)]   // waiting
        [TestCase(false, 30000)]  // transporting
        [TestCase(false, 100000)] // treating
        [TestCase(false, 200000)] // resumed, returning
        [TestCase(false, 239500)] // just before the deadline
        [TestCase(false, 241000)] // after the miss
        [TestCase(true, 99000)]   // before the encounter
        [TestCase(true, 100000)]  // encounter, send pending
        [TestCase(true, 100500)]  // message in transit
        [TestCase(true, 101000)]  // delivered, read pending
        [TestCase(true, 110000)]  // read
        public void FileSaveLoad_AtEachStage_ContinuesLikeTheUninterruptedRun(bool avoid, long saveAt)
        {
            if (!avoid) InjureSender();
            RunTo(saveAt);
            Settle();
            var store = new FileSessionSaveStore(_folder, _session.Id);
            Assert.That(store.Commit(SessionSnapshots.Capture(_session, _codec), SaveReasons.Manual, 0).IsCommitted, Is.True);
            using (var loaded = SessionSnapshots.Restore(store.LoadCurrent().Snapshot, _session.Definition, _codec))
            {
                loaded.ActiveLoop.Simulation.SetTimeScale(1);
                Assert.That(WorldSnapshot.Validate(loaded.ActiveLoop.World), Is.Empty);
                RunTo(loaded.ActiveLoop, 320000);
                RunTo(320000);
                Assert.That(Encoding.UTF8.GetString(WorldBytes(loaded.ActiveLoop)), Is.EqualTo(Encoding.UTF8.GetString(WorldBytes(Loop))));
            }
        }

        [Test]
        public void NewLoop_RestartsFromTheInitialAppointmentWithoutCareOrTrace()
        {
            InjureSender();
            RunTo(250000);
            var old = Loop;
            var restart = Loop.Termination.Restart(Player);
            Loop.Simulation.Tick(0);
            Assert.That(Loop.Simulation.TryGetReceipt(restart.Id, out var result) && result.IsCompleted, Is.True);
            Assert.That(_session.AdvanceToNextLoop().Succeeded, Is.True);

            Assert.That(Loop, Is.Not.SameAs(old));
            Assert.That(Loop.World.Care.GetCases(), Is.Empty);
            Assert.That(Loop.World.Care.GetOverrides(), Is.Empty);
            Assert.That(Loop.World.Health.GetRecoveries(), Is.Empty);
            Assert.That(Loop.World.Causality.Count, Is.Zero);
            Assert.That(Appointment().Status, Is.EqualTo(AppointmentStatus.Scheduled));
            Assert.That(old.Care.Request(Sender, CareCase.KeyOf(Sender, Pot)).Rejection, Is.EqualTo(CommandRejection.LoopNotActive));
            Loop.Simulation.SetTimeScale(1);
            RunTo(120000);
            Assert.That(Appointment().Status, Is.EqualTo(AppointmentStatus.Held), "Without a contact the new loop follows the original routine.");
        }

        [Test]
        public void Prediction_RunsTheSameCareRules_WithoutChangingTheActualWorld()
        {
            InjureSender();
            RunTo(7000);
            Settle();
            Assert.That(Care.Status, Is.EqualTo(CareStatus.Waiting));
            var before = Bytes();
            var result = new PredictionSandbox(_codec).Predict(_session, GameDuration.FromSeconds(300));
            Assert.That(result.Fault, Is.Null);
            Assert.That(result.Status, Is.EqualTo(PredictionStatus.PhysicsUnavailable), "The pot is still falling: physics stays uncomputed.");
            Assert.That(result.ReachedTime.Milliseconds, Is.GreaterThanOrEqualTo(300000));
            Assert.That(result.Assumptions, Does.Contain(PredictionAssumptions.NoPhysics));
            Assert.That(Bytes(), Is.EqualTo(before));
            Assert.That(Care.Status, Is.EqualTo(CareStatus.Waiting));
        }

        // ---- Snapshot meaning checks ----

        private WorldSnapshotData CapturedAfterHandoverWithInjury()
        {
            Start(CausalChainTestContent.CreateSession(new GameTime(300000)));
            InjureSender();
            RunTo(320000);
            return SaveJson.FromBytes<WorldSnapshotData>(WorldBytes(Loop));
        }

        [TestCase("dropCareTrace")]
        [TestCase("recoveryWithoutCare")]
        [TestCase("careStatusRewind")]
        [TestCase("overrideStep")]
        [TestCase("heldOutsideWindow")]
        [TestCase("missedBeforeDeadline")]
        [TestCase("orphanAppointmentTrace")]
        [TestCase("traceParentLater")]
        [TestCase("traceAllocator")]
        [TestCase("missingSection")]
        public void Snapshot_WithInconsistentCareAppointmentOrTrace_IsRejected(string corruption)
        {
            var data = CapturedAfterHandoverWithInjury();
            Assert.That(WorldSnapshot.Restore(SaveJson.FromBytes<WorldSnapshotData>(SaveJson.ToBytes(data)), _codec), Is.Not.Null);
            var nodes = data.Causality.Nodes.ToList();
            switch (corruption)
            {
                case "dropCareTrace":
                    nodes.RemoveAll(n => n.Kind == "CareResumed");
                    data.Causality.Nodes = nodes.ToArray();
                    break;
                case "recoveryWithoutCare":
                    data.Care.Cases = Array.Empty<CareCaseData>();
                    break;
                case "careStatusRewind":
                    data.Care.Cases[0].Status = (int)CareStatus.Treating;
                    break;
                case "overrideStep":
                    data.Care.Overrides[0].Step = 1;
                    break;
                case "heldOutsideWindow":
                    data.Appointments[0].HeldAt = data.Appointments[0].OpensAt - 1;
                    data.Appointments[0].ResolvedAt = data.Appointments[0].HeldAt;
                    break;
                case "missedBeforeDeadline":
                    data.Appointments[0].Status = (int)AppointmentStatus.Missed;
                    data.Appointments[0].HeldAt = null;
                    data.Appointments[0].SenderPosition = null;
                    data.Appointments[0].RecipientPosition = null;
                    data.Appointments[0].MessageId = 0;
                    data.Appointments[0].ReadClaimId = 0;
                    break;
                case "orphanAppointmentTrace":
                    data.Appointments[0].ReadClaimId = 0;
                    break;
                case "traceParentLater":
                    nodes.First(n => n.Kind == "CareRequested").ParentIds = new[] { nodes.Last().Id };
                    break;
                case "traceAllocator":
                    data.Causality.NextId += 3;
                    break;
                case "missingSection":
                    data.Care = null;
                    break;
            }
            var bytes = SaveJson.ToBytes(data);
            Assert.That(Failure(() => WorldSnapshot.Restore(SaveJson.FromBytes<WorldSnapshotData>(bytes), _codec)), Is.InstanceOf<SnapshotException>());
        }

        [Test]
        public void SessionSnapshot_WithATraceLaterThanTheLoopExecution_IsRejected()
        {
            RunTo(120000);
            var data = SessionSnapshots.Capture(_session, _codec);
            data.ActiveLoop.ExecutionSequence = data.ActiveLoop.World.Causality.Nodes.Max(n => n.ExecutionSequence) - 1;
            var bytes = SaveJson.ToBytes(data);
            Assert.That(Failure(() => SessionSnapshots.Restore(SaveJson.FromBytes<SessionSnapshotData>(bytes), _session.Definition, _codec).Dispose()),
                Is.InstanceOf<SnapshotException>());
        }

        [Test]
        public void SavedAppointmentForAnotherDefinition_IsRejectedByTheRuntime()
        {
            RunTo(20000);
            var store = new FileSessionSaveStore(_folder, _session.Id);
            Assert.That(store.Commit(SessionSnapshots.Capture(_session, _codec), SaveReasons.Manual, 0).IsCommitted, Is.True);
            var other = CausalChainTestContent.CreateSession(new GameTime(300000));
            Assert.That(Failure(() => SessionSnapshots.Restore(store.LoadCurrent().Snapshot, other, _codec).Dispose()), Is.Not.Null);
        }
    }
}
