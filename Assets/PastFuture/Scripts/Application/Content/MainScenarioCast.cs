using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;

namespace PastFuture.Application.Content
{
    /// <summary>One person of GDD 4 (NPC_001~016) and its reserved ContentFixed EntityId (ADR-599). Immutable.</summary>
    public sealed class MainScenarioPerson
    {
        internal MainScenarioPerson(string contentId, long entity, string name, bool isPresentActor)
        {
            ContentId = contentId;
            Entity = new EntityId(entity);
            Name = name;
            IsPresentActor = isPresentActor;
        }

        /// <summary>GDD content id, e.g. "NPC_002".</summary>
        public string ContentId { get; }

        /// <summary>Reserved fixed id: NPC_0nn → nn (2026-12-08 user decision, ADR-599).</summary>
        public EntityId Entity { get; }

        /// <summary>Name as listed in GDD 4 (Korean).</summary>
        public string Name { get; }

        /// <summary>
        /// False for NPC_004 (the real 서이현): a person who died in the past, never created as a living actor
        /// (Handover 16-6). Its id stays reserved so that records can name it.
        /// </summary>
        public bool IsPresentActor { get; }

        public override string ToString() => $"{ContentId} {Name} ({Entity})";
    }

    /// <summary>
    /// The fixed EntityIds of the main scenario's people (ADR-599). Only the id reservation and names of GDD 4: no
    /// routines, positions, knowledge or relationships are defined here. NPC_008, 012, 013 and 014 are actors of the main
    /// loop (<see cref="WestCityContent"/>, ADR-643), and so are 010, 015 and 016 (<see cref="OldTownCoastContent"/>, ADR-644) and 003 and 006 (<see cref="MedicalEstateContent"/>, ADR-645) and 005 and 011 (<see cref="OuterCityContent"/>, ADR-646) and 007 (<see cref="FormalMeetingsContent"/>, ADR-647) and 002 (<see cref="FormalContactsContent"/>, ADR-648) and 009 (<see cref="FormalAccidentContent"/>, ADR-649). The protagonist is NPC_001 = <see cref="MainScenarioContent.Protagonist"/>.
    /// </summary>
    public static class MainScenarioCast
    {
        public static MainScenarioPerson Protagonist => Find("NPC_001");
        public static MainScenarioPerson YoonHaewon => Find("NPC_002");
        public static MainScenarioPerson BaekJeongheon => Find("NPC_003");
        public static MainScenarioPerson SeoIhyeonDeceased => Find("NPC_004");
        public static MainScenarioPerson BaekTaesan => Find("NPC_005");
        public static MainScenarioPerson BaekSeojin => Find("NPC_006");
        public static MainScenarioPerson HanJaewook => Find("NPC_007");
        public static MainScenarioPerson KangTaeseok => Find("NPC_008");
        public static MainScenarioPerson ParkJinsu => Find("NPC_009");
        public static MainScenarioPerson JeongMisuk => Find("NPC_010");
        public static MainScenarioPerson BaekDohyeon => Find("NPC_011");
        public static MainScenarioPerson LeeJunho => Find("NPC_012");
        public static MainScenarioPerson KimSuyeon => Find("NPC_013");
        public static MainScenarioPerson OhMinjae => Find("NPC_014");
        public static MainScenarioPerson ChoiEunju => Find("NPC_015");
        public static MainScenarioPerson JangHyeonwoo => Find("NPC_016");

        /// <summary>GDD 4 NPC_001~016 in id order; a new array on each call.</summary>
        public static MainScenarioPerson[] All() => new[]
        {
            new MainScenarioPerson("NPC_001", 1, "주인공", true),
            new MainScenarioPerson("NPC_002", 2, "윤해원 / 현재 서이현", true),
            new MainScenarioPerson("NPC_003", 3, "백정헌", true),
            new MainScenarioPerson("NPC_004", 4, "서이현 (실제 인물)", false),
            new MainScenarioPerson("NPC_005", 5, "백태산", true),
            new MainScenarioPerson("NPC_006", 6, "백서진", true),
            new MainScenarioPerson("NPC_007", 7, "한재욱", true),
            new MainScenarioPerson("NPC_008", 8, "강태석", true),
            new MainScenarioPerson("NPC_009", 9, "박진수", true),
            new MainScenarioPerson("NPC_010", 10, "정미숙", true),
            new MainScenarioPerson("NPC_011", 11, "백도현", true),
            new MainScenarioPerson("NPC_012", 12, "이준호", true),
            new MainScenarioPerson("NPC_013", 13, "김수연", true),
            new MainScenarioPerson("NPC_014", 14, "오민재", true),
            new MainScenarioPerson("NPC_015", 15, "최은주", true),
            new MainScenarioPerson("NPC_016", 16, "장현우", true),
        };

        public static MainScenarioPerson Find(string contentId)
        {
            foreach (var person in All())
                if (person.ContentId == contentId) return person;
            throw new KeyNotFoundException($"No person {contentId} in GDD 4.");
        }

        public static bool TryFind(EntityId entity, out MainScenarioPerson person)
        {
            foreach (var candidate in All())
                if (candidate.Entity == entity) { person = candidate; return true; }
            person = null;
            return false;
        }

        internal static IReadOnlyList<MainScenarioPerson> Resolve(params string[] contentIds)
        {
            var people = new List<MainScenarioPerson>();
            foreach (var id in contentIds ?? Array.Empty<string>()) people.Add(Find(id));
            return people.AsReadOnly();
        }
    }
}
