using PastFuture.Domain.Entities;
using PastFuture.Domain.Investigation;
using PastFuture.Domain.Items;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Spatial;

namespace PastFuture.Application.Content
{
    /// <summary>
    /// What the protagonist finds in its own room (ADR-642): E_001~003 on the phone and E_004 in the travel notebook. The
    /// names are GDD 8.2 rows; the texts were confirmed by the user on 2026-12-24 (E_003 quotes the GDD line). They give no
    /// more than the protagonist could know. All four are the protagonist's own records, so their author is the protagonist:
    /// NPC_002 (<see cref="MainScenarioCast"/>) is not an actor of the loop yet. Positions, masses and the times of writing
    /// (the calendar date of Day 1 is undecided) are provisional.
    /// </summary>
    public static class StartRoomRecordsContent
    {
        public static readonly EntityId Phone = new EntityId(110);
        public static readonly EntityId TravelNotebook = new EntityId(111);

        public const string PhoneName = "휴대폰";
        public const string TravelNotebookName = "낡은 수첩";

        public static readonly KnowledgeKey PhotoKey = new KnowledgeKey("Evidence.E_001");
        public static readonly KnowledgeKey ConversationKey = new KnowledgeKey("Evidence.E_002");
        public static readonly KnowledgeKey MessageKey = new KnowledgeKey("Evidence.E_003");
        public static readonly KnowledgeKey TravelKey = new KnowledgeKey("Evidence.E_004");

        public const string PhotoText =
            "해 질 무렵의 바닷가. 두 사람이 나란히 서 있다. 한 사람은 나, 다른 한 사람은 카메라가 아니라 바다 쪽을 보고 있다. 뒤로 등대가 작게 보인다.\n"
            + "3년 전 10월 26일 17:41 · 해림 해변";

        public const string ConversationText =
            "[3년 전 10월 26일]\n"
            + "상대: 아까 바다에서 만난 사람이에요. 사진 잘 나왔어요?\n"
            + "나: 네, 지금 보낼게요. (사진 1장)\n"
            + "나: 이름을 뭐라고 저장하면 될까요?\n"
            + "상대: 윤해원이요. 아까 말한 그대로예요.\n"
            + "상대: 이 이름으로 저장해 주는 사람은 처음이네요.\n"
            + "[10월 27일]\n"
            + "나: 저는 이제 돌아가요. 어제 이야기 나눠서 좋았어요.\n"
            + "윤해원: 저도요. 조심히 가세요.\n"
            + "[이듬해 2월 3일]\n"
            + "윤해원: 오늘 바다에 눈이 왔어요. 문득 생각나서요.\n"
            + "나: 거기는 눈도 오는군요. 잘 지내죠?\n"
            + "윤해원: 네. 그럭저럭요.\n"
            + "(이후 대화 없음)";

        public const string MessageText =
            "[7일 전]\n"
            + "윤해원: 오랜만이에요. 그날 바다에서 찍었던 사진, 아직 가지고 있나요? 꼭 확인하고 싶은 게 있어요.\n"
            + "나: 오랜만이에요. 있을 거예요. 찾아볼게요.\n"
            + "(답장 없음)";

        public const string TravelText =
            "10월 26일~27일, 해림. 혼자.\n"
            + "첫날: 역 → 등대 → 해변. 해변에서 만난 사람과 이야기하고 사진 한 장.\n"
            + "둘째 날: 오전 기차로 돌아옴.\n"
            + "(끼워진 표: 해림행, 10월 26일)";

        private const long Day = 24L * 60 * 60 * 1000;

        /// <summary>On the nightstand, in front of the clock.</summary>
        public static readonly WorldPosition PhonePosition = new WorldPosition(-2.2f, 0.51f, 0.36f);
        public static readonly WorldPosition PhoneSize = new WorldPosition(0.075f, 0.01f, 0.15f);
        public static readonly ItemMass PhoneMass = new ItemMass(200);

        /// <summary>On the dresser, beside the mirror.</summary>
        public static readonly WorldPosition TravelNotebookPosition = new WorldPosition(2.2f, 0.915f, 0.2f);
        public static readonly WorldPosition TravelNotebookSize = new WorldPosition(0.1f, 0.02f, 0.14f);
        public static readonly ItemMass TravelNotebookMass = new ItemMass(120);

        /// <summary>The phone's three records in the order they are leafed through, then the notebook.</summary>
        public static DocumentDefinition[] CreateDocuments(EntityId protagonist) => new[]
        {
            OnPhone("E_001", "3년 전 사진", protagonist, PhotoKey, PhotoText, -3 * 365 * Day),
            OnPhone("E_002", "과거 대화 기록", protagonist, ConversationKey, ConversationText, -(3 * 365 - 100) * Day),
            OnPhone("E_003", "최근 메시지", protagonist, MessageKey, MessageText, -7 * Day),
            new DocumentDefinition("E_004", "오래된 여행 기록", TravelNotebook, TravelNotebookMass, protagonist, TravelKey, TravelText,
                -(3 * 365 - 1) * Day, TravelNotebookName, canBeSubmitted: false),
        };

        public static ItemSpatialDefinition CreatePhoneSpatial() => new ItemSpatialDefinition(Phone, ItemSpatialPose.At(PhonePosition), PhoneSize);
        public static ItemSpatialDefinition CreateTravelNotebookSpatial() =>
            new ItemSpatialDefinition(TravelNotebook, ItemSpatialPose.At(TravelNotebookPosition), TravelNotebookSize);

        private static DocumentDefinition OnPhone(string evidenceId, string name, EntityId protagonist, KnowledgeKey key, string text, long writtenAt) =>
            new DocumentDefinition(evidenceId, name, Phone, PhoneMass, protagonist, key, text, writtenAt, PhoneName, canBeSubmitted: false);
    }
}
