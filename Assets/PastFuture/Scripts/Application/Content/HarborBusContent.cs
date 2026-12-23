using PastFuture.Domain.Commerce;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.Transit;

namespace PastFuture.Application.Content
{
    /// <summary>
    /// The test bus of M6 step 8 (ADR-634, 2026-12-23 user approval): one bus between a stop south of the harbor square (05) and
    /// a small test stop square in 01 중심 시가지, 300 m to the west along one straight road with a pavement beside it. Not a GDD
    /// line, company or terminal: the id is in the TestFixture range and the names say "테스트". Every place, time and fare here
    /// is provisional.
    /// <para>
    /// 30 km/h at the 20x clock covers the 300 m in 36 real seconds, 12 game minutes; walking takes about 100 real seconds, 33
    /// game minutes. It stands 3 minutes at each stop, so each stop has a departure every 30 minutes from 07:30 to 21:00.
    /// </para>
    /// </summary>
    public static class HarborBusContent
    {
        public static readonly EntityId Bus = new EntityId(900701);
        public const string BusName = "테스트 버스", FareAccount = "Transit.TestBus.Fares";
        public const string HarborStop = "Stop.Test.HarborSquare", CentralStop = "Stop.Test.Central";
        public const long Fare = 500;
        public const int FirstDay = 1, LastDay = 7, ServiceStartMinute = 7 * 60 + 30, RoundTrips = 27;

        /// <summary>Site boxes: the harbor stop and the road (05), and the stop square of 01. The road runs along z = -121.2.</summary>
        public static readonly WorldPosition StopMin = new WorldPosition(-10, -1, -126), StopMax = new WorldPosition(10, 4, -116);
        public static readonly WorldPosition RoadMin = new WorldPosition(-294, -1, -126), RoadMax = new WorldPosition(-10, 4, -116);
        public static readonly WorldPosition CentralMin = new WorldPosition(-314, -1, -126), CentralMax = new WorldPosition(-294, 4, -106);

        /// <summary>Centre of the 2 m opening in the square's south wall, and the pavement where the sites meet.</summary>
        public static readonly WorldPosition SquareSouthDoor = new WorldPosition(0, 0, -116), StopRoadEdge = new WorldPosition(-10, 0, -117.7f),
            RoadCentralEdge = new WorldPosition(-294, 0, -117.7f);

        public static TransitDefinition Create() => new TransitDefinition(Bus, BusName,
            Stop(HarborStop, "항구 광장 정류장", MainCityContent.HarborStopSite, -4),
            Stop(CentralStop, "중심 시가지 테스트 정류장", MainCityContent.CentralStopSite, -304),
            new WorldPosition(8, 2.8f, 2.5f), new WorldPosition(0, 0, 0.6f), FirstDay, LastDay, ServiceStartMinute, RoundTrips,
            GameDuration.FromMinutes(3), GameDuration.FromMinutes(12), Fare, FareAccount, 2f);

        /// <summary>Fares leave the protagonist's wallet into this account; nothing is paid out of it yet.</summary>
        public static AccountDefinition CreateFareAccount() => new AccountDefinition(FareAccount, Bus, 0, AccountKind.External);

        private static TransitStop Stop(string id, string name, string site, float x) => new TransitStop(id, name, site,
            new WorldPosition(x, 0, -121.2f), new WorldPosition(x, 0, -119.6f), PlayerPose.At(new WorldPosition(x, 0, -118.2f)));
    }
}
