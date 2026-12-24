using System;
using System.Collections.Generic;

namespace PastFuture.Application.Content
{
    /// <summary>The four parts of GDD 8.2.</summary>
    internal enum FormalEvidenceGroup
    {
        /// <summary>A. The protagonist and the meeting at the sea.</summary>
        Encounter = 1,

        /// <summary>B. The shelter 15 years ago.</summary>
        Shelter = 2,

        /// <summary>C. The family's illegal business.</summary>
        FamilyBusiness = 3,

        /// <summary>D. The present murder plan.</summary>
        MurderPlan = 4,
    }

    /// <summary>
    /// One row of GDD 8.2 (E_001~035) with only what the source says (ADR-641). A definition is not a piece of evidence
    /// anyone has: no item, position, author, access condition or credibility is authored yet. Immutable.
    /// </summary>
    internal sealed class FormalEvidenceDefinition
    {
        internal FormalEvidenceDefinition(string id, FormalEvidenceGroup group, string name, string custody, string content,
            IReadOnlyList<MainScenarioPerson> holders)
        {
            Id = id;
            Group = group;
            Name = name;
            Custody = custody;
            Content = content;
            Holders = holders;
        }

        /// <summary>GDD id, e.g. "E_001".</summary>
        public string Id { get; }

        public FormalEvidenceGroup Group { get; }
        public string Name { get; }

        /// <summary>The GDD 8.2 "기본 위치/보유자" text.</summary>
        public string Custody { get; }

        /// <summary>The GDD 8.2 "내용" text, as a note for authors. Not the text a player reads.</summary>
        public string Content { get; }

        /// <summary>
        /// The people <see cref="Custody"/> itself names as holders, any one of them when there are several. Empty when it
        /// names a place, even someone's home.
        /// </summary>
        public IReadOnlyList<MainScenarioPerson> Holders { get; }

        public override string ToString() => $"{Id} {Name}";
    }

    /// <summary>One row of GDD 8.1 (M_001~007). Immutable.</summary>
    internal sealed class FormalMysteryDefinition
    {
        internal FormalMysteryDefinition(string id, string question, string authorTruth)
        {
            Id = id;
            Question = question;
            AuthorTruth = authorTruth;
        }

        public string Id { get; }
        public string Question { get; }

        /// <summary>The author's answer. Never shown, hinted or used to judge a hypothesis (GDD 8.6).</summary>
        public string AuthorTruth { get; }

        public override string ToString() => $"{Id} {Question}";
    }

    /// <summary>
    /// One claim to prove of GDD 8.9 with the evidence ids its row names. The source calls them examples: neither an AND
    /// condition nor a complete list, and its unnamed testimony and material stay in <see cref="Note"/>.
    /// </summary>
    internal sealed class FormalClaimDefinition
    {
        internal FormalClaimDefinition(string name, string note, params string[] evidence)
        {
            Name = name;
            Note = note;
            Evidence = Array.AsReadOnly(evidence);
        }

        /// <summary>The claim as GDD 8.9 names it; the source gives claims no id.</summary>
        public string Name { get; }

        /// <summary>The GDD 8.9 "대표 증거군" text.</summary>
        public string Note { get; }

        public IReadOnlyList<string> Evidence { get; }
        public override string ToString() => Name;
    }

    /// <summary>One row of GDD 12.2 (END_001~012). The condition is the source's direction, not an evaluated rule. Immutable.</summary>
    internal sealed class FormalEndingDefinition
    {
        internal FormalEndingDefinition(string id, string name, string conditionNote, string resultNote)
        {
            Id = id;
            Name = name;
            ConditionNote = conditionNote;
            ResultNote = resultNote;
        }

        public string Id { get; }
        public string Name { get; }
        public string ConditionNote { get; }
        public string ResultNote { get; }
        public override string ToString() => $"{Id} {Name}";
    }

    /// <summary>
    /// The formal evidence, mysteries, claims and main endings of the first scenario as data only (M7 step 1, ADR-641),
    /// next to <see cref="MainScenarioCast"/> and <see cref="MainScenarioEvents"/>. No loop definition, world or save uses
    /// them yet. Internal on purpose: they hold the scenario's answers, so Presentation cannot reach them.
    /// </summary>
    internal static class MainScenarioCase
    {
        /// <summary>GDD 8.1 M_001~007 in id order; a new array on each call.</summary>
        public static FormalMysteryDefinition[] Mysteries() => new[]
        {
            new FormalMysteryDefinition("M_001", "교통사고는 우연인가?", "계획된 살인"),
            new FormalMysteryDefinition("M_002", "바다에서 만난 사람은 누구인가?", "윤해원"),
            new FormalMysteryDefinition("M_003", "해원은 왜 사망 기록이 존재하는가?", "15년 전 신원 조작"),
            new FormalMysteryDefinition("M_004", "15년 전 실제 사망자는 누구인가?", "서이현"),
            new FormalMysteryDefinition("M_005", "백림 가문은 무엇을 숨기는가?", "불법 야생동물 거래·아동 노동착취 및 관련 은폐"),
            new FormalMysteryDefinition("M_006", "왜 주인공을 죽이려 하는가?", "내부 고발 자료를 받았다는 오해"),
            new FormalMysteryDefinition("M_007", "살해 지시자는 누구인가?", "백정헌"),
        };

        /// <summary>GDD 8.2 E_001~035 in id order; a new array on each call.</summary>
        public static FormalEvidenceDefinition[] AllEvidence() => new[]
        {
            Evidence("E_001", FormalEvidenceGroup.Encounter, "3년 전 사진", "주인공 휴대폰", "윤해원과 함께 찍은 해변 사진"),
            Evidence("E_002", FormalEvidenceGroup.Encounter, "과거 대화 기록", "주인공 휴대폰", "상대가 본명을 윤해원이라고 소개"),
            Evidence("E_003", FormalEvidenceGroup.Encounter, "최근 메시지", "주인공 휴대폰", "7일 전 사진을 찾는다는 연락"),
            Evidence("E_004", FormalEvidenceGroup.Encounter, "오래된 여행 기록", "주인공 방", "만난 날짜와 장소"),
            Evidence("E_005", FormalEvidenceGroup.Encounter, "미완성 편지", "윤해원의 집", "주인공에게 도움을 요청하려던 내용"),
            Evidence("E_006", FormalEvidenceGroup.Encounter, "개인 일기", "윤해원의 집", "자신의 신원에 대한 의문"),
            Evidence("E_007", FormalEvidenceGroup.Encounter, "서점 직원 명부", "구시가지 서점", "현재 서이현이라는 이름으로 근무"),
            Evidence("E_008", FormalEvidenceGroup.Shelter, "시설 단체사진", "폐쇄된 보호시설", "어린 시절 윤해원과 서이현"),
            Evidence("E_009", FormalEvidenceGroup.Shelter, "최초 입소자 명단", "정미숙", "두 아이의 실제 신원", "NPC_010"),
            Evidence("E_010", FormalEvidenceGroup.Shelter, "수정된 입소자 명단", "의료재단 기록보관소", "최초 명단과 다른 내용"),
            Evidence("E_011", FormalEvidenceGroup.Shelter, "과거 사망 기록", "병원", "윤해원이 사망했다는 공식 기록"),
            Evidence("E_012", FormalEvidenceGroup.Shelter, "시설 폐쇄 관련 기사", "지역신문사", "시설 운영 문제"),
            Evidence("E_013", FormalEvidenceGroup.Shelter, "어린 시절 편지", "정미숙의 집", "두 아이의 관계"),
            Evidence("E_014", FormalEvidenceGroup.Shelter, "당시 의료 기록", "한재욱", "서이현의 실제 사망을 뒷받침하는 자료", "NPC_007"),
            Evidence("E_015", FormalEvidenceGroup.Shelter, "사냥 활동 기록", "백태산 산장", "당시 아이들이 산악 지역에 있었다는 정황"),
            Evidence("E_016", FormalEvidenceGroup.Shelter, "최초 수사 보고서", "강태석", "당시 수사의 미해결 의문", "NPC_008"),
            Evidence("E_017", FormalEvidenceGroup.Shelter, "개인 유품", "보호시설", "실제 사망한 서이현의 존재"),
            Evidence("E_018", FormalEvidenceGroup.FamilyBusiness, "과거 사업 장부", "가문 저택", "불법 사업 관련 거래"),
            Evidence("E_019", FormalEvidenceGroup.FamilyBusiness, "화물 운송 기록", "백림해운", "불법 거래 정황"),
            Evidence("E_020", FormalEvidenceGroup.FamilyBusiness, "재단 내부 보고서", "야생동물 보호재단", "정상 사업과 불법 사업의 관계"),
            Evidence("E_021", FormalEvidenceGroup.FamilyBusiness, "과거 활동 사진", "백태산 산장", "가문의 불법 사냥 활동"),
            Evidence("E_022", FormalEvidenceGroup.FamilyBusiness, "내부 조사 자료", "백서진", "후계자의 독자 조사", "NPC_006"),
            Evidence("E_023", FormalEvidenceGroup.FamilyBusiness, "시설 운영비 내역", "의료재단", "시설과 가문 사업의 연계"),
            Evidence("E_024", FormalEvidenceGroup.FamilyBusiness, "내부 고발 자료", "한재욱", "과거 사건과 기록 조작 종합 자료", "NPC_007"),
            Evidence("E_025", FormalEvidenceGroup.FamilyBusiness, "과거 직원 진술서", "정미숙", "아동들이 사업에 동원된 사실", "NPC_010"),
            Evidence("E_026", FormalEvidenceGroup.MurderPlan, "운전자 인적 정보", "경찰서", "박진수의 신원 및 과거 직장"),
            Evidence("E_027", FormalEvidenceGroup.MurderPlan, "차량 관련 기록", "경찰서", "예정 사고 차량과 박진수의 관계"),
            Evidence("E_028", FormalEvidenceGroup.MurderPlan, "금전 거래 내역", "수사 자료/관계자", "박진수와 가문의 금전 관계"),
            Evidence("E_029", FormalEvidenceGroup.MurderPlan, "관계자 연락 기록", "박진수", "가문 관계자와의 접촉 정황", "NPC_009"),
            Evidence("E_030", FormalEvidenceGroup.MurderPlan, "내부 고발 준비 문서", "한재욱", "주인공을 외부 증인으로 지목한 사실", "NPC_007"),
            Evidence("E_031", FormalEvidenceGroup.MurderPlan, "백정헌의 관련 기록", "의료재단", "주인공을 고발 관련자로 판단한 정황"),
            Evidence("E_032", FormalEvidenceGroup.MurderPlan, "박진수의 진술", "박진수", "살해 계획에 대한 직접 증언", "NPC_009"),
            Evidence("E_033", FormalEvidenceGroup.MurderPlan, "가문 관계자의 증언", "백도현 또는 백서진", "백정헌의 지시를 뒷받침하는 증언 (획득한 정보에 따라 가능)", "NPC_011", "NPC_006"),
            Evidence("E_034", FormalEvidenceGroup.MurderPlan, "내부 고발 자료 전달 기록", "윤해원 또는 한재욱", "주인공이 실제 자료를 받지 않았다는 정황", "NPC_002", "NPC_007"),
            Evidence("E_035", FormalEvidenceGroup.MurderPlan, "백정헌의 진술", "백정헌", "최종 동기와 책임", "NPC_003"),
        };

        /// <summary>GDD 8.9 in source order; a new array on each call.</summary>
        public static FormalClaimDefinition[] Claims() => new[]
        {
            new FormalClaimDefinition("신원 조작", "E_009/E_010 입소 기록, E_011/E_014 의료·사망 기록, 생존자 확인/증언",
                "E_009", "E_010", "E_011", "E_014"),
            new FormalClaimDefinition("과거 범죄", "E_015/E_018~E_025 시설·사업 자료, 독립적인 관계자 증언",
                "E_015", "E_018", "E_019", "E_020", "E_021", "E_022", "E_023", "E_024", "E_025"),
            new FormalClaimDefinition("현재 살해 계획", "E_028/E_029 금전·연락 자료, E_032~E_033 관련자 증언, 지시를 입증하는 객관 자료",
                "E_028", "E_029", "E_032", "E_033"),
            new FormalClaimDefinition("최종 배후 및 동기", "E_030/E_031/E_034/E_035 고발 관계·오해·책임을 뒷받침하는 자료",
                "E_030", "E_031", "E_034", "E_035"),
        };

        /// <summary>GDD 12.2 END_001~012 in id order; a new array on each call.</summary>
        public static FormalEndingDefinition[] Endings() => new[]
        {
            new FormalEndingDefinition("END_001", "예정된 죽음 (Predestined Death)", "기본 예정 사고가 발생하고 주인공 사망", "최초 미래와 동일한 결말 방향. 해원 행방 불명·사건 은폐는 기본 미래의 결과이며 개입했다면 실제 상태를 기록. 암전, 알람, 회차 재시작"),
            new FormalEndingDefinition("END_002", "나만의 내일 (My Own Tomorrow)", "예정된 죽음을 피했으나 사건 미해결, 조사하지 않는 삶", "주인공 생존, 해원 독자 행동, 이후 재조사 가능. 강제 종료 없음"),
            new FormalEndingDefinition("END_003", "떠나는 사람 (Departure)", "해림시를 영구히 떠나는 선택", "기차 창 너머 멀어지는 바다. 단순한 일시적 외출은 해당하지 않음"),
            new FormalEndingDefinition("END_004", "마지막 희생 (Last Sacrifice)", "주인공의 개입으로 해원이 생존했고 주인공은 사망", "다른 사람의 미래를 바꿈. 백정헌의 실제 수사 상태는 별도 기록"),
            new FormalEndingDefinition("END_005", "너무 늦은 진실 (Too Late)", "전체 사건 입증, 주인공 생존, 해원 사망", "진실을 알지만 해원에게 전하지 못함"),
            new FormalEndingDefinition("END_006", "잘못된 정의 (False Justice)", "잘못된 추리·부실한 근거로 무고한 사람에게 실제 피해가 발생", "진실은 남아 있음. 노트의 틀린 가설만으로 발생하지 않음"),
            new FormalEndingDefinition("END_007", "새로운 공범 (Accomplice)", "범죄를 알고도 자신의 이익을 위해 은폐에 가담", "가문과 협력, 해원 신뢰 붕괴 가능, 이후 결과 경험"),
            new FormalEndingDefinition("END_008", "복수의 끝 (Revenge)", "주인공이 백정헌을 직접 살해", "주인공 수사 대상, 가문과 과거 사건은 자동 해결되지 않음"),
            new FormalEndingDefinition("END_009", "무너진 가문 (The Fallen House)", "가문의 조직적 범죄 입증 및 관련 사업의 유지 불가능", "가문의 영향력 상실. 무고한 직원·환자·노동자도 영향을 받음"),
            new FormalEndingDefinition("END_010", "새로운 가문 (A New Beginning)", "백정헌의 책임 규명, 백서진의 개혁 성공 및 정상 사업 분리", "범죄 관련 책임과 사업 개혁, 도시 피해 최소화"),
            new FormalEndingDefinition("END_011", "되찾은 이름 (Reclaimed Name)", "주인공 생존, 해원 안전 확보, 신원 조작·과거 범죄·현재 살해 계획과 백정헌 책임 입증", "대표 완전 해결 엔딩. 해원의 신원 회복 절차 시작, 이현이 실제 이름으로 기억될 수 있음"),
            new FormalEndingDefinition("END_012", "다시 만난 바다 (The Sea Remembers)", "END_011 이후 해원과 해변에서 후일담 발생", "관계와 양측 의사에 따라 연인·친구·평범한 인연·각자의 길"),
        };

        private static FormalEvidenceDefinition Evidence(string id, FormalEvidenceGroup group, string name, string custody, string content,
            params string[] holders) =>
            new FormalEvidenceDefinition(id, group, name, custody, content, MainScenarioCast.Resolve(holders));
    }
}
