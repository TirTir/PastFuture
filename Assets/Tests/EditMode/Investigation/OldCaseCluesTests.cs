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
    // ADR-653 (M7 step 5-2-2): the hospital's death record, the letters, what 정미숙 and 강태석 answer and what they keep. Handover ID 없음.
    // Same source is linked by Unity and headless.
    public sealed class OldCaseCluesTests
    {
        private static readonly EntityId Player = MainScenarioContent.Protagonist, Phone = StartRoomRecordsContent.Phone, Jang = OldTownCoastContent.JangHyeonwoo, Jeong = OldTownCoastContent.JeongMisuk,
            Taesan = OuterCityContent.BaekTaesan, Boat = MountainCluesContent.Boat, Record = MountainCluesContent.HuntingRecord;
        private static readonly WorldPosition AtNightstand = new WorldPosition(-1.5f, 0, 0.3f), AtJang = new WorldPosition(-491.5f, 0, -105.5f), AtJeong = new WorldPosition(-492.5f, 0, -123.5f),
            AtTable = new WorldPosition(-493, 0, -122), AtShelf = new WorldPosition(-311.5f, 0, 52), AtBox = new WorldPosition(-503.5f, 0, -111.5f), AtBeds = new WorldPosition(-338.4f, 0, 255.5f),
            AtFacilityShelf = new WorldPosition(-335, 0, 258.6f), AtLodge = new WorldPosition(-297.6f, 0, 256.8f);
        private static readonly EntityId Kang = WestCityContent.KangTaeseok, DeathRecord = OldCaseCluesContent.DeathRecord, Letters = OldCaseCluesContent.Letters,
            Report = OldCaseCluesContent.InquiryReport, Statement = OldCaseCluesContent.StaffStatement;
        private static readonly WorldPosition AtRecordRoom = new WorldPosition(-332.4f, 0, 45), AtDrawers = new WorldPosition(-508, 0, -95.4f), AtKang = new WorldPosition(-321.6f, 0, -74),
            AtCounter = new WorldPosition(-320, 0, -75.4f), AtCafe = new WorldPosition(-286, 0, -239.5f);
        private static readonly string[] OfJeong = { OldCaseCluesContent.JeongBoat, OldCaseCluesContent.JeongChildren, OldCaseCluesContent.JeongDeath },
            OfKang = { OldCaseCluesContent.KangFacility, OldCaseCluesContent.KangDeath, OldCaseCluesContent.KangRecord, OldCaseCluesContent.KangDoubts },
            Both = { FirstCluesContent.JeongHaewon, FirstCluesContent.JeongPhoto, FirstCluesContent.JeongIhyeon, FirstCluesContent.JeongBoth };
        private readonly ScheduledEventPayloadCodecs _codecs = ScheduledEventPayloadCodecs.CreateDefault();
        private readonly List<SessionRuntime> _sessions = new List<SessionRuntime>();
        private EntityPresentationRegistry _views;
        private EntityBinding _player;
        private ItemInteractionService _items;

        // Day 1 14:00 in the police station, the hunting record in hand, it and the death record read; most tests start there.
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

        private void Take(LoopRuntime loop, WorldPosition at, EntityId item)
        {
            Move(loop, at);
            Assert.That(PickUp(loop, item), Is.True);
        }

        private SessionRuntime Station()
        {
            if (_noon == null)
            {
                var session = Fresh();
                var loop = session.ActiveLoop;
                ReadAt(loop, AtShelf, FormalRecordsContent.ResidentList);
                ReadAt(loop, AtLodge, Record);
                ReadAt(loop, AtRecordRoom, DeathRecord);
                Take(loop, AtLodge, Record);
                AdvanceTo(loop, GameTime.At(1, 14, 0));
                Move(loop, AtKang);
                _noon = Capture(session);
            }

            return Restore(_noon);
        }

        /// <summary>In the restaurant on Day 1, everything said that makes 정미숙 put the first list down.</summary>
        private LoopRuntime AfterTheFirstList()
        {
            var loop = Fresh().ActiveLoop;
            ReadAt(loop, AtShelf, FormalRecordsContent.ResidentList);
            TakePhone(loop, "E_001", "E_002");
            AdvanceTo(loop, GameTime.At(1, 11, 5));
            Move(loop, AtJeong);
            foreach (var id in Both) Ask(loop, id);
            Drop(loop, Phone);
            return loop;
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
            Assert.That(loop.Investigation.Topics.Skip(13).Take(7).Select(t => (t.Npc.Value, t.Prompt, t.Answer)), Is.EqualTo(new[]
            {
                (10L, "나무 배를 보여 준다", "식당 주인: \"이게 아직 남아 있었군요. 집 서랍장 위에 두 아이가 주고받은 편지가 있어요. 문은 열려 있으니 읽어 보세요.\""),
                (10L, "산에 간 아이들에 대해 묻는다", "식당 주인: \"…시설에서 일하던 사람이 적어 둔 진술서가 있어요. 내지 못하고 여태 갖고 있었어요.\""),
                (10L, "사망 기록에 대해 묻는다", "식당 주인: \"그 이름이 아니라는 걸 저는 알았어요. 바꿔 적는 걸 도왔으니까요. 그 아이를 지키는 길이라고 생각했어요.\""),
                (8L, "보호시설 사건에 대해 묻는다", "경찰서 형사: \"그 사건은 오래전에 종결됐습니다.\""),
                (8L, "사망 기록에 대해 묻는다", "경찰서 형사: \"기록은 그렇게 남아 있습니다. 저도 그 이상은 확인하지 못했습니다.\""),
                (8L, "사냥 기록을 보여 준다", "경찰서 형사: \"…아이들이 산에 있었다는 기록이군요. 그때는 이런 게 하나도 없었습니다.\""),
                (8L, "남은 의문에 대해 묻는다", "경찰서 형사: \"제가 처음 쓴 보고서입니다. 답을 찾지 못한 것이 셋 있습니다. 다시 조사하려면 이것만으로는 부족합니다.\""),
            }));
            var rows = MainScenarioCase.AllEvidence().ToDictionary(r => r.Id, r => r.Name);
            foreach (var (item, evidence, site, author, text) in new[]
                     {
                         (121L, "E_011", OldCaseCluesContent.HospitalSite, EntityId.None, "사망 기록\n윤해원 · 11세\n장소: 백림 아동보호시설 안\n원인: (적혀 있지 않음)\n확인한 사람: (글씨를 알아볼 수 없음)"),
                         (122L, "E_013", OldTownCoastContent.JeongHomeSite, EntityId.None, "해원이에게. 바다에 가면 배부터 띄우자. 지금 깎고 있어. 이현\n이현이에게. 나는 바다를 한 번도 못 봤어. 먼저 보면 어떤지 알려 줘. 아니다, 같이 봐. 해원"),
                         (123L, "E_016", WestCityContent.PoliceSite, Kang, "최초 수사 보고서\n백림 아동보호시설 아동 사망 · 사망자 윤해원, 11세\n확인하지 못한 것 1: 아이들이 산에 있었다는 말. 시설은 부인함\n확인하지 못한 것 2: 사망을 확인한 사람\n확인하지 못한 것 3: 서이현이 옮겨 갔다는 시설\n처리: 증거 부족으로 종결"),
                         (124L, "E_025", OldTownCoastContent.RestaurantSite, EntityId.None, "과거 직원 진술서\n산에서 일이 있는 날이면 아이들을 데려갔다. 짐을 나르게 하고 짐승을 몰게 했다.\n그만두게 해 달라고 말했지만 바뀌지 않았다.\n이름: (비어 있음)"),
                     })
            {
                var document = loop.Investigation.FindDocument(new EntityId(item));
                Assert.That((document.EvidenceId, document.Name, document.Text), Is.EqualTo((evidence, rows[evidence], text)));
                Assert.That(document.CanBeSubmitted, Is.False);
                Assert.That(document.Author, Is.EqualTo(author), evidence);
                var pose = loop.SpatialItems.Single(s => s.Item == document.Item).Initial;
                Assert.That(pose.Sleeping, Is.True);
                Assert.That(loop.City.TryLocate(pose.Position, out var at) ? at.Site : null, Is.EqualTo(site), evidence);
            }

            Assert.That(loop.Investigation.FindPersonName(Kang), Is.EqualTo("경찰서 형사"));
            Assert.That(InvestigationDefinition.MaxTopicsPerNpc, Is.EqualTo(8));
        }

        [Test]
        public void NoText_SaysWhatIsUndecided_OrNamesWhoIsToBlame()
        {
            var loop = MainScenarioContent.CreateSessionDefinition().Loop;
            var words = loop.Investigation.Topics.Skip(13).Take(7).SelectMany(t => new[] { t.Prompt, t.Answer, t.Told ?? "" })
                .Concat(Enumerable.Range(121, 4).Select(i => loop.Investigation.FindDocument(new EntityId(i)).Text)).ToList();
            foreach (var secret in new[] { "정헌", "태산", "백도현", "박진수", "재욱", "강태석", "정미숙", "이사장", "의료재단", "민박", "제보", "살아 있", "총", "추락", "년 전" })
                Assert.That(words.Where(w => w.Contains(secret)), Is.Empty, secret);
        }

        [Test]
        public void OnePerson_HasAtMostEightTopics()
        {
            var loop = MainScenarioContent.CreateSessionDefinition().Loop.Investigation;
            Assert.That(loop.Topics.GroupBy(t => t.Npc).Max(g => g.Count()), Is.EqualTo(7), "정미숙");
            InvestigationDefinition With(int count) => new InvestigationDefinition(Array.Empty<DocumentDefinition>(), Array.Empty<TestimonyDefinition>(), Array.Empty<SightingDefinition>(), 2.5f,
                topics: Enumerable.Range(0, count).Select(i => new DialogueTopicDefinition("t" + i, Kang, "p", "a")).ToArray());
            Assert.That(With(8).Topics.Count, Is.EqualTo(8));
            Assert.That(Failure(() => With(9)), Is.InstanceOf<ArgumentException>());
        }

        // --- The chain -------------------------------------------------------------------------------------------------

        [Test]
        public void FromTheStartRoomToTheReport_OnFootOnTheFirstDay_WithoutAnyAbility()
        {
            var session = Fresh();
            var loop = session.ActiveLoop;
            var from = AtNightstand;
            // Walks along the city's routes at 3 m/s, not a jump: only the turns inside rooms and the reading are left out.
            void Walk(WorldPosition to, int hour = 0, int minute = 0)
            {
                Assert.That(loop.Definition.City.TryFindWalkingRoute(from, to, out var route), Is.True);
                AdvanceTo(loop, loop.Simulation.Now + route.EstimateGameDuration(3, 20));
                if (hour > 0 && loop.Simulation.Now < GameTime.At(1, hour, minute)) AdvanceTo(loop, GameTime.At(1, hour, minute));
                Move(loop, to);
                from = to;
                Console.WriteLine($"[PastFuture.Measure] {loop.Simulation.Now} at ({to.X}, {to.Z}) after {route.Metres:F0} m");
            }

            TakePhone(loop, "E_001", "E_002");
            Walk(AtCafe, 9, 10);
            Ask(loop, FirstCluesContent.ChoiPhoto);
            Walk(AtJang, 10, 5);
            Ask(loop, FirstCluesContent.JangPhoto);
            Walk(AtJeong, 11, 5);
            foreach (var id in Both) Ask(loop, id);
            Assert.That(Open(loop, Jeong).Length, Is.EqualTo(4));
            ReadAt(loop, AtTable, FirstCluesContent.FirstResidentList);
            Drop(loop, Phone);
            Walk(AtBox);
            ReadAt(loop, AtBox, MountainCluesContent.Newspaper);
            Walk(AtBeds);
            ReadAt(loop, AtBeds, Boat);
            Take(loop, AtBeds, Boat);
            Walk(AtLodge);
            ReadAt(loop, AtLodge, Record);
            Drop(loop, Boat);
            Take(loop, AtLodge, Record);
            Walk(AtRecordRoom);
            ReadAt(loop, AtRecordRoom, DeathRecord);
            Walk(AtKang);
            Assert.That(Ask(loop, OldCaseCluesContent.KangFacility), Does.Contain("종결"));
            Ask(loop, OldCaseCluesContent.KangDeath);
            Ask(loop, OldCaseCluesContent.KangRecord);
            Assert.That(Placement(loop, Report), Is.EqualTo(ItemPlacement.KeptBy(Kang)));
            Ask(loop, OldCaseCluesContent.KangDoubts);
            Assert.That(Placement(loop, Report), Is.EqualTo(ItemPlacement.InWorld));
            Assert.That(Placement(loop, Record), Is.EqualTo(ItemPlacement.HeldBy(Player)), "he only looks at it");
            ReadAt(loop, AtCounter, Report);
            Drop(loop, Record);
            Walk(AtLodge);
            Take(loop, AtLodge, Boat);
            Walk(AtJeong);
            Assert.That(loop.Simulation.Now, Is.LessThan(GameTime.At(1, 20, 0)), "the restaurant is still open");
            Assert.That(Open(loop, Jeong).Length, Is.EqualTo(6), "the photo and the boat are never in the hand together");
            foreach (var id in OfJeong) Ask(loop, id);
            ReadAt(loop, AtTable, Statement);
            Walk(AtDrawers);
            ReadAt(loop, AtDrawers, Letters);
            foreach (var key in new[] { OldCaseCluesContent.DeathRecordKey, OldCaseCluesContent.LettersKey, OldCaseCluesContent.InquiryReportKey, OldCaseCluesContent.StaffStatementKey })
                Assert.That(Knows(loop, Player, key), Is.True, key.ToString());
            Assert.That(WorldSnapshot.Validate(loop.World), Is.Empty);

            var journal = session.OpenJournal(Player);
            Assert.That(journal.TryCompare(journal.Current.Where(i => i.Source.Key == Topic(loop, OldCaseCluesContent.KangDoubts).AnswerKey).ToList(), out var board), Is.True);
            Assert.That(board.Cards.Single().SpeakerName, Is.EqualTo("경찰서 형사"));
        }

        // --- What can be said ------------------------------------------------------------------------------------------

        [Test]
        public void KnowingNothing_ThereIsNothingToSay()
        {
            var loop = Fresh().ActiveLoop;
            AdvanceTo(loop, GameTime.At(1, 12, 0));
            foreach (var (at, npc, topics) in new[] { (AtKang, Kang, OfKang), (AtJeong, Jeong, OfJeong) })
            {
                Move(loop, at);
                Assert.That(loop.Investigation.CanConverse(npc), Is.True);
                Assert.That(Open(loop, npc), Is.Empty);
                foreach (var id in topics) Refused(loop, id);
            }
        }

        [Test]
        public void TheCase_CanBeAskedAboutFromEverySourceThatNamesTheFacility()
        {
            foreach (var (item, at, opens) in new[] { (FormalRecordsContent.ResidentList, AtShelf, true), (MountainCluesContent.Newspaper, AtBox, true), (MountainCluesContent.GroupPhoto, AtFacilityShelf, false) })
            {
                var loop = Fresh().ActiveLoop;
                ReadAt(loop, at, item);
                AdvanceTo(loop, GameTime.At(1, 12, 0));
                Move(loop, AtKang);
                Assert.That(Open(loop, Kang), Is.EqualTo(opens ? OfKang.Take(1) : Array.Empty<string>()), item.ToString());
            }
        }

        [Test]
        public void TheReport_NeedsTheDeathRecordAskedAndTheHuntingRecordShown_InEitherOrder()
        {
            foreach (var order in new[] { new[] { OfKang[1], OfKang[2] }, new[] { OfKang[2], OfKang[1] } })
            {
                var loop = Station().ActiveLoop;
                Assert.That(Open(loop, Kang), Is.EqualTo(OfKang.Take(3)));
                foreach (var id in order)
                {
                    Refused(loop, OldCaseCluesContent.KangDoubts);
                    Assert.That(Placement(loop, Report), Is.EqualTo(ItemPlacement.KeptBy(Kang)));
                    Ask(loop, id);
                }

                Ask(loop, OldCaseCluesContent.KangDoubts);
                Assert.That(Placement(loop, Report), Is.EqualTo(ItemPlacement.InWorld));
                Ask(loop, OldCaseCluesContent.KangDoubts);
                Assert.That(Placement(loop, Report), Is.EqualTo(ItemPlacement.InWorld), "asked again, nothing more is put down");
            }
        }

        [Test]
        public void TheHuntingRecord_IsShownOnlyInHand_AndOnlyWhenItWasRead()
        {
            var loop = Station().ActiveLoop;
            Drop(loop, Record);
            Assert.That(Open(loop, Kang), Is.EqualTo(OfKang.Take(2)));
            Refused(loop, OldCaseCluesContent.KangRecord);

            var unread = Fresh().ActiveLoop;
            Take(unread, AtLodge, Record);
            AdvanceTo(unread, GameTime.At(1, 14, 0));
            Move(unread, AtKang);
            Assert.That(Open(unread, Kang), Is.Empty);
        }

        [Test]
        public void SheAdmitsHerPart_OnlyAfterTheTwoNames_AndTheDeathRecord()
        {
            var early = Fresh().ActiveLoop;
            ReadAt(early, AtRecordRoom, DeathRecord);
            AdvanceTo(early, GameTime.At(1, 11, 5));
            Move(early, AtJeong);
            Refused(early, OldCaseCluesContent.JeongDeath);

            var loop = AfterTheFirstList();
            Refused(loop, OldCaseCluesContent.JeongDeath);
            ReadAt(loop, AtRecordRoom, DeathRecord);
            Move(loop, AtJeong);
            Assert.That(Ask(loop, OldCaseCluesContent.JeongDeath), Does.Contain("바꿔 적는 걸 도왔으니까요"));
        }

        [Test]
        public void SheKeepsTwoThings_AndPutsEachDownWithItsOwnAnswer()
        {
            var loop = Station().ActiveLoop;
            Assert.That(Placement(loop, Statement), Is.EqualTo(ItemPlacement.KeptBy(Jeong)));
            Move(loop, AtJeong);
            Ask(loop, OldCaseCluesContent.JeongChildren);
            Assert.That(Placement(loop, Statement), Is.EqualTo(ItemPlacement.InWorld));
            Assert.That(Placement(loop, FirstCluesContent.FirstResidentList), Is.EqualTo(ItemPlacement.KeptBy(Jeong)));
            Assert.That(Placement(loop, Report), Is.EqualTo(ItemPlacement.KeptBy(Kang)));

            var other = AfterTheFirstList();
            Assert.That(Placement(other, FirstCluesContent.FirstResidentList), Is.EqualTo(ItemPlacement.InWorld));
            Assert.That(Placement(other, Statement), Is.EqualTo(ItemPlacement.KeptBy(Jeong)));
        }

        [Test]
        public void TheBoat_IsShownToHerOnlyInHand_AndTheLettersCanBeReadWithoutHerWord()
        {
            var loop = Fresh().ActiveLoop;
            ReadAt(loop, AtBeds, Boat);
            ReadAt(loop, AtDrawers, Letters);
            AdvanceTo(loop, GameTime.At(1, 11, 5));
            Move(loop, AtJeong);
            Refused(loop, OldCaseCluesContent.JeongBoat);
            Take(loop, AtBeds, Boat);
            Move(loop, AtJeong);
            Assert.That(Ask(loop, OldCaseCluesContent.JeongBoat), Does.Contain("편지"));
            Assert.That(Placement(loop, Boat), Is.EqualTo(ItemPlacement.HeldBy(Player)));
        }

        [Test]
        public void KeptThings_ArePutDownOnlyWhereTheirPlaceIs()
        {
            var loop = Station().ActiveLoop;
            Ask(loop, OldCaseCluesContent.KangDeath);
            Ask(loop, OldCaseCluesContent.KangRecord);
            AdvanceTo(loop, GameTime.At(1, 23, 30));
            foreach (var (npc, home, topic) in new[] { (Kang, WestCityContent.KangHome, OldCaseCluesContent.KangDoubts), (Jeong, OldTownCoastContent.JeongHome, OldCaseCluesContent.JeongChildren) })
            {
                Move(loop, new WorldPosition(home.X + 1.2f, 0, home.Z));
                Assert.That(loop.Investigation.CanConverse(npc), Is.True, "at home");
                Refused(loop, topic);
            }
        }

        [Test]
        public void TalkingToHim_DoesNotKeepTheReporterAway_AndHeDoesNotSayWhoCame()
        {
            var quiet = Fresh().ActiveLoop;
            AdvanceTo(quiet, GameTime.At(1, 13, 30));
            Assert.That(Knows(quiet, Kang, FormalMeetingsContent.RecordsClaim), Is.True);

            var loop = Fresh().ActiveLoop;
            ReadAt(loop, AtShelf, FormalRecordsContent.ResidentList);
            ReadAt(loop, AtRecordRoom, DeathRecord);
            AdvanceTo(loop, GameTime.At(1, 10, 59));
            Move(loop, AtKang);
            for (var minute = 0; minute < 5; minute++)
            {
                Ask(loop, OldCaseCluesContent.KangFacility);
                Ask(loop, OldCaseCluesContent.KangDeath);
                AdvanceTo(loop, loop.Simulation.Now + GameDuration.FromMinutes(1));
            }

            AdvanceTo(loop, GameTime.At(1, 13, 30));
            Assert.That(Knows(loop, Kang, FormalMeetingsContent.RecordsClaim), Is.True);
            Assert.That(Knows(loop, Player, FormalMeetingsContent.RecordsClaim), Is.False);
            Assert.That(Open(loop, Kang), Is.EqualTo(OfKang.Take(2)), "what he was told opens nothing");
        }

        [Test]
        public void Dead_HeKeepsTheReport()
        {
            var loop = Station().ActiveLoop;
            Ask(loop, OfKang[1]);
            Ask(loop, OfKang[2]);
            Execute(loop, loop.Termination.DebugKill(Kang));
            Refused(loop, OldCaseCluesContent.KangDoubts);
            Assert.That(Placement(loop, Report), Is.EqualTo(ItemPlacement.KeptBy(Kang)));
        }

        [Test]
        public void TheyLearnOnlyWhatTheyWereToldOrShown_AndNobodyElseDoes()
        {
            var loop = Station().ActiveLoop;
            Ask(loop, OfKang[1]);
            Assert.That(Knows(loop, Kang, MountainCluesContent.HuntingRecordKey), Is.False);
            Ask(loop, OfKang[2]);
            Ask(loop, OfKang[3]);
            Assert.That(Knows(loop, Kang, MountainCluesContent.HuntingRecordKey), Is.True);
            Assert.That(Knows(loop, Kang, OldCaseCluesContent.DeathRecordKey) || Knows(loop, Kang, FormalRecordsContent.ResidentListKey), Is.False);
            AdvanceTo(loop, GameTime.At(2, 7, 0));
            foreach (var other in loop.Definition.Npcs.Select(n => n.Actor).Where(a => a != Kang))
                Assert.That(loop.World.Knowledge.GetKnowledgeOf(other).Any(k => k.Key == MountainCluesContent.HuntingRecordKey || k.Key.Value.StartsWith("Dialogue.", StringComparison.Ordinal)), Is.False, other.ToString());
        }

        [Test]
        public void NextLoop_WhatWasReadIsRemembered_ButHeHasSeenNothing()
        {
            var session = Station();
            foreach (var id in OfKang) Ask(session.ActiveLoop, id);
            Execute(session.ActiveLoop, session.ActiveLoop.Termination.DebugKill(Player));
            Assert.That(session.AdvanceToNextLoop().Succeeded, Is.True);
            Attach(session);
            var loop = session.ActiveLoop;
            Assert.That(Placement(loop, Report), Is.EqualTo(ItemPlacement.KeptBy(Kang)));
            Choose(loop);
            AdvanceTo(loop, GameTime.At(1, 14, 0));
            Move(loop, AtKang);
            Assert.That(Open(loop, Kang), Is.EqualTo(OfKang.Take(2)));
            Ask(loop, OfKang[1]);
            Refused(loop, OldCaseCluesContent.KangDoubts);
            Take(loop, AtLodge, Record);
            Move(loop, AtKang);
            Ask(loop, OfKang[2]);
            Ask(loop, OfKang[3]);
        }

        // --- Saving ----------------------------------------------------------------------------------------------------

        [Test]
        public void SavedBetweenTwoQuestions_ItGoesOnTheSameWay_AndAChangedSaveIsRefused()
        {
            var session = Station();
            Ask(session.ActiveLoop, OfKang[2]);
            Ask(session.ActiveLoop, OfKang[1]);
            var restored = Restore(Capture(session));
            Assert.That(Placement(restored.ActiveLoop, Report), Is.EqualTo(ItemPlacement.KeptBy(Kang)));
            Ask(restored.ActiveLoop, OfKang[3]);
            Ask(session.ActiveLoop, OfKang[3]);
            byte[] World(SessionRuntime s) => SaveJson.ToBytes(WorldSnapshot.Capture(s.ActiveLoop.World, _codecs));
            Assert.That(World(restored), Is.EqualTo(World(session)));

            foreach (var missing in OfKang.Skip(1))
            {
                var data = SaveJson.FromBytes<SessionSnapshotData>(Capture(session));
                var world = data.ActiveLoop.World;
                world.Investigation.Dialogues = world.Investigation.Dialogues.Where(d => d.Topic != missing).ToArray();
                Assert.That(Failure(() => SessionSnapshots.Restore(data, MainScenarioContent.CreateSessionDefinition(), _codecs)), Is.Not.Null, "the report lies there without " + missing);
            }
        }
    }
}
