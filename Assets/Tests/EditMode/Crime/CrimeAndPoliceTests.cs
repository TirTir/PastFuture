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
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Crime;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.Crime
{
    // ADR-632 (M6 step 6): an actual trespass, the keeper who sees it, the report that reaches the test officer after a
    // delay, the officer's case and its walk to the scene are separate records. Handover ID 없음 (16-13 has no original test
    // ids). Same source is linked by headless. Since ADR-633 the main scenario's officer can also arrest; these tests keep the
    // step 6 rules with an officer that only looks (no custody), and ArrestAndCustodyTests covers the arrest.
    public sealed class CrimeAndPoliceTests
    {
        private static readonly EntityId Player = MainScenarioContent.Protagonist;
        private static readonly EntityId Shed = HarborShedContent.Facility;
        private static readonly EntityId Keeper = HarborShedContent.Keeper;
        private static readonly EntityId Officer = HarborPoliceContent.Officer;

        /// <summary>Inside the shed, about 2 m from the keeper's post.</summary>
        private static readonly WorldPosition Inside = new WorldPosition(14, 0.05f, -110);

        /// <summary>In the square, outside the shed: 1.5 m from where the officer looks around.</summary>
        private static readonly WorldPosition NearScene = new WorldPosition(7, 0.05f, -107);

        /// <summary>In the square, far from the shed's door.</summary>
        private static readonly WorldPosition Away = new WorldPosition(0, 0.05f, -100);

        private readonly ScheduledEventPayloadCodecs _codecs = ScheduledEventPayloadCodecs.CreateDefault();
        private readonly List<SessionRuntime> _sessions = new List<SessionRuntime>();
        private string _folder;

        private sealed class View : IEntityPresentation
        {
            public View(EntityId id) => EntityId = id;
            public EntityId EntityId { get; }
            public string DebugName => EntityId.ToString();
        }

        private sealed class Run
        {
            public SessionRuntime Session;
            public EntityPresentationRegistry Views;
            public EntityBinding Binding;
            public LoopRuntime Loop => Session.ActiveLoop;
            public CrimeStore Crime => Loop.World.Crime;
        }

        [SetUp]
        public void SetUp() => _folder = Path.Combine(Path.GetTempPath(), "PastFutureCrime", Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            foreach (var session in _sessions) session.Dispose();
            _sessions.Clear();
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        /// <summary>The test crime with an officer that only looks (ADR-632, no custody).</summary>
        private static CrimeDefinition LookOnly() => new CrimeDefinition(HarborPoliceContent.Create().Trespasses, HarborPoliceContent.Create().Police);

        /// <summary>
        /// The shed with its keeper, the officer and <paramref name="crime"/> (the look-only test crime by default), nothing else.
        /// A crime with custody also gets the main economy (its fine account).
        /// </summary>
        private static SessionDefinition ShedAndOfficer(CrimeDefinition crime = null, NpcRoutineDefinition officer = null)
        {
            crime = crime ?? LookOnly();
            return new SessionDefinition(new ContentVersion("Test.Crime", 1),
                new LoopDefinition("Test.Crime", Player, AbilitySelectionPolicy.ChooseOne, MainScenarioContent.CreateAbilities(), null,
                    new[] { Keeper, Officer }, new[] { HarborShedContent.CreateKeeperRoutine(), officer ?? HarborPoliceContent.CreateOfficerRoutine() },
                    playerStart: PlayerPose.At(Away), city: MainCityContent.Create(), facilities: new[] { HarborShedContent.Create() },
                    npcPace: MainCityContent.NpcPace, economy: crime.Custody == null ? null : MainScenarioContent.CreateEconomy(), crime: crime, transit: crime.Custody == null ? null : HarborBusContent.Create()));
        }

        private Run Start(SessionDefinition definition = null)
        {
            var run = new Run { Session = SessionRuntime.CreateNew(definition ?? MainScenarioContent.CreateSessionDefinition()) };
            _sessions.Add(run.Session);
            run.Session.StartFirstLoop();
            Bind(run);
            run.Loop.Simulation.SetTimeScale(1);
            Execute(run, run.Loop.Abilities.Select(Player, new EntityId(109)));
            run.Loop.Simulation.Tick(0);
            Assert.That(run.Loop.Simulation.Clock.IsHeld, Is.False);
            return run;
        }

        private static void Bind(Run run)
        {
            run.Views = new EntityPresentationRegistry();
            Assert.That(run.Views.TryBind(Player, new View(Player), out run.Binding), Is.EqualTo(BindResult.Bound));
        }

        private static void Execute(Run run, CommandSubmission command)
        {
            Assert.That(command.IsAccepted, Is.True, command.ToString());
            run.Loop.Simulation.Tick(0);
            Assert.That(run.Loop.Simulation.TryGetReceipt(command.Id, out var receipt) && receipt.IsCompleted, Is.True, receipt?.ToString());
        }

        private static void Move(Run run, WorldPosition position)
        {
            var poses = run.Loop.PlayerPoses;
            Execute(run, poses.Observe(new PlayerPoseObservation(poses.Context, run.Binding, poses.IssueSequence(), PlayerPose.At(position)), run.Views));
        }

        private static void AdvanceTo(Run run, GameTime time)
        {
            var ms = time.Milliseconds - run.Loop.Simulation.Now.Milliseconds;
            Assert.That(ms, Is.GreaterThanOrEqualTo(0));
            while (ms > 0)
            {
                var step = Math.Min(ms, 60_000);
                run.Loop.Simulation.Tick(step / 1000.0);
                ms -= step;
            }

            Assert.That(run.Loop.Simulation.Now, Is.EqualTo(time));
        }

        private static void ToSafePoint(Run run)
        {
            for (var i = 0; i < 10 && !run.Session.IsAtSafePoint; i++) run.Loop.Simulation.Tick(1);
            Assert.That(run.Session.IsAtSafePoint, Is.True);
        }

        private static WorldCommitResult Commit(Run run, params WorldOperation[] operations)
        {
            var change = run.Loop.World.BeginChange(run.Loop.Simulation.Now);
            foreach (var operation in operations) change.Add(operation);
            return run.Loop.World.Commit(change.Build());
        }

        private static NpcState OfficerState(Run run)
        {
            Assert.That(run.Loop.World.Npcs.TryGet(Officer, out var state), Is.True);
            return state;
        }

        private static bool Between(GameTime time, GameTime from, GameTime to) => time >= from && time <= to;

        private static Exception Failure(Action action)
        {
            try { action(); return null; }
            catch (Exception e) { return e; }
        }

        private Run SaveAndLoad(Run run)
        {
            ToSafePoint(run);
            var store = new FileSessionSaveStore(Path.Combine(_folder, Guid.NewGuid().ToString("N")), run.Session.Id);
            Assert.That(new SessionSaveService(store, _codecs).Save(run.Session, SaveReasons.Manual).IsSaved, Is.True);
            var load = SessionSaveService.Load(store, run.Session.Definition, _codecs);
            Assert.That(load.Succeeded, Is.True, load.ToString());
            _sessions.Add(load.Session);
            var loaded = new Run { Session = load.Session };
            Bind(loaded);
            loaded.Loop.Simulation.SetTimeScale(1);
            return loaded;
        }

        // --- The actual crime ------------------------------------------------------------------------------------------

        [Test]
        public void Trespass_IsAnActualCrimeEvenUnseen_AndBeingInsideDuringBusinessIsNot()
        {
            var run = Start(ShedAndOfficer());
            AdvanceTo(run, GameTime.At(1, 7, 0));
            Move(run, Inside);
            var crime = run.Crime.Crimes.Single();
            Assert.That((crime.Actor, crime.Facility, crime.IsOpen, crime.Start), Is.EqualTo((Player, Shed, true, GameTime.At(1, 7, 0))));
            Assert.That(run.Loop.Crime.OngoingCrime, Is.SameAs(crime));
            AdvanceTo(run, GameTime.At(1, 7, 30));
            Move(run, Away);
            crime = run.Crime.Crimes.Single();
            Assert.That((crime.IsOpen, crime.End), Is.EqualTo((false, GameTime.At(1, 7, 30))), "one stay is one crime");
            Assert.That((run.Crime.Witnesses.Count, run.Crime.Cases.Count), Is.EqualTo((0, 0)), "the keeper was still at home: nobody saw it");

            AdvanceTo(run, GameTime.At(1, 9, 0));
            Move(run, Inside);
            AdvanceTo(run, GameTime.At(1, 9, 30));
            Assert.That(run.Crime.Crimes.Count, Is.EqualTo(1), "being inside during business is no crime");
            Assert.That(run.Loop.Crime.OngoingCrime, Is.Null);
            Assert.That(WorldSnapshot.Validate(run.Loop.World), Is.Empty);
        }

        // --- Witness, report, case and dispatch ------------------------------------------------------------------------

        [Test]
        public void Keeper_SeesTheTrespasser_TheOfficerLearnsAfterTenMinutes_WalksToTheScene_AndComesBack()
        {
            var run = Start(ShedAndOfficer());
            AdvanceTo(run, GameTime.At(1, 7, 0));
            Move(run, Inside);
            AdvanceTo(run, GameTime.At(1, 7, 55));
            var witness = run.Crime.Witnesses.Single();
            Assert.That((witness.Witness, witness.Perceived, witness.Crime), Is.EqualTo((Keeper, Player, 1L)), "recognised within 6 m");
            Assert.That(Between(witness.Time, GameTime.At(1, 7, 51), GameTime.At(1, 7, 53)), Is.True, "when the keeper came in: " + witness.Time);
            Assert.That(witness.Message, Is.GreaterThan(0L), "the keeper called the officer");
            Assert.That(run.Crime.Cases, Is.Empty, "the call has not arrived yet");
            var keeperKnows = run.Loop.Knowledge.ForActor(Keeper).Reader.GetAll().Single(v => v.Key == CrimeOperations.ReportKey(Shed, 1));
            Assert.That(keeperKnows.Verification, Is.EqualTo(KnowledgeVerification.DirectObservation));

            AdvanceTo(run, GameTime.At(1, 8, 3));
            var record = run.Crime.Cases.Single();
            Assert.That((record.Officer, record.Place, record.Suspect, record.LastKnown), Is.EqualTo((Officer, Shed, Player, Inside)));
            Assert.That(record.OpenedAt.Milliseconds - witness.Time.Milliseconds, Is.InRange(600_000L, 601_000L), "the call takes 10 minutes");
            var officerKnows = run.Loop.Knowledge.ForActor(Officer).Reader.GetAll().Single(v => v.Key == CrimeOperations.ReportKey(Shed, 1));
            Assert.That(officerKnows.Verification, Is.EqualTo(KnowledgeVerification.Reported), "the officer only heard it");
            Assert.That(record.Status, Is.EqualTo(CaseStatus.Responding), "on duty, the officer goes at once");
            var walk = OfficerState(run);
            Assert.That((walk.Status, walk.Origin, walk.Destination), Is.EqualTo((NpcRoutineStatus.Responding, HarborPoliceContent.Post, HarborPoliceContent.ShedScene)));
            Assert.That(walk.EndsAt - walk.StartedAt, Is.EqualTo(GameDuration.FromMinutes(4)), "16.8 m at the NPC pace");
            var crime = run.Crime.Crimes.Single();
            Assert.That((crime.IsOpen, crime.End), Is.EqualTo((false, GameTime.At(1, 8, 0))), "business opened: the actual crime ended at 08:00");

            AdvanceTo(run, walk.EndsAt + GameDuration.FromMinutes(1));
            var dispatch = run.Crime.Dispatches.Single();
            Assert.That((dispatch.Phase, OfficerState(run).PositionAt(run.Loop.Simulation.Now)), Is.EqualTo((DispatchPhase.Inspecting, HarborPoliceContent.ShedScene)));
            Assert.That(run.Crime.Cases.Single().Spotted, Is.EqualTo(EntityId.None), "the protagonist is still inside, behind the wall");
            Move(run, NearScene);
            run.Loop.Simulation.Tick(1);
            record = run.Crime.Cases.Single();
            Assert.That((record.Spotted, record.LastKnown), Is.EqualTo((Player, NearScene)), "the officer saw the named suspect near the scene");

            AdvanceTo(run, GameTime.At(1, 8, 30));
            Assert.That((run.Crime.Dispatches.Single().Phase, run.Crime.Cases.Single().Status), Is.EqualTo((DispatchPhase.Done, CaseStatus.Inspected)));
            var back = OfficerState(run);
            Assert.That((back.Status, back.StepIndex, back.Origin), Is.EqualTo((NpcRoutineStatus.Acting, HarborPoliceContent.Life.WorkStepOn(1), HarborPoliceContent.Post)),
                "back at the post, on the duty it left");
            Assert.That(run.Crime.Crimes.Single().Actor, Is.EqualTo(Player), "nothing the police did changed the actual crime");
            Assert.That(run.Loop.World.Health.IsDead(Player) || run.Loop.IsTerminationRequested, Is.False, "no arrest and no loop reset");
            Assert.That(WorldSnapshot.Validate(run.Loop.World), Is.Empty);

            AdvanceTo(run, GameTime.At(1, 21, 0));
            Assert.That(OfficerState(run).StepIndex, Is.EqualTo(HarborPoliceContent.Life.WorkStepOn(1) + 2), "the officer's day went on: it is home");
        }

        [Test]
        public void UnrecognisedTrespasser_IsReportedAsSomeone_AndASightingDoesNotMakeASuspect()
        {
            var nearSighted = new CrimeDefinition(new[] { new TrespassDefinition(Shed, HarborPoliceContent.ShedScene, 0.5f) },
                HarborPoliceContent.Create().Police);
            var run = Start(ShedAndOfficer(nearSighted));
            AdvanceTo(run, GameTime.At(1, 7, 0));
            Move(run, Inside);
            AdvanceTo(run, GameTime.At(1, 8, 3));
            Assert.That(run.Crime.Witnesses.Single().Perceived, Is.EqualTo(EntityId.None));
            var record = run.Crime.Cases.Single();
            Assert.That((record.Suspect, record.LastKnown), Is.EqualTo((EntityId.None, Inside)), "the police know only that someone was there");
            Assert.That(run.Crime.Crimes.Single().Actor, Is.EqualTo(Player), "the actual trespasser is still the protagonist");
            Move(run, NearScene);
            AdvanceTo(run, GameTime.At(1, 8, 9));
            record = run.Crime.Cases.Single();
            Assert.That((record.Spotted, record.Suspect, record.LastKnown), Is.EqualTo((Player, EntityId.None, Inside)),
                "being seen near the scene is remembered, not taken as the suspect");
            Assert.That(WorldSnapshot.Validate(run.Loop.World), Is.Empty);
        }

        [Test]
        public void DeadOfficer_GetsNoReport_AndADeadKeeperSeesNothing()
        {
            var run = Start(ShedAndOfficer());
            Assert.That(Commit(run, PastFuture.Domain.Health.HealthOperations.ConfirmDeath(Officer, "Test.Crime", default)).IsCommitted, Is.True);
            AdvanceTo(run, GameTime.At(1, 7, 0));
            Move(run, Inside);
            AdvanceTo(run, GameTime.At(1, 8, 30));
            var witness = run.Crime.Witnesses.Single();
            Assert.That((witness.Perceived, witness.Message), Is.EqualTo((Player, 0L)), "the keeper saw it but there was nobody to call");
            Assert.That(run.Crime.Cases, Is.Empty);

            var second = Start(ShedAndOfficer());
            Assert.That(Commit(second, PastFuture.Domain.Health.HealthOperations.ConfirmDeath(Keeper, "Test.Crime", default)).IsCommitted, Is.True);
            AdvanceTo(second, GameTime.At(1, 7, 0));
            Move(second, Inside);
            AdvanceTo(second, GameTime.At(1, 8, 30));
            Assert.That((second.Crime.Crimes.Count, second.Crime.Witnesses.Count, second.Crime.Cases.Count), Is.EqualTo((1, 0, 0)), "a crime nobody saw is never reported");
            Assert.That(WorldSnapshot.Validate(second.Loop.World), Is.Empty);
        }

        [Test]
        public void OfficerOffDuty_KeepsTheCaseOpen_UntilItIsAtItsPost()
        {
            var late = new NpcWorkLife("Harbor.Officer", Officer, "Harbor.Police", HarborPoliceContent.OfficerHome, HarborPoliceContent.BoxDoor,
                HarborPoliceContent.Post, 1, 7, 9 * 60, 20 * 60 + 30);
            var police = new PoliceDefinition(late, HarborPoliceContent.ReportDelay, HarborPoliceContent.InspectTime, HarborPoliceContent.SpotDistance);
            var crime = new CrimeDefinition(HarborPoliceContent.Create().Trespasses, police);
            var run = Start(ShedAndOfficer(crime, late.Generate(MainCityContent.Create(), MainCityContent.NpcPace)));
            AdvanceTo(run, GameTime.At(1, 7, 0));
            Move(run, Inside);
            AdvanceTo(run, GameTime.At(1, 8, 30));
            var record = run.Crime.Cases.Single();
            Assert.That((record.Status, run.Crime.Dispatches.Count), Is.EqualTo((CaseStatus.Open, 0)), "the officer read it on the way but is not at its post");
            AdvanceTo(run, GameTime.At(1, 9, 10));
            var dispatch = run.Crime.Dispatches.Single();
            Assert.That(Between(dispatch.StartedAt, GameTime.At(1, 9, 1), GameTime.At(1, 9, 3)), Is.True, "sent when its duty began: " + dispatch.StartedAt);
            Assert.That(WorldSnapshot.Validate(run.Loop.World), Is.Empty);
        }

        [Test]
        public void OfficerDyingOnTheWay_EndsTheTrip_AndTheCaseIsOpenAgain()
        {
            var run = Start(ShedAndOfficer());
            AdvanceTo(run, GameTime.At(1, 7, 0));
            Move(run, Inside);
            AdvanceTo(run, GameTime.At(1, 8, 3));
            Assert.That(OfficerState(run).Status, Is.EqualTo(NpcRoutineStatus.Responding));
            Assert.That(Commit(run, PastFuture.Domain.Health.HealthOperations.ConfirmDeath(Officer, "Test.Crime", default)).IsCommitted, Is.True);
            run.Loop.Simulation.Tick(1);
            Assert.That((run.Crime.Dispatches.Single().Phase, run.Crime.Cases.Single().Status, OfficerState(run).Status),
                Is.EqualTo((DispatchPhase.Aborted, CaseStatus.Open, NpcRoutineStatus.Interrupted)));
            AdvanceTo(run, GameTime.At(1, 9, 0));
            Assert.That(run.Crime.Dispatches.Count, Is.EqualTo(1), "nobody else goes");
            Assert.That(WorldSnapshot.Validate(run.Loop.World), Is.Empty);
        }

        // --- Saves, loops and prediction -------------------------------------------------------------------------------

        [Test]
        public void SaveAndLoad_BeforeTheCallArrives_OnTheWay_AndComingBack_GoOnAsWithoutSaving()
        {
            Run Play(bool save)
            {
                var run = Start(ShedAndOfficer());
                AdvanceTo(run, GameTime.At(1, 7, 0));
                Move(run, Inside);
                AdvanceTo(run, GameTime.At(1, 7, 56));
                if (save) run = SaveAndLoad(run);
                AdvanceTo(run, GameTime.At(1, 8, 3));
                if (save) run = SaveAndLoad(run);
                AdvanceTo(run, GameTime.At(1, 8, 6));
                Move(run, NearScene);
                AdvanceTo(run, GameTime.At(1, 8, 12));
                if (save) run = SaveAndLoad(run);
                AdvanceTo(run, GameTime.At(1, 8, 40));
                return run;
            }

            var straight = Play(false);
            var saved = Play(true);
            Assert.That(SaveJson.ToBytes(CrimeSnapshots.Capture(saved.Crime)), Is.EqualTo(SaveJson.ToBytes(CrimeSnapshots.Capture(straight.Crime))));
            var a = OfficerState(straight);
            var b = OfficerState(saved);
            Assert.That((b.Status, b.StepIndex, b.StartedAt, b.EndsAt), Is.EqualTo((a.Status, a.StepIndex, a.StartedAt, a.EndsAt)));
            Assert.That(saved.Crime.Cases.Single().Status, Is.EqualTo(CaseStatus.Inspected));
        }

        [Test]
        public void Snapshot_ThatDisagreesWithTheCrime_IsRefused()
        {
            var run = Start();
            AdvanceTo(run, GameTime.At(1, 7, 0));
            Move(run, Inside);
            AdvanceTo(run, GameTime.At(1, 8, 3));
            ToSafePoint(run);
            Assert.That(run.Crime.Dispatches.Single().Phase, Is.EqualTo(DispatchPhase.ToScene));
            var bytes = SaveJson.ToBytes(SessionSnapshots.Capture(run.Session, _codecs));
            Assert.That(Failure(() => SessionSnapshots.Restore(SaveJson.FromBytes<SessionSnapshotData>(bytes), run.Session.Definition, _codecs)), Is.Null);
            void Refused(Action<CrimeStoreData> tamper, string what)
            {
                var data = SaveJson.FromBytes<SessionSnapshotData>(bytes);
                tamper(data.ActiveLoop.World.Crime);
                Assert.That(Failure(() => SessionSnapshots.Restore(data, run.Session.Definition, _codecs)), Is.Not.Null, what);
            }

            Refused(c => c.Cases[0].Suspect = 0, "the police suspect someone the report does not name");
            Refused(c => c.Witnesses[0].Perceived = 0, "the witness says it recognised nobody, its observation says otherwise");
            Refused(c => c.Dispatches[0].Phase = (int)DispatchPhase.Inspecting, "looking around while the officer is still walking");
            Refused(c => c.Dispatches = new DispatchData[0], "the officer responds to no case");
            Refused(c => c.Cases[0].Status = (int)CaseStatus.Inspected, "inspected before arriving");
            Refused(c => c.Dispatches[0].ResumeStep += 4, "left another day's duty");
            Refused(c => c.Crimes[0].Actor = Keeper.Value, "a crime by someone this loop does not define");
            Refused(c => c.Crimes[0].End = c.Crimes[0].Start, "seen after the crime had ended");
            Refused(c => c.Crimes = new CrimeData[0], "a witness of no crime");
        }

        [Test]
        public void NewLoop_StartsWithoutCrimes_AndAPredictionReportsOnlyInsideItsSandbox()
        {
            var run = Start();
            AdvanceTo(run, GameTime.At(1, 7, 45));
            Move(run, Inside);
            ToSafePoint(run);
            var before = SaveJson.ToBytes(WorldSnapshot.Capture(run.Loop.World, _codecs));
            Assert.That(new PredictionSandbox(_codecs).Predict(run.Session, GameDuration.FromMinutes(10)), Is.Not.Null);
            Assert.That(SaveJson.ToBytes(WorldSnapshot.Capture(run.Loop.World, _codecs)), Is.EqualTo(before), "the predicted sighting and call stay in the sandbox");
            Assert.That(run.Crime.Witnesses, Is.Empty);

            AdvanceTo(run, GameTime.At(1, 8, 10));
            Assert.That((run.Crime.Witnesses.Count, run.Crime.Cases.Count), Is.EqualTo((1, 1)));
            var restart = run.Loop.Termination.Restart(Player);
            Assert.That(restart.IsAccepted, Is.True, restart.ToString());
            run.Loop.Simulation.Tick(0);
            run.Session.AdvanceToNextLoop();
            Assert.That(run.Loop.Id.Sequence, Is.EqualTo(2));
            Assert.That((run.Crime.Crimes.Count, run.Crime.Witnesses.Count, run.Crime.Cases.Count, run.Crime.Dispatches.Count), Is.EqualTo((0, 0, 0, 0)),
                "the past resets: no crime, report or case is carried over");
            Assert.That(OfficerState(run).Status, Is.EqualTo(NpcRoutineStatus.Waiting));
        }

        [Test]
        public void Definitions_NeedAFacilityOfTheLoop_AndAnOfficerLivingItsWorkLife()
        {
            Assert.That(Failure(() => new TrespassDefinition(Shed, HarborPoliceContent.ShedScene, 0)), Is.TypeOf<ArgumentException>());
            Assert.That(Failure(() => new PoliceDefinition(HarborPoliceContent.Life, GameDuration.Zero, HarborPoliceContent.InspectTime, 8)), Is.TypeOf<ArgumentException>());
            var twice = new TrespassDefinition(Shed, HarborPoliceContent.ShedScene, 6);
            Assert.That(Failure(() => new CrimeDefinition(new[] { twice, twice }, HarborPoliceContent.Create().Police)), Is.TypeOf<ArgumentException>());
            var elsewhere = new CrimeDefinition(new[] { new TrespassDefinition(new EntityId(999), HarborPoliceContent.ShedScene, 6) }, HarborPoliceContent.Create().Police);
            Assert.That(Failure(() => ShedAndOfficer(elsewhere)), Is.TypeOf<ArgumentException>(), "a trespass in no facility of the loop");
            Assert.That(Failure(() => ShedAndOfficer(officer: HarborShedContent.CreateKeeperRoutine())), Is.TypeOf<ArgumentException>(),
                "the officer needs its own routine");
            var keeperOfficer = new NpcWorkLife("HarborShed.Keeper", Keeper, "X", HarborShedContent.KeeperHome, HarborPoliceContent.BoxDoor, HarborPoliceContent.Post, 1, 7, 480, 1200);
            var own = new CrimeDefinition(HarborPoliceContent.Create().Trespasses, new PoliceDefinition(keeperOfficer, HarborPoliceContent.ReportDelay, HarborPoliceContent.InspectTime, 8));
            Assert.That(Failure(() => ShedAndOfficer(own)), Is.TypeOf<ArgumentException>(), "the keeper cannot be the officer of its own shed");
            Assert.That(CrimeOperations.TryParseReport(CrimeOperations.ReportKey(Shed, 3), CrimeOperations.ReportValue(EntityId.None, Inside), out var place, out var who, out var at)
                && place == Shed && who == EntityId.None && at.Equals(Inside), Is.True);
        }
    }
}
