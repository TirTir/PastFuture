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
    // ADR-654 (M7 step 5-2-3): the ledger, the freight record, the foundation's report, and what 백서진 and 백도현 answer. Handover ID 없음.
    // Same source is linked by Unity and headless.
    public sealed class FamilyBusinessTests
    {
        private static readonly EntityId Player = MainScenarioContent.Protagonist, Jeongheon = MedicalEstateContent.BaekJeongheon, Seojin = MedicalEstateContent.BaekSeojin, Dohyeon = OuterCityContent.BaekDohyeon;
        private static readonly EntityId Ledger = FamilyBusinessContent.Ledger, Freight = FamilyBusinessContent.FreightRecord, Report = FamilyBusinessContent.FoundationReport, Notes = FamilyBusinessContent.InquiryNotes;
        private static readonly WorldPosition AtNightstand = new WorldPosition(-1.5f, 0, 0.3f), AtLedger = new WorldPosition(-511.6f, 0, 11.2f), AtReport = new WorldPosition(-488.4f, 0, -38.6f),
            AtNotes = new WorldPosition(-488.4f, 0, -41.4f), AtSeojin = new WorldPosition(-490.5f, 0, -40), AtFreight = new WorldPosition(37.4f, 0, -131), AtDohyeon = new WorldPosition(40, 0, -133.5f),
            AtLodge = new WorldPosition(-297.6f, 0, 256.8f), InTheRoom = new WorldPosition(-507, 0, 8);
        private static readonly string[] OfSeojin = { FamilyBusinessContent.SeojinWork, FamilyBusinessContent.SeojinReport, FamilyBusinessContent.SeojinLedger, FamilyBusinessContent.SeojinChildren, FamilyBusinessContent.SeojinInquiry },
            OfDohyeon = { FamilyBusinessContent.DohyeonWork, FamilyBusinessContent.DohyeonFreight, FamilyBusinessContent.DohyeonWeight };
        private readonly ScheduledEventPayloadCodecs _codecs = ScheduledEventPayloadCodecs.CreateDefault();
        private readonly List<SessionRuntime> _sessions = new List<SessionRuntime>();
        private EntityPresentationRegistry _views;
        private EntityBinding _player;
        private ItemInteractionService _items;

        // Day 1 14:00 in the wildlife foundation, the ledger in hand, it and the report read; most tests start there.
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

        private SessionRuntime Foundation()
        {
            if (_noon == null)
            {
                var session = Fresh();
                var loop = session.ActiveLoop;
                ReadAt(loop, AtReport, Report);
                ReadAt(loop, AtLedger, Ledger);
                Take(loop, AtLedger, Ledger);
                AdvanceTo(loop, GameTime.At(1, 14, 0));
                Move(loop, AtSeojin);
                _noon = Capture(session);
            }

            return Restore(_noon);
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
            Assert.That(loop.Investigation.Topics.Skip(20).Select(t => (t.Npc.Value, t.Prompt, t.Answer)), Is.EqualTo(new[]
            {
                (6L, "재단이 하는 일을 묻는다", "보호재단 이사: \"다친 동물을 구조해서 돌려보내는 곳입니다. 재단은 정상 운영되고 있습니다.\""),
                (6L, "내부 보고서에 대해 묻는다", "보호재단 이사: \"숫자가 맞지 않는 건 저도 압니다. 확인하고 있다는 말씀만 드릴게요.\""),
                (6L, "장부를 보여 준다", "보호재단 이사: \"…이 장부가 정말 있었군요. 저한테는 없다고 했어요.\""),
                (6L, "산에 간 아이들에 대해 묻는다", "보호재단 이사: \"아이들을 산에 데려갔다고요? …저는 처음 듣는 이야기예요.\""),
                (6L, "확인하고 있는 것에 대해 묻는다", "보호재단 이사: \"혼자 모은 자료예요. 여기서 성실하게 일하는 사람들까지 다치게 하고 싶지는 않아요. 그것만 기억해 주세요.\""),
                (11L, "회사가 하는 일을 묻는다", "해운회사 대표: \"짐을 받아서 보내는 회사입니다. 사업은 모두 합법적입니다.\""),
                (11L, "화물 기록을 보여 준다", "해운회사 대표: \"빈 상자도 무게는 나갑니다. 직원이 잘못 적었겠지요.\""),
                (11L, "맞지 않는 무게에 대해 다시 묻는다", "해운회사 대표: \"나는 손해 보는 일은 하지 않습니다. 입을 여는 쪽이 이익이 되면 그때 다시 이야기합시다.\""),
            }));
            var rows = MainScenarioCase.AllEvidence().ToDictionary(r => r.Id, r => r.Name);
            foreach (var (item, evidence, site, author, text) in new[]
                     {
                         (125L, "E_018", MedicalEstateContent.MansionSite, EntityId.None, "가문 사업 장부\n산림 사업: 짐승을 판 돈. 허가 번호 칸은 비어 있음\n운반: 백림해운\n보낸 돈: 아동보호시설, 산림 사업 관리비\n확인: (도장이 번져 알아볼 수 없음)"),
                         (126L, "E_019", OuterCityContent.ShippingSite, EntityId.None, "화물 운송 기록\n보낸 곳: 백림 야생동물 보호재단\n품목: 빈 운반 상자 4개\n잰 무게: 312 kg\n받는 곳: (지워져 있음)"),
                         (127L, "E_020", MedicalEstateContent.WildlifeSite, EntityId.None, "재단 내부 보고서\n구조한 동물 41 · 돌려보낸 동물 29 · 보호 중 8\n나머지 4: 나간 서류 없음\n운반은 백림해운이 맡음. 비용은 저택의 가문 장부에서 처리"),
                         (128L, "E_022", MedicalEstateContent.WildlifeSite, Seojin, "내부 조사 자료\n서류 없이 나간 동물이 네 마리. 같은 날 백림해운에 빈 상자 네 개를 맡김\n비용을 낸 계정은 가문 장부를 봐야 알 수 있음\n재단에서 이 일을 아는 사람은 일부. 나머지 직원은 모름\n가문에 물었으나 장부는 없다는 답을 들음"),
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

            Assert.That(loop.Investigation.FindPersonName(Seojin), Is.EqualTo("보호재단 이사"));
            Assert.That(loop.Investigation.FindPersonName(Dohyeon), Is.EqualTo("해운회사 대표"));
        }

        [Test]
        public void NoText_NamesWhoIsToBlame_OrWhatTheyDoNotSay()
        {
            var loop = MainScenarioContent.CreateSessionDefinition().Loop;
            var words = loop.Investigation.Topics.Skip(20).SelectMany(t => new[] { t.Prompt, t.Answer, t.Told ?? "" })
                .Concat(Enumerable.Range(125, 4).Select(i => loop.Investigation.FindDocument(new EntityId(i)).Text)).ToList();
            foreach (var secret in new[] { "정헌", "서진", "도현", "태산", "박진수", "재욱", "해원", "이현", "의료재단", "이사장", "아버지", "사망", "죽", "살해", "사고", "신원", "년 전" })
                Assert.That(words.Where(w => w.Contains(secret)), Is.Empty, secret);
        }

        // --- The chain -------------------------------------------------------------------------------------------------

        [Test]
        public void FromTheFoundationToTheCompany_OnFootOnTheFirstDay_WithoutAnyAbility()
        {
            var session = Fresh();
            var loop = session.ActiveLoop;
            var from = AtNightstand;
            void Walk(WorldPosition to, int hour = 0, int minute = 0)
            {
                Assert.That(loop.Definition.City.TryFindWalkingRoute(from, to, out var route), Is.True);
                AdvanceTo(loop, loop.Simulation.Now + route.EstimateGameDuration(3, 20));
                if (hour > 0 && loop.Simulation.Now < GameTime.At(1, hour, minute)) AdvanceTo(loop, GameTime.At(1, hour, minute));
                Move(loop, to);
                from = to;
                Console.WriteLine($"[PastFuture.Measure] {loop.Simulation.Now} at ({to.X}, {to.Z}) after {route.Metres:F0} m");
            }

            // Where ADR-653 ends its own chain on foot: 정미숙's home at 14:35.
            Move(loop, new WorldPosition(-508, 0, -95.4f)); from = new WorldPosition(-508, 0, -95.4f);
            AdvanceTo(loop, GameTime.At(1, 14, 35));
            Walk(AtReport);
            ReadAt(loop, AtReport, Report);
            Move(loop, AtSeojin);
            Ask(loop, FamilyBusinessContent.SeojinWork);
            Ask(loop, FamilyBusinessContent.SeojinReport);
            Refused(loop, FamilyBusinessContent.SeojinInquiry);
            Walk(AtLedger);
            ReadAt(loop, AtLedger, Ledger);
            Take(loop, AtLedger, Ledger);
            Walk(AtSeojin);
            Assert.That(loop.Simulation.Now, Is.LessThan(GameTime.At(1, 16, 40)), "before 백서진 leaves for the mansion");
            Ask(loop, FamilyBusinessContent.SeojinLedger);
            Assert.That(Placement(loop, Notes), Is.EqualTo(ItemPlacement.KeptBy(Seojin)));
            Ask(loop, FamilyBusinessContent.SeojinInquiry);
            Assert.That(Placement(loop, Notes), Is.EqualTo(ItemPlacement.InWorld));
            Assert.That(Placement(loop, Ledger), Is.EqualTo(ItemPlacement.HeldBy(Player)), "only looked at");
            Drop(loop, Ledger);
            ReadAt(loop, AtNotes, Notes);
            Walk(AtFreight);
            ReadAt(loop, AtFreight, Freight);
            Take(loop, AtFreight, Freight);
            Walk(AtDohyeon);
            Assert.That(loop.Simulation.Now, Is.LessThan(GameTime.At(1, 18, 0)), "he is still at work");
            foreach (var id in OfDohyeon) Ask(loop, id);
            foreach (var key in new[] { FamilyBusinessContent.LedgerKey, FamilyBusinessContent.FreightRecordKey, FamilyBusinessContent.FoundationReportKey, FamilyBusinessContent.InquiryNotesKey })
                Assert.That(Knows(loop, Player, key), Is.True, key.ToString());
            Assert.That(WorldSnapshot.Validate(loop.World), Is.Empty);

            var journal = session.OpenJournal(Player);
            foreach (var (topic, name) in new[] { (FamilyBusinessContent.SeojinInquiry, "보호재단 이사"), (FamilyBusinessContent.DohyeonWeight, "해운회사 대표") })
            {
                Assert.That(journal.TryCompare(journal.Current.Where(i => i.Source.Key == Topic(loop, topic).AnswerKey).ToList(), out var board), Is.True);
                Assert.That(board.Cards.Single().SpeakerName, Is.EqualTo(name));
            }
        }

        // --- What can be said ------------------------------------------------------------------------------------------

        [Test]
        public void KnowingNothing_ThereIsNothingToSay()
        {
            var loop = Fresh().ActiveLoop;
            AdvanceTo(loop, GameTime.At(1, 12, 0));
            foreach (var (at, npc, topics) in new[] { (AtSeojin, Seojin, OfSeojin), (AtDohyeon, Dohyeon, OfDohyeon) })
            {
                Move(loop, at);
                Assert.That(loop.Investigation.CanConverse(npc), Is.True);
                Assert.That(Open(loop, npc), Is.Empty);
                foreach (var id in topics) Refused(loop, id);
            }
        }

        [Test]
        public void EachSource_OpensOnlyItsOwnQuestions()
        {
            foreach (var (item, at, ofSeojin, ofDohyeon) in new[]
                     {
                         (Ledger, AtLedger, new[] { OfSeojin[0] }, new[] { OfDohyeon[0] }),
                         (Report, AtReport, new[] { OfSeojin[0], OfSeojin[1] }, new[] { OfDohyeon[0] }),
                         (Freight, AtFreight, Array.Empty<string>(), new[] { OfDohyeon[0] }),
                         (MountainCluesContent.HuntingPhoto, AtLodge, new[] { OfSeojin[0] }, Array.Empty<string>()),
                         (MountainCluesContent.HuntingRecord, AtLodge, new[] { OfSeojin[3] }, Array.Empty<string>()),
                     })
            {
                var loop = Fresh().ActiveLoop;
                ReadAt(loop, at, item);
                AdvanceTo(loop, GameTime.At(1, 12, 0));
                Move(loop, AtSeojin);
                Assert.That(Open(loop, Seojin), Is.EqualTo(ofSeojin), item.ToString());
                Move(loop, AtDohyeon);
                Assert.That(Open(loop, Dohyeon), Is.EqualTo(ofDohyeon), item.ToString());
            }
        }

        [Test]
        public void TheNotes_NeedTheReportAskedAndTheLedgerShown_InEitherOrder()
        {
            foreach (var order in new[] { new[] { OfSeojin[1], OfSeojin[2] }, new[] { OfSeojin[2], OfSeojin[1] } })
            {
                var loop = Foundation().ActiveLoop;
                Assert.That(Open(loop, Seojin), Is.EqualTo(OfSeojin.Take(3)));
                foreach (var id in order)
                {
                    Refused(loop, FamilyBusinessContent.SeojinInquiry);
                    Assert.That(Placement(loop, Notes), Is.EqualTo(ItemPlacement.KeptBy(Seojin)));
                    Ask(loop, id);
                }

                Ask(loop, FamilyBusinessContent.SeojinInquiry);
                Ask(loop, FamilyBusinessContent.SeojinInquiry);
                Assert.That(Placement(loop, Notes), Is.EqualTo(ItemPlacement.InWorld));
            }
        }

        [Test]
        public void TheLedger_AndTheFreightRecord_AreShownOnlyInHand_AndOnlyWhenRead()
        {
            var loop = Foundation().ActiveLoop;
            Drop(loop, Ledger);
            Refused(loop, FamilyBusinessContent.SeojinLedger);
            Assert.That(Open(loop, Seojin), Is.EqualTo(OfSeojin.Take(2)));
            ReadAt(loop, AtFreight, Freight);
            Move(loop, AtDohyeon);
            Refused(loop, FamilyBusinessContent.DohyeonFreight);
            Refused(loop, FamilyBusinessContent.DohyeonWeight);
            Take(loop, AtFreight, Freight);
            Move(loop, AtDohyeon);
            Ask(loop, FamilyBusinessContent.DohyeonFreight);
            Drop(loop, Freight);
            Assert.That(Ask(loop, FamilyBusinessContent.DohyeonWeight), Does.Contain("이익이 되면"));

            var unread = Fresh().ActiveLoop;
            Take(unread, AtLedger, Ledger);
            AdvanceTo(unread, GameTime.At(1, 14, 0));
            Move(unread, AtSeojin);
            Assert.That(Open(unread, Seojin), Is.Empty);
            Drop(unread, Ledger);
            Take(unread, AtFreight, Freight);
            Move(unread, AtDohyeon);
            Assert.That(Open(unread, Dohyeon), Is.Empty);
        }

        [Test]
        public void TheNotes_ArePutDownOnlyAtTheFoundation()
        {
            var loop = Foundation().ActiveLoop;
            Ask(loop, OfSeojin[1]);
            Ask(loop, OfSeojin[2]);
            AdvanceTo(loop, GameTime.At(1, 17, 40));
            Move(loop, new WorldPosition(MedicalEstateContent.MansionGuest.X + 1.5f, 0, MedicalEstateContent.MansionGuest.Z));
            Assert.That(loop.Investigation.CanConverse(Seojin), Is.True, "in the mansion");
            Refused(loop, FamilyBusinessContent.SeojinInquiry);
            Assert.That(Placement(loop, Notes), Is.EqualTo(ItemPlacement.KeptBy(Seojin)));
        }

        [Test]
        public void TheFamily_MeetsAsBefore_WithAVisitorInTheRoom_AndTheLedgerGone()
        {
            var loop = Foundation().ActiveLoop;
            Ask(loop, OfSeojin[2]);
            AdvanceTo(loop, GameTime.At(1, 16, 50));
            Move(loop, InTheRoom);
            AdvanceTo(loop, GameTime.At(1, 17, 40));
            foreach (var who in new[] { Jeongheon, Seojin }) Assert.That(Knows(loop, who, FormalMeetingsContent.QuarrelMemory), Is.True, who.ToString());
            AdvanceTo(loop, GameTime.At(2, 8, 40));
            foreach (var who in new[] { Jeongheon, Seojin, Dohyeon }) Assert.That(Knows(loop, who, FormalMeetingsContent.FamilyMeetingMemory), Is.True, who.ToString());
            Assert.That(Knows(loop, Player, FormalMeetingsContent.QuarrelMemory) || Knows(loop, Player, FormalMeetingsContent.FamilyMeetingMemory), Is.False, "only seen, not written down");
            Assert.That(Knows(loop, Jeongheon, FamilyBusinessContent.LedgerKey) || Knows(loop, Dohyeon, FamilyBusinessContent.LedgerKey), Is.False);
        }

        [Test]
        public void TheyLearnOnlyWhatTheyWereToldOrShown_AndNobodyElseDoes()
        {
            var loop = Foundation().ActiveLoop;
            Ask(loop, OfSeojin[1]);
            Assert.That(Knows(loop, Seojin, FamilyBusinessContent.LedgerKey), Is.False);
            Ask(loop, OfSeojin[2]);
            Assert.That(Knows(loop, Seojin, FamilyBusinessContent.LedgerKey), Is.True);
            AdvanceTo(loop, GameTime.At(2, 12, 0));
            foreach (var other in loop.Definition.Npcs.Select(n => n.Actor).Where(a => a != Seojin))
                Assert.That(loop.World.Knowledge.GetKnowledgeOf(other).Any(k => k.Key == FamilyBusinessContent.LedgerKey || k.Key.Value.StartsWith("Dialogue.", StringComparison.Ordinal)), Is.False, other.ToString());
        }

        [Test]
        public void Dead_TheyAnswerNothing_AndTheNotesAreKept()
        {
            var loop = Foundation().ActiveLoop;
            Ask(loop, OfSeojin[1]);
            Ask(loop, OfSeojin[2]);
            Execute(loop, loop.Termination.DebugKill(Seojin));
            Refused(loop, FamilyBusinessContent.SeojinInquiry);
            Assert.That(Placement(loop, Notes), Is.EqualTo(ItemPlacement.KeptBy(Seojin)));
        }

        [Test]
        public void NextLoop_WhatWasReadIsRemembered_ButTheyHaveSeenNothing()
        {
            var session = Foundation();
            foreach (var id in new[] { OfSeojin[1], OfSeojin[2], OfSeojin[4] }) Ask(session.ActiveLoop, id);
            ReadAt(session.ActiveLoop, AtFreight, Freight);
            Drop(session.ActiveLoop, Ledger);
            Take(session.ActiveLoop, AtFreight, Freight);
            Move(session.ActiveLoop, AtDohyeon);
            Ask(session.ActiveLoop, OfDohyeon[1]);
            Execute(session.ActiveLoop, session.ActiveLoop.Termination.DebugKill(Player));
            Assert.That(session.AdvanceToNextLoop().Succeeded, Is.True);
            Attach(session);
            var loop = session.ActiveLoop;
            Assert.That(Placement(loop, Notes), Is.EqualTo(ItemPlacement.KeptBy(Seojin)));
            Choose(loop);
            AdvanceTo(loop, GameTime.At(1, 14, 0));
            Move(loop, AtDohyeon);
            Assert.That(Open(loop, Dohyeon), Is.EqualTo(OfDohyeon.Take(1)));
            Move(loop, AtSeojin);
            Assert.That(Open(loop, Seojin), Is.EqualTo(OfSeojin.Take(2)));
            Ask(loop, OfSeojin[1]);
            Refused(loop, FamilyBusinessContent.SeojinInquiry);
        }

        // --- Saving ----------------------------------------------------------------------------------------------------

        [Test]
        public void SavedBetweenTwoQuestions_ItGoesOnTheSameWay_AndAChangedSaveIsRefused()
        {
            var session = Foundation();
            Ask(session.ActiveLoop, OfSeojin[2]);
            Ask(session.ActiveLoop, OfSeojin[1]);
            var restored = Restore(Capture(session));
            Assert.That(Placement(restored.ActiveLoop, Notes), Is.EqualTo(ItemPlacement.KeptBy(Seojin)));
            Ask(restored.ActiveLoop, OfSeojin[4]);
            Ask(session.ActiveLoop, OfSeojin[4]);
            byte[] World(SessionRuntime s) => SaveJson.ToBytes(WorldSnapshot.Capture(s.ActiveLoop.World, _codecs));
            Assert.That(World(restored), Is.EqualTo(World(session)));

            foreach (var missing in new[] { OfSeojin[1], OfSeojin[2], OfSeojin[4] })
            {
                var data = SaveJson.FromBytes<SessionSnapshotData>(Capture(session));
                var world = data.ActiveLoop.World;
                world.Investigation.Dialogues = world.Investigation.Dialogues.Where(d => d.Topic != missing).ToArray();
                Assert.That(Failure(() => SessionSnapshots.Restore(data, MainScenarioContent.CreateSessionDefinition(), _codecs)), Is.Not.Null, "the notes lie there without " + missing);
            }
        }
    }
}
