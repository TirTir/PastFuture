using PastFuture.Domain.Crime;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;

namespace PastFuture.Application.Content
{
    /// <summary>
    /// The test crime of M6 step 6 (ADR-632, 2026-12-23 user approval): trespass in the test shed and a test officer who
    /// stands at a post in the harbor square. Not a GDD police force (no 경찰서, detective or real officer is made): the id is in
    /// the TestFixture range and the name says "테스트". Every time, distance and position here is provisional.
    /// <para>
    /// The officer lives on the west side of the residential lane, is at its police box in the square from 07:40 and leaves it
    /// at 20:30 on Days 1~7. The shed keeper who sees a trespasser from inside the shed calls the officer; the call arrives
    /// after 10 minutes. While on duty the officer walks to the shed's door, looks around for 5 minutes and walks back.
    /// </para>
    /// </summary>
    public static class HarborPoliceContent
    {
        public static readonly EntityId Officer = new EntityId(900602);
        public const string OfficerName = "테스트 순경";
        public const int FirstDay = 1, LastDay = 7;
        public const int AtBoxMinute = 7 * 60 + 40, LeavesBoxMinute = 20 * 60 + 30;

        /// <summary>West side of the residential lane, clear of the shop's keeper home (-2.4, -30) and its counter.</summary>
        public static readonly WorldPosition OfficerHome = new WorldPosition(-2.2f, 0, -21);

        /// <summary>The police box in the square's north-west corner, and the post in front of it.</summary>
        public static readonly WorldPosition BoxDoor = new WorldPosition(-8, 0, -100);
        public static readonly WorldPosition Post = new WorldPosition(-8, 0, -104);

        /// <summary>Where the officer looks around: in the square, just outside the shed's door.</summary>
        public static readonly WorldPosition ShedScene = new WorldPosition(8.5f, 0, -107);

        public const float IdentifyDistance = 6f, SpotDistance = 8f;
        public static readonly GameDuration ReportDelay = new GameDuration(10L * GameTime.MillisecondsPerMinute);
        public static readonly GameDuration InspectTime = new GameDuration(5L * GameTime.MillisecondsPerMinute);

        public static readonly NpcWorkLife Life = new NpcWorkLife("Harbor.Officer", Officer, "Harbor.Police", OfficerHome, BoxDoor, Post,
            FirstDay, LastDay, AtBoxMinute, LeavesBoxMinute);

        public static NpcRoutineDefinition CreateOfficerRoutine() => Life.Generate(MainCityContent.Create(), MainCityContent.NpcPace);

        public static CrimeDefinition Create() => new CrimeDefinition(
            new[] { new TrespassDefinition(HarborShedContent.Facility, ShedScene, IdentifyDistance) },
            new PoliceDefinition(Life, ReportDelay, InspectTime, SpotDistance));
    }
}
