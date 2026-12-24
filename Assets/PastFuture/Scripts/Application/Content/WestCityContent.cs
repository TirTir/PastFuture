using PastFuture.Domain.Entities;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Spatial;

namespace PastFuture.Application.Content
{
    /// <summary>
    /// The first formal places and people of the city (M7 step 3-1, ADR-643, 2026-12-24 user approval): the residential road
    /// west of the test lane (02), the avenue of 01 with the protagonist's company, the police station and the crosswalk, and
    /// the days of 강태석, 이준호, 김수연 and 오민재. Greybox; sizes and positions may move by a few metres.
    /// <para>
    /// From GDD 9.2: 강태석 is at the station at 08:00; the two office workers work in the morning and the afternoon; 오민재 goes
    /// out in the afternoon. Every other time here is authored for this step. Nobody can be asked anything yet, no formal event
    /// happens here, and the crosswalk is only the place EVT_010 is planned for. 이준호 works in the same building; the source
    /// does not say that he is a colleague.
    /// </para>
    /// </summary>
    public static class WestCityContent
    {
        public const string RoadSite = "Site.Residential.WestRoad", ApartmentLobbySite = "Site.Residential.WestApartment.Lobby",
            ApartmentUnitsSite = "Site.Residential.WestApartment.Units", NeighbourHomeSite = "Site.Residential.NeighbourHome",
            AvenueEastSite = "Site.Central.Avenue.East", CrosswalkRoadSite = "Site.Central.Avenue.Road", AvenueWestSite = "Site.Central.Avenue.West",
            CompanySite = "Site.Central.Company", PoliceSite = "Site.Central.PoliceStation";
        public const string LaneWestDoor = "Portal.LaneWestDoor", ApartmentDoor = "Portal.WestApartment.Entrance", ApartmentUnitsDoor = "Portal.WestApartment.Units",
            NeighbourDoor = "Portal.NeighbourHome", RoadAvenueEast = "Portal.Avenue.NorthEast", RoadAvenueWest = "Portal.Avenue.NorthWest",
            CrosswalkEast = "Portal.Crosswalk.East", CrosswalkWest = "Portal.Crosswalk.West", CompanyDoor = "Portal.Company", PoliceDoor = "Portal.PoliceStation",
            AvenueStopEast = "Portal.Avenue.SouthEast", AvenueStopWest = "Portal.Avenue.SouthWest";

        public static readonly EntityId KangTaeseok = new EntityId(8), LeeJunho = new EntityId(12), KimSuyeon = new EntityId(13), OhMinjae = new EntityId(14);

        /// <summary>Centre of the 2 m opening in the lane's west wall, between the investigator's corner and the shop counter.</summary>
        public static readonly WorldPosition LaneWestDoorPosition = new WorldPosition(-3, 0, -8);

        /// <summary>The middle of the crosswalk between the company and the police station.</summary>
        public static readonly WorldPosition Crosswalk = new WorldPosition(-304, 0, -63);

        public static readonly WorldPosition KangHome = new WorldPosition(-186, 0, 1), LeeHome = new WorldPosition(-180, 0, 1.5f), KimHome = new WorldPosition(-174, 0, 1),
            OhHome = new WorldPosition(-30, 0, -2);
        // The two office workers walk at the same hours: the home nearer the door goes with the desk farther from it, so they
        // stay about 4 m apart all the way instead of walking inside each other.
        public static readonly WorldPosition KangPost = new WorldPosition(-323, 0, -74), LeePost = new WorldPosition(-282.5f, 0, -58), KimPost = new WorldPosition(-286, 0, -50),
            OhOuting = new WorldPosition(-297, 0, -82);

        // Shared faces belong to the box whose Min they are.
        internal static SiteDefinition[] CreateSites(DistrictId residential, DistrictId central) => new[]
        {
            Site(RoadSite, residential, -314, -11, -3, -5),
            Site(ApartmentLobbySite, residential, -190, -5, -170, -1),
            Site(ApartmentUnitsSite, residential, -190, -1, -170, 3),
            Site(NeighbourHomeSite, residential, -34, -5, -26, 1),
            Site(AvenueEastSite, central, -299, -106, -294, -11),
            Site(CrosswalkRoadSite, central, -309, -106, -299, -11),
            Site(AvenueWestSite, central, -314, -106, -309, -11),
            Site(CompanySite, central, -294, -60, -280, -46),
            Site(PoliceSite, central, -328, -80, -314, -66),
        };

        // The doors of buildings, and the corners into the avenue, are 1 m or more out on the road side: walks are straight lines that know no walls, and a corner on the
        // wall itself would drag a body along it for metres.
        internal static SitePortal[] CreatePortals() => new[]
        {
            new SitePortal(LaneWestDoor, MainCityContent.ResidentialLaneSite, RoadSite, LaneWestDoorPosition),
            new SitePortal(NeighbourDoor, RoadSite, NeighbourHomeSite, new WorldPosition(-30, 0, -6)),
            new SitePortal(ApartmentDoor, RoadSite, ApartmentLobbySite, new WorldPosition(-180, 0, -6)),
            new SitePortal(ApartmentUnitsDoor, ApartmentLobbySite, ApartmentUnitsSite, new WorldPosition(-180, 0, -1)),
            new SitePortal(RoadAvenueEast, RoadSite, AvenueEastSite, new WorldPosition(-296.5f, 0, -9.5f)),
            new SitePortal(RoadAvenueWest, RoadSite, AvenueWestSite, new WorldPosition(-311.5f, 0, -9.5f)),
            new SitePortal(CrosswalkEast, AvenueEastSite, CrosswalkRoadSite, new WorldPosition(-299, 0, -63)),
            new SitePortal(CrosswalkWest, CrosswalkRoadSite, AvenueWestSite, new WorldPosition(-309, 0, -63)),
            new SitePortal(CompanyDoor, AvenueEastSite, CompanySite, new WorldPosition(-295, 0, -53)),
            new SitePortal(PoliceDoor, AvenueWestSite, PoliceSite, new WorldPosition(-313, 0, -73)),
            new SitePortal(AvenueStopEast, AvenueEastSite, MainCityContent.CentralStopSite, new WorldPosition(-296.5f, 0, -106)),
            new SitePortal(AvenueStopWest, AvenueWestSite, MainCityContent.CentralStopSite, new WorldPosition(-311.5f, 0, -106)),
        };

        /// <summary>In id order: 강태석, 이준호, 김수연, 오민재. Day 1~7, like the other routines of Main.</summary>
        public static NpcDailyLife[] CreateLives() => new[]
        {
            Life(KangTaeseok, "KangTaeseok", KangHome, new NpcStay("Police.Work", KangPost, Minute(8, 0), Minute(21, 0))),
            Life(LeeJunho, "LeeJunho", LeeHome, new NpcStay("Office.Work", LeePost, Minute(9, 0), Minute(18, 0))),
            Life(KimSuyeon, "KimSuyeon", KimHome, new NpcStay("Office.Work", KimPost, Minute(9, 0), Minute(18, 0))),
            Life(OhMinjae, "OhMinjae", OhHome, new NpcStay("Outing", OhOuting, Minute(14, 0), Minute(18, 0))),
        };

        public static NpcRoutineDefinition[] CreateRoutines()
        {
            var city = MainCityContent.Create();
            var lives = CreateLives();
            var routines = new NpcRoutineDefinition[lives.Length];
            for (var i = 0; i < lives.Length; i++) routines[i] = lives[i].Generate(city, MainCityContent.NpcPace);
            return routines;
        }

        private static NpcDailyLife Life(EntityId actor, string name, WorldPosition home, params NpcStay[] stays) =>
            new NpcDailyLife("Life." + name, actor, "Home", home, 1, 7, stays);

        private static int Minute(int hour, int minute) => (hour * 60) + minute;

        private static SiteDefinition Site(string id, DistrictId district, float x0, float z0, float x1, float z1) =>
            new SiteDefinition(id, district, new WorldPosition(x0, -1, z0), new WorldPosition(x1, 4, z1));
    }
}
