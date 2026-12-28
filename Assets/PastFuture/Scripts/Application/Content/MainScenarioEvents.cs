using System;
using System.Collections.Generic;
using PastFuture.Domain.Time;

namespace PastFuture.Application.Content
{
    /// <summary>How much of a formal event's definition is authored (ADR-599).</summary>
    public enum FormalEventAuthoring
    {
        /// <summary>
        /// Only the GDD 10.4 row exists: id, base time, name and the people named for it. Location, conditions and effects
        /// are not authored, so the event is not scheduled in any world (recording it would write an event that did not
        /// happen).
        /// </summary>
        Unauthored = 1,

        /// <summary>Place, people and effect are authored (ADR-647) and the event is part of the main loop.</summary>
        Authored = 2,
    }

    /// <summary>One row of GDD 10.4 (EVT_002~010) with only what the source says (ADR-599). Immutable.</summary>
    public sealed class FormalEventDefinition
    {
        internal FormalEventDefinition(string id, GameTime baseTime, string name, string changeNote,
            IReadOnlyList<MainScenarioPerson> participants, bool participantsOpen, FormalEventAuthoring authoring)
        {
            Id = id;
            BaseTime = baseTime;
            Name = name;
            ChangeNote = changeNote;
            Participants = participants;
            ParticipantsOpen = participantsOpen;
            Authoring = authoring;
        }

        /// <summary>GDD id, e.g. "EVT_002".</summary>
        public string Id { get; }

        /// <summary>The base time of the default future. A reference: the same time does not by itself make it happen.</summary>
        public GameTime BaseTime { get; }

        public string Name { get; }

        /// <summary>The GDD 10.4 "변화 조건 및 영향 예시" text, as a note for authors. Not a condition.</summary>
        public string ChangeNote { get; }

        /// <summary>People named for the event in GDD 10.4 or the schedules of GDD 9. Not a complete list when <see cref="ParticipantsOpen"/>.</summary>
        public IReadOnlyList<MainScenarioPerson> Participants { get; }

        /// <summary>The source leaves further participants undecided (e.g. EVT_004's contact, GDD 17.1).</summary>
        public bool ParticipantsOpen { get; }

        public FormalEventAuthoring Authoring { get; }

        public override string ToString() => $"{Id} {Name} @{BaseTime} {Authoring}";
    }

    /// <summary>
    /// The formal main events EVT_002~010 of GDD 10.4 as data only (ADR-599). EVT_001 is the loop lifecycle (ADR-581).
    /// The rows keep only what the source says. EVT_003, 004, 005 and 007 are authored in <see cref="FormalMeetingsContent"/>
    /// (ADR-647), EVT_006 and 008 in <see cref="FormalContactsContent"/> (ADR-648), EVT_010 in <see cref="FormalAccidentContent"/>
    /// (ADR-649), EVT_009 in <see cref="FormalRecordsContent"/> (ADR-650); EVT_002 is in no loop definition or world, and what is undecided about it (GDD 17.1) is not invented
    /// here.
    /// </summary>
    public static class MainScenarioEvents
    {
        /// <summary>EVT_002~010 in id order; a new array on each call.</summary>
        public static FormalEventDefinition[] All() => new[]
        {
            Row("EVT_002", 1, 9, "의료재단 임원회의", "참석자 상태와 이동 일정에 따라 변경", true, "NPC_003"),
            Row("EVT_003", 1, 11, "강태석 제보 접수", "한재욱의 행동 및 확보 자료, 경찰 상태에 따라 수사 변화", false, "NPC_007", "NPC_008"),
            Row("EVT_004", 1, 14, "한재욱 외부 인물 접촉", "보호 여부·일정·이동 상태 등에 따라 변경", true, "NPC_007"),
            Row("EVT_005", 1, 17, "백정헌과 백서진 갈등", "두 사람의 지식·관계·참석 여부에 따라 변화", false, "NPC_003", "NPC_006"),
            Row("EVT_006", 1, 21, "한재욱 연락 두절", "보호·협력에 성공하면 취소/변경 가능; 사망 확정 아님", false, "NPC_007"),
            Row("EVT_007", 2, 8, "백림 가문 가족회의", "가문 내부 갈등, 관계자 상태에 따라 변경", true, "NPC_003"),
            Row("EVT_008", 2, 12, "해원의 행방 관련 소식", "해원 및 연락 가능한 NPC 상태에 따라 변경", true, "NPC_002"),
            Row("EVT_009", 2, 16, "내부 자료 일부 소실", "자료가 다른 곳에 보존되어 있으면 변경/취소 가능", false),
            Row("EVT_010", 2, 19, "주인공의 예정 교통사고", "주인공·박진수·교통·수사 및 사건 상태에 따라 변경/취소", false, "NPC_001", "NPC_009"),
        };

        public static FormalEventDefinition Find(string id)
        {
            foreach (var row in All())
                if (row.Id == id) return row;
            throw new KeyNotFoundException($"No formal event {id} in GDD 10.4.");
        }

        private static FormalEventDefinition Row(string id, int day, int hour, string name, string note, bool open, params string[] people) =>
            new FormalEventDefinition(id, GameTime.At(day, hour, 0), name, note, MainScenarioCast.Resolve(people), open,
                Array.IndexOf(AuthoredIds, id) >= 0 ? FormalEventAuthoring.Authored : FormalEventAuthoring.Unauthored);

        private static readonly string[] AuthoredIds = { FormalMeetingsContent.ReportId, FormalMeetingsContent.ContactId, FormalMeetingsContent.QuarrelId, FormalMeetingsContent.FamilyMeetingId, FormalContactsContent.OutOfContactId, FormalContactsContent.NewsId, FormalRecordsContent.LossId, Endings.PredestinedDeathService.EventType };
    }
}
