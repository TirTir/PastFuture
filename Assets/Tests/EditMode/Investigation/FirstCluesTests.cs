using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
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
using PastFuture.Domain.Health;
using PastFuture.Domain.Investigation;
using PastFuture.Domain.Items;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.Investigation
{
    // ADR-651 (M7 step 5-1): topics, showing the photo, E_007, and E_009 that its keeper puts down. Handover ID 없음.
    // Same source is linked by Unity and headless.
    public sealed class FirstCluesTests
    {
        private static readonly EntityId Player = MainScenarioContent.Protagonist, Phone = StartRoomRecordsContent.Phone, Staff = FirstCluesContent.StaffList, First = FirstCluesContent.FirstResidentList,
            Choi = OldTownCoastContent.ChoiEunju, Jang = OldTownCoastContent.JangHyeonwoo, Jeong = OldTownCoastContent.JeongMisuk;
        private static readonly WorldPosition AtNightstand = new WorldPosition(-1.5f, 0, 0.3f), AtChoi = new WorldPosition(-285.5f, 0, -240.5f), AtJang = new WorldPosition(-491.5f, 0, -105.5f),
            AtJeong = new WorldPosition(-492.5f, 0, -123.5f), AtTable = new WorldPosition(-493, 0, -122), AtShelf = new WorldPosition(-311.5f, 0, 52);
        private readonly ScheduledEventPayloadCodecs _codecs = ScheduledEventPayloadCodecs.CreateDefault();
        private readonly List<SessionRuntime> _sessions = new List<SessionRuntime>();
        private EntityPresentationRegistry _views;
        private EntityBinding _player;
        private ItemInteractionService _items;

        // Day 1 12:00 with the photo and the old conversation read and the phone in hand; most tests start there.
        private static byte[] _noon;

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
            _items = new ItemInteractionService(session.ActiveLoop.Simulation, _views);
            Assert.That(_views.TryBind(Player, new View(Player), out _player), Is.EqualTo(BindResult.Bound));
            session.ActiveLoop.Simulation.SetTimeScale(1);
            return session;
        }

        private SessionRuntime Fresh()
        {
            var session = SessionRuntime.CreateNew(MainScenarioContent.CreateSessionDefinition());
            session.StartFirstLoop();
            Attach(session);
            Choose(session.ActiveLoop);
            return session;
        }

        private SessionRuntime Noon()
        {
            if (_noon == null)
            {
                var session = Fresh();
                TakePhone(session.ActiveLoop, "E_001", "E_002");
                AdvanceTo(session.ActiveLoop, GameTime.At(1, 12, 0));
                _noon = Capture(session);
            }

            return Restore(_noon);
        }

        private void TakePhone(LoopRuntime loop, params string[] read)
        {
            Move(loop, AtNightstand);
            Assert.That(PickUp(loop, Phone), Is.True);
            foreach (var id in read) Execute(loop, loop.Investigation.Read(Phone, id));
        }

        private static CommandReceipt Execute(LoopRuntime loop, CommandSubmission command, bool success = true)
        {
            Assert.That(command.IsAccepted, Is.True, command.ToString());
            loop.Simulation.Tick(0);
            Assert.That(loop.Simulation.TryGetReceipt(command.Id, out var receipt), Is.True);
            Assert.That(receipt.IsCompleted, Is.EqualTo(success), receipt.ToString());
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

        private void Move(LoopRuntime loop, WorldPosition position)
        {
            var poses = loop.PlayerPoses;
            Execute(loop, poses.Observe(new PlayerPoseObservation(poses.Context, _player, poses.IssueSequence(), PlayerPose.At(position)), _views));
        }

        private bool PickUp(LoopRuntime loop, EntityId item)
        {
            if (!_views.TryGetPresentation(item, out var view) || !_views.TryGetBinding(view, out var binding))
                Assert.That(_views.TryBind(item, new View(item), out binding), Is.EqualTo(BindResult.Bound));
            var pick = _items.PickUp(new PickUpItemRequest(Player, binding, 1f));
            loop.Simulation.Tick(0);
            return _items.Refresh(pick).IsCompleted;
        }

        private static void Drop(LoopRuntime loop, EntityId item) =>
            Assert.That(loop.Simulation.Commit(loop.Simulation.BeginChange().Add(ItemOperations.Drop(item, Player)).Build()).IsCommitted, Is.True);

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

        /// <summary>Test only, by reflection because the headless build has no internals access: nothing in the main scenario can injure her yet.</summary>
        private static void Injure(LoopRuntime loop, EntityId actor)
        {
            var now = loop.Simulation.Now;
            var injury = typeof(InjuryRecord).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic).Single()
                .Invoke(new object[] { actor, new EntityId(900999), 1L, 1L, now, now, 7f, default(WorldPosition) });
            typeof(HealthStore).GetMethod("AddInjury", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(loop.World.Health, new[] { injury });
        }

        private static ItemPlacement Placement(LoopRuntime loop, EntityId item) => loop.World.Items.TryGetPlacement(item, out var placement) ? placement : throw new AssertionException(item.ToString());
        private static DialogueTopicDefinition Topic(LoopRuntime loop, string id) => loop.Definition.Investigation.FindTopic(id);
        private static string[] Open(LoopRuntime loop, EntityId npc) => loop.Investigation.OpenTopics(npc).Select(t => t.Id).ToArray();
        private static bool Knows(LoopRuntime loop, EntityId who, KnowledgeKey key) => loop.World.Knowledge.Knows(who, key);
        private static Exception Failure(Action action) { try { action(); return null; } catch (Exception e) { return e; } }

        private static string Ask(LoopRuntime loop, string id)
        {
            Execute(loop, loop.Investigation.Ask(Topic(loop, id)));
            return loop.Knowledge.ForActor(Player).Reader.GetClaims(Topic(loop, id).AnswerKey).Single().Value;
        }

        private static void Refused(LoopRuntime loop, string id)
        {
            var before = loop.World.Revision;
            Execute(loop, loop.Investigation.Ask(Topic(loop, id)), success: false);
            Assert.That(loop.World.Revision, Is.EqualTo(before), id);
        }

        /// <summary>Noon at 정미숙's after all three were brought up.</summary>
        private SessionRuntime BeforeTheList()
        {
            var session = Noon();
            var loop = session.ActiveLoop;
            Move(loop, AtJang);
            Ask(loop, FirstCluesContent.JangPhoto);
            Move(loop, AtJeong);
            foreach (var id in new[] { FirstCluesContent.JeongHaewon, FirstCluesContent.JeongPhoto, FirstCluesContent.JeongIhyeon }) Ask(loop, id);
            return session;
        }

        // --- Content ---------------------------------------------------------------------------------------------------

        [Test]
        public void Content_IsTheApprovedWords()
        {
            var loop = MainScenarioContent.CreateSessionDefinition().Loop;
            Assert.That(loop.Investigation.Topics.Take(8).Select(t => (t.Npc.Value, t.Prompt, t.Answer)), Is.EqualTo(new[]
            {
                (15L, "사진을 보여 준다", "카페 주인: \"여기 앞 해변이네요. 이 사람, 바다 보러 자주 와요. 구시가지 서점에서 일한다고 들었는데 이름은 몰라요.\""),
                (16L, "사진을 보여 준다", "서점 주인: \"우리 직원 서이현 씨네요. 며칠째 안 나오고 연락도 안 돼서 걱정하고 있어요.\""),
                (16L, "윤해원이라는 이름을 묻는다", "서점 주인: \"윤해원이요? 처음 듣는 이름이에요.\""),
                (16L, "어디 있을지 묻는다", "서점 주인: \"저도 모르겠어요. 쉬는 시간이면 근처 식당 사장님과 이야기하곤 했는데, 그분은 아실지도요.\""),
                (10L, "윤해원이라는 이름을 묻는다", "식당 주인: \"해원이라는 이름은 어디서 들으셨어요?\""),
                (10L, "사진을 보여 준다", "식당 주인: \"…바다에 갔었군요. 이 사진, 다른 사람에게도 보여 줬어요?\""),
                (10L, "서이현이라는 이름을 묻는다", "식당 주인: \"서점에서 들으셨겠네요. 성실한 사람이에요.\""),
                (10L, "두 이름에 대해 묻는다", "식당 주인: \"두 아이 다 제가 돌봤어요. 처음 적은 명단을 버리지 못했어요. 의료재단 기록보관소에 있는 명단과 비교해 보세요. 더는 말씀드리기 어려워요.\""),
            }));
            var staff = loop.Investigation.FindDocument(Staff); var first = loop.Investigation.FindDocument(First);
            Assert.That((Staff.Value, First.Value), Is.EqualTo((114L, 115L)));
            Assert.That(staff.Text, Is.EqualTo("직원 명부\n장현우 · 대표\n서이현 · 직원 · 10:00~19:00\n비고: 서이현 씨 며칠째 결근. 연락 안 됨"));
            Assert.That(first.Text, Is.EqualTo("백림 아동보호시설 입소자 명단 (최초 작성본)\n윤해원 · 11세 · 재원\n서이현 · 12세 · 재원\n비고: 두 아이는 같은 방을 씀"));
            var rows = MainScenarioCase.AllEvidence().ToDictionary(r => r.Id, r => r.Name);
            foreach (var document in new[] { staff, first })
            {
                Assert.That(document.Name, Is.EqualTo(rows[document.EvidenceId]));
                Assert.That(document.CanBeSubmitted, Is.False);
            }

            Assert.That(first.WrittenAt, Is.LessThan(loop.Investigation.FindDocument(FormalRecordsContent.ResidentList).WrittenAt), "written before it was corrected");
            string Site(EntityId item) => loop.City.TryLocate(loop.SpatialItems.Single(s => s.Item == item).Initial.Position, out var at) ? at.Site : null;
            Assert.That((Site(Staff), Site(First)), Is.EqualTo((OldTownCoastContent.BookshopSite, OldTownCoastContent.RestaurantSite)));
            foreach (var npc in new[] { Choi, Jang, Jeong }) Assert.That(loop.Investigation.FindPersonName(npc), Does.EndWith("주인"), "nobody told the player a name");
        }

        [Test]
        public void Definition_RefusesWhatCannotBeSaid()
        {
            var main = MainScenarioContent.CreateSessionDefinition().Loop;
            var site = Topic(FirstCluesContent.JeongBoth).Within;
            DialogueTopicDefinition Topic(string id) => main.Investigation.FindTopic(id);
            DialogueTopicDefinition Make(string id, EntityId npc = default, string shows = null, string[] after = null, EntityId puts = default) =>
                new DialogueTopicDefinition(id, npc.IsValid ? npc : Jang, "p", "a", shows: shows, after: after, puts: puts, within: puts.IsValid ? site : null);
            InvestigationDefinition Define(params DialogueTopicDefinition[] topics) => new InvestigationDefinition(main.Investigation.Documents, main.Investigation.Testimonies, null, @case: main.Investigation.Case, topics: topics);
            Assert.That(Failure(() => Define(Make("a"), Make("b", after: new[] { "a" }), Make("c", shows: "E_001"), Make("d", puts: First))), Is.Null);
            foreach (var topics in new[]
                     {
                         new[] { Make("a"), Make("a") }, new[] { Make("a", TestMysteryContent.Resident) }, new[] { Make("a", TestMysteryContent.Investigator) },
                         new[] { Make("a"), Make("b"), Make("c"), Make("d"), Make("e") }, new[] { Make("b", after: new[] { "a" }), Make("a") }, new[] { Make("a", Choi), Make("b", after: new[] { "a" }) },
                         new[] { Make("a", shows: "E_099") }, new[] { Make("a", shows: "E_001"), Make("b", shows: "E_001") }, new[] { Make("a", puts: new EntityId(101)) }, new[] { Make("a", puts: First), Make("b", Choi, puts: First) },
                     })
                Assert.That(Failure(() => Define(topics)), Is.InstanceOf<ArgumentException>(), string.Join(",", topics.Select(t => t.Id + t.Npc)));
            Assert.That(Failure(() => new DialogueTopicDefinition("a", Jang, "p", "a", puts: First)), Is.InstanceOf<ArgumentException>(), "nowhere to put it down");
        }

        // --- The chain -------------------------------------------------------------------------------------------------

        [Test]
        public void FromThePhotoToTheArchive_InOneLoop_WithoutAnyAbility()
        {
            var session = Fresh();
            var loop = session.ActiveLoop;
            TakePhone(loop, "E_001", "E_002");
            AdvanceTo(loop, GameTime.At(1, 9, 5));
            Move(loop, AtChoi);
            Assert.That(Open(loop, Choi), Is.EqualTo(new[] { FirstCluesContent.ChoiPhoto }));
            Assert.That(Ask(loop, FirstCluesContent.ChoiPhoto), Does.Contain("구시가지 서점"));
            AdvanceTo(loop, GameTime.At(1, 10, 5));
            Move(loop, AtJang);
            Assert.That(Open(loop, Jang), Is.EqualTo(new[] { FirstCluesContent.JangPhoto, FirstCluesContent.JangHaewon }));
            Ask(loop, FirstCluesContent.JangPhoto);
            Assert.That(Ask(loop, FirstCluesContent.JangWhere), Does.Contain("식당"));
            Execute(loop, loop.Investigation.Read(Staff));
            Move(loop, AtJeong);
            foreach (var id in new[] { FirstCluesContent.JeongHaewon, FirstCluesContent.JeongPhoto, FirstCluesContent.JeongIhyeon })
            {
                Assert.That(Open(loop, Jeong), Does.Not.Contain(FirstCluesContent.JeongBoth));
                Ask(loop, id);
            }

            Execute(loop, loop.Investigation.Read(First), success: false);
            Assert.That(Ask(loop, FirstCluesContent.JeongBoth), Does.Contain("기록보관소"));
            Assert.That(Placement(loop, First), Is.EqualTo(ItemPlacement.InWorld));
            Move(loop, AtTable);
            Execute(loop, loop.Investigation.Read(First));
            Move(loop, AtShelf);
            Execute(loop, loop.Investigation.Read(FormalRecordsContent.ResidentList));

            var journal = session.OpenJournal(Player);
            var lists = journal.Current.Where(i => i.Source.Key == FirstCluesContent.FirstResidentListKey || i.Source.Key == FormalRecordsContent.ResidentListKey).ToList();
            Assert.That(journal.TryCompare(lists, out var board), Is.True);
            Assert.That(board.Cards.Count, Is.EqualTo(2));
            Assert.That(WorldSnapshot.Validate(loop.World), Is.Empty);
        }

        [Test]
        public void TheListCanBeTakenByHand_OnlyAfterItWasPutDown()
        {
            var loop = BeforeTheList().ActiveLoop;
            Drop(loop, Phone);
            Assert.That(PickUp(loop, First), Is.False);
            Ask(loop, FirstCluesContent.JeongBoth);
            Assert.That(loop.ItemSpatial.TryGet(First, out var state) && state.Pose.Position.Equals(FirstCluesContent.FirstResidentListPosition) && state.Pose.Sleeping, Is.True);
            Assert.That(PickUp(loop, First), Is.True);
            Ask(loop, FirstCluesContent.JeongBoth);
            Assert.That(Placement(loop, First), Is.EqualTo(ItemPlacement.HeldBy(Player)), "she does not put it down twice");
        }

        // --- What can be said ------------------------------------------------------------------------------------------

        [Test]
        public void KnowingNothing_ThereIsNothingToSay_AndNoNameIsOffered()
        {
            var loop = Fresh().ActiveLoop;
            AdvanceTo(loop, GameTime.At(1, 12, 0));
            foreach (var (npc, at) in new[] { (Choi, AtChoi), (Jang, AtJang), (Jeong, AtJeong) })
            {
                Move(loop, at);
                Assert.That(loop.Investigation.CanConverse(npc), Is.True);
                Assert.That(Open(loop, npc), Is.Empty);
                foreach (var topic in loop.Definition.Investigation.Topics.Where(t => t.Npc == npc)) Refused(loop, topic.Id);
            }

            Execute(loop, loop.Investigation.Read(First), success: false);
            Assert.That(loop.World.Investigation.Dialogues, Is.Empty);
        }

        [Test]
        public void ThePhoto_IsShownOnlyWithThePhoneInHand_AndOnlyWhenItWasSeen()
        {
            var loop = Noon().ActiveLoop;
            Move(loop, AtJeong);
            Assert.That(Open(loop, Jeong), Is.EqualTo(new[] { FirstCluesContent.JeongHaewon, FirstCluesContent.JeongPhoto }), "서이현 is not known yet");
            Drop(loop, Phone);
            Assert.That(Open(loop, Jeong), Is.EqualTo(new[] { FirstCluesContent.JeongHaewon }));
            Refused(loop, FirstCluesContent.JeongPhoto);

            var unread = Fresh().ActiveLoop;
            TakePhone(unread, "E_002");
            AdvanceTo(unread, GameTime.At(1, 12, 0));
            Move(unread, AtJeong);
            Assert.That(Open(unread, Jeong), Is.EqualTo(new[] { FirstCluesContent.JeongHaewon }));
        }

        [Test]
        public void TheNameIhyeon_CanBeAskedFromEverySourceThatHasIt()
        {
            foreach (var source in new[] { "Jang", "E_007", "E_010" })
            {
                var loop = Noon().ActiveLoop;
                Move(loop, source == "E_010" ? AtShelf : AtJang);
                if (source == "Jang") Ask(loop, FirstCluesContent.JangPhoto);
                else Execute(loop, loop.Investigation.Read(source == "E_007" ? Staff : FormalRecordsContent.ResidentList));
                Move(loop, AtJeong);
                Assert.That(Open(loop, Jeong), Does.Contain(FirstCluesContent.JeongIhyeon), source);
            }
        }

        [Test]
        public void TheThreeThings_WorkInAnyOrder_AndTwoAreNotEnough()
        {
            var three = new[] { FirstCluesContent.JeongHaewon, FirstCluesContent.JeongPhoto, FirstCluesContent.JeongIhyeon };
            foreach (var order in new[] { new[] { 0, 1, 2 }, new[] { 2, 1, 0 }, new[] { 1, 2, 0 } })
            {
                var loop = Noon().ActiveLoop;
                Move(loop, AtJang);
                Ask(loop, FirstCluesContent.JangPhoto);
                Move(loop, AtJeong);
                foreach (var index in order)
                {
                    Refused(loop, FirstCluesContent.JeongBoth);
                    Ask(loop, three[index]);
                }

                Assert.That(Open(loop, Jeong).Length, Is.EqualTo(4));
                Ask(loop, FirstCluesContent.JeongBoth);
            }
        }

        [Test]
        public void AskingAgain_GivesTheSameAnswer_AndNothingNew()
        {
            var loop = Noon().ActiveLoop;
            Move(loop, AtJang);
            var first = Ask(loop, FirstCluesContent.JangPhoto);
            var world = SaveJson.ToBytes(WorldSnapshot.Capture(loop.World, _codecs).Investigation);
            var claims = loop.World.Knowledge.Count;
            Assert.That(Ask(loop, FirstCluesContent.JangPhoto), Is.EqualTo(first));
            Assert.That(SaveJson.ToBytes(WorldSnapshot.Capture(loop.World, _codecs).Investigation), Is.EqualTo(world));
            Assert.That(loop.World.Knowledge.Count, Is.EqualTo(claims));
        }

        [Test]
        public void OutsideHerRestaurant_SheHasNoListToPutDown()
        {
            var loop = BeforeTheList().ActiveLoop;
            // 20:05: she locks up from outside the door.
            for (var time = GameTime.At(1, 20, 5); loop.World.Npcs.TryGet(Jeong, out var her) && Topic(loop, FirstCluesContent.JeongBoth).Within.Contains(her.PositionAt(loop.Simulation.Now)); time += GameDuration.FromMinutes(1))
            {
                AdvanceTo(loop, time);
                Assert.That(time, Is.LessThan(GameTime.At(1, 21, 0)));
            }

            loop.World.Npcs.TryGet(Jeong, out var npc);
            Move(loop, npc.PositionAt(loop.Simulation.Now));
            Assert.That(Open(loop, Jeong), Is.EqualTo(new[] { FirstCluesContent.JeongHaewon, FirstCluesContent.JeongPhoto, FirstCluesContent.JeongIhyeon }));
            Refused(loop, FirstCluesContent.JeongBoth);
            Assert.That(Placement(loop, First), Is.EqualTo(ItemPlacement.KeptBy(Jeong)));
        }

        [Test]
        public void FarAwayOrDead_NobodyAnswers()
        {
            var loop = BeforeTheList().ActiveLoop;
            Move(loop, new WorldPosition(AtJeong.X - 3, 0, AtJeong.Z));
            Assert.That(loop.Investigation.CanConverse(Jeong), Is.False);
            Refused(loop, FirstCluesContent.JeongBoth);
            Move(loop, AtJeong);
            Execute(loop, loop.Termination.DebugKill(Jeong));
            Assert.That(loop.Investigation.CanConverse(Jeong), Is.False);
            Refused(loop, FirstCluesContent.JeongBoth);
            Assert.That(Placement(loop, First), Is.EqualTo(ItemPlacement.KeptBy(Jeong)), "nobody finds it in this loop");
            Assert.That(WorldSnapshot.Validate(loop.World), Is.Empty);
        }

        [Test]
        public void Injured_SheDoesNotAnswer()
        {
            var loop = BeforeTheList().ActiveLoop;
            Injure(loop, Jeong);
            Assert.That(loop.World.Health.IsIncapacitated(Jeong), Is.True);
            Assert.That(loop.Investigation.CanConverse(Jeong), Is.False);
            Refused(loop, FirstCluesContent.JeongBoth);
        }

        [Test]
        public void SeeingThroughWalls_ShowsTheListOnlyAfterItWasPutDown()
        {
            var loop = BeforeTheList().ActiveLoop;
            var items = new List<EntityId>(); var people = new List<EntityId>();
            loop.XRay.CollectTargets(items, people);
            Assert.That((items.Contains(Staff), items.Contains(First)), Is.EqualTo((true, false)));
            Ask(loop, FirstCluesContent.JeongBoth);
            loop.XRay.CollectTargets(items, people);
            Assert.That(items.Contains(First), Is.True);
        }

        // --- What everybody knows --------------------------------------------------------------------------------------

        [Test]
        public void TheyLearnOnlyWhatTheyWereToldOrShown()
        {
            var loop = Noon().ActiveLoop;
            Move(loop, AtJang);
            Ask(loop, FirstCluesContent.JangHaewon);
            Assert.That(Knows(loop, Jang, StartRoomRecordsContent.PhotoKey), Is.False);
            Ask(loop, FirstCluesContent.JangPhoto);
            Assert.That(Knows(loop, Jang, StartRoomRecordsContent.PhotoKey), Is.True);
            Assert.That(Knows(loop, Jang, StartRoomRecordsContent.ConversationKey), Is.False, "the phone's other records were not shown");
            Assert.That(Knows(loop, Jang, Topic(loop, FirstCluesContent.JangHaewon).ToldKey), Is.True);
            foreach (var other in new[] { Choi, Jeong })
                Assert.That(loop.World.Knowledge.GetKnowledgeOf(other).Any(k => k.Key == StartRoomRecordsContent.PhotoKey || k.Key.Value.StartsWith("Dialogue.", StringComparison.Ordinal)), Is.False);
            AdvanceTo(loop, GameTime.At(2, 7, 0));
            Assert.That(loop.World.Knowledge.GetKnowledgeOf(Jeong).Any(k => k.Key == StartRoomRecordsContent.PhotoKey), Is.False, "nobody passes it on");
        }

        [Test]
        public void ThePlayerIsToldNothingAboutWhereHaewonIs_EvenAfterTheNews()
        {
            var session = BeforeTheList();
            var loop = session.ActiveLoop;
            AdvanceTo(loop, GameTime.At(2, 12, 30));
            Assert.That(Knows(loop, Jeong, FormalContactsContent.News), Is.True);
            Move(loop, AtJeong);
            foreach (var id in Open(loop, Jeong)) Ask(loop, id);
            Assert.That(session.OpenJournal(Player).Current.Any(i => (i.Source.Value ?? "").Contains("해안") || (i.Source.Value ?? "").Contains("민박")), Is.False);
            Assert.That(session.OpenJournal(Player).Current.Any(i => i.Source.Key.Value.EndsWith(".Told", StringComparison.Ordinal)), Is.False);
        }

        [Test]
        public void TheNotebookSaysWhoSaidIt_WithoutAName()
        {
            var session = Noon();
            var loop = session.ActiveLoop;
            Move(loop, AtJang);
            Ask(loop, FirstCluesContent.JangPhoto);
            var journal = session.OpenJournal(Player);
            Assert.That(journal.TryCompare(journal.Current.Where(i => i.Source.Key == Topic(loop, FirstCluesContent.JangPhoto).AnswerKey).ToList(), out var board), Is.True);
            Assert.That(board.Cards.Single().SpeakerName, Is.EqualTo("서점 주인"));
            Assert.That(journal.Evidence.Any(e => e.Name == "최초 입소자 명단" || e.Name == "서점 직원 명부"), Is.False, "unread");
        }

        [Test]
        public void NextLoop_TheNamesAreRemembered_ButThePhotoMustBeInHand_AndSheRemembersNothing()
        {
            var session = BeforeTheList();
            Ask(session.ActiveLoop, FirstCluesContent.JeongBoth);
            Execute(session.ActiveLoop, session.ActiveLoop.Termination.DebugKill(Player));
            Assert.That(session.AdvanceToNextLoop().Succeeded, Is.True);
            Attach(session);
            var loop = session.ActiveLoop;
            Assert.That(Placement(loop, First), Is.EqualTo(ItemPlacement.KeptBy(Jeong)));
            Assert.That(loop.World.Investigation.Dialogues, Is.Empty);
            Choose(loop);
            TakePhone(loop);
            AdvanceTo(loop, GameTime.At(1, 12, 0));
            Move(loop, AtJeong);
            var three = new[] { FirstCluesContent.JeongHaewon, FirstCluesContent.JeongPhoto, FirstCluesContent.JeongIhyeon };
            Assert.That(Open(loop, Jeong), Is.EqualTo(three));
            Assert.That(loop.World.Knowledge.GetKnowledgeOf(Jeong).Any(k => k.Key.Value.StartsWith("Dialogue.", StringComparison.Ordinal)), Is.False);
            Refused(loop, FirstCluesContent.JeongBoth);
            Drop(loop, Phone);
            Assert.That(Open(loop, Jeong), Is.EqualTo(new[] { FirstCluesContent.JeongHaewon, FirstCluesContent.JeongIhyeon }));
            Assert.That(PickUp(loop, Phone), Is.True);
            foreach (var id in three) Ask(loop, id);
            Ask(loop, FirstCluesContent.JeongBoth);
            Assert.That(Restore(Capture(session)).ActiveLoop.World.Investigation.Dialogues.Count, Is.EqualTo(4));
        }

        // --- Saving ----------------------------------------------------------------------------------------------------

        [Test]
        public void SavedBetweenTwoQuestions_ItGoesOnTheSameWay()
        {
            var session = BeforeTheList();
            var bytes = Capture(session);
            var restored = Restore(bytes);
            Assert.That(Placement(restored.ActiveLoop, First), Is.EqualTo(ItemPlacement.KeptBy(Jeong)));
            Ask(restored.ActiveLoop, FirstCluesContent.JeongBoth);
            Ask(session.ActiveLoop, FirstCluesContent.JeongBoth);
            byte[] World(SessionRuntime s) => SaveJson.ToBytes(WorldSnapshot.Capture(s.ActiveLoop.World, _codecs));
            Assert.That(World(restored), Is.EqualTo(World(session)));
            var after = Restore(Capture(session)).ActiveLoop;
            Assert.That(Placement(after, First), Is.EqualTo(ItemPlacement.InWorld));
            Assert.That(after.World.Investigation.Dialogues.Select(d => d.Topic), Is.EqualTo(new[] { FirstCluesContent.JangPhoto, FirstCluesContent.JeongHaewon, FirstCluesContent.JeongPhoto, FirstCluesContent.JeongIhyeon, FirstCluesContent.JeongBoth }));
        }

        [Test]
        public void ChangedSaves_AreRefused()
        {
            var session = BeforeTheList();
            var kept = Capture(session);
            Ask(session.ActiveLoop, FirstCluesContent.JeongBoth);
            var put = Capture(session);
            Assert.That(Failure(() => Restore(put)), Is.Null);
            void Bad(string why, byte[] bytes, Action<WorldSnapshotData> change)
            {
                var data = SaveJson.FromBytes<SessionSnapshotData>(bytes);
                change(data.ActiveLoop.World);
                Assert.That(Failure(() => SessionSnapshots.Restore(data, MainScenarioContent.CreateSessionDefinition(), _codecs)), Is.Not.Null, why);
            }

            InvestigationDialogueData Last(WorldSnapshotData w) => w.Investigation.Dialogues[w.Investigation.Dialogues.Length - 1];
            ItemData Item(WorldSnapshotData w) => w.Items.Single(i => i.Id == First.Value);
            Bad("she put it down without a word", kept, w => { Item(w).Placement = (int)ItemPlacementKind.InWorld; Item(w).Holder = 0; });
            Bad("somebody else keeps it", kept, w => Item(w).Holder = Jang.Value);
            Bad("she said it and still keeps it", put, w => { Item(w).Placement = (int)ItemPlacementKind.KeptBy; Item(w).Holder = Jeong.Value; });
            Bad("another item is kept", put, w => { var phone = w.Items.Single(i => i.Id == Staff.Value); phone.Placement = (int)ItemPlacementKind.KeptBy; phone.Holder = Jang.Value; });
            Bad("no dialogues", put, w => w.Investigation.Dialogues = null);
            Bad("the last is missing", put, w => w.Investigation.Dialogues = w.Investigation.Dialogues.Take(4).ToArray());
            Bad("an earlier one is missing", put, w => w.Investigation.Dialogues = w.Investigation.Dialogues.Where(d => d.Topic != FirstCluesContent.JeongPhoto).ToArray());
            Bad("twice", put, w => w.Investigation.Dialogues = w.Investigation.Dialogues.Append(Last(w)).ToArray());
            Bad("unknown topic", put, w => Last(w).Topic = "Jeong.Other");
            Bad("another person", put, w => Last(w).Npc = Jang.Value);
            Bad("another answer", put, w => Last(w).Answer = w.Investigation.Dialogues[1].Answer);
            Bad("told something", put, w => Last(w).Told = w.Investigation.Dialogues[1].Told);
            Bad("told nothing", put, w => w.Investigation.Dialogues[1].Told = 0);
            Bad("another time", put, w => Last(w).At += 1000);
            ClaimData Claim(WorldSnapshotData w, long id) => w.KnowledgeSources.Claims.Single(c => c.Id == id);
            Bad("the last one first", put, w => w.Investigation.Dialogues = w.Investigation.Dialogues.Take(1).Append(Last(w)).Concat(w.Investigation.Dialogues.Skip(1).Take(3)).ToArray());
            Bad("other words", put, w => Claim(w, Last(w).Answer).Value += "!");
            Bad("said earlier", put, w => { var claim = Claim(w, Last(w).Answer); claim.AssertedAt -= 1000; claim.OccurrenceTime -= 1000; });
        }
    }
}
