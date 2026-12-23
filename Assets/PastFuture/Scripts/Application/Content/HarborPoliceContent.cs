using PastFuture.Domain.Commerce;
using PastFuture.Domain.Crime;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Player;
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
    /// <para>
    /// M6 step 7 (ADR-633, 2026-12-23 user approval): a test holding cell west of the square. If the officer, looking around,
    /// sees the protagonist whom the keeper recognised, it walks to where it saw it and arrests it if it is still within 2 m:
    /// a 5,000 won fine from the wallet (recorded unpaid if the wallet cannot pay), the cell for 2 hours, then the door opens.
    /// Not a GDD 경찰서 or 교도소: the cell has no trial, sentence or prison life.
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

        /// <summary>Inside the test cell west of the square: x -14.2~-10.2, z -104~-100 (the square's west wall is its east wall).</summary>
        public static readonly WorldPosition CellMin = new WorldPosition(-14.2f, -1, -104), CellMax = new WorldPosition(-10, 4, -100);

        /// <summary>The 1.2 m cell door in the square's west wall at x -10.2~-10 (closed body), and the portal on the door line.</summary>
        public static readonly WorldPosition CellDoorCentre = new WorldPosition(-10.1f, 1.05f, -102);
        public static readonly WorldPosition CellDoorSize = new WorldPosition(0.1f, 2.1f, 1.2f);
        public static readonly WorldPosition CellPortalPosition = new WorldPosition(-10, 0, -102);

        /// <summary>Where the arrested person is put, facing the door (east).</summary>
        public static readonly PlayerPose Cell = PlayerPose.At(new WorldPosition(-12.6f, 0.05f, -102), 90);

        public const float ArrestDistance = 2f;
        public static readonly GameDuration CustodyTime = new GameDuration(2L * 60 * GameTime.MillisecondsPerMinute);
        public const long Fine = 5_000;
        public const string FineAccount = "Harbor.Police.Fines";

        /// <summary>Where fines go: an outside account of the test police, held in the officer's name (no police organisation exists).</summary>
        public static AccountDefinition CreateFineAccount() => new AccountDefinition(FineAccount, Officer, 0, AccountKind.External);

        public static CustodyDefinition CreateCustody() => new CustodyDefinition(MainCityContent.HarborCellSite, MainCityContent.CellDoor, CellDoorCentre,
            CellDoorSize, Cell, ArrestDistance, CustodyTime, Fine, FineAccount);

        public static CrimeDefinition Create() => new CrimeDefinition(
            new[] { new TrespassDefinition(HarborShedContent.Facility, ShedScene, IdentifyDistance) },
            new PoliceDefinition(Life, ReportDelay, InspectTime, SpotDistance), CreateCustody());
    }
}
