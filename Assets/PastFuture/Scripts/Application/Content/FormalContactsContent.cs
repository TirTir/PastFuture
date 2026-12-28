using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;

namespace PastFuture.Application.Content
{
    /// <summary>
    /// M7 step 4-2 (ADR-648, 2026-12-28 user approval): 윤해원 (NPC_002) in the closed guest house of 08, EVT_006, her calls that
    /// nobody answers, and EVT_008. The source has the hours except 21:05; decided by the user because GDD 17.1 leaves them open:
    /// she writes to 정미숙 that she is safe and at the coast (not where), neither call of Day 1 is answered, and she stays there on
    /// Days 3 to 7 for now.
    /// <para>
    /// From EVT_006 on 한재욱 cannot be reached. That is derived (<see cref="EventConditionKind.ParticipantUnreachable"/>), so it
    /// ends by itself if a later step lets EVT_006 be cancelled. She only learns that nobody answers. Nothing here is shown.
    /// </para>
    /// </summary>
    public static class FormalContactsContent
    {
        public const string GuestHouseSite = "Site.Seaside.GuestHouse", GuestHouseDoor = "Portal.Seaside.GuestHouse";
        public const string OutOfContactId = "EVT_006", NewsId = "EVT_008";

        /// <summary>Calls in vain are no messages: a message fails only when its recipient is dead.</summary>
        public const string FirstCallId = "Main.Call.1", SecondCallId = "Main.Call.2", ThirdCallId = "Main.Call.3", FourthCallId = "Main.Call.4";

        public static readonly EntityId YoonHaewon = new EntityId(2);

        /// <summary>
        /// Upstairs in the closed building that ADR-644 put on the north side of the promenade. Not on the ground floor: there
        /// only a 0.2 m wall hides her, and x-ray sight (ADR-614, 0.5 m) would show somebody. Upstairs the building is solid.
        /// </summary>
        public static readonly WorldPosition GuestHouse = new WorldPosition(-303, 3, -232);

        public static readonly KnowledgeKey OutOfContactMemory = new KnowledgeKey("Main.Event.EVT_006"), News = new KnowledgeKey("Main.Event.EVT_008");

        // Shared faces belong to the box whose Min they are.
        internal static SiteDefinition[] CreateSites(DistrictId seaside) => new[]
        {
            new SiteDefinition(GuestHouseSite, seaside, new WorldPosition(-309, -1, -235), new WorldPosition(-297, 4, -229)),
        };

        internal static SitePortal[] CreatePortals() => new[]
        {
            new SitePortal(GuestHouseDoor, OldTownCoastContent.PromenadeSite, GuestHouseSite, new WorldPosition(-303, 0, -236)),
        };

        /// <summary>She never leaves. A routine needs a step, so one begins in the first night, where she already is.</summary>
        public static NpcRoutineDefinition[] CreateRoutines()
        {
            var begins = GameTime.At(2, 3, 0);
            return new[]
            {
                new NpcRoutineDefinition("Life.YoonHaewon", YoonHaewon, GuestHouse, new[]
                {
                    new NpcRoutineStep("GuestHouse.Stay", begins, GuestHouse, GameDuration.FromMinutes(1),
                        new GameDuration(GameTime.At(9, 7, 0).Milliseconds - begins.Milliseconds - GameTime.MillisecondsPerMinute)),
                }),
            };
        }

        public static ScheduledEventDefinition[] CreateEvents()
        {
            var han = FormalMeetingsContent.HanJaewook;
            return new[]
            {
                Call(FirstCallId, GameTime.At(1, 11, 0), "정미숙이 전화를 받지 않았다."),
                Call(SecondCallId, GameTime.At(1, 14, 0), "한재욱이 전화를 받지 않았다."),
                new ScheduledEventDefinition(OutOfContactId, GameTime.At(1, 21, 0), conditions: new EventConditionPolicy(
                    new[] { new EventParticipant("jaewook", han) },
                    new[] { EventConditionDefinition.Capable("jaewook.able", "jaewook") },
                    new[] { EventConditionDefinition.Dead("jaewook.dead", "jaewook") },
                    GameDuration.FromMinutes(30), GameDuration.FromMinutes(1), memory: new EventMemory(OutOfContactMemory, "한재욱이 연락을 끊었다."))),
                Call(ThirdCallId, GameTime.At(1, 21, 5), "한재욱과 연락이 닿지 않는다.", han),
                Call(FourthCallId, GameTime.At(2, 9, 0), "한재욱과 여전히 연락이 닿지 않는다.", han),
                new ScheduledEventDefinition(NewsId, GameTime.At(2, 12, 0), conditions: new EventConditionPolicy(
                    new[] { new EventParticipant("haewon", YoonHaewon), new EventParticipant("misuk", OldTownCoastContent.JeongMisuk) },
                    new[] { EventConditionDefinition.Capable("haewon.able", "haewon") },
                    new[] { EventConditionDefinition.Dead("haewon.dead", "haewon"), EventConditionDefinition.Dead("misuk.dead", "misuk") },
                    GameDuration.FromMinutes(60), GameDuration.FromMinutes(1),
                    message: new EventMessage("haewon", "misuk", News, "윤해원은 무사하며 해안에 머물고 있다.", GameDuration.FromMinutes(1)))),
            };
        }

        /// <summary>
        /// A call of hers that is not answered, now or never. Without <paramref name="unreachable"/> the user decided that it is
        /// not; with it, it depends on whether that person can be reached.
        /// </summary>
        private static ScheduledEventDefinition Call(string id, GameTime time, string value, EntityId unreachable = default)
        {
            var people = new List<EventParticipant> { new EventParticipant("haewon", YoonHaewon) };
            var needs = new List<EventConditionDefinition> { EventConditionDefinition.Capable("haewon.able", "haewon") };
            if (unreachable.IsValid)
            {
                people.Add(new EventParticipant("called", unreachable));
                needs.Add(EventConditionDefinition.Unreachable("called.unreachable", "called", OutOfContactId));
            }

            return new ScheduledEventDefinition(id, time, conditions: new EventConditionPolicy(people, needs,
                new[] { EventConditionDefinition.Dead("haewon.dead", "haewon") }, GameDuration.Zero, GameDuration.FromMinutes(1),
                memory: new EventMemory(new KnowledgeKey(id), value, "haewon")));
        }
    }
}
