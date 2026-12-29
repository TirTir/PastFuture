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
    // ADR-652 (M7 step 5-2-1): the old newspaper, the shut facility, the lodge and what 백태산 answers. Handover ID 없음.
    // Same source is linked by Unity and headless.
    public sealed class MountainCluesTests
    {
        private static readonly EntityId Player = MainScenarioContent.Protagonist, Phone = StartRoomRecordsContent.Phone, Jang = OldTownCoastContent.JangHyeonwoo, Jeong = OldTownCoastContent.JeongMisuk,
            Taesan = OuterCityContent.BaekTaesan, Boat = MountainCluesContent.Boat, Record = MountainCluesContent.HuntingRecord;
        private static readonly WorldPosition AtNightstand = new WorldPosition(-1.5f, 0, 0.3f), AtJang = new WorldPosition(-491.5f, 0, -105.5f), AtJeong = new WorldPosition(-492.5f, 0, -123.5f),
            AtTable = new WorldPosition(-493, 0, -122), AtShelf = new WorldPosition(-311.5f, 0, 52), AtBox = new WorldPosition(-503.5f, 0, -111.5f), AtBeds = new WorldPosition(-338.4f, 0, 255.5f),
            AtFacilityShelf = new WorldPosition(-335, 0, 258.6f), AtLodge = new WorldPosition(-297.6f, 0, 256.8f);
        private static readonly string[] All = { MountainCluesContent.TaesanFacility, MountainCluesContent.TaesanRecord, MountainCluesContent.TaesanBoat, MountainCluesContent.TaesanDay };
        private readonly ScheduledEventPayloadCodecs _codecs = ScheduledEventPayloadCodecs.CreateDefault();
        private readonly List<SessionRuntime> _sessions = new List<SessionRuntime>();
        private EntityPresentationRegistry _views;
        private EntityBinding _player;
        private ItemInteractionService _items;

        // Day 1 12:00 in the lodge, everything of the mountains read and the boat in hand; most tests start there.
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

        private void ReadAt(LoopRuntime loop, WorldPosition at, params EntityId[] items)
        {
            Move(loop, at);
            foreach (var item in items) Execute(loop, loop.Investigation.Read(item));
        }

        private void TakeBoat(LoopRuntime loop)
        {
            Move(loop, AtBeds);
            Assert.That(PickUp(loop, Boat), Is.True);
        }

        private SessionRuntime Noon()
        {
            if (_noon == null)
            {
                var session = Fresh();
                var loop = session.ActiveLoop;
                ReadAt(loop, AtShelf, FormalRecordsContent.ResidentList);
                ReadAt(loop, AtBeds, Boat);
                ReadAt(loop, AtLodge, Record);
                TakeBoat(loop);
                AdvanceTo(loop, GameTime.At(1, 12, 0));
                Move(loop, AtLodge);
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

        // --- Content ---------------------------------------------------------------------------------------------------

        [Test]
        public void Content_IsTheApprovedWords()
        {
            var loop = MainScenarioContent.CreateSessionDefinition().Loop;
            Assert.That(loop.Investigation.Topics.Skip(8).Select(t => (t.Npc.Value, t.Prompt, t.Answer)), Is.EqualTo(new[]
            {
                (16L, "백림 아동보호시설에 대해 묻는다", "서점 주인: \"오래전에 문을 닫은 곳이에요. 신문에도 났었는데. 신문사 앞에 지난 신문을 모아 둔 함이 있어요.\""),
                (5L, "보호시설에 대해 묻는다", "산장 노인: \"오래전 일이라 기억나지 않소.\""),
                (5L, "사냥 기록에 대해 묻는다", "산장 노인: \"…그걸 봤소. 아이들을 산에 데려가면 안 된다고 했소. 말만 하고 막지는 못했소.\""),
                (5L, "나무 배를 보여 준다", "산장 노인: \"이걸 어디서… 이현이가 깎던 거요. 바다에 띄운다고 했소.\""),
                (5L, "그날 무슨 일이 있었는지 묻는다", "산장 노인: \"산에서 아이 하나가 죽었소. 이현이었소. 그런데 서류에는 해원이가 죽었다고 적혔소. 나는 알면서 입을 다물었소. 그 이상은 말하지 못하겠소.\""),
            }));
            var rows = MainScenarioCase.AllEvidence().ToDictionary(r => r.Id, r => r.Name);
            foreach (var (item, evidence, site, text) in new[]
                     {
                         (116L, "E_008", MountainCluesContent.FacilitySite, "건물 앞에 아이들이 두 줄로 서 있다. 앞줄 끝의 두 아이가 손을 잡고 있다.\n뒷면: 앞줄 오른쪽 끝부터 윤해원, 서이현"),
                         (117L, "E_012", OldTownCoastContent.StreetSite, "해림의 지난 신문\n백림 아동보호시설 문 닫아\n북쪽 산악 지역에서 운영되던 백림 아동보호시설이 폐쇄됐다. 운영에 문제가 있었다는 지적이 이어졌으나 시설 측은 자세한 이유를 밝히지 않았다.\n남은 아이들은 다른 시설로 옮겼다."),
                         (118L, "E_015", OuterCityContent.LodgeSite, "사냥 활동 기록\n인원: 어른 넷, 시설 아이 둘\n아이들이 한 일: 짐 나르기, 몰이\n여백에 다른 글씨: 아이들은 빼자고 다시 말함"),
                         (119L, "E_017", MountainCluesContent.FacilitySite, "손바닥만 한 나무 배. 깎다 만 자국이 남아 있다.\n바닥에 새긴 글씨: 서이현. 해원이랑 바다 보러 가기"),
                         (120L, "E_021", OuterCityContent.LodgeSite, "산속 공터에 사냥한 짐승이 줄지어 놓여 있다. 뒤에 어른들이 서 있다. 트럭 문에 “백림”이라고 적혀 있다.\n뒷면: 허가 없음. 밖에 보이지 말 것"),
                     })
            {
                var document = loop.Investigation.FindDocument(new EntityId(item));
                Assert.That((document.EvidenceId, document.Name, document.Text), Is.EqualTo((evidence, rows[evidence], text)));
                Assert.That(document.CanBeSubmitted, Is.False);
                Assert.That(document.Author, Is.EqualTo(EntityId.None), "nobody is named as its writer");
                var pose = loop.SpatialItems.Single(s => s.Item == document.Item).Initial;
                Assert.That(pose.Sleeping, Is.True);
                Assert.That(loop.City.TryLocate(pose.Position, out var at) ? at.Site : null, Is.EqualTo(site), evidence);
            }

            Assert.That(loop.Investigation.FindPersonName(Taesan), Is.EqualTo("산장 노인"));
        }

        [Test]
        public void NoText_SaysWhatIsUndecided_OrNamesWhoIsToBlame()
        {
            var loop = MainScenarioContent.CreateSessionDefinition().Loop;
            var words = loop.Investigation.Topics.Skip(8).SelectMany(t => new[] { t.Prompt, t.Answer, t.Told ?? "" })
                .Concat(Enumerable.Range(116, 5).Select(i => loop.Investigation.FindDocument(new EntityId(i)).Text)).ToList();
            foreach (var secret in new[] { "백정헌", "정헌", "백태산", "태산", "백도현", "박진수", "이사장", "의료재단", "민박", "총", "추락", "년 전" })
                Assert.That(words.Where(w => w.Contains(secret)), Is.Empty, secret);
        }

        // --- The chain -------------------------------------------------------------------------------------------------

        [Test]
        public void FromThePhotoToTheLastAnswer_InOneLoop_WithoutAnyAbility()
        {
            var session = Fresh();
            var loop = session.ActiveLoop;
            TakePhone(loop, "E_001", "E_002");
            AdvanceTo(loop, GameTime.At(1, 10, 5));
            Move(loop, AtJang);
            Assert.That(Open(loop, Jang), Does.Not.Contain(MountainCluesContent.JangFacility), "the facility is not known yet");
            Ask(loop, FirstCluesContent.JangPhoto);
            AdvanceTo(loop, GameTime.At(1, 11, 5));
            Move(loop, AtJeong);
            foreach (var id in new[] { FirstCluesContent.JeongHaewon, FirstCluesContent.JeongPhoto, FirstCluesContent.JeongIhyeon, FirstCluesContent.JeongBoth }) Ask(loop, id);
            ReadAt(loop, AtTable, FirstCluesContent.FirstResidentList);
            Move(loop, AtJang);
            Assert.That(Open(loop, Jang).Length, Is.EqualTo(4), "all that fit");
            Assert.That(Ask(loop, MountainCluesContent.JangFacility), Does.Contain("신문사 앞"));
            ReadAt(loop, AtBox, MountainCluesContent.Newspaper);
            ReadAt(loop, AtFacilityShelf, MountainCluesContent.GroupPhoto);
            ReadAt(loop, AtBeds, Boat);
            Drop(loop, Phone);
            TakeBoat(loop);
            AdvanceTo(loop, GameTime.At(1, 16, 30));
            ReadAt(loop, AtLodge, Record, MountainCluesContent.HuntingPhoto);
            Assert.That(Ask(loop, MountainCluesContent.TaesanFacility), Does.Contain("기억나지 않소"));
            Ask(loop, MountainCluesContent.TaesanRecord);
            Ask(loop, MountainCluesContent.TaesanBoat);
            Assert.That(Ask(loop, MountainCluesContent.TaesanDay), Does.Contain("이현이었소"));
            Assert.That(Placement(loop, Boat), Is.EqualTo(ItemPlacement.HeldBy(Player)), "he only looks at it");
            Assert.That(WorldSnapshot.Validate(loop.World), Is.Empty);

            var journal = session.OpenJournal(Player);
            Assert.That(journal.TryCompare(journal.Current.Where(i => i.Source.Key == Topic(loop, MountainCluesContent.TaesanDay).AnswerKey).ToList(), out var board), Is.True);
            Assert.That(board.Cards.Single().SpeakerName, Is.EqualTo("산장 노인"));
        }

        // --- What can be said ------------------------------------------------------------------------------------------

        [Test]
        public void KnowingNothing_ThereIsNothingToSayToHim()
        {
            var loop = Fresh().ActiveLoop;
            AdvanceTo(loop, GameTime.At(1, 12, 0));
            Move(loop, AtLodge);
            Assert.That(loop.Investigation.CanConverse(Taesan), Is.True);
            Assert.That(Open(loop, Taesan), Is.Empty);
            foreach (var id in All) Refused(loop, id);
        }

        [Test]
        public void TheFacility_CanBeAskedAboutFromEverySourceThatNamesIt()
        {
            foreach (var (item, at, jang) in new[] { (FormalRecordsContent.ResidentList, AtShelf, true), (MountainCluesContent.Newspaper, AtBox, false), (MountainCluesContent.GroupPhoto, AtFacilityShelf, false) })
            {
                var loop = Fresh().ActiveLoop;
                ReadAt(loop, at, item);
                AdvanceTo(loop, GameTime.At(1, 12, 0));
                Move(loop, AtJang);
                Assert.That(Open(loop, Jang).Contains(MountainCluesContent.JangFacility), Is.EqualTo(jang), item.ToString());
                Move(loop, AtLodge);
                Assert.That(Open(loop, Taesan).Contains(MountainCluesContent.TaesanFacility), Is.EqualTo(item != MountainCluesContent.GroupPhoto), item.ToString());
            }
        }

        [Test]
        public void TheLastQuestion_NeedsBothTheRecordAndTheBoat_InEitherOrder()
        {
            foreach (var order in new[] { new[] { All[1], All[2] }, new[] { All[2], All[1] } })
            {
                var loop = Noon().ActiveLoop;
                Assert.That(Open(loop, Taesan), Is.EqualTo(All.Take(3)));
                Ask(loop, All[0]);
                foreach (var id in order)
                {
                    Refused(loop, MountainCluesContent.TaesanDay);
                    Ask(loop, id);
                }

                Assert.That(Open(loop, Taesan), Is.EqualTo(All));
                Ask(loop, MountainCluesContent.TaesanDay);
            }
        }

        [Test]
        public void TheBoat_IsShownOnlyInHand_AndOnlyWhenItWasRead()
        {
            var loop = Noon().ActiveLoop;
            Drop(loop, Boat);
            Assert.That(Open(loop, Taesan), Is.EqualTo(All.Take(2)));
            Refused(loop, MountainCluesContent.TaesanBoat);

            var unread = Fresh().ActiveLoop;
            TakeBoat(unread);
            AdvanceTo(unread, GameTime.At(1, 12, 0));
            Move(unread, AtLodge);
            Assert.That(Open(unread, Taesan), Is.Empty);
        }

        [Test]
        public void HeAnswers_WhereverHeIsInTheMountains()
        {
            foreach (var (hour, minute, place) in new[] { (9, 0, OuterCityContent.Trail), (14, 0, OuterCityContent.Forest), (17, 0, OuterCityContent.Lodge) })
            {
                var loop = Fresh().ActiveLoop;
                ReadAt(loop, AtShelf, FormalRecordsContent.ResidentList);
                AdvanceTo(loop, GameTime.At(1, hour, minute));
                Move(loop, new WorldPosition(place.X + 1.4f, 0, place.Z));
                Ask(loop, MountainCluesContent.TaesanFacility);
            }
        }

        [Test]
        public void Dead_HeTellsNobody()
        {
            var loop = Noon().ActiveLoop;
            Ask(loop, All[1]);
            Ask(loop, All[2]);
            Execute(loop, loop.Termination.DebugKill(Taesan));
            Assert.That(loop.Investigation.CanConverse(Taesan), Is.False);
            Refused(loop, MountainCluesContent.TaesanDay);
        }

        [Test]
        public void HeLearnsOnlyWhatHeWasToldOrShown_AndNobodyElseDoes()
        {
            var loop = Noon().ActiveLoop;
            Ask(loop, All[0]);
            Assert.That(Knows(loop, Taesan, MountainCluesContent.BoatKey), Is.False);
            Ask(loop, All[1]);
            Ask(loop, All[2]);
            Ask(loop, All[3]);
            Assert.That(Knows(loop, Taesan, MountainCluesContent.BoatKey), Is.True);
            Assert.That(Knows(loop, Taesan, MountainCluesContent.NewspaperKey) || Knows(loop, Taesan, FormalRecordsContent.ResidentListKey), Is.False);
            AdvanceTo(loop, GameTime.At(2, 7, 0));
            foreach (var other in loop.Definition.Npcs.Select(n => n.Actor).Where(a => a != Taesan))
                Assert.That(loop.World.Knowledge.GetKnowledgeOf(other).Any(k => k.Key == MountainCluesContent.BoatKey || k.Key.Value.StartsWith("Dialogue.", StringComparison.Ordinal)), Is.False, other.ToString());
        }

        [Test]
        public void NextLoop_TheRecordIsRemembered_ButTheBoatMustBeFetchedAgain()
        {
            var session = Noon();
            foreach (var id in All) Ask(session.ActiveLoop, id);
            Execute(session.ActiveLoop, session.ActiveLoop.Termination.DebugKill(Player));
            Assert.That(session.AdvanceToNextLoop().Succeeded, Is.True);
            Attach(session);
            var loop = session.ActiveLoop;
            Assert.That(Placement(loop, Boat), Is.EqualTo(ItemPlacement.InWorld));
            Choose(loop);
            AdvanceTo(loop, GameTime.At(1, 12, 0));
            Move(loop, AtLodge);
            Assert.That(Open(loop, Taesan), Is.EqualTo(All.Take(2)));
            Ask(loop, All[1]);
            Refused(loop, MountainCluesContent.TaesanDay);
            TakeBoat(loop);
            Move(loop, AtLodge);
            Ask(loop, All[2]);
            Ask(loop, All[3]);
        }

        // --- Saving ----------------------------------------------------------------------------------------------------

        [Test]
        public void SavedBetweenTwoQuestions_ItGoesOnTheSameWay_AndAChangedSaveIsRefused()
        {
            var session = Noon();
            Ask(session.ActiveLoop, All[2]);
            Ask(session.ActiveLoop, All[1]);
            var restored = Restore(Capture(session));
            Ask(restored.ActiveLoop, All[3]);
            Ask(session.ActiveLoop, All[3]);
            byte[] World(SessionRuntime s) => SaveJson.ToBytes(WorldSnapshot.Capture(s.ActiveLoop.World, _codecs));
            Assert.That(World(restored), Is.EqualTo(World(session)));

            var data = SaveJson.FromBytes<SessionSnapshotData>(Capture(session));
            var world = data.ActiveLoop.World;
            world.Investigation.Dialogues = world.Investigation.Dialogues.Where(d => d.Topic != All[2]).ToArray();
            Assert.That(Failure(() => SessionSnapshots.Restore(data, MainScenarioContent.CreateSessionDefinition(), _codecs)), Is.Not.Null, "the last answer without the boat");
        }
    }
}
