using System;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.World;

namespace PastFuture.Application.Content
{
    /// <summary>
    /// Code-defined content of the main scenario so far (ADR-581, ADR-582), until the content pipeline
    /// (ScriptableObject → Content Compiler, Handover 16-17) exists. Builds new immutable definitions on each call; holds
    /// no state.
    /// <para>
    /// Fixed EntityIds (ContentFixed range, 2026-12-05 user decision): the protagonist is 1, the start-room objects of
    /// AB_001~009 are 101~109. Ability IDs, objects and names are GDD 5.1; the bed is not a choice. NPC_002~016 are 2~16
    /// (2026-12-08 user decision, ADR-599, <see cref="MainScenarioCast"/>); 8, 12, 13 and 14 are actors since version 27 10, 15 and 16 since version 28, 3 and 6 since version 29, 5 and 11 since version 30, 7 since version 31 with the reporter 301, 2 since version 32, the others are only reserved.
    /// Initial events: EVT_005~009 with four calls, the departure of a car and EVT_010; EVT_003 and EVT_004 are appointments (EVT_001 is the lifecycle; the other rows are unauthored in
    /// <see cref="MainScenarioEvents"/>, not scheduled, see <see cref="ScheduledEventDefinition"/>).
    /// </para>
    /// <para>
    /// Selection-object masses (M4 step 1, ADR-601, 2026-12-09 user approval): provisional grams, not GDD values; they
    /// exist so the objects are real telekinesis targets (5 kg limit, ADR-583). The initial world declares them; the start
    /// room scene's rigidbodies use the same values. Version 2 added masses; version 3 also authors the player start pose (ADR-602).
    /// Version 5 adds the test mystery of the lane (<see cref="TestMysteryContent"/>, ADR-605): one test resident (TestFixture
    /// id 900501, approved exception), its routine, the note item 900511 and the investigation rules.
    /// Version 6 adds the test shop of the lane (<see cref="TestShopContent"/>, ADR-606): keeper 900502, passerby 900503
    /// and product 900512, the same approved TestFixture exception.
    /// Version 7 (ADR-607) schedules the test accident at Day 2 19:00 (<see cref="TestAccidentContent"/>, not EVT_010) and
    /// lets the keeper attend on Days 1~7 with one wage per game day.
    /// The city (<see cref="MainCityContent"/>, ADR-627) is a derived lookup over authored positions; it seeds no world state,
    /// so it did not change the version.
    /// Version 25 (ADR-634) adds the test bus 900701 between the harbor stop and a test stop in 01, its fares and the way on foot (TestFixture).
    /// Version 24 (ADR-633) adds the test holding cell west of the square, the arrest of a named and seen trespasser, its fine and release.
    /// Version 23 (ADR-632) adds trespass in the shed, its keeper's report and a test officer 900602 who goes to look (TestFixture).
    /// Version 22 (ADR-631) opens the shed's business account and the keeper's wallet and pays the keeper a daily wage (TestFixture).
    /// Version 38 (ADR-654) opens the mansion's living room, adds E_018, 019, 020 and 022 (125~128) and lets 6 and 11 be talked to; 6 keeps E_022 at first.
    /// Version 37 (ADR-653) opens the hospital's record room, adds E_011, 013, 016 and 025 (121~124) and lets 8 be talked to; 8 and 10 keep one each at first.
    /// Version 36 (ADR-652) opens the lodge and a room of the shut facility, adds E_008, 012, 015, 017 and 021 (116~120) and lets 5 be talked to.
    /// Version 35 (ADR-651) lets the keepers of the three shops be talked to and adds E_007 and E_009 (114, 115); 10 keeps E_009 at first.
    /// Version 34 (ADR-650) opens a room of the archive with E_010, puts E_023 (112, 113) in the foundation and adds EVT_009, which destroys E_010.
    /// Version 33 (ADR-649) adds 9, a car on the avenue of 01 and EVT_010 with END_001, and takes the test accident of version 7 out.
    /// Version 32 (ADR-648) adds 2, EVT_006 and EVT_008 and calls that are not answered.
    /// Version 31 (ADR-647) adds the first formal events, EVT_003, 004, 005 and 007, and the days of 7 and a reporter.
    /// Version 30 (ADR-646) adds the street east of the harbor stop, the mountains, the outskirts and the days of 5 and 11.
    /// Version 29 (ADR-645) adds the medical and estate districts, the road to them and the days of 3 and 6.
    /// Version 28 (ADR-644) adds the old town, the coast, the north alley, three shops and their keepers 10, 15 and 16.
    /// Version 27 (ADR-643) adds the residential road, the avenue of 01 and the days of the first formal people: 8, 12, 13 and 14.
    /// Version 26 (ADR-642) adds the protagonist's phone (110) and travel notebook (111) with the formal E_001~004.
    /// Version 21 (ADR-630) moves the shed keeper's home to the lane: NPC walks follow the city's routes at a checked pace.
    /// Version 20 (ADR-629) adds the test shed of the harbor, a facility with hours, a lock and a door, and its keeper (TestFixture).
    /// Version 19 (ADR-624) lets the test resident stop answering at noon, after telling the passerby what it says (TestFixture).
    /// Version 18 (ADR-623) adds the lane recorder and the record card for the camera's recording (TestFixture).
    /// Version 17 (ADR-620) adds the passerby's memo, a third document of the same case (TestFixture).
    /// Version 16 (ADR-619) adds the test investigator, the keeper's log and the case they can prove (TestFixture).
    /// Version 15 (ADR-618) enables the monitor and adds the test lights, camera and breaker (TestFixture).
    /// Version 14 (ADR-617) enables the curtain and adds private moments of the test resident and keeper (TestFixture).
    /// Version 13 (ADR-616) enables the mirror and adds the afterimages of the test resident and passerby (TestFixture).
    /// Version 12 (ADR-615) enables the book and adds the readable memories of the test resident and passerby (TestFixture).
    /// Version 11 (ADR-614) enables the glasses, and the passerby waiting behind the room wall can be seen (TestFixture).
    /// Version 10 (ADR-613) enables the clock: stopping one object's time and its initial effect.
    /// Version 9 (ADR-612) enables the fan and actual directional wind impulses.
    /// Version 8 (ADR-610) enables the paper's actual precognition choice and initial information request.
    /// </para>
    /// </summary>
    public static class MainScenarioContent
    {
        public const string ScenarioId = "PastFuture.Main";
        public const string LoopDefinitionId = "Loop.Main";

        public static readonly ContentVersion Version = new ContentVersion(ScenarioId, 38);

        public static readonly EntityId Protagonist = new EntityId(1);

        public static SessionDefinition CreateSessionDefinition()
        {
            var car = FormalAccidentContent.CreateRun();
            return new SessionDefinition(
                Version,
                new LoopDefinition(LoopDefinitionId, Protagonist, AbilitySelectionPolicy.ChooseOne, CreateAbilities(), CreateInitialEvents(car),
                    new[] { TestMysteryContent.Resident, TestShopContent.Keeper, TestShopContent.Passerby, TestMysteryContent.Investigator, HarborShedContent.Keeper, HarborPoliceContent.Officer, WestCityContent.KangTaeseok, WestCityContent.LeeJunho, WestCityContent.KimSuyeon, WestCityContent.OhMinjae, OldTownCoastContent.JeongMisuk, OldTownCoastContent.ChoiEunju, OldTownCoastContent.JangHyeonwoo, MedicalEstateContent.BaekJeongheon, MedicalEstateContent.BaekSeojin, OuterCityContent.BaekTaesan, OuterCityContent.BaekDohyeon, FormalMeetingsContent.HanJaewook, FormalMeetingsContent.Reporter, FormalContactsContent.YoonHaewon, FormalAccidentContent.ParkJinsu },
                    CreateRoutines(TestMysteryContent.CreateRoutine(), TestShopContent.CreateKeeperRoutine(), TestShopContent.CreatePasserbyRoutine(), TestMysteryContent.CreateInvestigatorRoutine(), HarborShedContent.CreateKeeperRoutine(), HarborPoliceContent.CreateOfficerRoutine()),
                    playerStart:PlayerPose.At(new WorldPosition(0,0.05f,-0.6f)), spatialItems:CreateSpatialItems(),
                    investigation:TestMysteryContent.CreateInvestigation(CreateDocuments(), CreateTopics(), CreateLabels()), commerce:TestShopContent.CreateCommerce(), devices:TestDeviceContent.Create(), city:MainCityContent.Create(),
                    facilities:CreateFacilities(), npcPace:MainCityContent.NpcPace, economy:CreateEconomy(), crime:HarborPoliceContent.Create(), transit:HarborBusContent.Create(),
                    appointments:FormalMeetingsContent.CreateAppointments(), initialClaims:FormalMeetingsContent.CreateInitialClaims(), vehicleRun:car));
        }

        /// <summary>The formal events that are authored as events (ADR-647, ADR-648, ADR-649, ADR-650). The test accident (ADR-607) is no longer one of them.</summary>
        private static ScheduledEventDefinition[] CreateInitialEvents(PastFuture.Domain.Transit.VehicleRunDefinition car)
        {
            var all = new System.Collections.Generic.List<ScheduledEventDefinition>(FormalMeetingsContent.CreateEvents());
            all.AddRange(FormalContactsContent.CreateEvents());
            all.AddRange(FormalRecordsContent.CreateEvents());
            all.AddRange(FormalAccidentContent.CreateEvents(Protagonist, car));
            return all.ToArray();
        }

        /// <summary>The formal records: the start room's (ADR-642), the medical foundation's (ADR-650), the first clues (ADR-651), those of the mountains (ADR-652), of the old case (ADR-653) and of the family business (ADR-654).</summary>
        private static PastFuture.Domain.Investigation.DocumentDefinition[] CreateDocuments()
        {
            var all = new System.Collections.Generic.List<PastFuture.Domain.Investigation.DocumentDefinition>(StartRoomRecordsContent.CreateDocuments(Protagonist));
            all.AddRange(FormalRecordsContent.CreateDocuments());
            all.AddRange(FirstCluesContent.CreateDocuments());
            all.AddRange(MountainCluesContent.CreateDocuments());
            all.AddRange(OldCaseCluesContent.CreateDocuments());
            all.AddRange(FamilyBusinessContent.CreateDocuments());
            return all.ToArray();
        }

        private static PastFuture.Domain.Investigation.DialogueTopicDefinition[] CreateTopics()
        {
            var all = new System.Collections.Generic.List<PastFuture.Domain.Investigation.DialogueTopicDefinition>(FirstCluesContent.CreateTopics());
            all.AddRange(MountainCluesContent.CreateTopics());
            all.AddRange(OldCaseCluesContent.CreateTopics());
            all.AddRange(FamilyBusinessContent.CreateTopics());
            return all.ToArray();
        }

        /// <summary>What the protagonist calls the people it can talk to.</summary>
        private static System.Collections.Generic.IReadOnlyDictionary<EntityId, string> CreateLabels()
        {
            var all = new System.Collections.Generic.Dictionary<EntityId, string>();
            foreach (var labels in new[] { FirstCluesContent.CreateLabels(), MountainCluesContent.CreateLabels(), OldCaseCluesContent.CreateLabels(), FamilyBusinessContent.CreateLabels() })
                foreach (var label in labels) all.Add(label.Key, label.Value);
            return all;
        }

        /// <summary>The shed's accounts and contract (ADR-631) the test police's fine account (ADR-633) and the test bus's fare account (ADR-634).</summary>
        public static PastFuture.Domain.Commerce.EconomyDefinition CreateEconomy()
        {
            var shed = HarborShedContent.CreateEconomy();
            var accounts = new System.Collections.Generic.List<PastFuture.Domain.Commerce.AccountDefinition>(shed.Accounts) { HarborPoliceContent.CreateFineAccount(), HarborBusContent.CreateFareAccount() };
            return new PastFuture.Domain.Commerce.EconomyDefinition(accounts, shed.Contracts);
        }

        /// <summary>The test shed (ADR-629) and the three shops of 03 and 08 (ADR-644).</summary>
        private static PastFuture.Domain.Facilities.FacilityDefinition[] CreateFacilities()
        {
            var all = new System.Collections.Generic.List<PastFuture.Domain.Facilities.FacilityDefinition> { HarborShedContent.Create() };
            all.AddRange(OldTownCoastContent.CreateFacilities());
            return all.ToArray();
        }

        /// <summary>The test NPCs' routines, then those of the formal people (ADR-643, ADR-644, ADR-645, ADR-646).</summary>
        private static PastFuture.Domain.Npcs.NpcRoutineDefinition[] CreateRoutines(params PastFuture.Domain.Npcs.NpcRoutineDefinition[] tests)
        {
            var all = new System.Collections.Generic.List<PastFuture.Domain.Npcs.NpcRoutineDefinition>(tests);
            all.AddRange(WestCityContent.CreateRoutines());
            all.AddRange(OldTownCoastContent.CreateRoutines());
            all.AddRange(MedicalEstateContent.CreateRoutines());
            all.AddRange(OuterCityContent.CreateRoutines());
            all.AddRange(FormalMeetingsContent.CreateRoutines());
            all.AddRange(FormalContactsContent.CreateRoutines());
            all.AddRange(FormalAccidentContent.CreateRoutines());
            return all.ToArray();
        }

        // Greybox initial body centres and sizes, ADR-603. These values seed the world and create the current views.
        public static ItemSpatialDefinition[] CreateSpatialItems()=>new[]
        {
            Spatial(101,-2.3f,0.565f,0.5f,0.12f,0.12f,0.06f),
            Spatial(102,-2.05f,0.52f,0.5f,0.14f,0.03f,0.05f),
            Spatial(103,2.2f,0.92f,0.6f,0.35f,0.03f,0.5f),
            Spatial(104,0.65f,0.775f,1.45f,0.15f,0.04f,0.22f),
            Spatial(105,0.15f,0.955f,1.8f,0.55f,0.4f,0.12f),
            Spatial(106,2.2f,0.445f,-1.3f,0.4f,0.08f,0.5f),
            Spatial(107,-0.15f,0.76f,1.45f,0.21f,0.01f,0.297f),
            Spatial(108,1.3f,0.205f,1.5f,0.3f,0.4f,0.25f),
            Spatial(109,-0.55f,0.815f,1.5f,0.08f,0.12f,0.08f),
            StartRoomRecordsContent.CreatePhoneSpatial(),
            StartRoomRecordsContent.CreateTravelNotebookSpatial(),
            TestMysteryContent.CreateNoteSpatial(),
            TestMysteryContent.CreateLogSpatial(),
            TestMysteryContent.CreateMemoSpatial(),
            TestDeviceContent.CreateCardSpatial(),
            TestShopContent.CreateProductSpatial(),
            FormalRecordsContent.CreateSpatialItems()[0],
            FormalRecordsContent.CreateSpatialItems()[1],
            FirstCluesContent.CreateSpatialItems()[0],
            FirstCluesContent.CreateSpatialItems()[1],
            MountainCluesContent.CreateSpatialItems()[0],
            MountainCluesContent.CreateSpatialItems()[1],
            MountainCluesContent.CreateSpatialItems()[2],
            MountainCluesContent.CreateSpatialItems()[3],
            MountainCluesContent.CreateSpatialItems()[4],
            OldCaseCluesContent.CreateSpatialItems()[0],
            OldCaseCluesContent.CreateSpatialItems()[1],
            OldCaseCluesContent.CreateSpatialItems()[2],
            OldCaseCluesContent.CreateSpatialItems()[3],
            FamilyBusinessContent.CreateSpatialItems()[0],
            FamilyBusinessContent.CreateSpatialItems()[1],
            FamilyBusinessContent.CreateSpatialItems()[2],
            FamilyBusinessContent.CreateSpatialItems()[3]
        };
        private static ItemSpatialDefinition Spatial(long id,float x,float y,float z,float sx,float sy,float sz)=>
            new ItemSpatialDefinition(new EntityId(id),ItemSpatialPose.At(new WorldPosition(x,y,z)),new WorldPosition(sx,sy,sz));

        /// <summary>GDD 5.1 AB_001~009 in ID order, with the provisional selection-object masses in grams (ADR-601).</summary>
        public static AbilityDefinition[] CreateAbilities() => new[]
        {
            Ability("AB_001", 101, "시계", "시간 조작", 300),
            Ability("AB_002", 102, "안경", "투시", 30),
            Ability("AB_003", 103, "거울", "과거 관찰", 2000),
            Ability("AB_004", 104, "책", "기억 탐색", 500),
            Ability("AB_005", 105, "모니터", "전자기기 제어", 4000),
            Ability("AB_006", 106, "커튼", "투명화", 1500),
            Ability("AB_007", 107, "종이", "미래 예지", 5),
            Ability("AB_008", 108, "선풍기", "바람 조작", 3000),
            Ability("AB_009", 109, "연필꽂이", "염력", 300),
        };

        private static AbilityDefinition Ability(string id, long item, string itemName, string abilityName, long grams) =>
            new AbilityDefinition(new AbilityId(id), new EntityId(item), itemName, abilityName, new ItemMass(grams));
    }
}
