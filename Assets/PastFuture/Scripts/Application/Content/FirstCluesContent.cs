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
    /// M7 step 5-1 (ADR-651, 2026-12-29 user approval): what 최은주, 장현우 and 정미숙 answer, E_007 on the bookshop's counter and
    /// E_009, which 정미숙 keeps until she has seen the photo and heard both names. The user confirmed every text and decided that
    /// 최은주 knows the face and the workplace, which the source does not say.
    /// <para>
    /// 정미숙 does not say that identities were exchanged, who changed the list or where 윤해원 is. Positions, masses and the times
    /// of writing are provisional. Neither document can be submitted: no formal assessor exists yet.
    /// </para>
    /// </summary>
    public static class FirstCluesContent
    {
        public const string ChoiPhoto = "Choi.Photo", JangPhoto = "Jang.Photo", JangHaewon = "Jang.Haewon", JangWhere = "Jang.Where",
            JeongHaewon = "Jeong.Haewon", JeongPhoto = "Jeong.Photo", JeongIhyeon = "Jeong.Ihyeon", JeongBoth = "Jeong.Both";

        /// <summary>What the protagonist calls them: nobody has told it their names.</summary>
        public const string ChoiLabel = "카페 주인", JangLabel = "서점 주인", JeongLabel = "식당 주인";

        public static readonly EntityId StaffList = new EntityId(114), FirstResidentList = new EntityId(115);
        public static readonly KnowledgeKey StaffListKey = new KnowledgeKey("Evidence.E_007"), FirstResidentListKey = new KnowledgeKey("Evidence.E_009");

        public const string StaffListText =
            "직원 명부\n"
            + "장현우 · 대표\n"
            + "서이현 · 직원 · 10:00~19:00\n"
            + "비고: 서이현 씨 며칠째 결근. 연락 안 됨";

        public const string FirstResidentListText =
            "백림 아동보호시설 입소자 명단 (최초 작성본)\n"
            + "윤해원 · 11세 · 재원\n"
            + "서이현 · 12세 · 재원\n"
            + "비고: 두 아이는 같은 방을 씀";

        /// <summary>On the bookshop's counter (its top is at 0.95 m) and on the restaurant's northern table (0.75 m).</summary>
        public static readonly WorldPosition StaffListPosition = new WorldPosition(-490.1f, 0.965f, -106.5f), FirstResidentListPosition = new WorldPosition(-494, 0.765f, -121.5f);

        private const string AskHaewon = "윤해원이라는 이름을 묻는다", ShowPhoto = "사진을 보여 준다", Photo = "E_001";
        private static readonly WorldPosition FolderSize = new WorldPosition(0.24f, 0.03f, 0.32f);
        private static readonly ItemMass FolderMass = new ItemMass(300);
        private const long Day = 24L * 60 * 60 * 1000;

        public static DocumentDefinition[] CreateDocuments() => new[]
        {
            new DocumentDefinition("E_007", "서점 직원 명부", StaffList, FolderMass, OldTownCoastContent.JangHyeonwoo, StaffListKey, StaffListText, -Day, canBeSubmitted: false),
            new DocumentDefinition("E_009", "최초 입소자 명단", FirstResidentList, FolderMass, EntityId.None, FirstResidentListKey, FirstResidentListText, -(15L * 365 + 30) * Day, canBeSubmitted: false),
        };

        /// <summary>They lie still from the start, like the other formal records (ADR-650).</summary>
        public static ItemSpatialDefinition[] CreateSpatialItems() => new[]
        {
            new ItemSpatialDefinition(StaffList, new ItemSpatialPose(StaffListPosition, WorldRotation.Identity, default, default, true), FolderSize),
            new ItemSpatialDefinition(FirstResidentList, new ItemSpatialPose(FirstResidentListPosition, WorldRotation.Identity, default, default, true), FolderSize),
        };

        public static IReadOnlyDictionary<EntityId, string> CreateLabels() => new Dictionary<EntityId, string>
        {
            [OldTownCoastContent.ChoiEunju] = ChoiLabel, [OldTownCoastContent.JangHyeonwoo] = JangLabel, [OldTownCoastContent.JeongMisuk] = JeongLabel,
        };

        public static DialogueTopicDefinition[] CreateTopics()
        {
            EntityId choi = OldTownCoastContent.ChoiEunju, jang = OldTownCoastContent.JangHyeonwoo, jeong = OldTownCoastContent.JeongMisuk;
            var photo = new[] { StartRoomRecordsContent.PhotoKey };
            var haewon = new[] { StartRoomRecordsContent.ConversationKey };
            // Wherever the protagonist can have read or heard "서이현".
            var ihyeon = new[] { new KnowledgeKey("Dialogue." + JangPhoto), StaffListKey, FormalRecordsContent.ResidentListKey, FirstResidentListKey };
            var restaurant = Array.Find(OldTownCoastContent.CreateSites(MainCityContent.Residential, MainCityContent.OldTown, MainCityContent.Seaside), s => s.Id == OldTownCoastContent.RestaurantSite);
            return new[]
            {
                new DialogueTopicDefinition(ChoiPhoto, choi, ShowPhoto,
                    Says(ChoiLabel, "여기 앞 해변이네요. 이 사람, 바다 보러 자주 와요. 구시가지 서점에서 일한다고 들었는데 이름은 몰라요."), photo, shows: Photo),
                new DialogueTopicDefinition(JangPhoto, jang, ShowPhoto,
                    Says(JangLabel, "우리 직원 서이현 씨네요. 며칠째 안 나오고 연락도 안 돼서 걱정하고 있어요."), photo, shows: Photo),
                new DialogueTopicDefinition(JangHaewon, jang, AskHaewon,
                    Says(JangLabel, "윤해원이요? 처음 듣는 이름이에요."), haewon, told: "윤해원이라는 이름을 물었다."),
                new DialogueTopicDefinition(JangWhere, jang, "어디 있을지 묻는다",
                    Says(JangLabel, "저도 모르겠어요. 쉬는 시간이면 근처 식당 사장님과 이야기하곤 했는데, 그분은 아실지도요."), after: new[] { JangPhoto }),
                new DialogueTopicDefinition(JeongHaewon, jeong, AskHaewon,
                    Says(JeongLabel, "해원이라는 이름은 어디서 들으셨어요?"), haewon, told: "윤해원이라는 이름을 물었다."),
                new DialogueTopicDefinition(JeongPhoto, jeong, ShowPhoto,
                    Says(JeongLabel, "…바다에 갔었군요. 이 사진, 다른 사람에게도 보여 줬어요?"), photo, shows: Photo),
                new DialogueTopicDefinition(JeongIhyeon, jeong, "서이현이라는 이름을 묻는다",
                    Says(JeongLabel, "서점에서 들으셨겠네요. 성실한 사람이에요."), ihyeon, told: "서이현이라는 이름을 물었다."),
                new DialogueTopicDefinition(JeongBoth, jeong, "두 이름에 대해 묻는다",
                    Says(JeongLabel, "두 아이 다 제가 돌봤어요. 처음 적은 명단을 버리지 못했어요. 의료재단 기록보관소에 있는 명단과 비교해 보세요. 더는 말씀드리기 어려워요."),
                    after: new[] { JeongHaewon, JeongPhoto, JeongIhyeon }, puts: FirstResidentList, within: restaurant),
            };
        }

        private static string Says(string who, string words) => who + ": \"" + words + "\"";
    }
}
