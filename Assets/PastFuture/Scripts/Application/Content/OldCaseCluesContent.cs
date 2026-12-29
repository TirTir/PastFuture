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
    /// M7 step 5-2-2 (ADR-653, 2026-12-29 user approval): the hospital's record room with E_011, 정미숙's home with E_013, E_025
    /// which she keeps, E_016 which 강태석 keeps until he has seen the hunting record, and what the two answer. The user confirmed
    /// every text; that the false record places the death inside the facility is a new detail.
    /// <para>
    /// 강태석 only suspects (GDD 4.4). Who ordered the exchange, the cause of the death and where 윤해원 is are said nowhere here,
    /// and nobody hears from him who reported to him (EVT_003). Positions, masses and the times of writing are provisional. None
    /// of the documents can be submitted: no formal assessor exists yet.
    /// </para>
    /// </summary>
    public static class OldCaseCluesContent
    {
        public const string HospitalSite = "Site.Medical.Hospital", HospitalDoor = "Portal.Medical.Hospital";

        public const string JeongBoat = "Jeong.Boat", JeongChildren = "Jeong.Children", JeongDeath = "Jeong.Death",
            KangFacility = "Kang.Facility", KangDeath = "Kang.Death", KangRecord = "Kang.Record", KangDoubts = "Kang.Doubts";

        /// <summary>What the protagonist calls 강태석: nobody has told it his name.</summary>
        public const string KangLabel = "경찰서 형사";

        public static readonly EntityId DeathRecord = new EntityId(121), Letters = new EntityId(122), InquiryReport = new EntityId(123), StaffStatement = new EntityId(124);
        public static readonly KnowledgeKey DeathRecordKey = new KnowledgeKey("Evidence.E_011"), LettersKey = new KnowledgeKey("Evidence.E_013"),
            InquiryReportKey = new KnowledgeKey("Evidence.E_016"), StaffStatementKey = new KnowledgeKey("Evidence.E_025");

        public const string DeathRecordText =
            "사망 기록\n"
            + "윤해원 · 11세\n"
            + "장소: 백림 아동보호시설 안\n"
            + "원인: (적혀 있지 않음)\n"
            + "확인한 사람: (글씨를 알아볼 수 없음)";

        public const string LettersText =
            "해원이에게. 바다에 가면 배부터 띄우자. 지금 깎고 있어. 이현\n"
            + "이현이에게. 나는 바다를 한 번도 못 봤어. 먼저 보면 어떤지 알려 줘. 아니다, 같이 봐. 해원";

        public const string InquiryReportText =
            "최초 수사 보고서\n"
            + "백림 아동보호시설 아동 사망 · 사망자 윤해원, 11세\n"
            + "확인하지 못한 것 1: 아이들이 산에 있었다는 말. 시설은 부인함\n"
            + "확인하지 못한 것 2: 사망을 확인한 사람\n"
            + "확인하지 못한 것 3: 서이현이 옮겨 갔다는 시설\n"
            + "처리: 증거 부족으로 종결";

        public const string StaffStatementText =
            "과거 직원 진술서\n"
            + "산에서 일이 있는 날이면 아이들을 데려갔다. 짐을 나르게 하고 짐승을 몰게 했다.\n"
            + "그만두게 해 달라고 말했지만 바뀌지 않았다.\n"
            + "이름: (비어 있음)";

        /// <summary>
        /// The record room's shelf (its top is at 0.9 m), the chest of drawers at 정미숙's home (0.9 m), the police counter (1.05 m)
        /// and the restaurant's northern table (0.75 m), beside where she puts E_009.
        /// </summary>
        public static readonly WorldPosition DeathRecordPosition = new WorldPosition(-333.2f, 0.915f, 45), LettersPosition = new WorldPosition(-508, 0.915f, -94.6f),
            InquiryReportPosition = new WorldPosition(-320, 1.065f, -76.6f), StaffStatementPosition = new WorldPosition(-493.6f, 0.765f, -121.5f);

        private static readonly WorldPosition FolderSize = new WorldPosition(0.24f, 0.03f, 0.32f);
        private const long Day = 24L * 60 * 60 * 1000, Year = 365 * Day;

        // The face it shares with the street belongs to the street (ADR-645).
        internal static SiteDefinition CreateSite(DistrictId medical) =>
            new SiteDefinition(HospitalSite, medical, new WorldPosition(-334, -1, 40), new WorldPosition(-326, 4, 50));

        // 1 m out on the street side (ADR-643): walks are straight lines that know no walls.
        internal static SitePortal CreatePortal() =>
            new SitePortal(HospitalDoor, MedicalEstateContent.MedicalStreetSite, HospitalSite, new WorldPosition(-325, 0, 45));

        public static DocumentDefinition[] CreateDocuments() => new[]
        {
            Document("E_011", "과거 사망 기록", DeathRecord, 200, EntityId.None, DeathRecordKey, DeathRecordText, -(15 * Year + 9 * Day)),
            Document("E_013", "어린 시절 편지", Letters, 50, EntityId.None, LettersKey, LettersText, -(15 * Year + 25 * Day)),
            Document("E_016", "최초 수사 보고서", InquiryReport, 300, WestCityContent.KangTaeseok, InquiryReportKey, InquiryReportText, -15 * Year),
            // Whether 정미숙 wrote it is not said, so nobody is named as its writer.
            Document("E_025", "과거 직원 진술서", StaffStatement, 100, EntityId.None, StaffStatementKey, StaffStatementText, -(15 * Year - 20 * Day)),
        };

        /// <summary>They lie still from the start, like the other formal records (ADR-650).</summary>
        public static ItemSpatialDefinition[] CreateSpatialItems() => new[]
        {
            Lying(DeathRecord, DeathRecordPosition), Lying(Letters, LettersPosition), Lying(InquiryReport, InquiryReportPosition), Lying(StaffStatement, StaffStatementPosition),
        };

        public static IReadOnlyDictionary<EntityId, string> CreateLabels() => new Dictionary<EntityId, string> { [WestCityContent.KangTaeseok] = KangLabel };

        public static DialogueTopicDefinition[] CreateTopics()
        {
            EntityId jeong = OldTownCoastContent.JeongMisuk, kang = WestCityContent.KangTaeseok;
            const string jeongLabel = FirstCluesContent.JeongLabel, askDeath = "사망 기록에 대해 묻는다", toldDeath = "사망 기록에 대해 물었다.";
            var restaurant = Array.Find(OldTownCoastContent.CreateSites(MainCityContent.Residential, MainCityContent.OldTown, MainCityContent.Seaside), s => s.Id == OldTownCoastContent.RestaurantSite);
            var police = Array.Find(WestCityContent.CreateSites(MainCityContent.Residential, MainCityContent.Central), s => s.Id == WestCityContent.PoliceSite);
            return new[]
            {
                new DialogueTopicDefinition(JeongBoat, jeong, "나무 배를 보여 준다",
                    Says(jeongLabel, "이게 아직 남아 있었군요. 집 서랍장 위에 두 아이가 주고받은 편지가 있어요. 문은 열려 있으니 읽어 보세요."),
                    new[] { MountainCluesContent.BoatKey }, shows: "E_017"),
                new DialogueTopicDefinition(JeongChildren, jeong, "산에 간 아이들에 대해 묻는다",
                    Says(jeongLabel, "…시설에서 일하던 사람이 적어 둔 진술서가 있어요. 내지 못하고 여태 갖고 있었어요."),
                    new[] { MountainCluesContent.HuntingRecordKey, new KnowledgeKey("Dialogue." + MountainCluesContent.TaesanRecord) }, told: "산에 간 아이들에 대해 물었다.",
                    puts: StaffStatement, within: restaurant),
                new DialogueTopicDefinition(JeongDeath, jeong, askDeath,
                    Says(jeongLabel, "그 이름이 아니라는 걸 저는 알았어요. 바꿔 적는 걸 도왔으니까요. 그 아이를 지키는 길이라고 생각했어요."),
                    new[] { DeathRecordKey }, told: toldDeath, after: new[] { FirstCluesContent.JeongBoth }),
                new DialogueTopicDefinition(KangFacility, kang, "보호시설 사건에 대해 묻는다",
                    Says(KangLabel, "그 사건은 오래전에 종결됐습니다."),
                    new[] { FirstCluesContent.FirstResidentListKey, FormalRecordsContent.ResidentListKey, MountainCluesContent.NewspaperKey }, told: "보호시설 사건에 대해 물었다."),
                new DialogueTopicDefinition(KangDeath, kang, askDeath,
                    Says(KangLabel, "기록은 그렇게 남아 있습니다. 저도 그 이상은 확인하지 못했습니다."), new[] { DeathRecordKey }, told: toldDeath),
                new DialogueTopicDefinition(KangRecord, kang, "사냥 기록을 보여 준다",
                    Says(KangLabel, "…아이들이 산에 있었다는 기록이군요. 그때는 이런 게 하나도 없었습니다."), new[] { MountainCluesContent.HuntingRecordKey }, shows: "E_015"),
                new DialogueTopicDefinition(KangDoubts, kang, "남은 의문에 대해 묻는다",
                    Says(KangLabel, "제가 처음 쓴 보고서입니다. 답을 찾지 못한 것이 셋 있습니다. 다시 조사하려면 이것만으로는 부족합니다."),
                    after: new[] { KangDeath, KangRecord }, puts: InquiryReport, within: police),
            };
        }

        private static DocumentDefinition Document(string evidence, string name, EntityId item, int grams, EntityId author, KnowledgeKey key, string text, long writtenAt) =>
            new DocumentDefinition(evidence, name, item, new ItemMass(grams), author, key, text, writtenAt, canBeSubmitted: false);

        private static ItemSpatialDefinition Lying(EntityId item, WorldPosition position) =>
            new ItemSpatialDefinition(item, new ItemSpatialPose(position, WorldRotation.Identity, default, default, true), FolderSize);

        private static string Says(string who, string words) => who + ": \"" + words + "\"";
    }
}
