using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Content;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Time;

namespace PastFuture.Tests.EditMode.Events
{
    // ADR-599. The fixed ids of GDD 4 people and the unauthored GDD 10.4 rows EVT_002~010, checked against the source
    // table. Shared unchanged with headless. Handover ID 없음.
    public sealed class MainScenarioEventsTests
    {
        private static void Throws<T>(System.Action action, string message = null) where T : System.Exception
        {
            System.Exception thrown = null;
            try { action(); }
            catch (System.Exception exception) { thrown = exception; }
            Assert.That(thrown, Is.TypeOf<T>(), message);
        }

        [Test]
        public void Cast_ReservesNpc0nnAsEntityNn_WithoutClashingWithOtherFixedIds()
        {
            var cast = MainScenarioCast.All();
            Assert.That(cast.Select(p => p.ContentId), Is.EqualTo(Enumerable.Range(1, 16).Select(n => $"NPC_{n:000}")));
            Assert.That(cast.Select(p => p.Entity.Value), Is.EqualTo(Enumerable.Range(1, 16).Select(n => (long)n)));
            Assert.That(MainScenarioCast.Protagonist.Entity, Is.EqualTo(MainScenarioContent.Protagonist));
            var abilityItems = new HashSet<EntityId>(MainScenarioContent.CreateAbilities().Select(a => a.SelectionItem));
            foreach (var person in cast)
            {
                Assert.That(EntityIdRanges.Classify(person.Entity), Is.EqualTo(EntityIdRange.ContentFixed), person.ToString());
                Assert.That(abilityItems.Contains(person.Entity), Is.False, person.ToString());
            }

            Assert.That(cast.Where(p => !p.IsPresentActor).Select(p => p.ContentId), Is.EqualTo(new[] { "NPC_004" }),
                "The real 서이현 died in the past and is never a living actor (Handover 16-6).");
            Assert.That(MainScenarioCast.Find("NPC_009").Name, Is.EqualTo("박진수"));
            Assert.That(MainScenarioCast.TryFind(new EntityId(7), out var han) && han.ContentId == "NPC_007", Is.True);
            Assert.That(MainScenarioCast.TryFind(new EntityId(17), out _), Is.False);
            Throws<KeyNotFoundException>(() => MainScenarioCast.Find("NPC_017"));
        }

        [Test]
        public void FormalEvents_AreTheRowsOfGdd104_AtTheirBaseTimes()
        {
            var expected = new (string Id, int Day, int Hour, string Name)[]
            {
                ("EVT_002", 1, 9, "의료재단 임원회의"),
                ("EVT_003", 1, 11, "강태석 제보 접수"),
                ("EVT_004", 1, 14, "한재욱 외부 인물 접촉"),
                ("EVT_005", 1, 17, "백정헌과 백서진 갈등"),
                ("EVT_006", 1, 21, "한재욱 연락 두절"),
                ("EVT_007", 2, 8, "백림 가문 가족회의"),
                ("EVT_008", 2, 12, "해원의 행방 관련 소식"),
                ("EVT_009", 2, 16, "내부 자료 일부 소실"),
                ("EVT_010", 2, 19, "주인공의 예정 교통사고"),
            };
            var rows = MainScenarioEvents.All();
            Assert.That(rows.Select(r => (r.Id, r.BaseTime, r.Name)),
                Is.EqualTo(expected.Select(e => (e.Id, GameTime.At(e.Day, e.Hour, 0), e.Name))));
            foreach (var row in rows)
            {
                Assert.That(row.BaseTime, Is.GreaterThan(LoopDefinition.StartTime), row.ToString());
                Assert.That(row.BaseTime, Is.LessThanOrEqualTo(LoopDefinition.ScheduledAccidentTime), row.ToString());
                Assert.That(row.ChangeNote, Is.Not.Empty, row.ToString());
            }

            Assert.That(MainScenarioEvents.Find("EVT_010").BaseTime, Is.EqualTo(LoopDefinition.ScheduledAccidentTime));
            Throws<KeyNotFoundException>(() => MainScenarioEvents.Find("EVT_001"), "EVT_001 is the loop lifecycle (ADR-581).");
        }

        [Test]
        public void FormalEvents_NameOnlyTheSourcedPeople_AndOnlyEightAreAuthored()
        {
            var expected = new Dictionary<string, (string[] People, bool Open)>
            {
                ["EVT_002"] = (new[] { "NPC_003" }, true),
                ["EVT_003"] = (new[] { "NPC_007", "NPC_008" }, false),
                ["EVT_004"] = (new[] { "NPC_007" }, true),
                ["EVT_005"] = (new[] { "NPC_003", "NPC_006" }, false),
                ["EVT_006"] = (new[] { "NPC_007" }, false),
                ["EVT_007"] = (new[] { "NPC_003" }, true),
                ["EVT_008"] = (new[] { "NPC_002" }, true),
                ["EVT_009"] = (new string[0], false),
                ["EVT_010"] = (new[] { "NPC_001", "NPC_009" }, false),
            };
            foreach (var row in MainScenarioEvents.All())
            {
                Assert.That(row.Participants.Select(p => p.ContentId), Is.EqualTo(expected[row.Id].People), row.Id);
                Assert.That(row.ParticipantsOpen, Is.EqualTo(expected[row.Id].Open), row.Id);
                Assert.That(row.Authoring, Is.EqualTo(new[] { "EVT_003", "EVT_004", "EVT_005", "EVT_006", "EVT_007", "EVT_008", "EVT_009", "EVT_010" }.Contains(row.Id) ? FormalEventAuthoring.Authored : FormalEventAuthoring.Unauthored), row.Id);
                Assert.That(row.Participants.All(p => p.IsPresentActor), Is.True, row.Id);
            }
        }

        [Test]
        public void MainScenario_SchedulesOnlyAuthoredEvents_AndOnlyTheActorsBuiltSoFar()
        {
            var loop = MainScenarioContent.CreateSessionDefinition().Loop;
            // ADR-647: EVT_005 and EVT_007. ADR-648: EVT_006, EVT_008 and four calls. ADR-649: the car's departure and EVT_010, and no test accident any more. ADR-650: EVT_009. Unauthored formal events are never scheduled.
            Assert.That(loop.InitialEvents.Select(e => e.EventType), Is.EqualTo(new[] { "EVT_005", "EVT_007", "Main.Call.1", "Main.Call.2", "EVT_006", "Main.Call.3", "Main.Call.4", "EVT_008", "EVT_009", "Main.Car.Departure", "EVT_010" }));
            // ADR-605: the test actors have TestFixture ids. ADR-643: the first formal people are 8, 12, 13 and 14, then (ADR-644) 10, 15 and 16, then (ADR-645) 3 and 6, then (ADR-646) 5 and 11, then (ADR-647) 7 and a reporter, then (ADR-648) 2, then (ADR-649) 9.
            Assert.That(loop.InitialActors, Is.EqualTo(new[] { TestMysteryContent.Resident, TestShopContent.Keeper, TestShopContent.Passerby, TestMysteryContent.Investigator, HarborShedContent.Keeper, HarborPoliceContent.Officer, WestCityContent.KangTaeseok, WestCityContent.LeeJunho, WestCityContent.KimSuyeon, WestCityContent.OhMinjae, OldTownCoastContent.JeongMisuk, OldTownCoastContent.ChoiEunju, OldTownCoastContent.JangHyeonwoo, MedicalEstateContent.BaekJeongheon, MedicalEstateContent.BaekSeojin, OuterCityContent.BaekTaesan, OuterCityContent.BaekDohyeon, FormalMeetingsContent.HanJaewook, FormalMeetingsContent.Reporter, FormalContactsContent.YoonHaewon, FormalAccidentContent.ParkJinsu }), "The other NPC ids are reserved, not yet actors of the loop.");
            Assert.That(loop.Npcs.Select(n => n.Actor), Is.EquivalentTo(new[] { TestMysteryContent.Resident, TestShopContent.Keeper, TestShopContent.Passerby, TestMysteryContent.Investigator, HarborShedContent.Keeper, HarborPoliceContent.Officer, WestCityContent.KangTaeseok, WestCityContent.LeeJunho, WestCityContent.KimSuyeon, WestCityContent.OhMinjae, OldTownCoastContent.JeongMisuk, OldTownCoastContent.ChoiEunju, OldTownCoastContent.JangHyeonwoo, MedicalEstateContent.BaekJeongheon, MedicalEstateContent.BaekSeojin, OuterCityContent.BaekTaesan, OuterCityContent.BaekDohyeon, FormalMeetingsContent.HanJaewook, FormalMeetingsContent.Reporter, FormalContactsContent.YoonHaewon, FormalAccidentContent.ParkJinsu }));
            Assert.That(loop.InitialActors.Take(6).All(a => a.Value >= 900000), Is.True);
        }
    }
}
