using System;
using PastFuture.Application.Endings;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.Transit;

namespace PastFuture.Application.Content
{
    /// <summary>
    /// M7 step 4-3 (ADR-649, 2026-12-28 user approval): 박진수 (NPC_009), the car on the avenue of 01 and EVT_010. The source has the
    /// hour, the place and the two people; decided by the user because GDD 17.1 leaves them open: the car strikes whoever is in its
    /// way, it strikes who stands in the middle of the crosswalk at 19:00, it stands at the avenue's north end from Day 1, and he walks to it on
    /// Day 2 and home again afterwards. On the other days he stays at home for now.
    /// <para>
    /// The car runs at 8 m/s. It sets out whether or not anybody is there. Nothing here names the driver or the
    /// car's owner to the player, and having avoided the accident solves nothing.
    /// </para>
    /// </summary>
    public static class FormalAccidentContent
    {
        /// <summary>The closed house of ADR-646. Its data name does not say who lives there.</summary>
        public const string HouseSite = "Site.Outskirts.Home.1", HouseDoor = "Portal.Outskirts.Home.1";
        public const string DepartureId = "Main.Car.Departure";

        /// <summary>The car has no GDD number; 302 is reserved for this step.</summary>
        public static readonly EntityId ParkJinsu = new EntityId(9), Car = new EntityId(302);

        public static readonly WorldPosition House = new WorldPosition(-689, 0, -118);

        /// <summary>The middle of the carriageway; the south end stays clear of the bus stop square.</summary>
        public static readonly WorldPosition CarNorth = new WorldPosition(-304, 0, -13), CarSouth = new WorldPosition(-304, 0, -97);

        /// <summary>84 m at an even 0.4 m a game second: its front meets a person in the middle of the crosswalk at 19:00:00.</summary>
        public static readonly GameTime Departs = GameTime.At(2, 18, 58);
        public static readonly GameDuration RunTime = GameDuration.FromSeconds(210);

        /// <summary>Width, height, length. High enough to hide who sits in it.</summary>
        public static readonly WorldPosition CarSize = new WorldPosition(1.8f, 2, 4);

        public static readonly KnowledgeKey DepartureMemory = new KnowledgeKey(DepartureId);

        /// <summary>One car for a loop definition: its event and its routine speak of the same one.</summary>
        public static VehicleRunDefinition CreateRun() => new VehicleRunDefinition(Car, ParkJinsu, CarNorth, CarSouth, Departs, RunTime, CarSize, DepartureId);

        // Shared faces belong to the box whose Min they are.
        internal static SiteDefinition[] CreateSites(DistrictId outskirts) => new[]
        {
            new SiteDefinition(HouseSite, outskirts, new WorldPosition(-694, -1, -122), new WorldPosition(-684, 4, -114)),
        };

        /// <summary>
        /// The house door, 1 m out on the street side (ADR-643). The car has no kerb of its own: he goes over the crosswalk, because another
        /// way onto the carriageway would be a shortcut that changes the walks of others.
        /// </summary>
        internal static SitePortal[] CreatePortals() => new[]
        {
            new SitePortal(HouseDoor, OuterCityContent.OutskirtsStreetSite, HouseSite, new WorldPosition(-689, 0, -123)),
        };

        /// <summary>At home until the afternoon of Day 2, in the car from 18:30, home again from 19:05.</summary>
        public static NpcRoutineDefinition[] CreateRoutines()
        {
            var city = MainCityContent.Create();
            var there = Walk(city, House, CarNorth);
            var back = Walk(city, CarSouth, House);
            var seated = GameTime.At(2, 18, 30);
            var leaves = GameTime.At(2, 19, 5);
            // The others' last steps end 36 hours after Day 7's last walk; he stays as long.
            var end = GameTime.At(9, 7, 0);
            return new[]
            {
                new NpcRoutineDefinition("Life.ParkJinsu", ParkJinsu, House, new[]
                {
                    new NpcRoutineStep("Car.Wait", new GameTime(seated.Milliseconds - there.Milliseconds), CarNorth, there, GameDuration.FromMinutes(27)),
                    new NpcRoutineStep("Car.Drive", Departs, CarSouth, RunTime, GameDuration.FromMinutes(2)),
                    new NpcRoutineStep("Home", leaves, House, back, new GameDuration(end.Milliseconds - (leaves + back).Milliseconds)),
                }),
            };
        }

        /// <summary>
        /// The departure, only with him in the car and able, and EVT_010. The formal hour is when the car is on the crosswalk;
        /// the event can happen as long as the car moves, so it is due from the first second of the run and waits until the last.
        /// </summary>
        public static ScheduledEventDefinition[] CreateEvents(EntityId protagonist, VehicleRunDefinition run)
        {
            if (run == null) throw new ArgumentNullException(nameof(run));
            var second = GameDuration.FromSeconds(1);
            return new[]
            {
                new ScheduledEventDefinition(DepartureId, run.Departs, conditions: new EventConditionPolicy(
                    new[] { new EventParticipant("driver", run.Driver) },
                    new[] { EventConditionDefinition.Capable("driver.able", "driver"), EventConditionDefinition.Within("driver.at", "driver", run.From, 1) },
                    new[] { EventConditionDefinition.Dead("driver.dead", "driver") },
                    GameDuration.Zero, second, memory: new EventMemory(DepartureMemory, "차를 몰고 출발했다."))),
                new ScheduledEventDefinition(PredestinedDeathService.EventType, run.Departs + second, conditions: new EventConditionPolicy(
                    new[] { new EventParticipant("victim", protagonist), new EventParticipant("driver", run.Driver) },
                    new[] { EventConditionDefinition.Alive("victim.alive", "victim"), EventConditionDefinition.Struck("victim.struck", "victim", run) },
                    Array.Empty<EventConditionDefinition>(),
                    new GameDuration(run.RunTime.Milliseconds - second.Milliseconds), second)),
            };
        }

        private static GameDuration Walk(CityDefinition city, WorldPosition from, WorldPosition to) =>
            city.TryFindWalkingRoute(from, to, out var route) ? MainCityContent.NpcPace.WholeMinutes(route) : throw new InvalidOperationException("There is no way to the car.");
    }
}
