using System;
using System.Collections.Generic;
using System.Linq;
using PastFuture.Application.Content;
using PastFuture.Domain.Commerce;
using PastFuture.Domain.Crime;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Facilities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.Transit;
using PastFuture.Domain.World;

namespace PastFuture.Tests.EditMode.City
{
    /// <summary>
    /// A test-only city for the load measurements and long runs of M6 step 9 (ADR-636). Main's own timetables end on Day 7, so a
    /// longer run of Main would measure an empty city. This one keeps the test shed, its keeper, the test officer and the bus
    /// running until <c>lastDay</c> and adds <c>workers</c> NPCs who commute from the lane to the square every day and are paid
    /// for it. Uses the game's own definitions and rules; it is not game content and never reaches Main.
    /// Linked by the headless tests and by Tools/Headless/PastFuture.Load.Headless.
    /// </summary>
    public static class LoadCity
    {
        public const long FirstWorker = 910_000, Wage = 1_000;
        public const string Business = "Load.Business";
        public static readonly EntityId Player = MainScenarioContent.Protagonist;

        /// <summary>In the lane, away from every workplace and from the bus.</summary>
        public static readonly WorldPosition PlayerStart = new WorldPosition(0, 0.05f, -20);

        public static EntityId Worker(int index) => new EntityId(FirstWorker + index);
        public static string Contract(int index) => "Load.Worker." + index + ".Employment";
        public static string Wallet(int index) => "Load.Worker." + index + ".Wallet";

        /// <param name="employed">False leaves the workers commuting without a contract, so the cost of payroll can be told apart.</param>
        public static SessionDefinition Create(int workers, int lastDay, bool employed = true)
        {
            if (workers < 0) throw new ArgumentOutOfRangeException(nameof(workers));
            var city = MainCityContent.Create();
            var pace = MainCityContent.NpcPace;
            var shedLife = Extend(HarborShedContent.Life, lastDay);
            var policeLife = Extend(HarborPoliceContent.Life, lastDay);
            var actors = new List<EntityId> { shedLife.Actor, policeLife.Actor };
            var routines = new List<NpcRoutineDefinition> { shedLife.Generate(city, pace), policeLife.Generate(city, pace) };
            var accounts = new List<AccountDefinition>
            {
                new AccountDefinition(HarborShedContent.BusinessAccount, HarborShedContent.Facility, HarborShedContent.DailyWage * lastDay),
                new AccountDefinition(HarborShedContent.KeeperAccount, HarborShedContent.Keeper, 0),
                HarborPoliceContent.CreateFineAccount(), HarborBusContent.CreateFareAccount(),
            };
            var contracts = new List<EmploymentDefinition>
            {
                new EmploymentDefinition(HarborShedContent.Employment, shedLife, HarborShedContent.BusinessAccount, HarborShedContent.KeeperAccount,
                    HarborShedContent.DailyWage, HarborShedContent.SettleMinute),
            };
            if (workers > 0 && employed) accounts.Add(new AccountDefinition(Business, HarborShedContent.Facility, checked(Wage * workers * lastDay)));
            for (var i = 0; i < workers; i++)
            {
                var life = WorkerLife(i, lastDay);
                actors.Add(life.Actor);
                routines.Add(life.Generate(city, pace));
                if (!employed) continue;
                accounts.Add(new AccountDefinition(Wallet(i), life.Actor, 0));
                contracts.Add(new EmploymentDefinition(Contract(i), life, Business, Wallet(i), Wage, HarborShedContent.SettleMinute));
            }

            var police = HarborPoliceContent.Create();
            return new SessionDefinition(new ContentVersion("Test.LoadCity." + workers + "x" + lastDay + (employed ? "" : ".Unpaid"), 1),
                new LoopDefinition("Test.LoadCity", Player, AbilitySelectionPolicy.ChooseOne, MainScenarioContent.CreateAbilities(), null, actors, routines,
                    playerStart: PlayerPose.At(PlayerStart), city: city, facilities: new[] { Shed(shedLife) }, npcPace: pace,
                    economy: new EconomyDefinition(accounts, contracts),
                    crime: new CrimeDefinition(police.Trespasses,
                        new PoliceDefinition(policeLife, HarborPoliceContent.ReportDelay, HarborPoliceContent.InspectTime, HarborPoliceContent.SpotDistance), police.Custody),
                    transit: Bus(lastDay)));
        }

        /// <summary>Home, door and post spread over the lane and the square; departures spread over an hour.</summary>
        private static NpcWorkLife WorkerLife(int i, int lastDay)
        {
            var home = new WorldPosition(-2.5f + ((i % 11) * 0.5f), 0, -4 - ((i / 11) % 31));
            var door = new WorldPosition(-9 + ((i % 19) * 1f), 0, -98 - ((i / 19) % 8));
            var post = new WorldPosition(door.X, 0, door.Z - 8);
            return new NpcWorkLife("Load.Worker." + i, Worker(i), "Load.Worker", home, door, post, 1, lastDay, (8 * 60) + (i % 60), (18 * 60) + (i % 60));
        }

        private static NpcWorkLife Extend(NpcWorkLife life, int lastDay) => new NpcWorkLife(life.Id, life.Actor, life.ActivityPrefix, life.Home, life.Door, life.Post,
            life.FirstDay, lastDay, life.AtDoorToOpenMinute, life.AtDoorToCloseMinute);

        private static FacilityDefinition Shed(NpcWorkLife life)
        {
            var days = Enumerable.Range(life.FirstDay, life.LastDay - life.FirstDay + 1).ToArray();
            return new FacilityDefinition(HarborShedContent.Facility, HarborShedContent.Name, MainCityContent.HarborShedSite,
                new FacilityEntranceDefinition(MainCityContent.ShedDoor, HarborShedContent.DoorCentre, HarborShedContent.DoorSize), life.FirstDay, life.LastDay,
                HarborShedContent.OpensAtMinute, HarborShedContent.ClosesAtMinute, life.Actor, days.Select(life.OpenStepOn), days.Select(life.CloseStepOn));
        }

        private static TransitDefinition Bus(int lastDay)
        {
            var line = HarborBusContent.Create();
            return new TransitDefinition(line.Bus, line.Name, line.First, line.Second, line.BodySize, line.Seat, line.FirstDay, lastDay, line.ServiceStartMinute,
                line.RoundTrips, line.Dwell, line.RunTime, line.Fare, line.FareAccount, line.BoardDistance);
        }
    }
}
