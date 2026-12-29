using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Investigation;
using PastFuture.Domain.Items;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Spatial;

namespace PastFuture.Application.Content
{
    /// <summary>
    /// M7 step 5-2-3 (ADR-654, 2026-12-29 user approval): the old ledger in the mansion's living room (E_018), the freight record
    /// of the shipping company (E_019), the wildlife foundation's report (E_020), E_022 which 백서진 keeps until the ledger was
    /// shown, and what 백서진 and 백도현 answer. The user confirmed every text; the four animals, the empty crates, the weight and
    /// "there is no ledger" are new details.
    /// <para>
    /// 백서진 does not know of the child's death or the exchanged identities (GDD 4.4). 백도현 admits nothing, and nothing here says
    /// who led the trade or that he knows of a plan. Nobody reacts to a visitor in the mansion: there are no rules for that yet.
    /// Positions, masses and the times of writing are provisional. None of the documents can be submitted.
    /// </para>
    /// </summary>
    public static class FamilyBusinessContent
    {
        public const string SeojinWork = "Seojin.Work", SeojinReport = "Seojin.Report", SeojinLedger = "Seojin.Ledger", SeojinChildren = "Seojin.Children", SeojinInquiry = "Seojin.Inquiry",
            DohyeonWork = "Dohyeon.Work", DohyeonFreight = "Dohyeon.Freight", DohyeonWeight = "Dohyeon.Weight";

        /// <summary>What the protagonist calls them: nobody has told it their names.</summary>
        public const string SeojinLabel = "보호재단 이사", DohyeonLabel = "해운회사 대표";

        public static readonly EntityId Ledger = new EntityId(125), FreightRecord = new EntityId(126), FoundationReport = new EntityId(127), InquiryNotes = new EntityId(128);
        public static readonly KnowledgeKey LedgerKey = new KnowledgeKey("Evidence.E_018"), FreightRecordKey = new KnowledgeKey("Evidence.E_019"),
            FoundationReportKey = new KnowledgeKey("Evidence.E_020"), InquiryNotesKey = new KnowledgeKey("Evidence.E_022");

        public const string LedgerText =
            "가문 사업 장부\n"
            + "산림 사업: 짐승을 판 돈. 허가 번호 칸은 비어 있음\n"
            + "운반: 백림해운\n"
            + "보낸 돈: 아동보호시설, 산림 사업 관리비\n"
            + "확인: (도장이 번져 알아볼 수 없음)";

        public const string FreightRecordText =
            "화물 운송 기록\n"
            + "보낸 곳: 백림 야생동물 보호재단\n"
            + "품목: 빈 운반 상자 4개\n"
            + "잰 무게: 312 kg\n"
            + "받는 곳: (지워져 있음)";

        public const string FoundationReportText =
            "재단 내부 보고서\n"
            + "구조한 동물 41 · 돌려보낸 동물 29 · 보호 중 8\n"
            + "나머지 4: 나간 서류 없음\n"
            + "운반은 백림해운이 맡음. 비용은 저택의 가문 장부에서 처리";

        public const string InquiryNotesText =
            "내부 조사 자료\n"
            + "서류 없이 나간 동물이 네 마리. 같은 날 백림해운에 빈 상자 네 개를 맡김\n"
            + "비용을 낸 계정은 가문 장부를 봐야 알 수 있음\n"
            + "재단에서 이 일을 아는 사람은 일부. 나머지 직원은 모름\n"
            + "가문에 물었으나 장부는 없다는 답을 들음";

        /// <summary>The living room's writing desk, clear of the three places the family stands at; the company's table; and the foundation's desk. All tops are at 0.75 m.</summary>
        public static readonly WorldPosition LedgerPosition = new WorldPosition(-511.6f, 0.765f, 12.3f), FreightRecordPosition = new WorldPosition(36.2f, 0.765f, -131),
            FoundationReportPosition = new WorldPosition(-487.2f, 0.765f, -39.4f), InquiryNotesPosition = new WorldPosition(-487.2f, 0.765f, -40.6f);

        private static readonly WorldPosition FolderSize = new WorldPosition(0.24f, 0.03f, 0.32f);
        private const long Day = 24L * 60 * 60 * 1000, Year = 365 * Day;

        public static DocumentDefinition[] CreateDocuments() => new[]
        {
            Document("E_018", "과거 사업 장부", Ledger, 800, EntityId.None, LedgerKey, LedgerText, -16 * Year),
            Document("E_019", "화물 운송 기록", FreightRecord, 200, EntityId.None, FreightRecordKey, FreightRecordText, -40 * Day),
            Document("E_020", "재단 내부 보고서", FoundationReport, 300, EntityId.None, FoundationReportKey, FoundationReportText, -30 * Day),
            Document("E_022", "내부 조사 자료", InquiryNotes, 300, MedicalEstateContent.BaekSeojin, InquiryNotesKey, InquiryNotesText, -10 * Day),
        };

        /// <summary>They lie still from the start, like the other formal records (ADR-650).</summary>
        public static ItemSpatialDefinition[] CreateSpatialItems() => new[]
        {
            Lying(Ledger, LedgerPosition), Lying(FreightRecord, FreightRecordPosition), Lying(FoundationReport, FoundationReportPosition), Lying(InquiryNotes, InquiryNotesPosition),
        };

        public static IReadOnlyDictionary<EntityId, string> CreateLabels() =>
            new Dictionary<EntityId, string> { [MedicalEstateContent.BaekSeojin] = SeojinLabel, [OuterCityContent.BaekDohyeon] = DohyeonLabel };

        public static DialogueTopicDefinition[] CreateTopics()
        {
            EntityId seojin = MedicalEstateContent.BaekSeojin, dohyeon = OuterCityContent.BaekDohyeon;
            var foundation = Array.Find(MedicalEstateContent.CreateSites(MainCityContent.Medical, MainCityContent.BaekrimEstate), s => s.Id == MedicalEstateContent.WildlifeSite);
            return new[]
            {
                new DialogueTopicDefinition(SeojinWork, seojin, "재단이 하는 일을 묻는다",
                    Says(SeojinLabel, "다친 동물을 구조해서 돌려보내는 곳입니다. 재단은 정상 운영되고 있습니다."),
                    new[] { LedgerKey, FoundationReportKey, MountainCluesContent.HuntingPhotoKey }, told: "재단이 하는 일을 물었다."),
                new DialogueTopicDefinition(SeojinReport, seojin, "내부 보고서에 대해 묻는다",
                    Says(SeojinLabel, "숫자가 맞지 않는 건 저도 압니다. 확인하고 있다는 말씀만 드릴게요."), new[] { FoundationReportKey }, told: "내부 보고서에 대해 물었다."),
                new DialogueTopicDefinition(SeojinLedger, seojin, "장부를 보여 준다",
                    Says(SeojinLabel, "…이 장부가 정말 있었군요. 저한테는 없다고 했어요."), new[] { LedgerKey }, shows: "E_018"),
                new DialogueTopicDefinition(SeojinChildren, seojin, "산에 간 아이들에 대해 묻는다",
                    Says(SeojinLabel, "아이들을 산에 데려갔다고요? …저는 처음 듣는 이야기예요."),
                    new[] { MountainCluesContent.HuntingRecordKey, OldCaseCluesContent.StaffStatementKey }, told: "산에 간 아이들에 대해 물었다."),
                new DialogueTopicDefinition(SeojinInquiry, seojin, "확인하고 있는 것에 대해 묻는다",
                    Says(SeojinLabel, "혼자 모은 자료예요. 여기서 성실하게 일하는 사람들까지 다치게 하고 싶지는 않아요. 그것만 기억해 주세요."),
                    after: new[] { SeojinReport, SeojinLedger }, puts: InquiryNotes, within: foundation),
                new DialogueTopicDefinition(DohyeonWork, dohyeon, "회사가 하는 일을 묻는다",
                    Says(DohyeonLabel, "짐을 받아서 보내는 회사입니다. 사업은 모두 합법적입니다."),
                    new[] { LedgerKey, FreightRecordKey, FoundationReportKey }, told: "회사가 하는 일을 물었다."),
                new DialogueTopicDefinition(DohyeonFreight, dohyeon, "화물 기록을 보여 준다",
                    Says(DohyeonLabel, "빈 상자도 무게는 나갑니다. 직원이 잘못 적었겠지요."), new[] { FreightRecordKey }, shows: "E_019"),
                new DialogueTopicDefinition(DohyeonWeight, dohyeon, "맞지 않는 무게에 대해 다시 묻는다",
                    Says(DohyeonLabel, "나는 손해 보는 일은 하지 않습니다. 입을 여는 쪽이 이익이 되면 그때 다시 이야기합시다."), after: new[] { DohyeonFreight }),
            };
        }

        private static DocumentDefinition Document(string evidence, string name, EntityId item, int grams, EntityId author, KnowledgeKey key, string text, long writtenAt) =>
            new DocumentDefinition(evidence, name, item, new ItemMass(grams), author, key, text, writtenAt, canBeSubmitted: false);

        private static ItemSpatialDefinition Lying(EntityId item, WorldPosition position) =>
            new ItemSpatialDefinition(item, new ItemSpatialPose(position, WorldRotation.Identity, default, default, true), FolderSize);

        private static string Says(string who, string words) => who + ": \"" + words + "\"";
    }
}
