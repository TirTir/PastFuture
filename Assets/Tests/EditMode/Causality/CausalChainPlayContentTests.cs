using System;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Abilities;
using PastFuture.Application.Content;
using PastFuture.Application.Entities;
using PastFuture.Application.Loops;
using PastFuture.Application.Physics;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Appointments;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Medical;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Perception;
using PastFuture.Domain.Physics;
using PastFuture.Domain.Spatial;

namespace PastFuture.Tests.EditMode.Causality
{
    // ADR-598. The play-scene fixture keeps the step 5 chain and only moves the release later; ADR-600 adds a bystander
    // and one wall for the witness rule. Shared unchanged with headless. Handover ID 없음 (fixture values are provisional).
    public sealed class CausalChainPlayContentTests
    {
        private static readonly EntityId Sender = CausalChainPlayContent.Sender, Recipient = CausalChainPlayContent.Recipient,
            Pot = CausalChainPlayContent.Pot;

        private sealed class View : IEntityPresentation
        {
            public View(EntityId entity) => EntityId = entity;
            public EntityId EntityId { get; }
            public string DebugName => EntityId.ToString();
        }

        private SessionRuntime _session;
        private EntityPresentationRegistry _registry;
        private LoopRuntime Loop => _session.ActiveLoop;

        [SetUp]
        public void SetUp()
        {
            _session = SessionRuntime.CreateNew(CausalChainPlayContent.CreateSession());
            _session.StartFirstLoop().Simulation.SetTimeScale(1);
            _registry = new EntityPresentationRegistry();
        }

        [TearDown]
        public void TearDown() => _session?.Dispose();

        private EntityBinding Bind(EntityId id)
        {
            Assert.That(_registry.TryBind(id, new View(id), out var binding), Is.EqualTo(BindResult.Bound));
            return binding;
        }

        private void RunTo(long milliseconds)
        {
            var guard = 0;
            while (Loop.Simulation.Now.Milliseconds < milliseconds && !Loop.Simulation.IsFinal)
            {
                Loop.Simulation.Tick(Math.Min((milliseconds - Loop.Simulation.Now.Milliseconds) / 1000.0, 30));
                Assert.That(++guard, Is.LessThan(10000), "Clock did not advance.");
            }
        }

        private AppointmentState Appointment()
        {
            Assert.That(Loop.World.Appointments.TryGet(CausalChainPlayContent.AppointmentId, out var state), Is.True);
            return state;
        }

        private NpcState Npc(EntityId actor) => Loop.World.Npcs.GetAll().Single(n => n.Actor == actor);

        [Test]
        public void PlayContent_DiffersFromTheStep5FixtureOnlyInReleaseTimeTheSendersFirstWalkAndTheWitnessSetup()
        {
            var play = CausalChainPlayContent.CreateSession().Loop;
            var step5 = CausalChainTestContent.CreateSession().Loop;
            Assert.That(CausalChainPlayContent.CreateSession().Content, Is.Not.EqualTo(CausalChainTestContent.CreateSession().Content));
            Assert.That(play.Protagonist, Is.EqualTo(step5.Protagonist));
            Assert.That(play.InitialActors.ToArray(), Is.EqualTo(step5.InitialActors.Concat(new[] { CausalChainPlayContent.Bystander }).ToArray()));
            Assert.That(step5.Perception, Is.Null);
            Assert.That(play.Perception, Is.EqualTo(CausalChainPlayContent.Perception));
            var bystander = play.Npcs.Single(n => n.Actor == CausalChainPlayContent.Bystander);
            Assert.That(bystander.InitialPosition, Is.EqualTo(CausalChainPlayContent.BystanderSpot));
            Assert.That(bystander.Steps.All(s => s.Destination.Equals(CausalChainPlayContent.BystanderSpot)), Is.True, "The bystander stays put.");

            var hazard = play.FallingHazards.Single();
            var original = step5.FallingHazards.Single();
            Assert.That(hazard.Item, Is.EqualTo(original.Item));
            Assert.That(hazard.ReleaseAt.Milliseconds, Is.EqualTo(30000));
            Assert.That(original.ReleaseAt.Milliseconds, Is.EqualTo(5000));
            Assert.That(hazard.InitialBody.Position, Is.EqualTo(original.InitialBody.Position));
            Assert.That(hazard.Mass, Is.EqualTo(original.Mass));
            Assert.That(hazard.MinimumImpactSpeed, Is.EqualTo(original.MinimumImpactSpeed));

            Assert.That(play.Npcs.Count, Is.EqualTo(step5.Npcs.Count + 1));
            for (var i = 0; i < step5.Npcs.Count; i++)
            {
                var a = play.Npcs[i];
                var b = step5.Npcs[i];
                Assert.That(a.Actor, Is.EqualTo(b.Actor));
                Assert.That(a.InitialPosition, Is.EqualTo(b.InitialPosition));
                Assert.That(a.Steps.Count, Is.EqualTo(b.Steps.Count));
                for (var s = 0; s < a.Steps.Count; s++)
                {
                    Assert.That(a.Steps[s].Activity, Is.EqualTo(b.Steps[s].Activity));
                    Assert.That(a.Steps[s].NotBefore, Is.EqualTo(b.Steps[s].NotBefore));
                    Assert.That(a.Steps[s].Destination, Is.EqualTo(b.Steps[s].Destination));
                    Assert.That(a.Steps[s].ActivityTime, Is.EqualTo(b.Steps[s].ActivityTime));
                    var walk = a.Actor == Sender && s == 0;
                    Assert.That(a.Steps[s].TravelTime, Is.EqualTo(walk ? CausalChainPlayContent.SenderWalk : b.Steps[s].TravelTime));
                }
            }

            var care = play.CareProfiles.Single();
            var careOriginal = step5.CareProfiles.Single();
            Assert.That((care.Actor, care.Hospital, care.Wait, care.Transport, care.Treatment, care.ReturnTravel),
                Is.EqualTo((careOriginal.Actor, careOriginal.Hospital, careOriginal.Wait, careOriginal.Transport, careOriginal.Treatment, careOriginal.ReturnTravel)));
            Assert.That(play.Appointments.Single().SameAs(step5.Appointments.Single()), Is.True);
        }

        [Test]
        public void PlayContent_SenderIsUnderThePotWhenItIsReleased()
        {
            RunTo(CausalChainPlayContent.ReleaseAt.Milliseconds);
            var position = Npc(Sender).PositionAt(Loop.Simulation.Now);
            var pot = CausalChainPlayContent.PotStart;
            Assert.That(Math.Abs(position.X - pot.X), Is.LessThan(0.2f));
            Assert.That(Math.Abs(position.Z - pot.Z), Is.LessThan(0.2f));
            Assert.That(Npc(Sender).Status, Is.EqualTo(NpcRoutineStatus.Moving));
            Assert.That(Loop.FallingHazards.TryGet(Pot, out var hazard) && hazard.Status == FallingHazardStatus.ReleaseRequested, Is.True);
        }

        [Test]
        public void PlayContent_InjuryAtRelease_DelaysCarePastTheDeadline_AndMissesTheAppointmentWithoutTransfer()
        {
            var pot = Bind(Pot);
            var sender = Bind(Sender);
            Bind(Recipient);
            RunTo(CausalChainPlayContent.ReleaseAt.Milliseconds);
            Assert.That(Loop.FallingHazards.TryGet(Pot, out var state), Is.True);
            var submitted = Loop.FallingHazards.Observe(new FallingHazardObservation(Loop.FallingHazards.Context, pot, sender, state.Sequence + 1,
                new HazardBodyState(new WorldPosition(0, 1, 0), BodyRotation.Identity, new WorldPosition(0, -7, 0), new WorldPosition(0, 0, 0)),
                false, 7, state.ReleaseEvent), _registry);
            Assert.That(submitted.IsAccepted, Is.True, submitted.ToString());
            Loop.Simulation.Tick(0);
            Assert.That(Loop.World.Health.IsIncapacitated(Sender), Is.True);

            RunTo(300000);
            Assert.That(Loop.World.Care.GetCases().Single().Status, Is.EqualTo(CareStatus.Completed));
            Assert.That(Appointment().Status, Is.EqualTo(AppointmentStatus.Missed));
            Assert.That(Appointment().MessageId, Is.Zero);
            Assert.That(Loop.World.Communication.ForObserver(Recipient).Messages, Is.Empty);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void PlayContent_WhoSeesTheRescuer_DependsOnWhereThePlayerStands(bool standAtSpawn)
        {
            var pot = Bind(Pot);
            Bind(Sender);
            var telekinesis = new TelekinesisService(Loop.Simulation, _registry);
            RunTo(CausalChainPlayContent.ReleaseAt.Milliseconds);
            // At the spawn the wall hides the player from the street NPCs; on the street side it hides the player from the bystander.
            var where = standAtSpawn ? new WorldPosition(-3, 0.05f, -4) : new WorldPosition(2, 0, 2);
            var begin = telekinesis.Begin(CausalChainPlayContent.Player, pot, 6, where);
            Loop.Simulation.Tick(0);
            Assert.That(Loop.Simulation.TryGetReceipt(begin.Id, out var receipt) && receipt.IsCompleted, Is.True, receipt?.ToString());
            Observe(pot, new WorldPosition(3, 4, 0), false);
            Assert.That(telekinesis.TryGetActive(CausalChainPlayContent.Player, out var activation), Is.True);
            telekinesis.End(CausalChainPlayContent.Player, activation.Id, AbilityActivationEndReason.Released);
            Loop.Simulation.Tick(0);
            Observe(pot, new WorldPosition(3, 0.2f, 0), true);

            var seenBy = Loop.World.Perception.Witnesses.Where(w => w.SawActor).Select(w => w.Witness).OrderBy(e => e.Value).ToArray();
            Assert.That(seenBy, Is.EqualTo(standAtSpawn
                ? new[] { CausalChainPlayContent.Bystander }
                : new[] { Sender, Recipient }));
            Assert.That(Loop.World.Health.InjuryCount, Is.Zero);
            Assert.That(Loop.World.Perception.Credits.Count, Is.EqualTo(seenBy.Length));
            Assert.That(Loop.World.NpcSocial.ForObserver(CausalChainPlayContent.Bystander).TrustIn(CausalChainPlayContent.Player), Is.EqualTo(standAtSpawn ? 55 : 50));
            Assert.That(Loop.World.NpcSocial.ForObserver(Sender).TrustIn(CausalChainPlayContent.Player), Is.EqualTo(standAtSpawn ? 50 : 55));
        }

        private void Observe(EntityBinding pot, WorldPosition position, bool settled)
        {
            Assert.That(Loop.FallingHazards.TryGet(Pot, out var state), Is.True);
            var submitted = Loop.FallingHazards.Observe(new FallingHazardObservation(Loop.FallingHazards.Context, pot, default(EntityBinding), state.Sequence + 1,
                new HazardBodyState(position, BodyRotation.Identity, settled ? new WorldPosition(0, 0, 0) : new WorldPosition(0, -5, 0), new WorldPosition(0, 0, 0)),
                settled, 0, state.ReleaseEvent), _registry);
            Assert.That(submitted.IsAccepted, Is.True, submitted.ToString());
            Loop.Simulation.Tick(0);
            Assert.That(Loop.Simulation.TryGetReceipt(submitted.Id, out var receipt) && receipt.IsCompleted, Is.True, receipt?.ToString());
        }

        [Test]
        public void PlayContent_WithoutContact_SenderKeepsTheRoutine_AndHandsOverAtTheAppointment()
        {
            RunTo(130000);
            Assert.That(Loop.World.Health.InjuryCount, Is.Zero);
            Assert.That(Loop.World.Care.GetCases(), Is.Empty);
            Assert.That(Appointment().Status, Is.EqualTo(AppointmentStatus.Held));
            Assert.That(Appointment().ReadClaimId, Is.GreaterThan(0));
            Assert.That(Loop.World.Communication.ForObserver(Recipient).Messages.Count(), Is.EqualTo(1));
        }
    }
}
