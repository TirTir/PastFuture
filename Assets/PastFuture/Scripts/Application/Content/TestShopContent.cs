using PastFuture.Domain.Commerce;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;

namespace PastFuture.Application.Content
{
    /// <summary>
    /// The M4 vertical slice's minimal town life (ADR-606, 2026-12-10 user approval): a test shop in the residential lane,
    /// its keeper and a passerby. Not story content: ids are in the TestFixture range, names say "테스트". Every time,
    /// position, amount and price here is provisional. The keeper attends from 07:05 until 18:00 on each of Days 1~7
    /// (ADR-607; Day 1 only before). Routines are finite (ADR-593), so the days are authored; after Day 7 the keeper stays
    /// home. The passerby walks on Day 1 only.
    /// </summary>
    public static class TestShopContent
    {
        public static readonly EntityId Keeper = new EntityId(900502);
        public static readonly EntityId Passerby = new EntityId(900503);
        public static readonly EntityId Product = new EntityId(900512);
        public const string KeeperName = "테스트 점원";
        public const string ProductName = "테스트 간식";
        public const long OpeningMoney = 1_000;
        public const long OpeningShopMoney = 100_000;
        public const long Wage = 10_000;
        public const long Price = 5_000;
        public static readonly ItemMass ProductMass = new ItemMass(200);

        /// <summary>Counter at the lane's west wall (StartRoomSceneBuilder "Shop_Counter"); the keeper stands south of it.</summary>
        public static readonly WorldPosition CounterCentre = new WorldPosition(-2.5f, 0.45f, -11.8f);
        public static readonly WorldPosition CounterSize = new WorldPosition(0.8f, 0.9f, 1.6f);
        public static readonly WorldPosition KeeperPost = new WorldPosition(-2.4f, 0, -13.3f);
        public static readonly WorldPosition Workplace = new WorldPosition(-1.4f, 0, -12.6f);
        public static readonly WorldPosition ProductPosition = new WorldPosition(-2.3f, 0.96f, -11.8f);
        public static readonly WorldPosition ProductSize = new WorldPosition(0.2f, 0.12f, 0.2f);
        // The walk stays on the east side: an NPC view pushes the player, so it must not cross the workplace.
        public static readonly WorldPosition KeeperHome = new WorldPosition(-2.4f, 0, -30f);
        public static readonly WorldPosition PasserbySouth = new WorldPosition(1.2f, 0, -30f);
        public static readonly WorldPosition PasserbyNorth = new WorldPosition(1.2f, 0, -5f);

        public static readonly GameTime KeeperLeavesHome = GameTime.At(1, 7, 3);
        public static readonly GameTime ShopCloses = GameTime.At(1, 18, 0);

        /// <summary>The last day the keeper attends (ADR-607).</summary>
        public const int LastWorkDay = 7;

        public static GameTime LeavesHomeOn(int day) => GameTime.At(day, 7, 3);
        public static GameTime ClosesOn(int day) => GameTime.At(day, 18, 0);

        /// <summary>Step indices of the keeper's routine in which it attends the shop: 0, 2, 4, ... one per day.</summary>
        public static int[] PostSteps()
        {
            var steps = new int[LastWorkDay];
            for (var day = 1; day <= LastWorkDay; day++) steps[day - 1] = (day - 1) * 2;
            return steps;
        }

        public static NpcRoutineDefinition CreateKeeperRoutine()
        {
            var travel = new GameDuration(2 * 60_000);
            var steps = new System.Collections.Generic.List<NpcRoutineStep>();
            for (var day = 1; day <= LastWorkDay; day++)
            {
                var leaves = LeavesHomeOn(day);
                var closes = ClosesOn(day);
                steps.Add(new NpcRoutineStep("TestShop.AttendShop", leaves, KeeperPost, travel, closes - (leaves + travel)));
                var home = day < LastWorkDay ? LeavesHomeOn(day + 1) - (closes + travel) : new GameDuration(36L * 60 * 60 * 1000);
                steps.Add(new NpcRoutineStep("TestShop.GoHome", closes, KeeperHome, travel, home));
            }

            return new NpcRoutineDefinition("TestShop.Keeper", Keeper, KeeperHome, steps);
        }

        public static NpcRoutineDefinition CreatePasserbyRoutine() => new NpcRoutineDefinition("TestShop.Passerby", Passerby, PasserbySouth, new[]
        {
            new NpcRoutineStep("TestShop.WalkNorth", GameTime.At(1, 7, 4), PasserbyNorth, new GameDuration(4 * 60_000), new GameDuration(10 * 60_000)),
            new NpcRoutineStep("TestShop.WalkSouth", GameTime.At(1, 7, 20), PasserbySouth, new GameDuration(4 * 60_000), new GameDuration(36L * 60 * 60 * 1000)),
        });

        public static CommerceDefinition CreateCommerce() => new CommerceDefinition(Keeper, PostSteps(), Workplace, 3f, 2.5f,
            new GameDuration(10 * 60_000), Wage, OpeningMoney, OpeningShopMoney,
            new[] { new ProductDefinition(Product, ProductName, ProductMass, Price) });

        public static ItemSpatialDefinition CreateProductSpatial() =>
            new ItemSpatialDefinition(Product, ItemSpatialPose.At(ProductPosition), ProductSize);
    }
}
