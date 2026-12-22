using PastFuture.Domain.Spatial;

namespace PastFuture.Application.Content
{
    /// <summary>
    /// The city of the main scenario (M6 step 1, ADR-627, 2026-12-22 user approval). The nine districts, their numbers and
    /// names are GDD 7.3; the id format "District.NN" is provisional because the source has none. Only 02 Residential has
    /// sites: the start room and the test lane of the vertical slice (greybox, not formal places). Their boxes equal the
    /// streaming regions of ADR-603 but are logical sites, independent of Scene and Region. The other eight districts are
    /// names only (Unauthored) until a later step authors a place in them.
    /// </summary>
    public static class MainCityContent
    {
        public const string WorldId = "Haerim";
        public const string StartRoomSite = "Site.Test.StartRoom", ResidentialLaneSite = "Site.Test.ResidentialLane";

        public static readonly DistrictId Central = new DistrictId("District.01"), Residential = new DistrictId("District.02"),
            OldTown = new DistrictId("District.03"), Medical = new DistrictId("District.04"), Harbor = new DistrictId("District.05"),
            BaekrimEstate = new DistrictId("District.06"), NorthernMountains = new DistrictId("District.07"),
            Seaside = new DistrictId("District.08"), Outskirts = new DistrictId("District.09");

        public static CityDefinition Create() => new CityDefinition(WorldId,
            new[]
            {
                District(Central, 1, "중심 시가지", "Central District"),
                new DistrictDefinition(Residential, 2, "주거지역", "Residential District", DistrictAuthoring.Connected),
                District(OldTown, 3, "구시가지", "Old Town"),
                District(Medical, 4, "의료 구역", "Medical District"),
                District(Harbor, 5, "항구", "Harbor District"),
                District(BaekrimEstate, 6, "백림 가문 거주지역", "Baekrim Estate"),
                District(NorthernMountains, 7, "북쪽 산악 지역", "Northern Mountains"),
                District(Seaside, 8, "해안 지역", "Seaside"),
                District(Outskirts, 9, "도시 외곽", "Outskirts"),
            },
            new[]
            {
                // Room z from -2.2 (inside) to 2.2; the lane ends at -2.2 (outside), the same split as SliceRegions.At.
                new SiteDefinition(StartRoomSite, Residential, new WorldPosition(-2.7f, -1, -2.2f), new WorldPosition(2.7f, 4, 2.2f)),
                new SiteDefinition(ResidentialLaneSite, Residential, new WorldPosition(-3, -1, -36), new WorldPosition(3, 4, -2.2f)),
            });

        private static DistrictDefinition District(DistrictId id, int number, string name, string englishName) =>
            new DistrictDefinition(id, number, name, englishName, DistrictAuthoring.Unauthored);
    }
}
