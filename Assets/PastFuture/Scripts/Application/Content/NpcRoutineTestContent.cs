using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Application.Content
{
    /// <summary>Engine-free M3 fixture, never selected by production Bootstrap or assigned a formal story id.</summary>
    public static class NpcRoutineTestContent
    {
        public static readonly EntityId Player = new EntityId(900001);
        public static readonly EntityId FirstNpc = new EntityId(900301);
        public static readonly EntityId SecondNpc = new EntityId(900302);

        public static SessionDefinition CreateSession() => new SessionDefinition(new ContentVersion("PastFuture.Test.NpcRoutines", 1),
            new LoopDefinition("Loop.Test.NpcRoutines", Player, AbilitySelectionPolicy.NotOfferedTestOnly, null, null,
                new[] { FirstNpc, SecondNpc }, new[]
                {
                    new NpcRoutineDefinition("Test.Npc.FirstRoutine", FirstNpc, new WorldPosition(0, 0, 0), new[]
                    {
                        Step("Test.Work", 2000, new WorldPosition(9, 0, 0), 4500, 2500),
                        Step("Test.Rest", 14000, new WorldPosition(9, 0, 6), 3000, 2000),
                    }),
                    new NpcRoutineDefinition("Test.Npc.SecondRoutine", SecondNpc, new WorldPosition(0, 0, 4), new[]
                    {
                        Step("Test.Visit", 4250, new WorldPosition(6, 0, 4), 3000, 4000),
                        Step("Test.Return", 16000, new WorldPosition(0, 0, 4), 5000, 3000),
                    }),
                }));

        private static NpcRoutineStep Step(string activity, long notBefore, WorldPosition destination, long travel, long duration) =>
            new NpcRoutineStep(activity, new GameTime(notBefore), destination, new GameDuration(travel), new GameDuration(duration));
    }
}
