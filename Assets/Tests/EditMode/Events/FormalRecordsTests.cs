using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Application.Entities;
using PastFuture.Application.Items;
using PastFuture.Application.Knowledge;
using PastFuture.Application.Loops;
using PastFuture.Application.Persistence;
using PastFuture.Application.Player;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Investigation;
using PastFuture.Domain.Items;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Player;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.Events
{
    // ADR-650 (M7 step 4-4): E_010, E_023, the archive and EVT_009. Handover T_014 (a destroyed original cannot be used) with real content.
    // Same source is linked by Unity and headless.
    public sealed class FormalRecordsTests
    {
        private static readonly EntityId Player = MainScenarioContent.Protagonist, List = FormalRecordsContent.ResidentList, Costs = FormalRecordsContent.OperatingCosts,
            Jeongheon = MedicalEstateContent.BaekJeongheon;
        private static readonly GameTime Loss = GameTime.At(2, 16, 0);
        private static readonly WorldPosition AtShelf = new WorldPosition(-311.5f, 0, 52), Street = new WorldPosition(-321, 0, 40), AtTable = new WorldPosition(-312, 0, 22.6f);
        private readonly ScheduledEventPayloadCodecs _codecs = ScheduledEventPayloadCodecs.CreateDefault();
        private readonly List<SessionRuntime> _sessions = new List<SessionRuntime>();
        private EntityPresentationRegistry _views;
        private EntityBinding _player;

        // Living to Day 2 15:40 takes a second or two; every test that starts there loads this one.
        private static byte[] _before;

        private sealed class View : IEntityPresentation
        {
            public View(EntityId id) => EntityId = id;
            public EntityId EntityId { get; }
            public string DebugName => EntityId.ToString();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var session in _sessions) session.Dispose();
            _sessions.Clear();
        }

        private SessionRuntime Attach(SessionRuntime session)
        {
            if (!_sessions.Contains(session)) _sessions.Add(session);
            _views = new EntityPresentationRegistry();
            Assert.That(_views.TryBind(Player, new View(Player), out _player), Is.EqualTo(BindResult.Bound));
            session.ActiveLoop.Simulation.SetTimeScale(1);
            return session;
        }

        private static CommandReceipt Execute(LoopRuntime loop, CommandSubmission command, bool success = true)
        {
            Assert.That(command.IsAccepted, Is.True, command.ToString());
            loop.Simulation.Tick(0);
            Assert.That(loop.Simulation.TryGetReceipt(command.Id, out var receipt), Is.True);
            if (success) Assert.That(receipt.IsCompleted, Is.True, receipt.ToString());
            return receipt;
        }

        private static void Choose(LoopRuntime loop)
        {
            Execute(loop, loop.Abilities.Select(Player, new EntityId(109)));
            loop.Simulation.Tick(0);
        }

        private byte[] Capture(SessionRuntime session)
        {
            for (var i = 0; i < 10 && !session.IsAtSafePoint; i++) session.ActiveLoop.Simulation.Tick(1);
            return SaveJson.ToBytes(SessionSnapshots.Capture(session, _codecs));
        }

        private SessionRuntime Restore(byte[] bytes) =>
            Attach(SessionSnapshots.Restore(SaveJson.FromBytes<SessionSnapshotData>(bytes), MainScenarioContent.CreateSessionDefinition(), _codecs));

        /// <summary>Day 2 15:40, the protagonist where given.</summary>
        private SessionRuntime BeforeTheLoss(WorldPosition? player = null)
        {
            if (_before == null)
            {
                var lived = SessionRuntime.CreateNew(MainScenarioContent.CreateSessionDefinition());
                lived.StartFirstLoop();
                Attach(lived);
                Choose(lived.ActiveLoop);
                AdvanceTo(lived.ActiveLoop, GameTime.At(2, 15, 40));
                _before = Capture(lived);
            }

            var session = Restore(_before);
            if (player.HasValue) Move(session.ActiveLoop, player.Value);
            return session;
        }

        private void Move(LoopRuntime loop, WorldPosition position)
        {
            var poses = loop.PlayerPoses;
            Execute(loop, poses.Observe(new PlayerPoseObservation(poses.Context, _player, poses.IssueSequence(), PlayerPose.At(position)), _views));
        }

        private EntityBinding Bind(EntityId item)
        {
            if (_views.TryGetPresentation(item, out var view) && _views.TryGetBinding(view, out var known)) return known;
            Assert.That(_views.TryBind(item, new View(item), out var binding), Is.EqualTo(BindResult.Bound));
            return binding;
        }

        private bool PickUp(LoopRuntime loop, EntityId item)
        {
            var items = new ItemInteractionService(loop.Simulation, _views);
            var pick = items.PickUp(new PickUpItemRequest(Player, Bind(item), 1f));
            loop.Simulation.Tick(0);
            return items.Refresh(pick).IsCompleted;
        }

        private void PutDown(LoopRuntime loop, EntityId item, WorldPosition at)
        {
            Assert.That(loop.Simulation.Commit(loop.Simulation.BeginChange().Add(ItemOperations.Drop(item, Player)).Build()).IsCommitted, Is.True);
            Record(loop, item, at);
        }

        private void Record(LoopRuntime loop, EntityId item, WorldPosition at)
        {
            var service = loop.ItemSpatial;
            Execute(loop, service.Observe(new ItemSpatialObservation(service.Context, Bind(item), service.IssueSequence(item), service.Placement(item), ItemSpatialPose.At(at)), _views));
        }

        private static void AdvanceTo(LoopRuntime loop, GameTime time)
        {
            var ms = time.Milliseconds - loop.Simulation.Now.Milliseconds;
            Assert.That(ms, Is.GreaterThanOrEqualTo(0));
            while (ms > 0 && !loop.Simulation.IsFinal)
            {
                var step = Math.Min(ms, 60_000);
                loop.Simulation.Tick(step / 1000.0);
                ms -= step;
            }
        }

        private static ItemPlacement Placement(LoopRuntime loop, EntityId item) => loop.World.Items.TryGetPlacement(item, out var placement) ? placement : throw new AssertionException(item.ToString());
        private static ScheduledEvent Event(LoopRuntime loop) => loop.World.Schedule.GetAll().Single(e => e.EventType == FormalRecordsContent.LossId);
        private static EventEvaluationDecision Decision(LoopRuntime loop) => Event(loop).LastEvaluation.Decision;
        private static WorldPosition At(LoopRuntime loop, EntityId npc) => loop.World.Npcs.TryGet(npc, out var state) ? state.PositionAt(loop.Simulation.Now) : throw new AssertionException(npc.ToString());
        private static string Evidence(SessionRuntime session, string name) => session.OpenJournal(Player).Evidence.SingleOrDefault(e => e.Name == name)?.Status.ToString();
        private static bool Knows(LoopRuntime loop, DocumentDefinition document) => loop.Knowledge.ForActor(Player).Reader.GetAll().Any(k => k.Key == document.Key && k.Value == document.Text);
        private static DocumentDefinition Document(LoopRuntime loop, EntityId item) => loop.Definition.Investigation.FindDocument(item);
        private static Exception Failure(Action action) { try { action(); return null; } catch (Exception e) { return e; } }

        // --- Content ---------------------------------------------------------------------------------------------------

        [Test]
        public void Content_IsTheApprovedTwoRecords_WordForWord()
        {
            var loop = MainScenarioContent.CreateSessionDefinition().Loop;
            var list = loop.Investigation.FindDocument(List); var costs = loop.Investigation.FindDocument(Costs);
            Assert.That((List.Value, Costs.Value), Is.EqualTo((112L, 113L)));
            Assert.That(list.Text, Is.EqualTo("백림 아동보호시설 입소자 명단 (정정본)\n윤해원 · 11세 · 사망\n서이현 · 12세 · 다른 시설로 전원\n정정 사유: (비어 있음)"));
            Assert.That(costs.Text, Is.EqualTo("백림 아동보호시설 운영비 내역\n들어온 돈: 백림 의료재단 지원금, 산림 사업 관리비\n나간 돈: 식비, 난방비, 산림 작업 장비\n비고: 산림 사업 관리비는 가문 사업 계정에서 보냄"));
            var rows = MainScenarioCase.AllEvidence().ToDictionary(r => r.Id, r => r.Name);
            foreach (var document in new[] { list, costs })
            {
                Assert.That(document.Name, Is.EqualTo(rows[document.EvidenceId]));
                Assert.That(document.CanBeSubmitted, Is.False);
                Assert.That(document.WrittenAt, Is.EqualTo(-15L * 365 * 24 * 60 * 60 * 1000), "fifteen years before");
                Assert.That(document.Author.IsValid, Is.False);
                Assert.That(document.Source, Is.EqualTo(document.Item));
            }

            foreach (var item in new[] { List, Costs })
                Assert.That(loop.SpatialItems.Single(s => s.Item == item).Initial.Sleeping, Is.True, "a moving item would keep the medical district loaded");
            string Site(EntityId item) => loop.City.TryLocate(loop.SpatialItems.Single(s => s.Item == item).Initial.Position, out var at) ? at.Site : null;
            Assert.That((Site(List), Site(Costs)), Is.EqualTo((FormalRecordsContent.ArchiveSite, MedicalEstateContent.FoundationSite)));
            var loss = loop.InitialEvents.Single(e => e.EventType == "EVT_009");
            Assert.That((loss.Time, loss.Conditions.Window, loss.Conditions.Destroys), Is.EqualTo((Loss, GameDuration.FromMinutes(30), List)));
            Assert.That(loss.Conditions.Memory == null && loss.Conditions.Message == null, Is.True, "nobody says or writes anything");
            Assert.That(MainScenarioEvents.Find("EVT_009").Authoring, Is.EqualTo(FormalEventAuthoring.Authored));
        }

        [Test]
        public void HeGoesToTheArchiveOnlyOnDay2_AndEverybodyElseLivesAsBefore()
        {
            var loop = MainScenarioContent.CreateSessionDefinition().Loop;
            foreach (var npc in loop.Npcs)
                Assert.That(npc.Steps.Count(s => s.Destination.Equals(FormalRecordsContent.ArchivePost)), Is.EqualTo(npc.Actor == Jeongheon ? 1 : 0), npc.Actor.ToString());

            var live = BeforeTheLoss().ActiveLoop;
            foreach (var (time, place) in new[]
                     {
                         (GameTime.At(2, 15, 44), MedicalEstateContent.FoundationPost), (GameTime.At(2, 15, 58), FormalRecordsContent.ArchivePost), (GameTime.At(2, 16, 4), FormalRecordsContent.ArchivePost),
                         (GameTime.At(2, 16, 20), MedicalEstateContent.FoundationPost), (GameTime.At(2, 17, 59), MedicalEstateContent.FoundationPost),
                     })
            {
                AdvanceTo(live, time);
                Assert.That(At(live, Jeongheon), Is.EqualTo(place), time.ToString());
            }
        }

        // --- The loss --------------------------------------------------------------------------------------------------

        [Test]
        public void LeftAlone_TheListIsGoneAt16_AndTheCostsStay()
        {
            var loop = BeforeTheLoss().ActiveLoop;
            AdvanceTo(loop, new GameTime(Loss.Milliseconds - 1000));
            Assert.That(Placement(loop, List).Kind, Is.EqualTo(ItemPlacementKind.InWorld));
            var gone = new List<WorldEvent>();
            using var seen = loop.Simulation.SubscribeWorldEvents(e => { if (e.Type == WorldEventType.ItemDestroyed) gone.Add(e); });
            AdvanceTo(loop, Loss);
            Assert.That(Placement(loop, List), Is.EqualTo(ItemPlacement.Destroyed));
            Assert.That(loop.World.Items.DestroyedItems, Is.EqualTo(new[] { List }));
            Assert.That(gone.Select(e => (e.Subject, e.Related, e.Time)), Is.EqualTo(new[] { (List, Jeongheon, Loss) }));
            Assert.That(Decision(loop), Is.EqualTo(EventEvaluationDecision.Proceed));
            Assert.That(Placement(loop, Costs).Kind, Is.EqualTo(ItemPlacementKind.InWorld));
            AdvanceTo(loop, GameTime.At(2, 18, 0));
            Assert.That(loop.World.Items.DestroyedItems, Is.EqualTo(new[] { List }));
        }

        [Test]
        public void ADestroyedRecord_CannotBeReadPickedUpMovedOrSubmitted()
        {
            var loop = BeforeTheLoss(AtShelf).ActiveLoop;
            var service = loop.ItemSpatial;
            AdvanceTo(loop, new GameTime(Loss.Milliseconds - 1000));
            Bind(List);
            AdvanceTo(loop, Loss);
            Assert.That(Execute(loop, loop.Investigation.Read(List), success: false).IsCompleted, Is.False);
            Assert.That(PickUp(loop, List), Is.False);
            Assert.That(service.Observe(new ItemSpatialObservation(service.Context, Bind(List), service.IssueSequence(List), service.Placement(List), ItemSpatialPose.At(AtShelf)), _views).IsAccepted, Is.False);
            foreach (var operation in new[] { ItemOperations.PickUp(List, Player), ItemOperations.Drop(List, Player), ItemOperations.Destroy(List, Jeongheon),
                         ItemSpatialOperations.Record(List, ItemSpatialPose.At(AtShelf), 99, loop.Simulation.Now) })
                Assert.That(loop.Simulation.Commit(loop.Simulation.BeginChange().Add(operation).Build()).IsCommitted, Is.False, operation.ToString());
            Assert.That(loop.Investigation.CanSubmit(List), Is.False);
            Assert.That(Knows(loop, Document(loop, List)), Is.False);
            Assert.That(Placement(loop, List), Is.EqualTo(ItemPlacement.Destroyed));
        }

        [Test]
        public void HeldAnywhere_EvenInsideTheArchive_ItIsPreserved()
        {
            foreach (var place in new[] { AtShelf, Street })
            {
                var loop = BeforeTheLoss(AtShelf).ActiveLoop;
                Assert.That(PickUp(loop, List), Is.True);
                Move(loop, place);
                AdvanceTo(loop, GameTime.At(2, 17, 0));
                Assert.That(Placement(loop, List), Is.EqualTo(ItemPlacement.HeldBy(Player)), place.ToString());
                Assert.That(Decision(loop), Is.EqualTo(EventEvaluationDecision.Cancelled));
                Assert.That(loop.World.Items.DestroyedItems, Is.Empty);
            }
        }

        [Test]
        public void PutSomewhereElse_ItIsPreserved_ButAnywhereInTheArchiveItIsFound()
        {
            foreach (var (place, preserved) in new[] { (new WorldPosition(-321, 0.02f, 53), true), (new WorldPosition(-317.5f, 0.02f, 48.5f), false) })
            {
                var loop = BeforeTheLoss(AtShelf).ActiveLoop;
                Assert.That(PickUp(loop, List), Is.True);
                PutDown(loop, List, place);
                AdvanceTo(loop, GameTime.At(2, 17, 0));
                Assert.That(Placement(loop, List), Is.EqualTo(preserved ? ItemPlacement.InWorld : ItemPlacement.Destroyed), place.ToString());
                Assert.That(Decision(loop), Is.EqualTo(preserved ? EventEvaluationDecision.Cancelled : EventEvaluationDecision.Proceed));
            }
        }

        [Test]
        public void PutBackAfterwards_ItStays()
        {
            var loop = BeforeTheLoss(AtShelf).ActiveLoop;
            Assert.That(PickUp(loop, List), Is.True);
            AdvanceTo(loop, GameTime.At(2, 16, 1));
            PutDown(loop, List, FormalRecordsContent.ResidentListPosition);
            AdvanceTo(loop, GameTime.At(2, 18, 0));
            Assert.That(Placement(loop, List), Is.EqualTo(ItemPlacement.InWorld));
        }

        [Test]
        public void WithoutHim_NothingIsLost()
        {
            var loop = BeforeTheLoss().ActiveLoop;
            Execute(loop, loop.Termination.DebugKill(Jeongheon));
            AdvanceTo(loop, GameTime.At(2, 18, 0));
            Assert.That(Placement(loop, List), Is.EqualTo(ItemPlacement.InWorld));
            Assert.That(Decision(loop), Is.EqualTo(EventEvaluationDecision.Cancelled));
        }

        [Test]
        public void IfHeIsLate_TheEventWaits_AndExpiresAfterHalfAnHour()
        {
            foreach (var (minutes, decision) in new[] { (10, EventEvaluationDecision.Proceed), (45, EventEvaluationDecision.Expired) })
            {
                var main = MainScenarioContent.CreateSessionDefinition();
                var loop = main.Loop;
                var late = loop.Npcs.Select(n => n.Actor != Jeongheon ? n : new NpcRoutineBuilder(n).Delay(FormalRecordsContent.ArchivePost, minutes)).ToArray();
                var session = SessionRuntime.CreateNew(new SessionDefinition(main.Content, new LoopDefinition(loop.Id, loop.Protagonist, loop.SelectionPolicy, loop.Abilities, loop.InitialEvents,
                    loop.InitialActors, late, loop.FallingHazards, loop.CareProfiles, loop.Appointments, loop.Perception, loop.PlayerStart, loop.SpatialItems, loop.Investigation, loop.Commerce, loop.Devices, loop.City,
                    loop.Facilities, loop.NpcPace, loop.Economy, loop.Crime, loop.Transit, loop.InitialClaims, loop.VehicleRun)));
                session.StartFirstLoop();
                Attach(session);
                Choose(session.ActiveLoop);
                AdvanceTo(session.ActiveLoop, GameTime.At(2, 16, 5));
                Assert.That(Placement(session.ActiveLoop, List), Is.EqualTo(ItemPlacement.InWorld));
                AdvanceTo(session.ActiveLoop, GameTime.At(2, 17, 30));
                Assert.That(Decision(session.ActiveLoop), Is.EqualTo(decision), minutes.ToString());
                Assert.That(session.ActiveLoop.World.Items.DestroyedItems.Count, Is.EqualTo(decision == EventEvaluationDecision.Proceed ? 1 : 0));
            }
        }

        /// <summary>The same routine with the walk to one place begun later; later steps are pushed only as far as needed.</summary>
        private sealed class NpcRoutineBuilder
        {
            private readonly Domain.Npcs.NpcRoutineDefinition _routine;
            public NpcRoutineBuilder(Domain.Npcs.NpcRoutineDefinition routine) => _routine = routine;

            public Domain.Npcs.NpcRoutineDefinition Delay(WorldPosition place, int minutes)
            {
                var earliest = GameTime.Start;
                return new Domain.Npcs.NpcRoutineDefinition(_routine.Id, _routine.Actor, _routine.InitialPosition, _routine.Steps.Select(s =>
                {
                    var at = s.Destination.Equals(place) ? s.NotBefore + GameDuration.FromMinutes(minutes) : s.NotBefore;
                    earliest = at < earliest ? earliest : at;
                    return new Domain.Npcs.NpcRoutineStep(s.Activity, earliest, s.Destination, s.TravelTime, s.ActivityTime);
                }).ToArray());
            }
        }

        // --- What the protagonist knows --------------------------------------------------------------------------------

        [Test]
        public void ReadBeforeItIsLost_ItIsStillKnown_AndTheNextLoopHasTheOriginalAgain()
        {
            var session = BeforeTheLoss(AtShelf);
            var loop = session.ActiveLoop;
            Execute(loop, loop.Investigation.Read(List));
            Assert.That(Knows(loop, Document(loop, List)), Is.True);
            AdvanceTo(loop, GameTime.At(2, 16, 30));
            Assert.That(loop.World.Items.DestroyedItems, Is.EqualTo(new[] { List }));
            Assert.That(Knows(loop, Document(loop, List)), Is.True);
            Assert.That(Evidence(session, "수정된 입소자 명단"), Is.EqualTo("ReadNotHeld"));
            Assert.That(Evidence(session, "시설 운영비 내역"), Is.Null, "never read");

            Execute(loop, loop.Termination.DebugKill(Player));
            Assert.That(session.AdvanceToNextLoop().Succeeded, Is.True);
            Attach(session);
            Assert.That(Placement(session.ActiveLoop, List), Is.EqualTo(ItemPlacement.InWorld));
            Assert.That(Evidence(session, "수정된 입소자 명단"), Is.EqualTo("RememberedOnly"));
            Assert.That(Restore(Capture(session)).ActiveLoop.World.Items.DestroyedItems, Is.Empty);
        }

        [Test]
        public void UnreadLoss_IsNotShownAnywhere()
        {
            var session = BeforeTheLoss(Street);
            var known = session.ActiveLoop.Knowledge.ForActor(Player).Reader.GetAll().Count;
            AdvanceTo(session.ActiveLoop, GameTime.At(2, 17, 0));
            Assert.That(session.ActiveLoop.World.Items.DestroyedItems, Is.EqualTo(new[] { List }));
            Assert.That(session.ActiveLoop.Knowledge.ForActor(Player).Reader.GetAll().Count, Is.EqualTo(known));
            Assert.That(Evidence(session, "수정된 입소자 명단"), Is.Null);
            var journal = session.OpenJournal(Player);
            Assert.That(journal.Current.Any(i => (i.Source.Value ?? "").Contains("명단")), Is.False);
        }

        [Test]
        public void TheWriterIsUnknown_AndTwoSuchRecordsAreNotCalledTheSamePerson()
        {
            var session = BeforeTheLoss(AtShelf);
            var loop = session.ActiveLoop;
            Execute(loop, loop.Investigation.Read(List));
            Move(loop, AtTable);
            Execute(loop, loop.Investigation.Read(Costs));
            var journal = session.OpenJournal(Player);
            var infos = journal.Current.Where(i => i.Source.Key == FormalRecordsContent.ResidentListKey || i.Source.Key == FormalRecordsContent.OperatingCostsKey).ToList();
            Assert.That(infos.Count, Is.EqualTo(2));
            Assert.That(journal.TryCompare(infos, out var board), Is.True);
            foreach (var card in board.Cards)
            {
                Assert.That((card.IsOwn, card.SpeakerName), Is.EqualTo((false, (string)null)));
                Assert.That(card.TimeKind, Is.EqualTo(BoardTimeKind.BeforeLoop));
            }

            Assert.That(board.Notices, Is.Empty);
        }

        // --- Saving ----------------------------------------------------------------------------------------------------

        [Test]
        public void SavedJustBeforeAndAfter_ItGoesOnTheSameWay()
        {
            var session = BeforeTheLoss(AtShelf);
            AdvanceTo(session.ActiveLoop, GameTime.At(2, 15, 59));
            var before = Restore(Capture(session)).ActiveLoop;
            AdvanceTo(before, GameTime.At(2, 16, 10));
            AdvanceTo(session.ActiveLoop, GameTime.At(2, 16, 10));
            Assert.That(before.World.Items.DestroyedItems, Is.EqualTo(new[] { List }));
            Assert.That(SaveJson.ToBytes(WorldSnapshot.Capture(before.World, _codecs)), Is.EqualTo(SaveJson.ToBytes(WorldSnapshot.Capture(session.ActiveLoop.World, _codecs))));
            var after = Restore(Capture(session)).ActiveLoop;
            Assert.That(Placement(after, List), Is.EqualTo(ItemPlacement.Destroyed));
            AdvanceTo(after, GameTime.At(2, 18, 0));
            Assert.That(after.World.Items.DestroyedItems, Is.EqualTo(new[] { List }));
        }

        [Test]
        public void SavingWhileItsViewIsStillThere_Works()
        {
            var session = BeforeTheLoss();
            var loop = session.ActiveLoop;
            loop.ItemSpatial.Register(Bind(List), _views, () => ItemSpatialPose.At(FormalRecordsContent.ResidentListPosition));
            AdvanceTo(loop, Loss);
            Assert.That(Failure(() => loop.ItemSpatial.PrepareSave()), Is.Null);
            Assert.That(Restore(Capture(session)).ActiveLoop.World.Items.DestroyedItems, Is.EqualTo(new[] { List }));
        }

        [Test]
        public void ASaveWhoseLossDisagrees_IsNotRestored()
        {
            var session = BeforeTheLoss();
            var early = Capture(session);
            AdvanceTo(session.ActiveLoop, GameTime.At(2, 16, 10));
            var late = Capture(session);
            void Rejected(byte[] bytes, Action<WorldSnapshotData> tamper, string what)
            {
                var data = SaveJson.FromBytes<SessionSnapshotData>(bytes);
                tamper(World(data));
                Assert.That(Failure(() => Restore(SaveJson.ToBytes(data))), Is.Not.Null, what);
            }

            Assert.That(Restore(late), Is.Not.Null);
            Rejected(late, w => w.Items.Single(i => i.Id == List.Value).Placement = (int)ItemPlacementKind.InWorld, "held, and still there");
            Rejected(early, w => w.Items.Single(i => i.Id == List.Value).Placement = (int)ItemPlacementKind.Destroyed, "gone before the event");
            Rejected(late, w => w.Items.Single(i => i.Id == Costs.Value).Placement = (int)ItemPlacementKind.Destroyed, "another record");
            Rejected(late, w => w.Items.Single(i => i.Id == List.Value).Holder = Player.Value, "gone and held");
        }

        private static WorldSnapshotData World(SessionSnapshotData data) => data.ActiveLoop.World;

        // --- Rules -----------------------------------------------------------------------------------------------------

        [Test]
        public void ADefinition_DestroysOnlyItsOwnPlacedDocuments_ByAnNpc()
        {
            var main = MainScenarioContent.CreateSessionDefinition().Loop;
            var archive = FormalRecordsContent.CreateSite(MainCityContent.Medical);
            LoopDefinition With(EntityId destroys, EntityId actor, EntityId item, SiteDefinition site) => new LoopDefinition("Test.Loss", Player, AbilitySelectionPolicy.ChooseOne, main.Abilities,
                new[] { new ScheduledEventDefinition("Test.Loss", Loss, conditions: new EventConditionPolicy(new[] { new EventParticipant("a", actor) }, new[] { EventConditionDefinition.Capable("able", "a") },
                    new[] { EventConditionDefinition.ItemMissing("gone", "a", item, site) }, GameDuration.FromMinutes(1), GameDuration.FromMinutes(1), destroys: destroys)) },
                main.InitialActors, main.Npcs, main.FallingHazards, main.CareProfiles, main.Appointments, main.Perception, main.PlayerStart, main.SpatialItems, main.Investigation, main.Commerce, main.Devices, main.City,
                main.Facilities);
            void Throws(Action action, string what) => Assert.That(Failure(action), Is.InstanceOf<ArgumentException>(), what);

            Assert.That(With(List, Jeongheon, List, archive), Is.Not.Null);
            Throws(() => With(new EntityId(104), Jeongheon, List, archive), "an ability's item");
            Throws(() => With(new EntityId(99999), Jeongheon, List, archive), "no item");
            Throws(() => With(List, Player, List, archive), "the protagonist");
            Throws(() => With(List, Jeongheon, new EntityId(99999), archive), "looking for no item");
            Throws(() => With(List, Jeongheon, List, new SiteDefinition(FormalRecordsContent.ArchiveSite, MainCityContent.Medical, archive.Min, new WorldPosition(-309, 4, 58))), "another box");
            Throws(() => EventConditionDefinition.ItemMissing("c", "a", EntityId.None, archive), "no item named");
            Throws(() => EventConditionDefinition.ItemMissing("c", "a", List, null), "no site named");
        }

        [Test]
        public void AFailedChange_BringsTheRecordBack()
        {
            var loop = BeforeTheLoss().ActiveLoop;
            var before = SaveJson.ToBytes(WorldSnapshot.Capture(loop.World, _codecs));
            Assert.That(loop.Simulation.Commit(loop.Simulation.BeginChange().Add(ItemOperations.Destroy(List, Jeongheon)).Add(ItemOperations.Drop(Costs, Player)).Build()).IsCommitted, Is.False);
            Assert.That(SaveJson.ToBytes(WorldSnapshot.Capture(loop.World, _codecs)), Is.EqualTo(before));
        }
    }
}
