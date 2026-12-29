using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Spatial;

namespace PastFuture.Application.Content
{
    /// <summary>
    /// M7 step 3-4 (ADR-646, 2026-12-24 user approval): the street east of the harbor stop (05) with the shipping company, the
    /// road north of the medical street to the mountains (07), the road west of the old town to the outskirts (09), and the days
    /// of 백태산 and 백도현. Greybox; sizes and positions may move by a few metres.
    /// <para>
    /// GDD 9.2 gives only morning, afternoon and evening for both, so every time here is authored, and so is the quay as the
    /// place of 백도현's evening: the source says neither where nor with whom. NPC_009 comes in step 4; nothing in the data says
    /// whose the closed house of 09 is. The warehouse, that house and the station are closed outsides; the
    /// lodge and one room of the shut facility are open since ADR-652 (<see cref="MountainCluesContent"/>). The mountains are flat because walks do not change height. All the new roads are dead ends.
    /// </para>
    /// </summary>
    public static class OuterCityContent
    {
        public const string QuayStreetSite = "Site.Harbor.QuayStreet", ShippingSite = "Site.Harbor.Shipping";
        public const string DohyeonHomeSite = "Site.Estate.Home.2";
        public const string MountainRoadSite = "Site.Mountain.Road", MountainSite = "Site.Mountain.Grounds", LodgeSite = "Site.Mountain.Lodge";
        public const string OutskirtsEntrySite = "Site.Outskirts.Entry", OutskirtsRoadSite = "Site.Outskirts.Road", OutskirtsStreetSite = "Site.Outskirts.Street";
        public const string StopEast = "Portal.Stop.East", ShippingDoor = "Portal.Harbor.Shipping", DohyeonHomeDoor = "Portal.Estate.Home.2",
            MountainRoadSouth = "Portal.Mountain.Road", MountainEntrance = "Portal.Mountain.Entrance", LodgeDoor = "Portal.Mountain.Lodge",
            OldTownWest = "Portal.OldTown.West", OutskirtsRoadEast = "Portal.Outskirts.Road", OutskirtsEntrance = "Portal.Outskirts.Entrance";

        public static readonly EntityId BaekTaesan = new EntityId(5), BaekDohyeon = new EntityId(11);

        public static readonly WorldPosition Lodge = new WorldPosition(-299, 0, 256), Trail = new WorldPosition(-335, 0, 215), Forest = new WorldPosition(-278, 0, 222);
        public static readonly WorldPosition DohyeonHome = new WorldPosition(-508, 0, -80), ShippingPost = new WorldPosition(40, 0, -135), Quay = new WorldPosition(56, 0, -121);

        /// <summary>In front of the closed doors nobody uses.</summary>
        public static readonly WorldPosition ShutFacilityGate = new WorldPosition(-335, 0, 251), StationFront = new WorldPosition(-716, 0, -133);

        // Shared faces belong to the box whose Min they are.
        internal static SiteDefinition[] CreateSites(DistrictId harbor, DistrictId estate, DistrictId mountains, DistrictId outskirts) => new[]
        {
            Site(QuayStreetSite, harbor, 10, -126, 62, -116),
            Site(ShippingSite, harbor, 33, -140, 47, -126),
            Site(DohyeonHomeSite, estate, -511, -83, -505, -77),
            Site(MountainRoadSite, mountains, -326, 70, -318, 200),
            Site(MountainSite, mountains, -345, 200, -265, 252),
            Site(LodgeSite, mountains, -304, 252, -294, 260),
            MountainCluesContent.CreateSite(mountains),
            Site(OutskirtsEntrySite, outskirts, -530, -131, -505, -125),
            Site(OutskirtsRoadSite, outskirts, -670, -131, -530, -125),
            Site(OutskirtsStreetSite, outskirts, -732, -134, -670, -122),
        };

        // Doors and corners are 1 m or more out on the road side (ADR-643): walks are straight lines that know no walls.
        internal static SitePortal[] CreatePortals() => new[]
        {
            Portal(StopEast, MainCityContent.HarborStopSite, QuayStreetSite, 10, -117.7f),
            Portal(ShippingDoor, QuayStreetSite, ShippingSite, 40, -125),
            Portal(DohyeonHomeDoor, MedicalEstateContent.StreetSite, DohyeonHomeSite, -504, -80),
            Portal(MountainRoadSouth, MedicalEstateContent.MedicalStreetSite, MountainRoadSite, -322, 70),
            Portal(MountainEntrance, MountainRoadSite, MountainSite, -322, 200),
            Portal(LodgeDoor, MountainSite, LodgeSite, -299, 251),
            MountainCluesContent.CreatePortal(),
            Portal(OldTownWest, OldTownCoastContent.StreetSite, OutskirtsEntrySite, -504, -128),
            Portal(OutskirtsRoadEast, OutskirtsEntrySite, OutskirtsRoadSite, -530, -128),
            Portal(OutskirtsEntrance, OutskirtsRoadSite, OutskirtsStreetSite, -670, -128),
        };

        /// <summary>In id order: 백태산, 백도현. Day 1~7, like the other routines of Main.</summary>
        public static NpcDailyLife[] CreateLives() => new[]
        {
            new NpcDailyLife("Life.BaekTaesan", BaekTaesan, "Home", Lodge, 1, 7, new[]
            {
                new NpcStay("Trail.Walk", Trail, Minute(8, 0), Minute(10, 0)),
                new NpcStay("Lodge.Rest", Lodge, Minute(10, 15), Minute(12, 45)),
                new NpcStay("Forest.Work", Forest, Minute(13, 0), Minute(16, 0)),
            }),
            // At the quay until 20:00 so that he is nowhere near the crosswalk of 01 at 19:00 (ADR-646).
            new NpcDailyLife("Life.BaekDohyeon", BaekDohyeon, "Home", DohyeonHome, 1, 7, new[]
            {
                new NpcStay("Shipping.Work", ShippingPost, Minute(10, 0), Minute(18, 0)),
                new NpcStay("Quay.Outing", Quay, Minute(18, 10), Minute(20, 0)),
            },
            new Dictionary<int, NpcStay[]>
            {
                // The family meeting (ADR-647), leaving five minutes after 백정헌, who takes the same road.
                [2] = new[]
                {
                    new NpcStay("Mansion.Visit", FormalMeetingsContent.MansionSecondGuest, Minute(7, 50), Minute(9, 5)),
                    new NpcStay("Shipping.Work", ShippingPost, Minute(11, 46), Minute(18, 0)),
                    new NpcStay("Quay.Outing", Quay, Minute(18, 10), Minute(20, 0)),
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
