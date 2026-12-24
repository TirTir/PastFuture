using System;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Content;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;

namespace PastFuture.Tests.EditMode.World
{
    // ADR-628 (M6 step 2). Handover ID 없음. Same source is linked by Unity and headless.
    public sealed class WalkingRouteTests
    {
        private const double Walk = 3.0, Sprint = 5.5, Scale = 20.0; // MovementSettings defaults and GameClock.DefaultScale
        private static readonly DistrictId D = new DistrictId("Test.D");
        private static readonly WorldPosition Start = new WorldPosition(0, 0.05f, -0.6f);

        private static double Planar(WorldPosition a, WorldPosition b) => Math.Sqrt(Math.Pow((double)a.X - b.X, 2) + Math.Pow((double)a.Z - b.Z, 2));

        private static double RoomToSquare() =>
            Planar(Start, MainCityContent.RoomDoorPosition) + Planar(MainCityContent.RoomDoorPosition, MainCityContent.LaneSouthDoorPosition)
            + Planar(MainCityContent.LaneSouthDoorPosition, MainCityContent.SquareEntrancePosition)
            + Planar(MainCityContent.SquareEntrancePosition, MainCityContent.HarborSquareCentre);

        private static SiteDefinition Box(string id, float x0, float x1) => new SiteDefinition(id, D, new WorldPosition(x0, 0, 0), new WorldPosition(x1, 1, 10));

        private static CityDefinition Row(params SitePortal[] portals) => new CityDefinition("W",
            new[] { new DistrictDefinition(D, 1, "d", "d", DistrictAuthoring.Connected) },
            new[] { Box("a", 0, 10), Box("b", 10, 20), Box("c", 20, 30), Box("far", 40, 50) }, portals);

        private static Exception Failure(Func<object> create)
        {
            try { create(); return null; }
            catch (Exception e) { return e; }
        }

        [Test]
        public void MainRoute_FromTheStartRoomToTheHarborSquare_PassesTheThreeDoorsInOrder()
        {
            var city = MainCityContent.Create();
            Assert.That(city.Portals.Select(p => p.Id).Where(p => p.StartsWith("Portal.Test.")), Is.EqualTo(new[] { MainCityContent.CellDoor, MainCityContent.LaneSouthDoor, MainCityContent.RoadCentralEdge, MainCityContent.RoomDoor, MainCityContent.ShedDoor, MainCityContent.SquareEntrance,
                MainCityContent.SquareSouthDoor, MainCityContent.StopRoadEdge }));
            Assert.That(city.TryFindWalkingRoute(Start, MainCityContent.HarborSquareCentre, out var route), Is.True);
            Assert.That(route.Portals, Is.EqualTo(new[] { MainCityContent.RoomDoor, MainCityContent.LaneSouthDoor, MainCityContent.SquareEntrance }));
            Assert.That(route.Sites, Is.EqualTo(new[]
                { MainCityContent.StartRoomSite, MainCityContent.ResidentialLaneSite, MainCityContent.HarborRoadSite, MainCityContent.HarborSquareSite }));
            Assert.That(route.Metres, Is.EqualTo(RoomToSquare()).Within(1e-4));
            Assert.That(route.Metres, Is.InRange(105.0, 106.0), "about 105.5 m with the provisional sizes");
        }

        [Test]
        public void MainRoute_Duration_IsLengthOverSpeedTimesTheClockScale()
        {
            Assert.That(MainCityContent.Create().TryFindWalkingRoute(Start, MainCityContent.HarborSquareCentre, out var route), Is.True);
            var metres = RoomToSquare();
            Assert.That(route.RealSeconds(Walk), Is.EqualTo(metres / Walk).Within(1e-6));
            Assert.That(route.EstimateGameDuration(Walk, Scale).Milliseconds, Is.EqualTo((long)Math.Round(metres / Walk * Scale * 1000)));
            Assert.That(route.EstimateGameDuration(Sprint, Scale).Milliseconds, Is.EqualTo((long)Math.Round(metres / Sprint * Scale * 1000)));
            Assert.That(route.EstimateGameDuration(Walk, 1).Milliseconds, Is.EqualTo((long)Math.Round(metres / Walk * 1000)));
            // Walking: about 35 real seconds and 11.7 game minutes; sprinting about 19 s and 6.4 min.
            Assert.That(route.EstimateGameDuration(Walk, Scale), Is.GreaterThan(GameDuration.FromMinutes(11)).And.LessThan(GameDuration.FromMinutes(12)));
            Assert.That(route.EstimateGameDuration(Sprint, Scale), Is.GreaterThan(GameDuration.FromMinutes(6)).And.LessThan(GameDuration.FromMinutes(7)));
            foreach (var bad in new[] { 0.0, -1.0, double.NaN, double.PositiveInfinity })
            {
                Assert.That(Failure(() => route.EstimateGameDuration(bad, Scale)), Is.TypeOf<ArgumentOutOfRangeException>(), "speed " + bad);
                Assert.That(Failure(() => route.EstimateGameDuration(Walk, bad)), Is.TypeOf<ArgumentOutOfRangeException>(), "scale " + bad);
                Assert.That(Failure(() => route.RealSeconds(bad)), Is.TypeOf<ArgumentOutOfRangeException>(), "real " + bad);
            }
        }

        [Test]
        public void Route_InOneSiteIsStraight_AndTheReverseHasTheSameLength()
        {
            var city = MainCityContent.Create();
            Assert.That(city.TryFindWalkingRoute(new WorldPosition(0, 0, -5), new WorldPosition(2, 0, -30), out var inside), Is.True);
            Assert.That(inside.Portals, Is.Empty);
            Assert.That(inside.Sites, Is.EqualTo(new[] { MainCityContent.ResidentialLaneSite }));
            Assert.That(inside.Metres, Is.EqualTo(Math.Sqrt(4 + 625)).Within(1e-4));

            Assert.That(city.TryFindWalkingRoute(MainCityContent.HarborSquareCentre, Start, out var back), Is.True);
            Assert.That(back.Metres, Is.EqualTo(RoomToSquare()).Within(1e-4));
            Assert.That(back.Portals, Is.EqualTo(new[] { MainCityContent.SquareEntrance, MainCityContent.LaneSouthDoor, MainCityContent.RoomDoor }));
        }

        [Test]
        public void Route_IsFalseOutsideEverySiteOrWithoutAChainOfPortals()
        {
            var city = MainCityContent.Create();
            Assert.That(city.TryFindWalkingRoute(Start, new WorldPosition(0, 0, -130), out var none), Is.False);
            Assert.That(none, Is.Null);
            Assert.That(city.TryFindWalkingRoute(new WorldPosition(50, 0, 0), Start, out _), Is.False);

            var row = Row(new SitePortal("ab", "a", "b", new WorldPosition(10, 0, 5)));
            Assert.That(row.TryFindWalkingRoute(new WorldPosition(1, 0, 5), new WorldPosition(15, 0, 5), out var ab), Is.True);
            Assert.That(ab.Metres, Is.EqualTo(14).Within(1e-4));
            Assert.That(row.TryFindWalkingRoute(new WorldPosition(1, 0, 5), new WorldPosition(25, 0, 5), out _), Is.False, "c has no portal");
            Assert.That(row.TryFindWalkingRoute(new WorldPosition(1, 0, 5), new WorldPosition(45, 0, 5), out _), Is.False, "far is isolated");
        }

        [Test]
        public void Route_ChoosesTheShortestChain_AndCrossesEveryPortalItUses()
        {
            // a-b-c through two doors near z = 9, or a-c through a long direct door: the doors win.
            var city = new CityDefinition("W", new[] { new DistrictDefinition(D, 1, "d", "d", DistrictAuthoring.Connected) },
                new[]
                {
                    new SiteDefinition("a", D, new WorldPosition(0, 0, 0), new WorldPosition(10, 1, 10)),
                    new SiteDefinition("b", D, new WorldPosition(10, 0, 0), new WorldPosition(20, 1, 10)),
                    new SiteDefinition("c", D, new WorldPosition(0, 0, 10), new WorldPosition(20, 1, 40)),
                },
                new[]
                {
                    new SitePortal("ab", "a", "b", new WorldPosition(10, 0, 9)),
                    new SitePortal("bc", "b", "c", new WorldPosition(15, 0, 10)),
                    new SitePortal("ac", "a", "c", new WorldPosition(1, 0, 10)),
                });
            Assert.That(city.TryFindWalkingRoute(new WorldPosition(9, 0, 9), new WorldPosition(16, 0, 12), out var route), Is.True);
            Assert.That(route.Portals, Is.EqualTo(new[] { "ab", "bc" }));
            Assert.That(route.Sites, Is.EqualTo(new[] { "a", "b", "c" }));
            var expected = 1 + Math.Sqrt(25 + 1) + Math.Sqrt(1 + 4);
            Assert.That(route.Metres, Is.EqualTo(expected).Within(1e-4));

            Assert.That(city.TryFindWalkingRoute(new WorldPosition(1, 0, 1), new WorldPosition(1, 0, 20), out var direct), Is.True);
            Assert.That(direct.Portals, Is.EqualTo(new[] { "ac" }));
            Assert.That(direct.Sites, Is.EqualTo(new[] { "a", "c" }));
        }

        [Test]
        public void Route_SettlesEachCrossingAtItsShortestDistance_BeforeGoingOn()
        {
            // Site c is reached early through a far door (a_c_long) and later, shorter, through b (z_b_c). The door on to d
            // (c_d) sorts before z_b_c, so it must wait for the shorter way into c instead of keeping the first one found.
            var city = new CityDefinition("W", new[] { new DistrictDefinition(D, 1, "d", "d", DistrictAuthoring.Connected) },
                new[]
                {
                    new SiteDefinition("a", D, new WorldPosition(0, 0, 0), new WorldPosition(10, 1, 10)),
                    new SiteDefinition("b", D, new WorldPosition(10, 0, 0), new WorldPosition(20, 1, 10)),
                    new SiteDefinition("c", D, new WorldPosition(0, 0, 10), new WorldPosition(20, 1, 20)),
                    new SiteDefinition("d", D, new WorldPosition(0, 0, 20), new WorldPosition(20, 1, 30)),
                },
                new[]
                {
                    new SitePortal("a_b", "a", "b", new WorldPosition(10, 0, 1)),
                    new SitePortal("a_c_long", "a", "c", new WorldPosition(0, 0, 10)),
                    new SitePortal("c_d", "c", "d", new WorldPosition(15, 0, 20)),
                    new SitePortal("z_b_c", "b", "c", new WorldPosition(15, 0, 10)),
                });
            Assert.That(city.TryFindWalkingRoute(new WorldPosition(9, 0, 1), new WorldPosition(15, 0, 25), out var route), Is.True);
            Assert.That(route.Portals, Is.EqualTo(new[] { "a_b", "z_b_c", "c_d" }));
            Assert.That(route.Sites, Is.EqualTo(new[] { "a", "b", "c", "d" }));
            Assert.That(route.Metres, Is.EqualTo(1 + Math.Sqrt(25 + 81) + 10 + 5).Within(1e-4));
        }

        [Test]
        public void Portals_AreRejectedUnlessDistinctBetweenTwoKnownSitesAndInsideOneOfThem()
        {
            Assert.That(Row().Portals, Is.Empty);
            Assert.That(Failure(() => Row(new SitePortal("p", "a", "b", new WorldPosition(10, 0, 5)), new SitePortal("p", "b", "c", new WorldPosition(20, 0, 5)))),
                Is.TypeOf<ArgumentException>(), "duplicate");
            // Inside the known site "a", so only the unknown-site rule can reject it.
            Assert.That(Failure(() => Row(new SitePortal("p", "a", "x", new WorldPosition(5, 0, 5)))), Is.TypeOf<ArgumentException>(), "unknown site");
            Assert.That(Failure(() => Row(new SitePortal("p", "a", "b", new WorldPosition(25, 0, 5)))), Is.TypeOf<ArgumentException>(), "in another site");
            Assert.That(Failure(() => Row(new SitePortal("p", "a", "b", new WorldPosition(35, 0, 5)))), Is.TypeOf<ArgumentException>(), "outside");
            Assert.That(Failure(() => new SitePortal("p", "a", "a", new WorldPosition(5, 0, 5))), Is.TypeOf<ArgumentException>(), "same site");
            Assert.That(Failure(() => new SitePortal(" ", "a", "b", new WorldPosition(5, 0, 5))), Is.TypeOf<ArgumentException>(), "id");
        }
    }
}
