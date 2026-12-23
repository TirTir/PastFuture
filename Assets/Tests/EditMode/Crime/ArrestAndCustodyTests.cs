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
using PastFuture.Domain.Commerce;
using PastFuture.Domain.Crime;
using PastFuture.Domain.Entities;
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
    // ADR-633 (M6 step 7): the test officer arrests the suspect a report named once it saw that suspect itself and reached it,
    // fines it through the ledger in the same change, puts it in the test cell and releases it after 2 hours. Handover
    // SAVE_T010 (구금 → 법적 상태 유지) and LOOP_T029 (reset → 초기 법적 상태) are covered for custody only; no prison exists, so
    // LOOP_T016 is not. Same source is linked by headless.
    public sealed class ArrestAndCustodyTests
    {
        private static readonly EntityId Player = MainScenarioContent.Protagonist;
        private static readonly EntityId Shed = HarborShedContent.Facility;
        private static readonly EntityId Officer = HarborPoliceContent.Officer;

        /// <summary>Inside the shed, about 2 m from the keeper's post.</summary>
        private static readonly WorldPosition Inside = new WorldPosition(14, 0.05f, -110);

        /// <summary>In the square, 1.5 m from where the officer looks around.</summary>
        private static readonly WorldPosition NearScene = new WorldPosition(7, 0.05f, -107);

        /// <summary>Where the officer stops, 1 m short of <see cref="NearScene"/> on the way from the scene.</summary>
        private static readonly WorldPosition Stop = CrimeOperations.StopShort(HarborPoliceContent.ShedScene, NearScene);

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
        public void SetUp() => _folder = Path.Combine(Path.GetTempPath(), "PastFutureCustody", Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            foreach (var session in _sessions) session.Dispose();
            _sessions.Clear();
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        /// <summary>The shed, its keeper, the officer and <paramref name="crime"/> with the main economy, but no shop (no wallet).</summary>
        private static SessionDefinition ShedAndOfficer(CrimeDefinition crime) =>
            new SessionDefinition(new ContentVersion("Test.Custody", 1),
                new LoopDefinition("Test.Custody", Player, AbilitySelectionPolicy.ChooseOne, MainScenarioContent.CreateAbilities(), null,
                    new[] { HarborShedContent.Keeper, Officer }, new[] { HarborShedContent.CreateKeeperRoutine(), HarborPoliceContent.CreateOfficerRoutine() },
                    playerStart: PlayerPose.At(Away), city: MainCityContent.Create(), facilities: new[] { HarborShedContent.Create() },
                    npcPace: MainCityContent.NpcPace, economy: MainScenarioContent.CreateEconomy(), crime: crime, transit: HarborBusContent.Create()));

        private static CustodyDefinition Custody(string site = null, string fineAccount = null) => new CustodyDefinition(site ?? MainCityContent.HarborCellSite,
            MainCityContent.CellDoor, HarborPoliceContent.CellDoorCentre, HarborPoliceContent.CellDoorSize, HarborPoliceContent.Cell,
            HarborPoliceContent.ArrestDistance, HarborPoliceContent.CustodyTime, HarborPoliceContent.Fine, fineAccount ?? HarborPoliceContent.FineAccount);

        private Run Start(SessionDefinition definition = null)
        {
            var run = new Run { Session = SessionRuntime.CreateNew(definition ?? MainScenarioContent.CreateSessionDefinition()) };
            _sessions.Add(run.Session);
            run.Session.StartFirstLoop();
            Bind(run);
            run.Loop.Simulation.SetTimeScale(1);
            Execute(run, run.Loop.Abilities.Select(Player, new EntityId(109)));
            run.Loop.Simulation.Tick(0);
            return run;
        }

        private static void Bind(Run run)
        {
            run.Views = new EntityPresentationRegistry();
            Assert.That(run.Views.TryBind(Player, new View(Player), out run.Binding), Is.EqualTo(BindResult.Bound));
        }

        private static CommandReceipt Submit(Run run, CommandSubmission command)
        {
            Assert.That(command.IsAccepted, Is.True, command.ToString());
            run.Loop.Simulation.Tick(0);
            Assert.That(run.Loop.Simulation.TryGetReceipt(command.Id, out var receipt), Is.True);
            return receipt;
        }

        private static void Execute(Run run, CommandSubmission command)
        {
            var receipt = Submit(run, command);
            Assert.That(receipt.IsCompleted, Is.True, receipt.ToString());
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

        private static NpcState OfficerState(Run run)
        {
            Assert.That(run.Loop.World.Npcs.TryGet(Officer, out var state), Is.True);
            return state;
        }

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

        /// <summary>The shop job (ADR-607) before the trespass, so the wallet holds 11,000 won.</summary>
        private static void EarnWage(Run run)
        {
            AdvanceTo(run, GameTime.At(1, 7, 6));
            Move(run, TestShopContent.Workplace);
            Execute(run, run.Loop.Commerce.StartWork());
            AdvanceTo(run, GameTime.At(1, 7, 18));
            Assert.That(run.Loop.Commerce.Balance, Is.EqualTo(TestShopContent.OpeningMoney + TestShopContent.Wage));
        }

        /// <summary>
        /// Trespasses from 07:20, so the keeper recognises the protagonist and calls; then stands near the scene while the officer
        /// looks around, and is seen. Returns at the moment the officer starts walking to it.
        /// </summary>
        private static void BeSeenNearTheScene(Run run)
        {
            AdvanceTo(run, GameTime.At(1, 7, 20));
            Move(run, Inside);
            AdvanceTo(run, GameTime.At(1, 8, 4));
            var walk = OfficerState(run);
            Assert.That((walk.Status, walk.Destination), Is.EqualTo((NpcRoutineStatus.Responding, HarborPoliceContent.ShedScene)));
            AdvanceTo(run, walk.EndsAt + GameDuration.FromMinutes(1));
            Assert.That(run.Crime.Dispatches.Single().Phase, Is.EqualTo(DispatchPhase.Inspecting));
            Move(run, NearScene);
            run.Loop.Simulation.Tick(1);
        }

        // --- Arrest ----------------------------------------------------------------------------------------------------

        [Test]
        public void NamedTrespasser_SeenAndReached_IsArrested_Fined_PutInTheCell_AndReleasedTwoHoursLater()
        {
            var run = Start();
            EarnWage(run);
            BeSeenNearTheScene(run);
            var record = run.Crime.Cases.Single();
            var dispatch = run.Crime.Dispatches.Single();
            Assert.That((record.Spotted, record.Suspect, dispatch.Phase, dispatch.Target), Is.EqualTo((Player, Player, DispatchPhase.Approaching, Stop)),
                "the officer saw the suspect the keeper named and walks to it");
            Assert.That(CrimeOperations.Horizontal(Stop, NearScene), Is.EqualTo(CrimeOperations.ApproachStandOff).Within(1e-4), "and stops 1 m short of it");
            var approach = OfficerState(run);
            Assert.That((approach.Origin, approach.Destination, approach.EndsAt - approach.StartedAt),
                Is.EqualTo((HarborPoliceContent.ShedScene, Stop, GameDuration.FromMinutes(1))), "0.5 m, rounded up to a whole minute");
            Assert.That(run.Crime.Custodies, Is.Empty, "not before it gets there");

            AdvanceTo(run, approach.EndsAt);
            var custody = run.Crime.Custodies.Single();
            Assert.That((custody.Actor, custody.Officer, custody.Case, custody.Start, custody.IsHeld), Is.EqualTo((Player, Officer, record.Id, approach.EndsAt, true)));
            Assert.That(custody.ReleaseAt - custody.Start, Is.EqualTo(HarborPoliceContent.CustodyTime));
            Assert.That((custody.Fine, custody.FinePaid), Is.EqualTo((HarborPoliceContent.Fine, true)));
            Assert.That(run.Loop.World.Commerce.TryGetTransaction(CrimeOperations.FineKey(record.Id), out var fine), Is.True);
            Assert.That((fine.Kind, fine.Amount, fine.Time), Is.EqualTo((LedgerKind.Fine, HarborPoliceContent.Fine, custody.Start)), "the fine is in the same change");
            Assert.That(run.Loop.Commerce.Balance, Is.EqualTo(TestShopContent.OpeningMoney + TestShopContent.Wage - HarborPoliceContent.Fine));
            Assert.That(run.Loop.World.Commerce.BalanceOf(HarborPoliceContent.FineAccount), Is.EqualTo(HarborPoliceContent.Fine));

            var pose = run.Loop.World.PlayerPose.Current;
            Assert.That((pose.Pose, pose.Relocations, pose.RelocatedAt), Is.EqualTo((HarborPoliceContent.Cell, 1L, custody.Start)), "put in the cell");
            Assert.That(MainCityContent.Create().TryLocate(pose.Pose.Position, out var where) && where.Site == MainCityContent.HarborCellSite, Is.True);
            Assert.That((run.Loop.Crime.HeldCustody, run.Loop.Crime.IsCellDoorOpen), Is.EqualTo((custody, false)));
            Assert.That(run.Crime.Cases.Single().Status, Is.EqualTo(CaseStatus.Arrested));
            var back = OfficerState(run);
            Assert.That((back.Status, back.Origin, back.Destination), Is.EqualTo((NpcRoutineStatus.Responding, Stop, HarborPoliceContent.Post)));
            Assert.That(run.Loop.IsTerminationRequested || run.Loop.World.Health.IsDead(Player), Is.False, "custody does not end the loop");

            var door = Submit(run, run.Loop.Facilities.WorkDoor(Player, Shed));
            Assert.That(door.Rejection, Is.EqualTo(CommandRejection.InCustody), "a held person works no door");
            Assert.That(WorldSnapshot.Validate(run.Loop.World), Is.Empty);

            AdvanceTo(run, GameTime.At(1, 9, 0));
            var duty = OfficerState(run);
            Assert.That((duty.Status, duty.StepIndex, run.Crime.Dispatches.Single().Phase, run.Crime.Cases.Single().Status),
                Is.EqualTo((NpcRoutineStatus.Acting, HarborPoliceContent.Life.WorkStepOn(1), DispatchPhase.Done, CaseStatus.Arrested)), "back on duty; the case stays closed");

            AdvanceTo(run, custody.ReleaseAt);
            custody = run.Crime.Custodies.Single();
            Assert.That((custody.Status, custody.ReleasedAt), Is.EqualTo((CustodyStatus.Released, custody.ReleaseAt)));
            Assert.That((run.Loop.Crime.HeldCustody, run.Loop.Crime.IsCellDoorOpen), Is.EqualTo(((CustodyRecord)null, true)), "the door opens");
            Move(run, Away);
            Assert.That(run.Loop.World.PlayerPose.Current.Pose.Position, Is.EqualTo(Away), "free to walk out");
            Assert.That(run.Crime.Crimes.Single().Actor, Is.EqualTo(Player), "the actual crime is unchanged");
            Assert.That(WorldSnapshot.Validate(run.Loop.World), Is.Empty);
        }

        [Test]
        public void WalletThatCannotPay_LeavesTheFineUnpaid_WithoutATransaction()
        {
            var run = Start();
            BeSeenNearTheScene(run);
            AdvanceTo(run, OfficerState(run).EndsAt);
            var custody = run.Crime.Custodies.Single();
            Assert.That((custody.Fine, custody.FinePaid), Is.EqualTo((HarborPoliceContent.Fine, false)));
            Assert.That(run.Loop.World.Commerce.Transactions.Any(t => t.Kind == LedgerKind.Fine), Is.False);
            Assert.That(run.Loop.Commerce.Balance, Is.EqualTo(TestShopContent.OpeningMoney), "the balance never goes below zero");
            Assert.That(WorldSnapshot.Validate(run.Loop.World), Is.Empty);
        }

        [Test]
        public void SuspectWhoLeavesBeforeTheOfficerArrives_IsNotArrested_AndTheOfficerWalksBack()
        {
            var run = Start();
            BeSeenNearTheScene(run);
            var approach = OfficerState(run);
            Move(run, Away);
            AdvanceTo(run, approach.EndsAt);
            var dispatch = run.Crime.Dispatches.Single();
            var walk = OfficerState(run);
            Assert.That((dispatch.Phase, walk.Origin, walk.Destination), Is.EqualTo((DispatchPhase.Returning, Stop, HarborPoliceContent.Post)));
            Assert.That(run.Crime.Custodies, Is.Empty, "nobody within 2 m on arrival: no chase");
            AdvanceTo(run, GameTime.At(1, 9, 0));
            Assert.That((run.Crime.Dispatches.Single().Phase, run.Crime.Cases.Single().Status), Is.EqualTo((DispatchPhase.Done, CaseStatus.Inspected)));
            Assert.That(run.Loop.World.PlayerPose.Current.Relocations, Is.EqualTo(0L));
            Assert.That(WorldSnapshot.Validate(run.Loop.World), Is.Empty);
        }

        [Test]
        public void SomeoneReported_IsSeenButNeverFollowed_AndAnOfficerWithoutACellOnlyLooks()
        {
            var police = HarborPoliceContent.Create().Police;
            var nearSighted = new CrimeDefinition(new[] { new TrespassDefinition(Shed, HarborPoliceContent.ShedScene, 0.5f) }, police, Custody());
            var run = Start(ShedAndOfficer(nearSighted));
            BeSeenNearTheScene(run);
            Assert.That((run.Crime.Cases.Single().Suspect, run.Crime.Cases.Single().Spotted), Is.EqualTo((EntityId.None, Player)));
            Assert.That(run.Crime.Dispatches.Single().Phase, Is.EqualTo(DispatchPhase.Inspecting), "a sighting alone makes nobody a suspect");
            AdvanceTo(run, GameTime.At(1, 9, 0));
            Assert.That(run.Crime.Custodies, Is.Empty);

            var lookOnly = Start(ShedAndOfficer(new CrimeDefinition(HarborPoliceContent.Create().Trespasses, police)));
            BeSeenNearTheScene(lookOnly);
            Assert.That((lookOnly.Crime.Cases.Single().Suspect, lookOnly.Crime.Dispatches.Single().Phase), Is.EqualTo((Player, DispatchPhase.Inspecting)));
            AdvanceTo(lookOnly, GameTime.At(1, 9, 0));
            Assert.That(lookOnly.Crime.Custodies, Is.Empty);
            Assert.That(WorldSnapshot.Validate(lookOnly.Loop.World), Is.Empty);
        }

        [Test]
        public void WithoutAShop_TheFineIsRecordedUnpaid()
        {
            var crime = new CrimeDefinition(HarborPoliceContent.Create().Trespasses, HarborPoliceContent.Create().Police, Custody());
            var run = Start(ShedAndOfficer(crime));
            BeSeenNearTheScene(run);
            AdvanceTo(run, OfficerState(run).EndsAt);
            Assert.That(run.Crime.Custodies.Single().FinePaid, Is.False);
            Assert.That(WorldSnapshot.Validate(run.Loop.World), Is.Empty);
        }

        [Test]
        public void PoseObservedBeforeOrAtTheArrest_DoesNotTakeThePlayerOutOfTheCell()
        {
            var run = Start();
            BeSeenNearTheScene(run);
            AdvanceTo(run, OfficerState(run).EndsAt);
            var state = run.Loop.World.PlayerPose.Current;
            var change = run.Loop.World.BeginChange(run.Loop.Simulation.Now);
            change.Add(PlayerPoseOperations.Record(Player, PlayerPose.At(NearScene), state.Sequence + 1, state.RelocatedAt));
            Assert.That(run.Loop.World.Commit(change.Build()).Status, Is.EqualTo(WorldCommitStatus.NoChange), "accepted but changes nothing");
            Assert.That(run.Loop.World.PlayerPose.Current.Pose, Is.EqualTo(HarborPoliceContent.Cell), "the body was seen before it was moved");
            Assert.That(WorldSnapshot.Validate(run.Loop.World), Is.Empty);
        }

        // --- Saves, loops and prediction -------------------------------------------------------------------------------

        [Test]
        public void SaveAndLoad_WhileApproaching_InTheCell_AndAfterRelease_GoOnAsWithoutSaving()
        {
            Run Play(bool save)
            {
                var run = Start();
                EarnWage(run);
                BeSeenNearTheScene(run);
                var arrives = OfficerState(run).EndsAt;
                if (save) run = SaveAndLoad(run);
                AdvanceTo(run, arrives + GameDuration.FromMinutes(1));
                Assert.That(run.Crime.Custodies.Single().IsHeld, Is.True);
                if (save) run = SaveAndLoad(run);
                AdvanceTo(run, GameTime.At(1, 9, 30));
                if (save) run = SaveAndLoad(run);
                AdvanceTo(run, GameTime.At(1, 11, 0));
                return run;
            }

            var straight = Play(false);
            var saved = Play(true);
            Assert.That(SaveJson.ToBytes(CrimeSnapshots.Capture(saved.Crime)), Is.EqualTo(SaveJson.ToBytes(CrimeSnapshots.Capture(straight.Crime))));
            Assert.That(saved.Loop.Commerce.Balance, Is.EqualTo(straight.Loop.Commerce.Balance));
            var a = straight.Loop.World.PlayerPose.Current;
            var b = saved.Loop.World.PlayerPose.Current;
            Assert.That((b.Pose, b.Relocations, b.RelocatedAt), Is.EqualTo((a.Pose, a.Relocations, a.RelocatedAt)));
            Assert.That(saved.Crime.Custodies.Single().Status, Is.EqualTo(CustodyStatus.Released));
        }

        [Test]
        public void Snapshot_ThatDisagreesWithTheCustody_IsRefused()
        {
            var run = Start();
            EarnWage(run);
            BeSeenNearTheScene(run);
            AdvanceTo(run, OfficerState(run).EndsAt + GameDuration.FromMinutes(1));
            ToSafePoint(run);
            Assert.That(run.Crime.Custodies.Single().IsHeld, Is.True);
            var bytes = SaveJson.ToBytes(SessionSnapshots.Capture(run.Session, _codecs));
            Assert.That(Failure(() => SessionSnapshots.Restore(SaveJson.FromBytes<SessionSnapshotData>(bytes), run.Session.Definition, _codecs)), Is.Null);
            void Refused(Action<SessionSnapshotData> tamper, string what)
            {
                var data = SaveJson.FromBytes<SessionSnapshotData>(bytes);
                tamper(data);
                Assert.That(Failure(() => SessionSnapshots.Restore(data, run.Session.Definition, _codecs)), Is.Not.Null, what);
            }

            Refused(d => d.ActiveLoop.World.Crime.Custodies[0].ReleaseAt += 60_000, "held longer than the cell holds");
            Refused(d => d.ActiveLoop.World.Crime.Custodies[0].FinePaid = false, "an unpaid fine the ledger has");
            Refused(d => d.ActiveLoop.World.Crime.Custodies[0].Fine = 1, "another fine than the defined one");
            Refused(d => d.ActiveLoop.World.Crime.Custodies = new CustodyData[0], "an arrested case without custody");
            Refused(d => d.ActiveLoop.World.Crime.Custodies[0].Officer = HarborShedContent.Keeper.Value, "held by someone who is not the case's officer");
            Refused(d => d.ActiveLoop.World.Crime.Dispatches[0].Approached = false, "arrested without walking to the suspect");
            Refused(d => d.ActiveLoop.World.Crime.Cases[0].Status = (int)CaseStatus.Responding, "a case still open after its arrest");
            Refused(d => d.ActiveLoop.World.PlayerPose.Relocations = 0, "moved into the cell by nothing");
        }

        [Test]
        public void NewLoop_StartsFree_AndAPredictedArrestStaysInItsSandbox()
        {
            var run = Start();
            AdvanceTo(run, GameTime.At(1, 7, 20));
            Move(run, Inside);
            AdvanceTo(run, GameTime.At(1, 8, 4));
            AdvanceTo(run, OfficerState(run).EndsAt + GameDuration.FromMinutes(1));
            Move(run, NearScene);
            ToSafePoint(run);
            var before = SaveJson.ToBytes(WorldSnapshot.Capture(run.Loop.World, _codecs));
            Assert.That(new PredictionSandbox(_codecs).Predict(run.Session, GameDuration.FromMinutes(5)), Is.Not.Null);
            Assert.That(SaveJson.ToBytes(WorldSnapshot.Capture(run.Loop.World, _codecs)), Is.EqualTo(before), "the predicted arrest stays in the sandbox");

            AdvanceTo(run, run.Loop.Simulation.Now + GameDuration.FromMinutes(3));
            Assert.That(run.Crime.Custodies.Single().IsHeld, Is.True);
            var restart = run.Loop.Termination.Restart(Player);
            Assert.That(restart.IsAccepted, Is.True, restart.ToString());
            run.Loop.Simulation.Tick(0);
            run.Session.AdvanceToNextLoop();
            Assert.That(run.Loop.Id.Sequence, Is.EqualTo(2));
            Assert.That((run.Crime.Custodies.Count, run.Loop.World.Commerce.Transactions.Count(t => t.Kind == LedgerKind.Fine)), Is.EqualTo((0, 0)),
                "the new loop starts in its initial legal state");
            var pose = run.Loop.World.PlayerPose.Current;
            Assert.That((pose.Relocations, pose.Pose), Is.EqualTo((0L, pose.InitialPose)), "back in the start room, not the cell");
            Assert.That(run.Loop.Crime.IsCellDoorOpen, Is.True);
        }

        [Test]
        public void Definitions_NeedACellSiteBehindItsPortal_AndAFineAccountOfTheOfficer()
        {
            Assert.That(Failure(() => new CustodyDefinition(MainCityContent.HarborCellSite, MainCityContent.CellDoor, HarborPoliceContent.CellDoorCentre,
                HarborPoliceContent.CellDoorSize, HarborPoliceContent.Cell, 0, HarborPoliceContent.CustodyTime, HarborPoliceContent.Fine, HarborPoliceContent.FineAccount)),
                Is.TypeOf<ArgumentException>(), "no arrest distance");
            Assert.That(Failure(() => new CustodyDefinition(MainCityContent.HarborCellSite, MainCityContent.CellDoor, HarborPoliceContent.CellDoorCentre,
                HarborPoliceContent.CellDoorSize, HarborPoliceContent.Cell, 2, GameDuration.Zero, HarborPoliceContent.Fine, HarborPoliceContent.FineAccount)),
                Is.TypeOf<ArgumentException>(), "no custody time");
            var trespasses = HarborPoliceContent.Create().Trespasses;
            var police = HarborPoliceContent.Create().Police;
            Assert.That(Failure(() => ShedAndOfficer(new CrimeDefinition(trespasses, police, Custody(site: MainCityContent.HarborShedSite)))), Is.TypeOf<ArgumentException>(),
                "the cell's portal does not lead into the shed");
            Assert.That(Failure(() => ShedAndOfficer(new CrimeDefinition(trespasses, police, Custody(fineAccount: HarborShedContent.BusinessAccount)))),
                Is.TypeOf<ArgumentException>(), "fines go into an account of the police, not the shed's");
            Assert.That(Failure(() => ShedAndOfficer(new CrimeDefinition(trespasses, police, Custody(fineAccount: "Nobody.Fines")))), Is.TypeOf<ArgumentException>());
            Assert.That(Failure(() => ShedAndOfficer(new CrimeDefinition(trespasses, police, Custody()))), Is.Null);
        }
    }
}
