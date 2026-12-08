using System;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Content;
using PastFuture.Application.Entities;
using PastFuture.Application.Loops;
using PastFuture.Application.Physics;
using PastFuture.Domain.Appointments;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Medical;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Physics;
using PastFuture.Domain.Spatial;

namespace PastFuture.Tests.EditMode.Causality
{
    // ADR-598. The play-scene fixture keeps the step 5 chain and only moves the release later. Shared unchanged with
    // headless. Handover ID 없음 (fixture timings are provisional).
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
        public void PlayContent_DiffersFromTheStep5FixtureOnlyInReleaseTimeAndTheSendersFirstWalk()
        {
            var play = CausalChainPlayContent.CreateSession().Loop;
            var step5 = CausalChainTestContent.CreateSession().Loop;
            Assert.That(CausalChainPlayContent.CreateSession().Content, Is.Not.EqualTo(CausalChainTestContent.CreateSession().Content));
            Assert.That(play.Protagonist, Is.EqualTo(step5.Protagonist));
            Assert.That(play.InitialActors.ToArray(), Is.EqualTo(step5.InitialActors.ToArray()));

            var hazard = play.FallingHazards.Single();
            var original = step5.FallingHazards.Single();
            Assert.That(hazard.Item, Is.EqualTo(original.Item));
            Assert.That(hazard.ReleaseAt.Milliseconds, Is.EqualTo(30000));
            Assert.That(original.ReleaseAt.Milliseconds, Is.EqualTo(5000));
            Assert.That(hazard.InitialBody.Position, Is.EqualTo(original.InitialBody.Position));
            Assert.That(hazard.Mass, Is.EqualTo(original.Mass));
            Assert.That(hazard.MinimumImpactSpeed, Is.EqualTo(original.MinimumImpactSpeed));

            for (var i = 0; i < play.Npcs.Count; i++)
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
