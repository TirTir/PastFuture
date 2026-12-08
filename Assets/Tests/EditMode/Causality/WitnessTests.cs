using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using PastFuture.Application.Abilities;
using PastFuture.Application.Content;
using PastFuture.Application.Entities;
using PastFuture.Application.Items;
using PastFuture.Application.Loops;
using PastFuture.Application.Persistence;
using PastFuture.Application.Physics;
using PastFuture.Application.Prediction;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Appointments;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Perception;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Physics;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.Causality
{
    // ADR-600. M3 step 8: witnessing and perceived rescue, and the integrated matrix of intervention x witness layout with
    // unrelated actions and save/load. Shared unchanged with headless. Handover ID 없음 (fixture geometry/values are provisional).
    public sealed class WitnessTests
    {
        public enum Intervention { None, MoveBefore, Telekinesis }

        private static readonly EntityId Player = WitnessTestContent.Player, Sender = WitnessTestContent.Sender,
            Recipient = WitnessTestContent.Recipient, Bystander = WitnessTestContent.Bystander, Pot = WitnessTestContent.Pot;
        private static readonly EntityId Box = new EntityId(900402);
        private readonly ScheduledEventPayloadCodecs _codec = ScheduledEventPayloadCodecs.CreateDefault();

        private sealed class View : IEntityPresentation
        {
            public View(EntityId entity) => EntityId = entity;
            public EntityId EntityId { get; }
            public string DebugName => EntityId.ToString();
        }

        /// <summary>A session with the player's loop services, as the composition root would create them.</summary>
        private sealed class Run : IDisposable
        {
            public SessionRuntime Session;
            public TelekinesisService Telekinesis;
            public ItemInteractionService Items;
            public LoopRuntime Loop => Session.ActiveLoop;
            public void Dispose() => Session?.Dispose();
        }

        private readonly List<Run> _runs = new List<Run>();
        private EntityPresentationRegistry _registry;
        private EntityBinding _pot, _sender, _box;
        private string _folder;

        [SetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "PastFutureWitness", Guid.NewGuid().ToString("N"));
            _registry = new EntityPresentationRegistry();
            _pot = Bind(Pot); _sender = Bind(Sender); _box = Bind(Box);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var run in _runs) run.Dispose();
            _runs.Clear();
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        private EntityBinding Bind(EntityId id)
        {
            Assert.That(_registry.TryBind(id, new View(id), out var binding), Is.EqualTo(BindResult.Bound));
            return binding;
        }

        private Run Start(WitnessLayout layout = WitnessLayout.Visible, bool withBox = false)
        {
            var session = SessionRuntime.CreateNew(WitnessTestContent.CreateSession(layout));
            session.StartFirstLoop();
            var run = Attach(session);
            if (withBox) Assert.That(run.Items.RegisterWorldItem(Box, ItemMass.FromKilograms(1.5f)), Is.True);
            return run;
        }

        private Run Attach(SessionRuntime session)
        {
            var run = new Run { Session = session };
            session.ActiveLoop.Simulation.SetTimeScale(1);
            run.Telekinesis = new TelekinesisService(session.ActiveLoop.Simulation, _registry);
            run.Items = new ItemInteractionService(session.ActiveLoop.Simulation, _registry);
            _runs.Add(run);
            return run;
        }

        private static void RunTo(Run run, long milliseconds)
        {
            var guard = 0;
            while (run.Loop.Simulation.Now.Milliseconds < milliseconds && !run.Loop.Simulation.IsFinal)
            {
                run.Loop.Simulation.Tick(Math.Min((milliseconds - run.Loop.Simulation.Now.Milliseconds) / 1000.0, 30));
                Assert.That(++guard, Is.LessThan(10000), "Clock did not advance.");
            }
        }

        private static void Settle(Run run)
        {
            for (var i = 0; i < 10 && !run.Session.IsAtSafePoint; i++) run.Loop.Simulation.Tick(1);
            Assert.That(run.Session.IsAtSafePoint, Is.True);
        }

        private static FallingHazardState Hazard(Run run)
        {
            Assert.That(run.Loop.FallingHazards.TryGet(Pot, out var state), Is.True);
            return state;
        }

        /// <summary>One physics checkpoint as the adapter would report it, processed at once.</summary>
        private void Observe(Run run, WorldPosition position, bool settled = false, bool contact = false, bool released = true)
        {
            var state = Hazard(run);
            var velocity = settled ? new WorldPosition(0, 0, 0) : new WorldPosition(0, -5, 0);
            var observation = new FallingHazardObservation(run.Loop.FallingHazards.Context, _pot, contact ? _sender : default(EntityBinding),
                state.Sequence + 1, new HazardBodyState(position, BodyRotation.Identity, velocity, new WorldPosition(0, 0, 0)), settled,
                contact ? 7 : 0, state.ReleaseEvent, released);
            var submitted = run.Loop.FallingHazards.Observe(observation, _registry);
            Assert.That(submitted.IsAccepted, Is.True, submitted.ToString());
            run.Loop.Simulation.Tick(0);
            Assert.That(run.Loop.Simulation.TryGetReceipt(submitted.Id, out var receipt) && receipt.IsCompleted, Is.True, receipt?.ToString());
        }

        private static void Complete(Run run, PastFuture.Application.Commands.CommandSubmission submission)
        {
            Assert.That(submission.IsAccepted, Is.True, submission.ToString());
            run.Loop.Simulation.Tick(0);
            Assert.That(run.Loop.Simulation.TryGetReceipt(submission.Id, out var receipt) && receipt.IsCompleted, Is.True, receipt?.ToString());
        }

        private void BeginTelekinesis(Run run, bool withPosition = true) =>
            Complete(run, withPosition
                ? run.Telekinesis.Begin(Player, _pot, 5, WitnessTestContent.PlayerSpot)
                : run.Telekinesis.Begin(Player, _pot, 5));

        private static void EndTelekinesis(Run run)
        {
            Assert.That(run.Telekinesis.TryGetActive(Player, out var activation), Is.True);
            Complete(run, run.Telekinesis.End(Player, activation.Id, AbilityActivationEndReason.Released));
        }

        /// <summary>The whole accident as scripted steps, so a save can be taken between any two of them.</summary>
        private List<Action<Run>> Script(Intervention intervention)
        {
            var steps = new List<Action<Run>>();
            switch (intervention)
            {
                case Intervention.None:
                    steps.Add(r => RunTo(r, 5000));
                    steps.Add(r => Observe(r, new WorldPosition(0, 4.5f, 0)));
                    steps.Add(r => Observe(r, new WorldPosition(0, 1, 0), contact: true));
                    steps.Add(r => Observe(r, new WorldPosition(0, 0.2f, 0), settled: true));
                    break;
                case Intervention.MoveBefore:
                    steps.Add(r => RunTo(r, 4000));
                    steps.Add(r => Observe(r, new WorldPosition(3, 5, 0), released: false));
                    steps.Add(r => RunTo(r, 5000));
                    steps.Add(r => Observe(r, new WorldPosition(3, 4.5f, 0)));
                    steps.Add(r => Observe(r, new WorldPosition(3, 0.2f, 0), settled: true));
                    break;
                default:
                    steps.Add(r => RunTo(r, 5000));
                    steps.Add(r => BeginTelekinesis(r));
                    steps.Add(r => Observe(r, new WorldPosition(2, 5, 0)));
                    steps.Add(EndTelekinesis);
                    steps.Add(r => Observe(r, new WorldPosition(3, 2, 0)));
                    steps.Add(r => Observe(r, new WorldPosition(3, 0.2f, 0), settled: true));
                    break;
            }
            return steps;
        }

        private Run Play(Intervention intervention, WitnessLayout layout = WitnessLayout.Visible, bool withBox = false)
        {
            var run = Start(layout, withBox);
            foreach (var step in Script(intervention)) step(run);
            return run;
        }

        private static int Trust(Run run, EntityId owner) => run.Loop.World.NpcSocial.ForObserver(owner).TrustIn(Player);
        private static string[] Kinds(Run run) => run.Loop.World.Causality.Nodes.Select(n => n.Kind).ToArray();
        private static WitnessRecord[] WitnessesOf(Run run, StimulusKind kind) =>
            run.Loop.World.Perception.Witnesses.Where(w => run.Loop.World.Perception.TryGetStimulus(w.Stimulus, out var s) && s.Kind == kind).ToArray();

        private static AppointmentState Appointment(Run run)
        {
            Assert.That(run.Loop.World.Appointments.TryGet(WitnessTestContent.AppointmentId, out var state), Is.True);
            return state;
        }

        private byte[] WorldBytes(Run run) => SaveJson.ToBytes(WorldSnapshot.Capture(run.Loop.World, _codec));

        private static Exception Failure(Action action)
        {
            try { action(); return null; }
            catch (Exception exception) { return exception; }
        }

        // ---- Geometry ----

        [Test]
        public void Occluder_BlocksOnlySegmentsThatCrossTheBox()
        {
            var wall = new OccluderBox(new WorldPosition(-1, 0, -1), new WorldPosition(1, 2, 1));
            Assert.That(wall.Blocks(new WorldPosition(-5, 1, 0), new WorldPosition(5, 1, 0)), Is.True);
            Assert.That(wall.Blocks(new WorldPosition(-5, 3, 0), new WorldPosition(5, 3, 0)), Is.False, "Above the wall.");
            Assert.That(wall.Blocks(new WorldPosition(-5, 1, 0), new WorldPosition(-2, 1, 0)), Is.False, "Ends before the wall.");
            Assert.That(wall.Blocks(new WorldPosition(0, 1, 0), new WorldPosition(0, 1, 0)), Is.True, "A point inside.");
            Assert.That(wall.Blocks(new WorldPosition(-5, 0, 3), new WorldPosition(5, 4, 3)), Is.False, "Beside the wall.");
            Assert.That(wall.Blocks(new WorldPosition(-3, 1, -3), new WorldPosition(3, 1, 3)), Is.True, "Diagonal through.");
            Assert.That(Failure(() => new OccluderBox(new WorldPosition(1, 0, 0), new WorldPosition(0, 1, 1))), Is.InstanceOf<ArgumentException>());
        }

        [Test]
        public void Profile_SeesWithinTheRadiusOnly_AndValidatesItsValues()
        {
            var profile = new PerceptionProfile(10, 1.6f, 1, null, 5);
            Assert.That(profile.CanSee(new WorldPosition(0, 0, 0), new WorldPosition(10, 0, 0)), Is.True);
            Assert.That(profile.CanSee(new WorldPosition(0, 0, 0), new WorldPosition(10.01f, 0, 0)), Is.False);
            Assert.That(profile.Eye(new WorldPosition(1, 0, 2)), Is.EqualTo(new WorldPosition(1, 1.6f, 2)));
            Assert.That(Failure(() => new PerceptionProfile(0, 1, 1, null, 5)), Is.InstanceOf<ArgumentException>());
            Assert.That(Failure(() => new PerceptionProfile(5, 1, 1, null, 101)), Is.InstanceOf<ArgumentException>());
            Assert.That(WitnessTestContent.Profile(WitnessLayout.Visible), Is.EqualTo(WitnessTestContent.Profile(WitnessLayout.Absent)));
            Assert.That(WitnessTestContent.Profile(WitnessLayout.Visible), Is.Not.EqualTo(WitnessTestContent.Profile(WitnessLayout.ActorHidden)));
        }

        // ---- Integrated matrix: intervention x witness layout ----

        [TestCase(Intervention.None, WitnessLayout.Visible)]
        [TestCase(Intervention.None, WitnessLayout.ActorHidden)]
        [TestCase(Intervention.None, WitnessLayout.FullyHidden)]
        [TestCase(Intervention.None, WitnessLayout.Absent)]
        [TestCase(Intervention.MoveBefore, WitnessLayout.Visible)]
        [TestCase(Intervention.MoveBefore, WitnessLayout.ActorHidden)]
        [TestCase(Intervention.MoveBefore, WitnessLayout.FullyHidden)]
        [TestCase(Intervention.MoveBefore, WitnessLayout.Absent)]
        [TestCase(Intervention.Telekinesis, WitnessLayout.Visible)]
        [TestCase(Intervention.Telekinesis, WitnessLayout.ActorHidden)]
        [TestCase(Intervention.Telekinesis, WitnessLayout.FullyHidden)]
        [TestCase(Intervention.Telekinesis, WitnessLayout.Absent)]
        public void Matrix_InjuryCareAppointmentWitnessAndTrust_FollowWhatActuallyHappenedAndWasSeen(Intervention intervention, WitnessLayout layout)
        {
            var run = Play(intervention, layout);
            RunTo(run, 300000);
            var world = run.Loop.World;
            var injured = intervention == Intervention.None;
            var bystanderSeesPot = layout == WitnessLayout.Visible || layout == WitnessLayout.ActorHidden;
            var rescueSeen = intervention == Intervention.Telekinesis && layout == WitnessLayout.Visible;

            // Actual outcome: only the contact injures; care and the missed appointment follow only from it.
            Assert.That(world.Health.InjuryCount, Is.EqualTo(injured ? 1 : 0));
            Assert.That(world.Care.GetCases().Count, Is.EqualTo(injured ? 1 : 0));
            Assert.That(Appointment(run).Status, Is.EqualTo(injured ? AppointmentStatus.Missed : AppointmentStatus.Held));
            Assert.That(run.Loop.Knowledge.ForActor(Recipient).Reader.GetClaims(CausalChainTestContent.Information).Count > 0, Is.EqualTo(!injured));

            // Stimuli: the fall always; the injury only on contact; anomalous motion only with telekinesis.
            var kinds = world.Perception.Stimuli.Select(s => s.Kind).ToArray();
            Assert.That(kinds.Count(k => k == StimulusKind.HazardFalling), Is.EqualTo(1));
            Assert.That(kinds.Count(k => k == StimulusKind.ActorInjured), Is.EqualTo(injured ? 1 : 0));
            Assert.That(kinds.Count(k => k == StimulusKind.AnomalousMotion), Is.EqualTo(intervention == Intervention.Telekinesis ? 1 : 0));
            Assert.That(world.Perception.Stimuli.All(s => s.IsResolved), Is.True);

            // The bystander sees the fall unless the tall wall hides it; never the injury behind the common wall.
            Assert.That(WitnessesOf(run, StimulusKind.HazardFalling).Any(w => w.Witness == Bystander), Is.EqualTo(bystanderSeesPot));
            Assert.That(WitnessesOf(run, StimulusKind.ActorInjured).Any(w => w.Witness == Bystander), Is.False);
            if (injured)
            {
                Assert.That(WitnessesOf(run, StimulusKind.ActorInjured).Select(w => w.Witness).ToArray(), Is.EqualTo(new[] { Recipient }));
                Assert.That(world.Knowledge.GetKnowledgeOf(Recipient).Any(k => k.Key == PerceptionOperations.PhenomenonKey(StimulusKind.ActorInjured, Pot)), Is.True);
            }

            // Who saw the actor: only the bystander, only with the low wall absent.
            var sawActor = world.Perception.Witnesses.Where(w => w.SawActor).Select(w => w.Witness).ToArray();
            Assert.That(sawActor, Is.EqualTo(rescueSeen ? new[] { Bystander } : new EntityId[0]));

            // Trust: +5 only for a perceived actual rescue; nobody else changes, and the injury never credits anyone.
            Assert.That(world.Perception.Credits.Count, Is.EqualTo(rescueSeen ? 1 : 0));
            Assert.That(Trust(run, Sender), Is.EqualTo(NpcSocialStore.DefaultTrust));
            Assert.That(Trust(run, Recipient), Is.EqualTo(NpcSocialStore.DefaultTrust));
            if (layout != WitnessLayout.Absent) Assert.That(Trust(run, Bystander), Is.EqualTo(rescueSeen ? 55 : 50));
            Assert.That(Kinds(run).Contains("RescuePerceived"), Is.EqualTo(rescueSeen));
            Assert.That(WorldSnapshot.Validate(world), Is.Empty);
        }

        [Test]
        public void PerceivedRescue_GivesOnlyPhenomenonAndActorObservations_NotTheAbility()
        {
            var run = Play(Intervention.Telekinesis);
            var world = run.Loop.World;
            var bystander = run.Loop.Knowledge.ForActor(Bystander).Reader;
            var anomaly = bystander.GetClaims(PerceptionOperations.PhenomenonKey(StimulusKind.AnomalousMotion, Pot)).Single();
            Assert.That(anomaly.Verification, Is.EqualTo(KnowledgeVerification.DirectObservation));
            Assert.That(anomaly.Speaker, Is.EqualTo(Bystander));
            var actor = bystander.GetClaims(PerceptionOperations.ActorKey(Pot)).Single();
            Assert.That(actor.Value, Is.EqualTo(Player.Value.ToString()));

            // The sender saw the pot move but not the player behind the common wall.
            var sender = run.Loop.Knowledge.ForActor(Sender).Reader;
            Assert.That(sender.GetClaims(PerceptionOperations.PhenomenonKey(StimulusKind.AnomalousMotion, Pot)).Count, Is.EqualTo(1));
            Assert.That(sender.Knows(PerceptionOperations.ActorKey(Pot)), Is.False);
            Assert.That(world.Knowledge.GetKnowledgeOf(Bystander).Any(k => k.Key.Value.Contains("Telekinesis") || k.Key.Value.Contains("AB_")), Is.False);
            Assert.That(world.Knowledge.GetKnowledgeOf(Player).Any(k => k.Key.Value.StartsWith("Perception.")), Is.False, "The player is not an NPC witness.");

            // Memory: the witness's own rescue experience, sourced from its own actor observation.
            var memory = run.Loop.World.NpcSocial.ForObserver(Bystander).Memories.Single();
            Assert.That(memory.Kind, Is.EqualTo(NpcMemoryKind.RescueWitnessed));
            Assert.That(memory.Counterpart, Is.EqualTo(Player));
            Assert.That(memory.Claim, Is.EqualTo(actor.ClaimId));
            Assert.That(memory.Message, Is.Zero);
        }

        [Test]
        public void Trace_LinksStimulusWitnessAndPerceivedRescue()
        {
            var run = Play(Intervention.Telekinesis);
            var nodes = run.Loop.World.Causality.Nodes;
            var anomaly = nodes.Single(n => n.Kind == "AnomalousMotion");
            Assert.That(anomaly.Subject, Is.EqualTo(Player));
            Assert.That(anomaly.Related, Is.EqualTo(Pot));
            Assert.That(anomaly.ParentIds, Is.Empty);
            var seen = nodes.Single(n => n.Kind == "Witnessed" && n.Subject == Bystander && n.ParentIds.Contains(anomaly.Id));
            var rescue = nodes.Single(n => n.Kind == "RescuePerceived");
            Assert.That(rescue.Subject, Is.EqualTo(Bystander));
            Assert.That(rescue.Related, Is.EqualTo(Player));
            Assert.That(rescue.ParentIds.ToArray(), Is.EqualTo(new[] { seen.Id }));
            Assert.That(rescue.Time, Is.EqualTo(Hazard(run).ObservedAt), "Credited when the pot actually came to rest.");
            Assert.That(nodes.Count(n => n.Kind == "Witnessed" && n.ParentIds.Contains(anomaly.Id)), Is.EqualTo(3), "Sender, recipient and bystander saw it.");
        }

        [Test]
        public void Credit_WaitsForTheActualOutcome_AndIsGivenOnce()
        {
            var run = Start();
            var steps = Script(Intervention.Telekinesis);
            for (var i = 0; i < steps.Count - 1; i++) steps[i](run);
            Assert.That(run.Loop.World.Perception.Witnesses.Any(w => w.SawActor), Is.True);
            Assert.That(run.Loop.World.Perception.Credits, Is.Empty, "Seen, but the pot is still falling.");
            Assert.That(Trust(run, Bystander), Is.EqualTo(50));
            steps[steps.Count - 1](run);
            Assert.That(Trust(run, Bystander), Is.EqualTo(55));
            Observe(run, new WorldPosition(3, 0.3f, 0));
            Observe(run, new WorldPosition(3, 0.2f, 0), settled: true);
            RunTo(run, 60000);
            Assert.That(Trust(run, Bystander), Is.EqualTo(55), "Settling again credits nothing more.");
            Assert.That(run.Loop.World.Perception.Credits.Count, Is.EqualTo(1));
        }

        [Test]
        public void FailedTelekinesis_SeenByTheBystander_StillInjures_AndCreditsNobody()
        {
            var run = Start();
            RunTo(run, 5000);
            BeginTelekinesis(run);
            Observe(run, new WorldPosition(0, 3, 0));
            EndTelekinesis(run);
            Observe(run, new WorldPosition(0, 1, 0), contact: true);
            Observe(run, new WorldPosition(0, 0.2f, 0), settled: true);
            RunTo(run, 60000);
            Assert.That(run.Loop.World.Health.InjuryCount, Is.EqualTo(1));
            Assert.That(run.Loop.World.Perception.Witnesses.Any(w => w.SawActor && w.Witness == Bystander), Is.True);
            Assert.That(run.Loop.World.Perception.Credits, Is.Empty);
            Assert.That(Trust(run, Bystander), Is.EqualTo(50));
        }

        [Test]
        public void TelekinesisBeforeTheRelease_IsSeen_ButIsNoRescue()
        {
            var run = Start();
            RunTo(run, 3000);
            BeginTelekinesis(run);
            Assert.That(run.Loop.World.Perception.Stimuli.Single().DuringFall, Is.False);
            Observe(run, new WorldPosition(3, 5, 0), released: false);
            EndTelekinesis(run);
            RunTo(run, 5000);
            Observe(run, new WorldPosition(3, 4.5f, 0));
            Observe(run, new WorldPosition(3, 0.2f, 0), settled: true);
            Assert.That(run.Loop.World.Perception.Witnesses.Any(w => w.SawActor), Is.True);
            Assert.That(run.Loop.World.Health.InjuryCount, Is.Zero);
            Assert.That(run.Loop.World.Perception.Credits, Is.Empty);
        }

        [Test]
        public void TelekinesisWithoutAnObservedActorPosition_ShowsOnlyThePhenomenon()
        {
            var run = Start();
            RunTo(run, 5000);
            BeginTelekinesis(run, withPosition: false);
            Observe(run, new WorldPosition(2, 5, 0));
            EndTelekinesis(run);
            Observe(run, new WorldPosition(3, 0.2f, 0), settled: true);
            Assert.That(WitnessesOf(run, StimulusKind.AnomalousMotion).Any(w => w.Witness == Bystander), Is.True);
            Assert.That(run.Loop.World.Perception.Witnesses.Any(w => w.SawActor), Is.False);
            Assert.That(run.Loop.World.Perception.Credits, Is.Empty);
        }

        [Test]
        public void LoopWithoutPerception_RecordsNoStimuli()
        {
            var session = SessionRuntime.CreateNew(CausalChainTestContent.CreateSession());
            session.StartFirstLoop();
            var run = Attach(session);
            RunTo(run, 5000);
            BeginTelekinesis(run);
            Observe(run, new WorldPosition(0, 1, 0), contact: true);
            RunTo(run, 20000);
            Assert.That(run.Loop.World.Perception.Profile, Is.Null);
            Assert.That(run.Loop.World.Perception.Stimuli, Is.Empty);
            Assert.That(run.Loop.World.Causality.Nodes.Any(n => n.Rule.StartsWith("Perception")), Is.False);
            Assert.That(WorldSnapshot.Validate(run.Loop.World), Is.Empty);
        }

        // ---- Unrelated actions ----

        private static string MainChain(Run run)
        {
            var world = run.Loop.World;
            var text = new StringBuilder();
            foreach (var n in world.Causality.Nodes) text.Append(n.Kind).Append('@').Append(n.Time.Milliseconds).Append(':').Append(n.Subject.Value).Append(';');
            foreach (var i in world.Health.GetInjuries()) text.Append("injury:").Append(i.Actor.Value).Append(';');
            foreach (var c in world.Care.GetCases()) text.Append("care:").Append(c.Status).Append('@').Append(c.ChangedAt.Milliseconds).Append(';');
            var a = Appointment(run);
            text.Append("appointment:").Append(a.Status).Append(a.HeldAt?.Milliseconds).Append(';');
            foreach (var npc in world.Npcs.GetAll()) text.Append(npc.Actor.Value).Append(npc.Status).Append(npc.Origin).Append(npc.StartedAt.Milliseconds).Append(';');
            foreach (var actor in new[] { Sender, Recipient, Bystander })
                foreach (var k in world.Knowledge.GetKnowledgeOf(actor)) text.Append(actor.Value).Append('=').Append(k.Key.Value).Append(';');
            foreach (var w in world.Perception.Witnesses) text.Append("w:").Append(w.Witness.Value).Append(w.SawActor).Append(';');
            text.Append("trust:").Append(Trust(run, Bystander));
            return text.ToString();
        }

        [TestCase(Intervention.None)]
        [TestCase(Intervention.Telekinesis)]
        public void UnrelatedPlayerActions_DoNotChangeTheMainChain(Intervention intervention)
        {
            var baseline = Play(intervention, withBox: true);
            RunTo(baseline, 300000);

            var run = Start(withBox: true);
            var steps = Script(intervention);
            // Before the accident: pick up and drop an unrelated box, move it with telekinesis, let time pass.
            RunTo(run, 1500);
            var pickUp = run.Items.PickUp(new PickUpItemRequest(Player, _box, 1));
            run.Loop.Simulation.Tick(0);
            Assert.That(run.Items.Refresh(pickUp).Status, Is.EqualTo(ItemInteractionStatus.Completed));
            var drop = run.Items.Drop(new DropItemRequest(Player, Box));
            run.Loop.Simulation.Tick(0);
            Assert.That(run.Items.Refresh(drop).Status, Is.EqualTo(ItemInteractionStatus.Completed));
            Complete(run, run.Telekinesis.Begin(Player, _box, 2, WitnessTestContent.PlayerSpot));
            Assert.That(run.Loop.World.Perception.Stimuli, Is.Empty, "Telekinesis on an unrelated item is not a hazard phenomenon here.");
            EndTelekinesis(run);
            foreach (var step in steps) step(run);
            // After the accident: the same unrelated actions again.
            Complete(run, run.Telekinesis.Begin(Player, _box, 2, WitnessTestContent.PlayerSpot));
            EndTelekinesis(run);
            RunTo(run, 300000);

            Assert.That(MainChain(run), Is.EqualTo(MainChain(baseline)));
            Assert.That(WorldSnapshot.Validate(run.Loop.World), Is.Empty);
        }

        // ---- Determinism, save/load, prediction, new loop ----

        [TestCase(Intervention.None)]
        [TestCase(Intervention.Telekinesis)]
        public void FrameSplitting_DoesNotChangeTheWorld(Intervention intervention)
        {
            var whole = Play(intervention);
            RunTo(whole, 300000);
            var split = Play(intervention);
            while (split.Loop.Simulation.Now.Milliseconds < 300000) split.Loop.Simulation.Tick(0.37);
            RunTo(split, 300000);
            Assert.That(Encoding.UTF8.GetString(WorldText(split)), Is.EqualTo(Encoding.UTF8.GetString(WorldText(whole))));
        }

        private byte[] WorldText(Run run)
        {
            var data = WorldSnapshot.Capture(run.Loop.World, _codec);
            data.Session = "compared";
            return SaveJson.ToBytes(data);
        }

        [TestCase(Intervention.None, 1)]
        [TestCase(Intervention.None, 2)]
        [TestCase(Intervention.None, 3)]
        [TestCase(Intervention.None, 4)]
        [TestCase(Intervention.MoveBefore, 2)]
        [TestCase(Intervention.MoveBefore, 4)]
        [TestCase(Intervention.Telekinesis, 2)]
        [TestCase(Intervention.Telekinesis, 3)]
        [TestCase(Intervention.Telekinesis, 4)]
        [TestCase(Intervention.Telekinesis, 5)]
        [TestCase(Intervention.Telekinesis, 6)]
        public void FileSaveLoad_BetweenAnyTwoSteps_ContinuesLikeTheUninterruptedRun(Intervention intervention, int savedAfter)
        {
            var original = Start();
            var steps = Script(intervention);
            for (var i = 0; i < savedAfter; i++) steps[i](original);
            Settle(original);
            var store = new FileSessionSaveStore(_folder, original.Session.Id);
            Assert.That(store.Commit(SessionSnapshots.Capture(original.Session, _codec), SaveReasons.Manual, 0).IsCommitted, Is.True);
            var loaded = Attach(SessionSnapshots.Restore(store.LoadCurrent().Snapshot, original.Session.Definition, _codec));
            Assert.That(WorldSnapshot.Validate(loaded.Loop.World), Is.Empty);
            for (var i = savedAfter; i < steps.Count; i++) { steps[i](original); steps[i](loaded); }
            RunTo(original, 300000);
            RunTo(loaded, 300000);
            Assert.That(Encoding.UTF8.GetString(WorldBytes(loaded)), Is.EqualTo(Encoding.UTF8.GetString(WorldBytes(original))));
        }

        [Test]
        public void Prediction_DoesNotChangeTheActualWitnessesOrTrust()
        {
            var run = Play(Intervention.Telekinesis);
            Settle(run);
            var before = SaveJson.ToBytes(SessionSnapshots.Capture(run.Session, _codec));
            var result = new PredictionSandbox(_codec).Predict(run.Session, GameDuration.FromSeconds(120));
            Assert.That(result.Fault, Is.Null);
            Assert.That(SaveJson.ToBytes(SessionSnapshots.Capture(run.Session, _codec)), Is.EqualTo(before));
            Assert.That(Trust(run, Bystander), Is.EqualTo(55));
        }

        [Test]
        public void NewLoop_ForgetsWitnessesAndTrust_ButKeepsTheRule()
        {
            var run = Play(Intervention.Telekinesis);
            Complete(run, run.Loop.Termination.Restart(Player));
            Assert.That(run.Session.AdvanceToNextLoop().Succeeded, Is.True);
            _runs.Remove(run);
            var next = Attach(run.Session);
            Assert.That(next.Loop.World.Perception.Profile, Is.EqualTo(WitnessTestContent.Profile(WitnessLayout.Visible)));
            Assert.That(next.Loop.World.Perception.Stimuli, Is.Empty);
            Assert.That(next.Loop.World.Perception.Credits, Is.Empty);
            Assert.That(Trust(next, Bystander), Is.EqualTo(50));
            Assert.That(next.Loop.World.NpcSocial.ForObserver(Bystander).Memories, Is.Empty);
        }

        // ---- Snapshot meaning checks ----

        [TestCase("dropWitnessTrace")]
        [TestCase("creditWithoutMemory")]
        [TestCase("memoryWithoutCredit")]
        [TestCase("witnessObservationOfAnother")]
        [TestCase("stimulusAllocator")]
        [TestCase("trustTampered")]
        [TestCase("sawActorWithoutObservation")]
        [TestCase("unresolvedWithWitness")]
        [TestCase("profileRemoved")]
        [TestCase("missingSection")]
        public void Snapshot_WithInconsistentPerception_IsRejected(string corruption)
        {
            var run = Play(Intervention.Telekinesis);
            var data = SaveJson.FromBytes<WorldSnapshotData>(WorldBytes(run));
            Assert.That(WorldSnapshot.Restore(SaveJson.FromBytes<WorldSnapshotData>(SaveJson.ToBytes(data)), _codec), Is.Not.Null);
            var p = data.Perception;
            switch (corruption)
            {
                case "dropWitnessTrace":
                    data.Causality.Nodes = data.Causality.Nodes.Where(n => n.Kind != "RescuePerceived").ToArray();
                    data.Causality.NextId--;
                    break;
                case "creditWithoutMemory":
                    data.NpcSocial.Memories = Array.Empty<NpcMemoryData>();
                    data.NpcSocial.Relationships = Array.Empty<NpcRelationshipData>();
                    break;
                case "memoryWithoutCredit":
                    p.Credits = Array.Empty<RescueCreditData>();
                    break;
                case "witnessObservationOfAnother":
                    var a = p.Witnesses.First(w => w.Witness == Bystander.Value);
                    var b = p.Witnesses.First(w => w.Witness != Bystander.Value);
                    a.Observation = b.Observation;
                    break;
                case "stimulusAllocator":
                    p.NextStimulusId += 2;
                    break;
                case "trustTampered":
                    data.NpcSocial.Relationships[0].Trust = 90;
                    break;
                case "sawActorWithoutObservation":
                    p.Witnesses.First(w => w.Witness == Recipient.Value).ActorObservation = p.Witnesses.First(w => w.ActorObservation > 0).ActorObservation;
                    break;
                case "unresolvedWithWitness":
                    p.Stimuli[0].Trace = 0;
                    break;
                case "profileRemoved":
                    data.Perception.Profile = null;
                    break;
                case "missingSection":
                    data.Perception = null;
                    break;
            }
            var bytes = SaveJson.ToBytes(data);
            Assert.That(Failure(() => WorldSnapshot.Restore(SaveJson.FromBytes<WorldSnapshotData>(bytes), _codec)), Is.InstanceOf<SnapshotException>());
        }

        [Test]
        public void SavedPerceptionForAnotherLayout_IsRejectedByTheRuntime()
        {
            var run = Start();
            RunTo(run, 2000);
            var store = new FileSessionSaveStore(_folder, run.Session.Id);
            Assert.That(store.Commit(SessionSnapshots.Capture(run.Session, _codec), SaveReasons.Manual, 0).IsCommitted, Is.True);
            var other = WitnessTestContent.CreateSession(WitnessLayout.ActorHidden);
            Assert.That(Failure(() => SessionSnapshots.Restore(store.LoadCurrent().Snapshot, other, _codec).Dispose()), Is.Not.Null);
        }
    }
}
