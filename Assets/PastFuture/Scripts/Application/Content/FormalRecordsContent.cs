using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Investigation;
using PastFuture.Domain.Items;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;

namespace PastFuture.Application.Content
{
    /// <summary>
    /// M7 step 4-4 (ADR-650, 2026-12-28 user approval): two records of the medical foundation, E_010 in its archive and E_023
    /// on the meeting table of its office, and EVT_009, in which E_010 is lost on Day 2 at 16:00. The user confirmed the texts,
    /// and decided what GDD 10.4 and 17.1 leave open: 백정헌 comes and destroys it himself, and only what lies in the archive at
    /// that moment. A record that was taken out in time is preserved and the event is cancelled; he does not look for it.
    /// <para>
    /// Nothing is announced. Nobody is named as the writer of either record (<see cref="DocumentDefinition.Source"/>). Neither
    /// can be submitted: no formal assessor exists yet. Positions, masses and the times of writing are provisional.
    /// </para>
    /// </summary>
    public static class FormalRecordsContent
    {
        public const string ArchiveSite = "Site.Medical.Archive", ArchiveDoor = "Portal.Medical.Archive";
        public const string LossId = "EVT_009";

        public static readonly EntityId ResidentList = new EntityId(112), OperatingCosts = new EntityId(113);
        public static readonly KnowledgeKey ResidentListKey = new KnowledgeKey("Evidence.E_010"), OperatingCostsKey = new KnowledgeKey("Evidence.E_023");

        public const string ResidentListText =
            "백림 아동보호시설 입소자 명단 (정정본)\n"
            + "윤해원 · 11세 · 사망\n"
            + "서이현 · 12세 · 다른 시설로 전원\n"
            + "정정 사유: (비어 있음)";

        public const string OperatingCostsText =
            "백림 아동보호시설 운영비 내역\n"
            + "들어온 돈: 백림 의료재단 지원금, 산림 사업 관리비\n"
            + "나간 돈: 식비, 난방비, 산림 작업 장비\n"
            + "비고: 산림 사업 관리비는 가문 사업 계정에서 보냄";

        /// <summary>On the archive's shelf (its top is at 0.9 m) and on the meeting table (0.75 m).</summary>
        public static readonly WorldPosition ResidentListPosition = new WorldPosition(-310.8f, 0.915f, 53), OperatingCostsPosition = new WorldPosition(-311, 0.765f, 23.3f);

        /// <summary>In front of the shelf, clear of the reader's place to either side.</summary>
        public static readonly WorldPosition ArchivePost = new WorldPosition(-312, 0, 53);

        private static readonly WorldPosition FolderSize = new WorldPosition(0.24f, 0.03f, 0.32f);
        private static readonly ItemMass FolderMass = new ItemMass(300);
        private const long FifteenYears = 15L * 365 * 24 * 60 * 60 * 1000;

        // The face it shares with the street belongs to the archive (ADR-645).
        internal static SiteDefinition CreateSite(DistrictId medical) =>
            new SiteDefinition(ArchiveSite, medical, new WorldPosition(-318, -1, 48), new WorldPosition(-310, 4, 58));

        // 1 m out on the street side (ADR-643): walks are straight lines that know no walls.
        internal static SitePortal CreatePortal() =>
            new SitePortal(ArchiveDoor, MedicalEstateContent.MedicalStreetSite, ArchiveSite, new WorldPosition(-319, 0, 53));

        public static DocumentDefinition[] CreateDocuments() => new[]
        {
            new DocumentDefinition("E_010", "수정된 입소자 명단", ResidentList, FolderMass, EntityId.None, ResidentListKey, ResidentListText, -FifteenYears, canBeSubmitted: false),
            new DocumentDefinition("E_023", "시설 운영비 내역", OperatingCosts, FolderMass, EntityId.None, OperatingCostsKey, OperatingCostsText, -FifteenYears, canBeSubmitted: false),
        };

        /// <summary>They lie still from the start: an item that still moves keeps its region loaded wherever the player is (ADR-603).</summary>
        private static ItemSpatialPose Lying(WorldPosition position) => new ItemSpatialPose(position, WorldRotation.Identity, default, default, true);

        public static ItemSpatialDefinition[] CreateSpatialItems() => new[]
        {
            new ItemSpatialDefinition(ResidentList, Lying(ResidentListPosition), FolderSize),
            new ItemSpatialDefinition(OperatingCosts, Lying(OperatingCostsPosition), FolderSize),
        };

        /// <summary>Waits up to half an hour for 백정헌; his death, or a record that does not lie in the archive, cancels it.</summary>
        public static ScheduledEventDefinition[] CreateEvents()
        {
            var archive = CreateSite(MainCityContent.Medical);
            return new[]
            {
                new ScheduledEventDefinition(LossId, GameTime.At(2, 16, 0), conditions: new EventConditionPolicy(
                    new[] { new EventParticipant("remover", MedicalEstateContent.BaekJeongheon) },
                    new[]
                    {
                        EventConditionDefinition.Capable("remover.able", "remover"),
                        EventConditionDefinition.Within("remover.at", "remover", ArchivePost, 1),
                    },
                    new[]
                    {
                        EventConditionDefinition.Dead("remover.dead", "remover"),
                        EventConditionDefinition.ItemMissing("record.elsewhere", "remover", ResidentList, archive),
                    },
                    GameDuration.FromMinutes(30), GameDuration.FromMinutes(1), destroys: ResidentList)),
            };
        }
    }
}
