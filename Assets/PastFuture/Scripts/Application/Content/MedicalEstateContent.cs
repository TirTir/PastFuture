using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Spatial;

namespace PastFuture.Application.Content
{
    /// <summary>
    /// M7 step 3-3 (ADR-645, 2026-12-24 user approval): the road west of the residential road, the medical district (04) with
    /// the foundation, the estate district (06) with the wildlife foundation, and the days of 백정헌 and 백서진. Greybox; sizes
    /// and positions may move by a few metres.
    /// <para>
    /// GDD 9.2 gives 백정헌 a Day 1 and a Day 2; Day 3~7 are provisional. The source does not say where the two meet on Day 1 at
    /// 17:00 or in which district 백서진 lives. What happens there (EVT_005,
    /// EVT_007) is in <see cref="FormalMeetingsContent"/> (ADR-647). Activities are named by what anybody could see. The homes are
    /// closed outsides; the mansion's living room is open since ADR-654 (<see cref="FamilyBusinessContent"/>) and one room of the hospital since ADR-653 (<see cref="OldCaseCluesContent"/>). One room of the archive is open too, and he goes there on Day 2 (ADR-650, <see cref="FormalRecordsContent"/>).
    /// </para>
    /// </summary>
    public static class MedicalEstateContent
    {
        public const string MedicalEntrySite = "Site.Medical.Entry", MedicalStreetSite = "Site.Medical.Street", FoundationSite = "Site.Medical.Foundation";
        public const string RoadSite = "Site.Estate.Road", EntrySite = "Site.Estate.Entry", StreetSite = "Site.Estate.Street", WildlifeSite = "Site.Estate.Wildlife",
            MansionSite = "Site.Estate.Mansion", SeojinHomeSite = "Site.Estate.Home.1";
        public const string RoadEast = "Portal.Estate.Road", MedicalFork = "Portal.Medical.Fork", MedicalMiddle = "Portal.Medical.Street", FoundationDoor = "Portal.Medical.Foundation",
            EstateEntrance = "Portal.Estate.Entrance", StreetCorner = "Portal.Estate.Street", WildlifeDoor = "Portal.Estate.Wildlife", MansionDoor = "Portal.Estate.Mansion",
            SeojinHomeDoor = "Portal.Estate.Home.1", StreetSouth = "Portal.Estate.South";

        public static readonly EntityId BaekJeongheon = new EntityId(3), BaekSeojin = new EntityId(6);

        public static readonly WorldPosition Mansion = new WorldPosition(-509, 0, 10), MansionGuest = new WorldPosition(-509, 0, 6), SeojinHome = new WorldPosition(-508, 0, -60);
        public static readonly WorldPosition FoundationPost = new WorldPosition(-309, 0, 20), WildlifePost = new WorldPosition(-489, 0, -40);

        // Shared faces belong to the box whose Min they are.
        internal static SiteDefinition[] CreateSites(DistrictId medical, DistrictId estate) => new[]
        {
            Site(MedicalEntrySite, medical, -326, -5, -318, 3),
            Site(MedicalStreetSite, medical, -326, 3, -318, 70),
            Site(FoundationSite, medical, -318, 13, -304, 27),
            FormalRecordsContent.CreateSite(medical),
            OldCaseCluesContent.CreateSite(medical),
            Site(RoadSite, estate, -480, -11, -314, -5),
            Site(EntrySite, estate, -497, -11, -480, -5),
            Site(StreetSite, estate, -505, -92, -497, 22),
            Site(WildlifeSite, estate, -497, -46, -485, -34),
            Site(MansionSite, estate, -513, 3, -505, 13),
            Site(SeojinHomeSite, estate, -511, -63, -505, -57),
        };

        // Doors and corners are 1 m or more out on the road side (ADR-643): walks are straight lines that know no walls.
        internal static SitePortal[] CreatePortals() => new[]
        {
            Portal(RoadEast, WestCityContent.RoadSite, RoadSite, -314, -8),
            Portal(MedicalFork, RoadSite, MedicalEntrySite, -322, -6.5f),
            Portal(MedicalMiddle, MedicalEntrySite, MedicalStreetSite, -322, 3),
            Portal(FoundationDoor, MedicalStreetSite, FoundationSite, -319, 20),
            FormalRecordsContent.CreatePortal(),
            OldCaseCluesContent.CreatePortal(),
            Portal(EstateEntrance, RoadSite, EntrySite, -480, -8),
            Portal(StreetCorner, EntrySite, StreetSite, -497, -8),
            Portal(WildlifeDoor, StreetSite, WildlifeSite, -498, -40),
            Portal(MansionDoor, StreetSite, MansionSite, -504, 8),
            Portal(SeojinHomeDoor, StreetSite, SeojinHomeSite, -504, -60),
            Portal(StreetSouth, StreetSite, OldTownCoastContent.StreetSite, -501, -92),
        };

        /// <summary>In id order: 백정헌, 백서진. Day 1~7, like the other routines of Main.</summary>
        public static NpcDailyLife[] CreateLives() => new[]
        {
            new NpcDailyLife("Life.BaekJeongheon", BaekJeongheon, "Home", Mansion, 1, 7,
                new[] { new NpcStay("Foundation.Work", FoundationPost, Minute(9, 0), Minute(18, 0)) },
                new Dictionary<int, NpcStay[]>
                {
                    // Home at 17:00 on Day 1; at home until 09:00 on Day 2.
                    [1] = new[] { new NpcStay("Foundation.Work", FoundationPost, Minute(9, 0), Minute(16, 4)) },
                    [2] = new[]
                    {
                        new NpcStay("Foundation.Work", FoundationPost, Minute(9, 56), Minute(15, 45)),
                        new NpcStay("Archive.Visit", FormalRecordsContent.ArchivePost, Minute(15, 57), Minute(16, 5)),
                        new NpcStay("Foundation.Work", FoundationPost, Minute(16, 17), Minute(18, 0)),
                    },
                }),
            new NpcDailyLife("Life.BaekSeojin", BaekSeojin, "Home", SeojinHome, 1, 7,
                new[] { new NpcStay("Wildlife.Work", WildlifePost, Minute(9, 0), Minute(18, 0)) },
                new Dictionary<int, NpcStay[]>
                {
                    // Five minutes ahead of 백정헌, so that the two do not walk through the same door inside each other.
                    [1] = new[]
                    {
                        new NpcStay("Wildlife.Work", WildlifePost, Minute(9, 0), Minute(16, 40)),
                        new NpcStay("Mansion.Visit", MansionGuest, Minute(16, 55), Minute(18, 0)),
                    },
                    // The family meeting (ADR-647), leaving five minutes before 백정헌.
                    [2] = new[]
                    {
                        new NpcStay("Mansion.Visit", MansionGuest, Minute(7, 55), Minute(8, 55)),
                        new NpcStay("Wildlife.Work", WildlifePost, Minute(9, 10), Minute(18, 0)),
                    },
                }),
        };

        public static NpcRoutineDefinition[] CreateRoutines()
        {
            var city = MainCityContent.Create();
            var lives = CreateLives();
            var routines = new NpcRoutineDefinition[lives.Length];
            for (var i = 0; i < lives.Length; i++) routines[i] = lives[i].Generate(city, MainCityContent.NpcPace);
            return routines;
        }

        private static int Minute(int hour, int minute) => (hour * 60) + minute;

        private static SitePortal Portal(string id, string a, string b, float x, float z) => new SitePortal(id, a, b, new WorldPosition(x, 0, z));

        private static SiteDefinition Site(string id, DistrictId district, float x0, float z0, float x1, float z1) =>
            new SiteDefinition(id, district, new WorldPosition(x0, -1, z0), new WorldPosition(x1, 4, z1));
    }
}
