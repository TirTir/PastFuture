using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Facilities;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Spatial;

namespace PastFuture.Application.Content
{
    /// <summary>
    /// M7 step 3-2 (ADR-644, 2026-12-24 user approval): the old town (03) with a bookshop and a restaurant, the coast (08) with
    /// a café, and the alley to the house in the north of 02. Greybox; sizes and positions may move by a few metres.
    /// <para>
    /// 정미숙, 최은주 and 장현우 keep the three shops like the test shed's keeper does (<see cref="NpcWorkLife"/>): a shop opens
    /// only when its keeper comes to the door. GDD 9.2 gives only morning, afternoon and evening, so every time here is
    /// authored. The shops' entity ids 201~203 are not from the source either. Nothing is sold yet. What the keepers answer is in <see cref="FirstCluesContent"/>.
    /// The other houses are closed outsides; nothing in the game says who lives in them.
    /// </para>
    /// </summary>
    public static class OldTownCoastContent
    {
        public const string AlleySouthSite = "Site.Residential.NorthAlley.South", AlleyNorthSite = "Site.Residential.NorthAlley.North";
        public const string RoadSite = "Site.OldTown.Road", EntrySite = "Site.OldTown.Entry", StreetSite = "Site.OldTown.Street",
            BookshopSite = "Site.OldTown.Bookshop", RestaurantSite = "Site.OldTown.Restaurant", JeongHomeSite = "Site.OldTown.Home.1", JangHomeSite = "Site.OldTown.Home.2";
        public const string CoastRoadNorthSite = "Site.Seaside.Road.North", CoastRoadSite = "Site.Seaside.Road", PromenadeSite = "Site.Seaside.Promenade",
            SandSite = "Site.Seaside.Sand", CafeSite = "Site.Seaside.Cafe", ChoiHomeSite = "Site.Seaside.Home.1";
        public const string AlleyEntrance = "Portal.NorthAlley.Entrance", AlleyMiddle = "Portal.NorthAlley.Middle", StopWest = "Portal.Stop.West",
            OldTownEntrance = "Portal.OldTown.Entrance", StreetCorner = "Portal.OldTown.Street", BookshopDoor = "Portal.OldTown.Bookshop",
            RestaurantDoor = "Portal.OldTown.Restaurant", JeongHomeDoor = "Portal.OldTown.Home.1", JangHomeDoor = "Portal.OldTown.Home.2",
            CoastRoadFork = "Portal.Seaside.Fork", CoastRoadMiddle = "Portal.Seaside.Road", PromenadeEntrance = "Portal.Seaside.Promenade",
            SandWest = "Portal.Seaside.Sand.West", SandEast = "Portal.Seaside.Sand.East", CafeDoor = "Portal.Seaside.Cafe", ChoiHomeDoor = "Portal.Seaside.Home.1";

        public static readonly EntityId JeongMisuk = new EntityId(10), ChoiEunju = new EntityId(15), JangHyeonwoo = new EntityId(16);
        public static readonly EntityId Bookshop = new EntityId(201), Restaurant = new EntityId(202), Cafe = new EntityId(203);
        public const int FirstDay = 1, LastDay = 7;

        /// <summary>In front of the house at the north end of the alley.</summary>
        public static readonly WorldPosition NorthHouse = new WorldPosition(-12, 0, 90);
        public static readonly WorldPosition Beach = new WorldPosition(-310, 0, -265);
        public static readonly WorldPosition JeongHome = new WorldPosition(-508, 0, -97), JangHome = new WorldPosition(-508, 0, -137), ChoiHome = new WorldPosition(-322, 0, -232);

        // The three doors are in west walls, which run along z: the only kind FacilityDoorView can show.
        private static readonly WorldPosition BookshopPortal = new WorldPosition(-497, 0, -104.5f), RestaurantPortal = new WorldPosition(-497, 0, -124.5f),
            CafePortal = new WorldPosition(-290, 0, -240.5f);

        public static readonly NpcWorkLife RestaurantLife = Life("JeongMisuk", JeongMisuk, "Restaurant", JeongHome, RestaurantPortal, Minute(9, 0), Minute(20, 5));
        public static readonly NpcWorkLife CafeLife = Life("ChoiEunju", ChoiEunju, "Cafe", ChoiHome, CafePortal, Minute(8, 50), Minute(20, 5));
        public static readonly NpcWorkLife BookshopLife = Life("JangHyeonwoo", JangHyeonwoo, "Bookshop", JangHome, BookshopPortal, Minute(9, 50), Minute(19, 5));

        // Shared faces belong to the box whose Min they are.
        internal static SiteDefinition[] CreateSites(DistrictId residential, DistrictId oldTown, DistrictId seaside) => new[]
        {
            Site(AlleySouthSite, residential, -14, -5, -10, 3),
            Site(AlleyNorthSite, residential, -14, 3, -10, 96),
            Site(RoadSite, oldTown, -480, -117, -314, -111),
            Site(EntrySite, oldTown, -497, -117, -480, -111),
            Site(StreetSite, oldTown, -505, -142, -497, -92),
            Site(BookshopSite, oldTown, -497, -109, -488, -100),
            Site(RestaurantSite, oldTown, -497, -129, -488, -120),
            Site(JeongHomeSite, oldTown, -511, -100, -505, -94),
            Site(JangHomeSite, oldTown, -511, -140, -505, -134),
            Site(CoastRoadNorthSite, seaside, -334, -126, -328, -117),
            Site(CoastRoadSite, seaside, -334, -235, -328, -126),
            Site(PromenadeSite, seaside, -345, -245, -290, -235),
            Site(SandSite, seaside, -345, -285, -275, -245),
            Site(CafeSite, seaside, -290, -245, -281, -236),
            Site(ChoiHomeSite, seaside, -325, -235, -319, -229),
        };

        internal static SitePortal[] CreatePortals() => new[]
        {
            Portal(AlleyEntrance, WestCityContent.RoadSite, AlleySouthSite, -12, -5),
            Portal(AlleyMiddle, AlleySouthSite, AlleyNorthSite, -12, 3),
            Portal(StopWest, MainCityContent.CentralStopSite, RoadSite, -314, -114),
            Portal(OldTownEntrance, RoadSite, EntrySite, -480, -114),
            Portal(StreetCorner, EntrySite, StreetSite, -497, -114),
            new SitePortal(BookshopDoor, StreetSite, BookshopSite, BookshopPortal),
            new SitePortal(RestaurantDoor, StreetSite, RestaurantSite, RestaurantPortal),
            Portal(JeongHomeDoor, StreetSite, JeongHomeSite, -504, -97),
            Portal(JangHomeDoor, StreetSite, JangHomeSite, -504, -137),
            // 1.5 m out on the road since ADR-647: the first walk from the old town cut the corner of the wall.
            Portal(CoastRoadFork, RoadSite, CoastRoadNorthSite, -331, -115.5f),
            Portal(CoastRoadMiddle, CoastRoadNorthSite, CoastRoadSite, -331, -126),
            Portal(PromenadeEntrance, CoastRoadSite, PromenadeSite, -331, -235),
            Portal(SandWest, PromenadeSite, SandSite, -331, -245),
            Portal(SandEast, PromenadeSite, SandSite, -305, -245),
            new SitePortal(CafeDoor, PromenadeSite, CafeSite, CafePortal),
            Portal(ChoiHomeDoor, PromenadeSite, ChoiHomeSite, -322, -236),
        };

        /// <summary>In id order: 정미숙, 최은주, 장현우.</summary>
        public static NpcWorkLife[] CreateLives() => new[] { RestaurantLife, CafeLife, BookshopLife };

        public static NpcRoutineDefinition[] CreateRoutines()
        {
            var city = MainCityContent.Create();
            var lives = CreateLives();
            var routines = new NpcRoutineDefinition[lives.Length];
            for (var i = 0; i < lives.Length; i++) routines[i] = lives[i].Generate(city, MainCityContent.NpcPace);
            return routines;
        }

        /// <summary>The names are the words of the source; it names none of the shops.</summary>
        public static FacilityDefinition[] CreateFacilities() => new[]
        {
            Shop(Bookshop, "서점", BookshopSite, BookshopDoor, BookshopPortal, BookshopLife, Minute(10, 0), Minute(19, 0)),
            Shop(Restaurant, "식당", RestaurantSite, RestaurantDoor, RestaurantPortal, RestaurantLife, Minute(11, 0), Minute(20, 0)),
            Shop(Cafe, "카페", CafeSite, CafeDoor, CafePortal, CafeLife, Minute(9, 0), Minute(20, 0)),
        };

        /// <summary>A keeper opens and closes from 1 m outside the door and works 6 m inside it.</summary>
        private static NpcWorkLife Life(string name, EntityId actor, string activity, WorldPosition home, WorldPosition door, int opens, int closes) =>
            new NpcWorkLife("Life." + name, actor, activity, home, new WorldPosition(door.X - 1, 0, door.Z), new WorldPosition(door.X + 6, 0, door.Z), FirstDay, LastDay, opens, closes);

        private static FacilityDefinition Shop(EntityId id, string name, string site, string portal, WorldPosition door, NpcWorkLife life, int opens, int closes)
        {
            var unlock = new List<int>();
            var @lock = new List<int>();
            for (var day = FirstDay; day <= LastDay; day++)
            {
                unlock.Add(life.OpenStepOn(day));
                @lock.Add(life.CloseStepOn(day));
            }

            return new FacilityDefinition(id, name, site, new FacilityEntranceDefinition(portal, new WorldPosition(door.X + 0.1f, 1.05f, door.Z), new WorldPosition(0.1f, 2.1f, 1.2f)),
                FirstDay, LastDay, opens, closes, life.Actor, unlock, @lock);
        }

        private static int Minute(int hour, int minute) => (hour * 60) + minute;

        private static SitePortal Portal(string id, string a, string b, float x, float z) => new SitePortal(id, a, b, new WorldPosition(x, 0, z));

        private static SiteDefinition Site(string id, DistrictId district, float x0, float z0, float x1, float z1) =>
            new SiteDefinition(id, district, new WorldPosition(x0, -1, z0), new WorldPosition(x1, 4, z1));
    }
}
