using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Investigation;
using PastFuture.Domain.Items;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Spatial;

namespace PastFuture.Application.Content
{
    /// <summary>
    /// M7 step 5-2-1 (ADR-652, 2026-12-29 user approval): an old newspaper in front of the newspaper office (E_012), one room of
    /// the shut facility with E_008 and E_017, the lodge with E_015 and E_021, and what 장현우 and 백태산 answer. The user
    /// confirmed every text; the wooden boat is a new detail.
    /// <para>
    /// How 서이현 died and who is to blame are undecided (GDD 3.1, 17.1), so no text or answer here says it, and the hunting
    /// record has neither a date nor an adult's name. Positions, masses and the times of writing are provisional. None of the
    /// documents can be submitted: no formal assessor exists yet.
    /// </para>
    /// </summary>
    public static class MountainCluesContent
    {
        public const string FacilitySite = "Site.Mountain.Facility", FacilityDoor = "Portal.Mountain.Facility";

        public const string JangFacility = "Jang.Facility", TaesanFacility = "Taesan.Facility", TaesanRecord = "Taesan.Record", TaesanBoat = "Taesan.Boat", TaesanDay = "Taesan.Day";

        /// <summary>What the protagonist calls 백태산: nothing it can read or hear gives his name yet.</summary>
        public const string TaesanLabel = "산장 노인";

        public static readonly EntityId GroupPhoto = new EntityId(116), Newspaper = new EntityId(117), HuntingRecord = new EntityId(118), Boat = new EntityId(119), HuntingPhoto = new EntityId(120);
        public static readonly KnowledgeKey GroupPhotoKey = new KnowledgeKey("Evidence.E_008"), NewspaperKey = new KnowledgeKey("Evidence.E_012"),
            HuntingRecordKey = new KnowledgeKey("Evidence.E_015"), BoatKey = new KnowledgeKey("Evidence.E_017"), HuntingPhotoKey = new KnowledgeKey("Evidence.E_021");

        public const string GroupPhotoText =
            "건물 앞에 아이들이 두 줄로 서 있다. 앞줄 끝의 두 아이가 손을 잡고 있다.\n"
            + "뒷면: 앞줄 오른쪽 끝부터 윤해원, 서이현";

        public const string NewspaperText =
            "해림의 지난 신문\n"
            + "백림 아동보호시설 문 닫아\n"
            + "북쪽 산악 지역에서 운영되던 백림 아동보호시설이 폐쇄됐다. 운영에 문제가 있었다는 지적이 이어졌으나 시설 측은 자세한 이유를 밝히지 않았다.\n"
            + "남은 아이들은 다른 시설로 옮겼다.";

        public const string HuntingRecordText =
            "사냥 활동 기록\n"
            + "인원: 어른 넷, 시설 아이 둘\n"
            + "아이들이 한 일: 짐 나르기, 몰이\n"
            + "여백에 다른 글씨: 아이들은 빼자고 다시 말함";

        public const string BoatText =
            "손바닥만 한 나무 배. 깎다 만 자국이 남아 있다.\n"
            + "바닥에 새긴 글씨: 서이현. 해원이랑 바다 보러 가기";

        public const string HuntingPhotoText =
            "산속 공터에 사냥한 짐승이 줄지어 놓여 있다. 뒤에 어른들이 서 있다. 트럭 문에 “백림”이라고 적혀 있다.\n"
            + "뒷면: 허가 없음. 밖에 보이지 말 것";

        /// <summary>
        /// The box of back issues (its top is at 0.9 m), the facility's shelf (0.9 m), its floor between the beds, and the lodge's
        /// desk (0.75 m), clear of 백태산's place.
        /// </summary>
        public static readonly WorldPosition NewspaperPosition = new WorldPosition(-504.5f, 0.915f, -111.5f), GroupPhotoPosition = new WorldPosition(-335, 0.905f, 259.4f),
            BoatPosition = new WorldPosition(-339.4f, 0.03f, 255.5f), HuntingRecordPosition = new WorldPosition(-296.2f, 0.765f, 256.8f), HuntingPhotoPosition = new WorldPosition(-296.2f, 0.755f, 258);

        private static readonly WorldPosition FolderSize = new WorldPosition(0.24f, 0.03f, 0.32f), PhotoSize = new WorldPosition(0.2f, 0.01f, 0.15f), BoatSize = new WorldPosition(0.16f, 0.06f, 0.08f);
        private const long Day = 24L * 60 * 60 * 1000, Year = 365 * Day;

        // The face it shares with the grounds belongs to the facility (ADR-645).
        internal static SiteDefinition CreateSite(DistrictId mountains) =>
            new SiteDefinition(FacilitySite, mountains, new WorldPosition(-342, -1, 252), new WorldPosition(-328, 4, 260));

        // The broken side entrance, 1 m out on the grounds (ADR-643): walks are straight lines that know no walls.
        internal static SitePortal CreatePortal() =>
            new SitePortal(FacilityDoor, OuterCityContent.MountainSite, FacilitySite, new WorldPosition(-330, 0, 251));

        public static DocumentDefinition[] CreateDocuments() => new[]
        {
            Document("E_008", "시설 단체사진", GroupPhoto, 10, GroupPhotoKey, GroupPhotoText, -(15 * Year + 90 * Day)),
            Document("E_012", "시설 폐쇄 관련 기사", Newspaper, 200, NewspaperKey, NewspaperText, -10 * Year),
            Document("E_015", "사냥 활동 기록", HuntingRecord, 300, HuntingRecordKey, HuntingRecordText, -(15 * Year + 10 * Day)),
            Document("E_017", "개인 유품", Boat, 100, BoatKey, BoatText, -(15 * Year + 20 * Day)),
            Document("E_021", "과거 활동 사진", HuntingPhoto, 10, HuntingPhotoKey, HuntingPhotoText, -(15 * Year + 60 * Day)),
        };

        /// <summary>They lie still from the start, like the other formal records (ADR-650).</summary>
        public static ItemSpatialDefinition[] CreateSpatialItems() => new[]
        {
            Lying(GroupPhoto, GroupPhotoPosition, PhotoSize), Lying(Newspaper, NewspaperPosition, FolderSize), Lying(HuntingRecord, HuntingRecordPosition, FolderSize),
            Lying(Boat, BoatPosition, BoatSize), Lying(HuntingPhoto, HuntingPhotoPosition, PhotoSize),
        };

        public static IReadOnlyDictionary<EntityId, string> CreateLabels() => new Dictionary<EntityId, string> { [OuterCityContent.BaekTaesan] = TaesanLabel };

        public static DialogueTopicDefinition[] CreateTopics()
        {
            EntityId jang = OldTownCoastContent.JangHyeonwoo, taesan = OuterCityContent.BaekTaesan;
            const string askFacility = "보호시설에 대해 물었다.";
            // Both lists carry the facility's name.
            var lists = new[] { FirstCluesContent.FirstResidentListKey, FormalRecordsContent.ResidentListKey };
            return new[]
            {
                new DialogueTopicDefinition(JangFacility, jang, "백림 아동보호시설에 대해 묻는다",
                    Says(FirstCluesContent.JangLabel, "오래전에 문을 닫은 곳이에요. 신문에도 났었는데. 신문사 앞에 지난 신문을 모아 둔 함이 있어요."), lists, told: askFacility),
                new DialogueTopicDefinition(TaesanFacility, taesan, "보호시설에 대해 묻는다",
                    Says(TaesanLabel, "오래전 일이라 기억나지 않소."), new[] { lists[0], lists[1], NewspaperKey }, told: askFacility),
                new DialogueTopicDefinition(TaesanRecord, taesan, "사냥 기록에 대해 묻는다",
                    Says(TaesanLabel, "…그걸 봤소. 아이들을 산에 데려가면 안 된다고 했소. 말만 하고 막지는 못했소."), new[] { HuntingRecordKey }, told: "사냥 기록에 대해 물었다."),
                new DialogueTopicDefinition(TaesanBoat, taesan, "나무 배를 보여 준다",
                    Says(TaesanLabel, "이걸 어디서… 이현이가 깎던 거요. 바다에 띄운다고 했소."), new[] { BoatKey }, shows: "E_017"),
                new DialogueTopicDefinition(TaesanDay, taesan, "그날 무슨 일이 있었는지 묻는다",
                    Says(TaesanLabel, "산에서 아이 하나가 죽었소. 이현이었소. 그런데 서류에는 해원이가 죽었다고 적혔소. 나는 알면서 입을 다물었소. 그 이상은 말하지 못하겠소."),
                    after: new[] { TaesanRecord, TaesanBoat }),
            };
        }

        // Nobody is named as the writer of any of them.
        private static DocumentDefinition Document(string evidence, string name, EntityId item, int grams, KnowledgeKey key, string text, long writtenAt) =>
            new DocumentDefinition(evidence, name, item, new ItemMass(grams), EntityId.None, key, text, writtenAt, canBeSubmitted: false);

        private static ItemSpatialDefinition Lying(EntityId item, WorldPosition position, WorldPosition size) =>
            new ItemSpatialDefinition(item, new ItemSpatialPose(position, WorldRotation.Identity, default, default, true), size);

        private static string Says(string who, string words) => who + ": \"" + words + "\"";
    }
}
