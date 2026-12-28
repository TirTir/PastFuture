using PastFuture.Domain.Npcs;
using PastFuture.Domain.Spatial;

namespace PastFuture.Application.Content
{
    /// <summary>
    /// The city of the main scenario (M6, ADR-627 and ADR-628). The nine districts, their numbers and names are GDD 7.3;
    /// the id format "District.NN" is provisional because the source has none.
    /// <para>
    /// 02 Residential has the start room and the test lane of the vertical slice (step 1). 05 Harbor, directly south of
    /// Residential on the GDD 7.2 map, has a test road and a test square behind a door at the lane's south end (step 2,
    /// 2026-12-22 user approval). All four are greybox test places, not formal facilities; the 60 m road and 20 m square
    /// are provisional sizes. Step 3 (ADR-629) adds the test shed east of the square, a facility with one door. Site boxes are logical places, independent of Scene and Region.
    /// Step 8 (ADR-634) adds a bus stop south of the square, a road and pavement west and a small stop square in 01 Central.
    /// The first formal places (ADR-643), a residential road west of the lane and the avenue of 01, are in <see cref="WestCityContent"/>;
    /// the old town (03), the coast (08) and the north of 02 (ADR-644) are in <see cref="OldTownCoastContent"/>;
    /// the medical (04) and estate (06) districts (ADR-645) are in <see cref="MedicalEstateContent"/>;
    /// the east of 05, the mountains (07) and the outskirts (09) (ADR-646) are in <see cref="OuterCityContent"/>;
    /// the insides of three closed buildings (ADR-647) are in <see cref="FormalMeetingsContent"/>, that of the guest house (ADR-648) in <see cref="FormalContactsContent"/>,
    /// that of the house of 09 (ADR-649) in <see cref="FormalAccidentContent"/>. Every district has places now.
    /// </para>
    /// </summary>
    public static class MainCityContent
    {
        public const string WorldId = "Haerim";
        public const string StartRoomSite = "Site.Test.StartRoom", ResidentialLaneSite = "Site.Test.ResidentialLane";
        public const string HarborRoadSite = "Site.Test.HarborRoad", HarborSquareSite = "Site.Test.HarborSquare", HarborShedSite = "Site.Test.HarborShed",
            HarborCellSite = "Site.Test.HarborCell", HarborStopSite = "Site.Test.HarborStop", HarborBusRoadSite = "Site.Test.HarborBusRoad",
            CentralStopSite = "Site.Test.CentralStop";
        public const string RoomDoor = "Portal.Test.RoomDoor", LaneSouthDoor = "Portal.Test.LaneSouthDoor", SquareEntrance = "Portal.Test.SquareEntrance",
            ShedDoor = "Portal.Test.ShedDoor", CellDoor = "Portal.Test.CellDoor", SquareSouthDoor = "Portal.Test.SquareSouthDoor", StopRoadEdge = "Portal.Test.StopRoadEdge",
            RoadCentralEdge = "Portal.Test.RoadCentralEdge";

        public static readonly DistrictId Central = new DistrictId("District.01"), Residential = new DistrictId("District.02"),
            OldTown = new DistrictId("District.03"), Medical = new DistrictId("District.04"), Harbor = new DistrictId("District.05"),
            BaekrimEstate = new DistrictId("District.06"), NorthernMountains = new DistrictId("District.07"),
            Seaside = new DistrictId("District.08"), Outskirts = new DistrictId("District.09");

        /// <summary>Centre of the door in the room's south wall (StartRoomSceneBuilder, the region guard of ADR-603).</summary>
        /// <summary>
        /// How fast NPCs of Main walk (ADR-630): generated lives walk 1.4 real metres per second at the default 20x clock, a
        /// human pace on screen. No authored walk may be faster than 6 m/s (a little above the player's 5.5 m/s sprint): the
        /// lane's routines written before the pace walk 2.1~5.5 m/s and were left as they are. Provisional.
        /// </summary>
        public static readonly NpcWalkingPace NpcPace = new NpcWalkingPace(1.4, 20, 6.0);

        public static readonly WorldPosition RoomDoorPosition = new WorldPosition(0.5f, 0, -2.2f);

        /// <summary>Centre of the 2 m door in the lane's south end wall (ADR-628).</summary>
        public static readonly WorldPosition LaneSouthDoorPosition = new WorldPosition(0, 0, -36);

        /// <summary>Where the road opens into the square (ADR-628).</summary>
        public static readonly WorldPosition SquareEntrancePosition = new WorldPosition(0, 0, -96);

        /// <summary>Centre of the test square.</summary>
        public static readonly WorldPosition HarborSquareCentre = new WorldPosition(0, 0, -106);

        public static CityDefinition Create() => new CityDefinition(WorldId,
            new[]
            {
                Connected(Central, 1, "중심 시가지", "Central District"),
                Connected(Residential, 2, "주거지역", "Residential District"),
                Connected(OldTown, 3, "구시가지", "Old Town"),
                Connected(Medical, 4, "의료 구역", "Medical District"),
                Connected(Harbor, 5, "항구", "Harbor District"),
                Connected(BaekrimEstate, 6, "백림 가문 거주지역", "Baekrim Estate"),
                Connected(NorthernMountains, 7, "북쪽 산악 지역", "Northern Mountains"),
                Connected(Seaside, 8, "해안 지역", "Seaside"),
                Connected(Outskirts, 9, "도시 외곽", "Outskirts"),
            },
            With(With(With(With(FormalAccidentContent.CreateSites(Outskirts), FormalContactsContent.CreateSites(Seaside)), FormalMeetingsContent.CreateSites(Residential, OldTown, Outskirts)), With(OuterCityContent.CreateSites(Harbor, BaekrimEstate, NorthernMountains, Outskirts), With(MedicalEstateContent.CreateSites(Medical, BaekrimEstate), With(OldTownCoastContent.CreateSites(Residential, OldTown, Seaside), WestCityContent.CreateSites(Residential, Central))))),
                // Room z from -2.2 (inside) to 2.2; the lane ends at -2.2 (outside), the same split as SliceRegions.At.
                new SiteDefinition(StartRoomSite, Residential, new WorldPosition(-2.7f, -1, -2.2f), new WorldPosition(2.7f, 4, 2.2f)),
                new SiteDefinition(ResidentialLaneSite, Residential, new WorldPosition(-3, -1, -36), new WorldPosition(3, 4, -2.2f)),
                // The road starts where the lane ends (z = -36 belongs to the lane) and opens into the square at z = -96.
                new SiteDefinition(HarborRoadSite, Harbor, new WorldPosition(-3, -1, -96), new WorldPosition(3, 4, -36)),
                new SiteDefinition(HarborSquareSite, Harbor, new WorldPosition(-10, -1, -116), new WorldPosition(10, 4, -96)),
                // ADR-629: the test shed east of the square; x = 10 (the door line) belongs to the shed.
                new SiteDefinition(HarborShedSite, Harbor, HarborShedContent.SiteMin, HarborShedContent.SiteMax),
                // ADR-633: the test cell west of the square; x = -10 (the door line) belongs to the square.
                new SiteDefinition(HarborCellSite, Harbor, HarborPoliceContent.CellMin, HarborPoliceContent.CellMax),
                // ADR-634: the bus stop south of the square, the road west to 01 and the stop square there. Shared faces belong to
                // the box whose Min they are: z = -116 to the square, x = -10 to the harbor stop, x = -294 to the road.
                new SiteDefinition(HarborStopSite, Harbor, HarborBusContent.StopMin, HarborBusContent.StopMax),
                new SiteDefinition(HarborBusRoadSite, Harbor, HarborBusContent.RoadMin, HarborBusContent.RoadMax),
                new SiteDefinition(CentralStopSite, Central, HarborBusContent.CentralMin, HarborBusContent.CentralMax)),
            With(With(With(With(FormalAccidentContent.CreatePortals(), FormalContactsContent.CreatePortals()), FormalMeetingsContent.CreatePortals()), With(OuterCityContent.CreatePortals(), With(MedicalEstateContent.CreatePortals(), With(OldTownCoastContent.CreatePortals(), WestCityContent.CreatePortals())))),
                new SitePortal(RoomDoor, StartRoomSite, ResidentialLaneSite, RoomDoorPosition),
                new SitePortal(LaneSouthDoor, ResidentialLaneSite, HarborRoadSite, LaneSouthDoorPosition),
                new SitePortal(SquareEntrance, HarborRoadSite, HarborSquareSite, SquareEntrancePosition),
                new SitePortal(ShedDoor, HarborSquareSite, HarborShedSite, HarborShedContent.PortalPosition),
                new SitePortal(CellDoor, HarborSquareSite, HarborCellSite, HarborPoliceContent.CellPortalPosition),
                new SitePortal(SquareSouthDoor, HarborSquareSite, HarborStopSite, HarborBusContent.SquareSouthDoor),
                new SitePortal(StopRoadEdge, HarborStopSite, HarborBusRoadSite, HarborBusContent.StopRoadEdge),
                new SitePortal(RoadCentralEdge, HarborBusRoadSite, CentralStopSite, HarborBusContent.RoadCentralEdge)));

        private static T[] With<T>(T[] more, params T[] first)
        {
            var all = new T[first.Length + more.Length];
            first.CopyTo(all, 0);
            more.CopyTo(all, first.Length);
            return all;
        }

        private static DistrictDefinition Connected(DistrictId id, int number, string name, string englishName) =>
            new DistrictDefinition(id, number, name, englishName, DistrictAuthoring.Connected);
    }
}
