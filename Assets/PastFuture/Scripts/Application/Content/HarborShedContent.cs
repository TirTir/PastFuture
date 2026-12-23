using System.Collections.Generic;
using PastFuture.Domain.Commerce;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Facilities;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;

namespace PastFuture.Application.Content
{
    /// <summary>
    /// The test facility of M6 step 3 (ADR-629, 2026-12-22 user approval): a small shed east of the test harbor square with
    /// one door, and its keeper. Not a GDD facility (no 백림해운 or warehouse is made): ids are in the TestFixture range and
    /// names say "테스트". Every time, size and position here is provisional.
    /// <para>
    /// It does business from 08:00 to 19:00 on Days 1~7. Since M6 step 4 (ADR-630) the keeper lives in the residential lane
    /// and walks to work through the lane's south door, the harbor road and the square (<see cref="Life"/>): at the door from
    /// 07:50 (unlocks and opens it), works inside, at the door again from 19:05 (closes and locks it) and walks home. So the
    /// door is open before business starts and after it ends, and stays locked during business if the keeper is late or
    /// hurt: the hours, the lock and who may be inside are separate.
    /// </para>
    /// </summary>
    public static class HarborShedContent
    {
        public static readonly EntityId Facility = new EntityId(900611);
        public static readonly EntityId Keeper = new EntityId(900601);
        public const string Name = "테스트 창고";
        public const string KeeperName = "테스트 창고지기";
        public const int FirstDay = 1, LastDay = 7;
        public const int OpensAtMinute = 8 * 60, ClosesAtMinute = 19 * 60;
        public const int AtDoorToUnlockMinute = 7 * 60 + 50, AtDoorToLockMinute = 19 * 60 + 5;

        /// <summary>Inside the shed: x 10~16.2, z -112~-104 (the square's east wall is its west wall).</summary>
        public static readonly WorldPosition SiteMin = new WorldPosition(10, -1, -112), SiteMax = new WorldPosition(16.2f, 4, -104);

        /// <summary>Centre of the 1.2 m door in the square's east wall at x 10~10.2 (the sliding body).</summary>
        public static readonly WorldPosition DoorCentre = new WorldPosition(10.1f, 1.05f, -108);
        public static readonly WorldPosition DoorSize = new WorldPosition(0.1f, 2.1f, 1.2f);

        /// <summary>The portal between the square and the shed, on the door line (x = 10 is inside the shed).</summary>
        public static readonly WorldPosition PortalPosition = new WorldPosition(10, 0, -108);

        /// <summary>
        /// The keeper's home on the east side of the residential lane (ADR-630), clear of the test resident's spot in front
        /// of the south door (0, -33.5) and of the lane's tables.
        /// </summary>
        public static readonly WorldPosition KeeperHome = new WorldPosition(2.2f, 0, -22);
        public static readonly WorldPosition DoorOutside = new WorldPosition(9, 0, -108);
        public static readonly WorldPosition KeeperPost = new WorldPosition(13.5f, 0, -108);

        /// <summary>Steps per day: 0 unlock at the door, 1 attend inside, 2 lock at the door, 3 home.</summary>
        public const int StepsPerDay = NpcWorkLife.StepsPerDay;

        /// <summary>The keeper's working life: home in the lane, the shed's door and a post inside it, Days 1~7.</summary>
        public static readonly NpcWorkLife Life = new NpcWorkLife("HarborShed.Keeper", Keeper, "HarborShed", KeeperHome, DoorOutside, KeeperPost,
            FirstDay, LastDay, AtDoorToUnlockMinute, AtDoorToLockMinute);

        /// <summary>When the keeper leaves home for work: the whole-minute walk from the lane before 07:50.</summary>
        public static GameTime LeavesHomeOn(int day) => new GameTime(ArrivesToUnlockOn(day).Milliseconds - Life.CommuteTime(MainCityContent.Create(), MainCityContent.NpcPace).Milliseconds);

        public static GameTime ArrivesToUnlockOn(int day) => Life.AtDoorToOpenOn(day);

        public static GameTime ArrivesToLockOn(int day) => Life.AtDoorToCloseOn(day);

        public static FacilityDefinition Create() => Create(Keeper);

        public static FacilityDefinition Create(EntityId keeper)
        {
            var unlock = new List<int>();
            var @lock = new List<int>();
            for (var day = FirstDay; day <= LastDay; day++)
            {
                unlock.Add(Life.OpenStepOn(day));
                @lock.Add(Life.CloseStepOn(day));
            }

            return new FacilityDefinition(Facility, Name, MainCityContent.HarborShedSite,
                new FacilityEntranceDefinition(MainCityContent.ShedDoor, DoorCentre, DoorSize), FirstDay, LastDay, OpensAtMinute, ClosesAtMinute,
                keeper, unlock, @lock);
        }

        /// <summary>The shed's business account, owned by the facility (ADR-631).</summary>
        public const string BusinessAccount = "HarborShed.Business";

        /// <summary>The keeper's own money (ADR-631).</summary>
        public const string KeeperAccount = "HarborShed.Keeper.Wallet";

        public const string Employment = "HarborShed.Keeper.Employment";

        /// <summary>Provisional (ADR-631): enough for three days' wages, so Day 4's wage stays owed.</summary>
        public const long OpeningBusinessBalance = 30_000, DailyWage = 8_000;
        public const int SettleMinute = 20 * 60;

        /// <summary>
        /// The keeper's employment (ADR-631, TestFixture): paid 8,000 won at 20:00 of each working day it actually worked,
        /// from the business account while it can pay.
        /// </summary>
        public static EconomyDefinition CreateEconomy() => new EconomyDefinition(
            new[] { new AccountDefinition(BusinessAccount, Facility, OpeningBusinessBalance), new AccountDefinition(KeeperAccount, Keeper, 0) },
            new[] { new EmploymentDefinition(Employment, Life, BusinessAccount, KeeperAccount, DailyWage, SettleMinute) });

        /// <summary>The keeper's days, made from <see cref="Life"/>. <paramref name="lateBy"/> delays the Day 1 departure (tests only).</summary>
        public static NpcRoutineDefinition CreateKeeperRoutine(GameDuration lateBy = default) =>
            Life.Generate(MainCityContent.Create(), MainCityContent.NpcPace, lateBy);
    }
}
