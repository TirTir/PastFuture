using System.Collections.Generic;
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
    /// It does business from 08:00 to 19:00 on Days 1~7. The keeper leaves home in the square at 07:45, is at the door from
    /// 07:50 (unlocks and opens it), works inside, is at the door again from 19:05 (closes and locks it) and walks home. So
    /// the door is open before business starts and after it ends, and stays locked during business if the keeper is late
    /// or hurt: the hours, the lock and who may be inside are separate.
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

        /// <summary>Inside the shed: x 10~16.2, z -112~-104 (the square's east wall is its west wall).</summary>
        public static readonly WorldPosition SiteMin = new WorldPosition(10, -1, -112), SiteMax = new WorldPosition(16.2f, 4, -104);

        /// <summary>Centre of the 1.2 m door in the square's east wall at x 10~10.2 (the sliding body).</summary>
        public static readonly WorldPosition DoorCentre = new WorldPosition(10.1f, 1.05f, -108);
        public static readonly WorldPosition DoorSize = new WorldPosition(0.1f, 2.1f, 1.2f);

        /// <summary>The portal between the square and the shed, on the door line (x = 10 is inside the shed).</summary>
        public static readonly WorldPosition PortalPosition = new WorldPosition(10, 0, -108);

        public static readonly WorldPosition KeeperHome = new WorldPosition(-8, 0, -114);
        public static readonly WorldPosition DoorOutside = new WorldPosition(9, 0, -108);
        public static readonly WorldPosition KeeperPost = new WorldPosition(13.5f, 0, -108);

        /// <summary>Steps per day: 0 unlock at the door, 1 attend inside, 2 lock at the door, 3 home.</summary>
        public const int StepsPerDay = 4;

        public static GameTime LeavesHomeOn(int day) => GameTime.At(day, 7, 45);

        public static GameTime ArrivesToUnlockOn(int day) => GameTime.At(day, 7, 50);

        public static GameTime ArrivesToLockOn(int day) => GameTime.At(day, 19, 5);

        public static FacilityDefinition Create() => Create(Keeper);

        public static FacilityDefinition Create(EntityId keeper)
        {
            var unlock = new List<int>();
            var @lock = new List<int>();
            for (var day = FirstDay; day <= LastDay; day++)
            {
                unlock.Add((day - FirstDay) * StepsPerDay);
                @lock.Add((day - FirstDay) * StepsPerDay + 2);
            }

            return new FacilityDefinition(Facility, Name, MainCityContent.HarborShedSite,
                new FacilityEntranceDefinition(MainCityContent.ShedDoor, DoorCentre, DoorSize), FirstDay, LastDay, OpensAtMinute, ClosesAtMinute,
                keeper, unlock, @lock);
        }

        /// <summary>The keeper's days. <paramref name="lateBy"/> delays the arrival to unlock on Day 1 (tests only).</summary>
        public static NpcRoutineDefinition CreateKeeperRoutine(GameDuration lateBy = default)
        {
            var minute = new GameDuration(60_000);
            var steps = new List<NpcRoutineStep>();
            for (var day = FirstDay; day <= LastDay; day++)
            {
                var leaves = LeavesHomeOn(day) + (day == FirstDay ? lateBy : GameDuration.Zero);
                var atDoor = leaves + new GameDuration(5 * 60_000);
                steps.Add(new NpcRoutineStep("HarborShed.Unlock", leaves, DoorOutside, new GameDuration(5 * 60_000), minute));
                var inside = atDoor + minute;
                var leavesPost = GameTime.At(day, 19, 3);
                steps.Add(new NpcRoutineStep("HarborShed.Attend", inside, KeeperPost, minute, leavesPost - (inside + minute)));
                steps.Add(new NpcRoutineStep("HarborShed.Lock", leavesPost, DoorOutside, new GameDuration(2 * 60_000), minute));
                var leavesDoor = ArrivesToLockOn(day) + minute;
                var home = leavesDoor + new GameDuration(5 * 60_000);
                var rest = day < LastDay ? LeavesHomeOn(day + 1) - home : new GameDuration(36L * 60 * 60 * 1000);
                steps.Add(new NpcRoutineStep("HarborShed.GoHome", leavesDoor, KeeperHome, new GameDuration(5 * 60_000), rest));
            }

            return new NpcRoutineDefinition("HarborShed.Keeper", Keeper, KeeperHome, steps);
        }
    }
}
