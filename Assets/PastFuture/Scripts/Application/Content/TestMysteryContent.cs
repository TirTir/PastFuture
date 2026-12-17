using PastFuture.Domain.Entities;
using PastFuture.Domain.Investigation;
using PastFuture.Domain.Items;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Perception;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;

namespace PastFuture.Application.Content
{
    /// <summary>
    /// The M4 vertical slice's test mystery (ADR-605, 2026-12-10 user approval). Not story content: no GDD person, event,
    /// evidence or mystery id; the ids are in the TestFixture range and every name says "테스트". It lives in the residential
    /// lane of <see cref="MainScenarioContent"/> so the slice has a clue, a testimony, a sighting and a contradiction:
    /// the note (written the evening before) says the resident would wait at the middle bench at 07:15; the resident's
    /// routine actually stands there 07:11~07:30; asked after 07:31, the resident says they stayed home 07:10~07:30.
    /// Nothing marks which statement is true. Every value here (times, positions, reach, radius) is provisional.
    /// </summary>
    public static class TestMysteryContent
    {
        public static readonly EntityId Resident = new EntityId(900501);
        public static readonly EntityId Note = new EntityId(900511);
        public const string NoteEvidenceId = "TEST_EV_001";
        public const string ResidentName = "테스트 주민";
        public const string NoteName = "테스트 쪽지";
        public static readonly KnowledgeKey NoteKey = new KnowledgeKey("TestMystery.Note");
        public static readonly KnowledgeKey TestimonyKey = new KnowledgeKey("TestMystery.Testimony.Morning");
        public static readonly KnowledgeKey SightingKey = new KnowledgeKey("TestMystery.Sighting.Bench");
        public const string NoteText = "07:15, 골목 가운데 벤치에서 기다릴게. — 테스트 주민";
        public const string TestimonyText = "테스트 주민: \"07:10부터 07:30까지 집 밖으로 나가지 않았어요.\"";
        public static readonly KnowledgeKey PasserbyKey = new KnowledgeKey("TestMystery.Sighting.Passerby");
        public const string PasserbyText = "테스트 행인이 시작 방 벽 바로 바깥에 서 있었다.";

        // Readable memories (AB_004, ADR-615): what the routine steps above were like for the NPC, hazy and without a time.
        public static readonly KnowledgeKey BenchMemoryKey = new KnowledgeKey("TestMystery.Memory.Bench");
        public const string BenchMemoryText = "테스트 주민의 흐릿한 기억: 아침 무렵, 골목의 벤치 옆에 서서 누군가를 기다렸다.";
        public static readonly KnowledgeKey HomeMemoryKey = new KnowledgeKey("TestMystery.Memory.Home");
        public const string HomeMemoryText = "테스트 주민의 흐릿한 기억: 골목을 지나 집 문 앞으로 돌아왔다.";
        public static readonly KnowledgeKey PasserbyMemoryKey = new KnowledgeKey("TestMystery.Memory.Passerby");
        public const string PasserbyMemoryText = "테스트 행인의 흐릿한 기억: 어느 벽 앞에서 잠시 걸음을 멈췄다.";
        public static readonly KnowledgeKey BookMemoryKey = new KnowledgeKey("TestMystery.Memory.Book");
        public const string BookMemoryText = "책에 남은 오래된 기억(테스트): 테스트 주민이 이 책을 천천히 넘기고 있었다. 언제였는지는 알 수 없다.";

        // Afterimages (AB_003, ADR-616): what could be seen at the place of the steps above, without a reason or a time.
        public static readonly KnowledgeKey BenchAfterimageKey = new KnowledgeKey("TestMystery.Afterimage.Bench");
        public const string BenchAfterimageText = "과거의 잔상(테스트): 테스트 주민이 이 벤치 옆에 한동안 서 있었다.";
        public static readonly KnowledgeKey PasserbyAfterimageKey = new KnowledgeKey("TestMystery.Afterimage.Passerby");
        public const string PasserbyAfterimageText = "과거의 잔상(테스트): 테스트 행인이 이 벽 앞에 멈춰 서 있었다.";

        // Private moments (AB_006, ADR-617): done only while the NPC notices nobody, and made out only from close by.
        public static readonly KnowledgeKey BenchPrivateKey = new KnowledgeKey("TestMystery.Private.Bench");
        public const string BenchPrivateText = "혼자일 때의 모습(테스트): 테스트 주민이 주위를 살핀 뒤 벤치 밑을 들여다보았다.";
        public static readonly KnowledgeKey CounterPrivateKey = new KnowledgeKey("TestMystery.Private.Counter");
        public const string CounterPrivateText = "혼자일 때의 모습(테스트): 테스트 점원이 진열대의 간식 수를 몇 번이고 다시 세었다.";
        public const string SightingText = "테스트 주민이 골목 가운데 벤치 옆에 서 있었다.";

        /// <summary>The resident's door at the lane's south end, and the spot next to the middle bench (lane builder geometry).</summary>
        public static readonly WorldPosition Home = new WorldPosition(0, 0, -33.5f);
        public static readonly WorldPosition BenchSpot = new WorldPosition(1.7f, 0, -17f);
        public static readonly WorldPosition NotePosition = new WorldPosition(2.5f, 0.51f, -26f);
        public static readonly WorldPosition NoteSize = new WorldPosition(0.15f, 0.01f, 0.1f);
        public static readonly ItemMass NoteMass = new ItemMass(10);

        public static readonly GameTime LeavesHome = GameTime.At(1, 7, 10);
        public static readonly GameTime LeavesBench = GameTime.At(1, 7, 30);
        public static readonly GameTime AnswersFrom = GameTime.At(1, 7, 31);

        /// <summary>The lane's north walls beside the door (StartRoomSceneBuilder lane geometry): the room cannot see the lane.</summary>
        public static readonly OccluderBox[] Occluders =
        {
            new OccluderBox(new WorldPosition(-3, 0, -2.2f), new WorldPosition(0, 2.8f, -2.0f)),
            new OccluderBox(new WorldPosition(1, 0, -2.2f), new WorldPosition(3, 2.8f, -2.0f)),
        };

        /// <summary>A private moment is made out within 3 m; the NPC itself looks out for others within 5 m.</summary>
        public static PerceptionProfile PrivateProfile => new PerceptionProfile(3f, 1.6f, 1.0f, Occluders, 0);
        public static PerceptionProfile PrivateAwareness => new PerceptionProfile(5f, 1.6f, 1.0f, Occluders, 0);

        /// <summary>Sighting rule: the ADR-600 radius/eye/body values; no rescue credit is involved.</summary>
        public static PerceptionProfile SightingProfile => new PerceptionProfile(15f, 1.6f, 1.0f, Occluders, 0);

        /// <summary>
        /// The passerby's stop just outside the room (07:08~07:18), recognised only from close by: in the open, or from the
        /// room through its wall with AB_002 (ADR-614).
        /// </summary>
        public static PerceptionProfile PasserbyProfile => new PerceptionProfile(4f, 1.6f, 1.0f, Occluders, 0);

        public static NpcRoutineDefinition CreateRoutine() => new NpcRoutineDefinition("TestMystery.Resident", Resident, Home, new[]
        {
            new NpcRoutineStep("TestMystery.WaitAtBench", LeavesHome, BenchSpot, new GameDuration(60_000), LeavesBench - (LeavesHome + new GameDuration(60_000))),
            new NpcRoutineStep("TestMystery.ReturnHome", LeavesBench, Home, new GameDuration(60_000), new GameDuration(36L * 60 * 60 * 1000)),
        });

        public static InvestigationDefinition CreateInvestigation() => new InvestigationDefinition(
            new[] { new DocumentDefinition(NoteEvidenceId, NoteName, Note, NoteMass, Resident, NoteKey, NoteText, -10L * 60 * 60 * 1000) },
            new[] { new TestimonyDefinition(Resident, TestimonyKey, TestimonyText, KnowledgeTemporalScope.CurrentLoop, LeavesHome.Milliseconds, AnswersFrom) },
            new[]
            {
                new SightingDefinition(Resident, 0, SightingKey, SightingText, SightingProfile),
                new SightingDefinition(TestShopContent.Passerby, 0, PasserbyKey, PasserbyText, PasserbyProfile),
                new SightingDefinition(Resident, 0, BenchPrivateKey, BenchPrivateText, PrivateProfile, PrivateAwareness),
                new SightingDefinition(TestShopContent.Keeper, 0, CounterPrivateKey, CounterPrivateText, PrivateProfile, PrivateAwareness),
            },
            memories: new[]
            {
                new MemoryDefinition(Resident, 0, BenchMemoryKey, BenchMemoryText),
                new MemoryDefinition(Resident, 1, HomeMemoryKey, HomeMemoryText),
                new MemoryDefinition(TestShopContent.Passerby, 0, PasserbyMemoryKey, PasserbyMemoryText),
            },
            oldMemory: new OldMemoryDefinition(Resident, BookMemoryKey, BookMemoryText, -365L * 24 * 60 * 60 * 1000),
            afterimages: new[]
            {
                new AfterimageDefinition(Resident, 0, BenchAfterimageKey, BenchAfterimageText),
                new AfterimageDefinition(TestShopContent.Passerby, 0, PasserbyAfterimageKey, PasserbyAfterimageText),
            });

        public static ItemSpatialDefinition CreateNoteSpatial() =>
            new ItemSpatialDefinition(Note, ItemSpatialPose.At(NotePosition), NoteSize);
    }
}
