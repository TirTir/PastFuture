using System;
using System.Collections.Generic;
using PastFuture.Application.Loops;
using PastFuture.Domain.Appointments;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;

namespace PastFuture.Application.Content
{
    /// <summary>
    /// M7 step 4-1 (ADR-647, 2026-12-28 user approval): the first formal events, EVT_003, 004, 005 and 007, and the days of
    /// 한재욱 (NPC_007) and of a reporter without a name. Each event happens only when its people are really there.
    /// <para>
    /// EVT_003 and EVT_004 are appointments (ADR-597): what is said reaches only the one who is told. EVT_005 and EVT_007 leave
    /// each participant the memory that they happened; what was said is not authored. Decided by the user because GDD 17.1
    /// leaves them open: the contact of EVT_004 is a reporter of the local paper at the café, 한재욱 hides at the railway
    /// station of 09 out of fear and on his own, and 백서진 and 백도현 come to EVT_007. EVT_006 is not an event yet: he only
    /// goes. Nothing here is shown to the player, who has no way to change it yet except by being nowhere near it.
    /// </para>
    /// </summary>
    public static class FormalMeetingsContent
    {
        public const string HouseSite = "Site.Residential.WestHouse", NewspaperSite = "Site.OldTown.Newspaper", StationSite = "Site.Outskirts.Station";
        public const string HouseDoor = "Portal.WestHouse", NewspaperDoor = "Portal.OldTown.Newspaper", StationDoor = "Portal.Outskirts.Station";
        public const string ReportId = "EVT_003", ContactId = "EVT_004", QuarrelId = "EVT_005", FamilyMeetingId = "EVT_007";

        /// <summary>The reporter has no GDD number; 301 is reserved for this step.</summary>
        public static readonly EntityId HanJaewook = new EntityId(7), Reporter = new EntityId(301);

        public static readonly KnowledgeKey RecordsClaim = new KnowledgeKey("Main.Facility.RecordsDiffer"), DisclosureClaim = new KnowledgeKey("Main.Facility.DisclosurePrepared"),
            QuarrelMemory = new KnowledgeKey("Main.Event.EVT_005"), FamilyMeetingMemory = new KnowledgeKey("Main.Event.EVT_007");

        /// <summary>The closed house kept for NPC_007 in ADR-643, and the insides of two closed buildings.</summary>
        public static readonly WorldPosition House = new WorldPosition(-210, 0, -2), Newspaper = new WorldPosition(-508, 0, -114), Station = new WorldPosition(-716, 0, -138);

        /// <summary>Across from 강태석's place, clear of the counter; and two places by the café's south table.</summary>
        public static readonly WorldPosition PoliceVisitor = new WorldPosition(-320, 0, -74), CafeGuest = new WorldPosition(-287.7f, 0, -241.5f), CafeReporter = new WorldPosition(-285.9f, 0, -242);

        /// <summary>The north side of the residential road near the avenue.</summary>
        public static readonly WorldPosition RoadSide = new WorldPosition(-296, 0, -7.6f);

        /// <summary>The mansion's third place; 백정헌 and the first guest stand 4 m apart on either side.</summary>
        public static readonly WorldPosition MansionSecondGuest = new WorldPosition(-511, 0, 8);

        // Shared faces belong to the box whose Min they are.
        internal static SiteDefinition[] CreateSites(DistrictId residential, DistrictId oldTown, DistrictId outskirts) => new[]
        {
            Site(HouseSite, residential, -213, -5, -207, 1),
            Site(NewspaperSite, oldTown, -511, -117, -505, -111),
            Site(StationSite, outskirts, -720, -142, -712, -134),
        };

        // 1 m out on the road side (ADR-643): walks are straight lines that know no walls.
        internal static SitePortal[] CreatePortals() => new[]
        {
            new SitePortal(HouseDoor, WestCityContent.RoadSite, HouseSite, new WorldPosition(-210, 0, -6)),
            new SitePortal(NewspaperDoor, OldTownCoastContent.StreetSite, NewspaperSite, new WorldPosition(-504, 0, -114)),
            new SitePortal(StationDoor, OuterCityContent.OutskirtsStreetSite, StationSite, new WorldPosition(-716, 0, -133)),
        };

        /// <summary>한재욱, then the reporter. Neither has the same day twice, so they are not <see cref="NpcDailyLife"/>s.</summary>
        public static NpcRoutineDefinition[] CreateRoutines()
        {
            // The others' last steps end 36 hours after Day 7's last walk; these two stay as long.
            var end = GameTime.At(9, 7, 0);
            return new[]
            {
                Routine("Life.HanJaewook", HanJaewook, House, end,
                    ("Police.Visit", PoliceVisitor, GameTime.At(1, 11, 0), true),
                    ("Cafe.Visit", CafeGuest, GameTime.At(1, 14, 0), true),
                    ("Home", House, GameTime.At(1, 14, 30), false),
                    // 강태석 comes home along the same road at the same hour: he stands aside for a moment instead of walking through him.
                    ("Road.Stop", RoadSide, GameTime.At(1, 21, 0), false),
                    ("Station.Stay", Station, GameTime.At(1, 21, 24), false)),
                // Five minutes ahead and behind, so that the two do not walk inside each other.
                Routine("Life.Reporter", Reporter, Newspaper, end,
                    ("Cafe.Visit", CafeReporter, GameTime.At(1, 13, 55), true),
                    ("Newspaper.Work", Newspaper, GameTime.At(1, 14, 35), false)),
            };
        }

        /// <summary>What 한재욱 knows before the loop: one line for each of the two he tells. No evidence and no witness is named.</summary>
        public static InitialClaimDefinition[] CreateInitialClaims() => new[]
        {
            new InitialClaimDefinition(HanJaewook, RecordsClaim, "과거 시설의 기록이 사실과 다르다."),
            new InitialClaimDefinition(HanJaewook, DisclosureClaim, "과거 시설의 기록이 사실과 다르다는 고발이 준비되고 있다."),
        };

        public static AppointmentDefinition[] CreateAppointments() => new[]
        {
            new AppointmentDefinition(ReportId, HanJaewook, WestCityContent.KangTaeseok, Between(PoliceVisitor, WestCityContent.KangPost),
                GameTime.At(1, 11, 0), GameTime.At(1, 13, 0), 2, RecordsClaim, GameDuration.FromMinutes(1)),
            new AppointmentDefinition(ContactId, HanJaewook, Reporter, Between(CafeGuest, CafeReporter),
                GameTime.At(1, 14, 0), GameTime.At(1, 14, 25), 2, DisclosureClaim, GameDuration.FromMinutes(1)),
        };

        public static ScheduledEventDefinition[] CreateEvents() => new[]
        {
            AtTheMansion(QuarrelId, GameTime.At(1, 17, 0), QuarrelMemory, "백정헌과 백서진이 다투었다.",
                ("jeongheon", MedicalEstateContent.BaekJeongheon), ("seojin", MedicalEstateContent.BaekSeojin)),
            AtTheMansion(FamilyMeetingId, GameTime.At(2, 8, 0), FamilyMeetingMemory, "백림 가문이 가족회의를 했다.",
                ("jeongheon", MedicalEstateContent.BaekJeongheon), ("seojin", MedicalEstateContent.BaekSeojin), ("dohyeon", OuterCityContent.BaekDohyeon)),
        };

        /// <summary>
        /// GDD 8.8, only levels 0 (none) and 1 (제보 접수): read from what 강태석 was actually told, never saved. Not for the player.
        /// </summary>
        public static int InvestigationLevel(LoopRuntime loop)
        {
            if (loop == null) throw new ArgumentNullException(nameof(loop));
            foreach (var claim in loop.Knowledge.ForActor(WestCityContent.KangTaeseok).Reader.GetClaims(RecordsClaim))
                if (claim.Speaker == HanJaewook) return 1;
            return 0;
        }

        /// <summary>Waits up to half an hour for everybody to be at the mansion and able; a death among them cancels it.</summary>
        private static ScheduledEventDefinition AtTheMansion(string id, GameTime time, KnowledgeKey memory, string value, params (string Role, EntityId Actor)[] people)
        {
            var participants = new List<EventParticipant>();
            var needs = new List<EventConditionDefinition>();
            var cancels = new List<EventConditionDefinition>();
            foreach (var (role, actor) in people)
            {
                participants.Add(new EventParticipant(role, actor));
                needs.Add(EventConditionDefinition.Capable(role + ".able", role));
                needs.Add(EventConditionDefinition.Within(role + ".at", role, new WorldPosition(-509, 0, 8), 3));
                cancels.Add(EventConditionDefinition.Dead(role + ".dead", role));
            }

            return new ScheduledEventDefinition(id, time, conditions: new EventConditionPolicy(participants, needs, cancels,
                GameDuration.FromMinutes(30), GameDuration.FromMinutes(1), memory: new EventMemory(memory, value)));
        }

        /// <summary>Each step either arrives at its time or leaves at it, and ends a minute before the next one sets out (ADR-643).</summary>
        private static NpcRoutineDefinition Routine(string id, EntityId actor, WorldPosition home, GameTime end, params (string Activity, WorldPosition Place, GameTime Time, bool Arrives)[] stops)
        {
            var city = MainCityContent.Create();
            var walks = new GameDuration[stops.Length];
            var leaves = new GameTime[stops.Length];
            for (var i = 0; i < stops.Length; i++)
            {
                if (!city.TryFindWalkingRoute(i == 0 ? home : stops[i - 1].Place, stops[i].Place, out var route)) throw new InvalidOperationException($"{id} has no way to {stops[i].Activity}.");
                walks[i] = MainCityContent.NpcPace.WholeMinutes(route);
                leaves[i] = stops[i].Arrives ? new GameTime(stops[i].Time.Milliseconds - walks[i].Milliseconds) : stops[i].Time;
            }

            var steps = new List<NpcRoutineStep>();
            for (var i = 0; i < stops.Length; i++)
            {
                var until = i + 1 < stops.Length ? leaves[i + 1].Milliseconds - GameTime.MillisecondsPerMinute : end.Milliseconds;
                steps.Add(new NpcRoutineStep(stops[i].Activity, leaves[i], stops[i].Place, walks[i], new GameDuration(until - (leaves[i] + walks[i]).Milliseconds)));
            }

            return new NpcRoutineDefinition(id, actor, home, steps);
        }

        private static WorldPosition Between(WorldPosition a, WorldPosition b) => new WorldPosition((a.X + b.X) / 2, 0, (a.Z + b.Z) / 2);

        private static SiteDefinition Site(string id, DistrictId district, float x0, float z0, float x1, float z1) =>
            new SiteDefinition(id, district, new WorldPosition(x0, -1, z0), new WorldPosition(x1, 4, z1));
    }
}
