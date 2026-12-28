using System;
using PastFuture.Application.Endings;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;

namespace PastFuture.Application.Content
{
    /// <summary>
    /// The M4 test accident (ADR-607, 2026-12-11 user approval). Test loops only since ADR-649: Main has the real EVT_010. Not GDD EVT_010: no vehicle, driver,
    /// 박진수 or investigation condition is authored, and the formal row stays unscheduled (ADR-599). It is due at the
    /// game rule's accident time, Day 2 19:00 (Handover 1절), and happens only to a living protagonist standing within
    /// <see cref="Radius"/> of <see cref="Point"/> at that instant; otherwise it expires at once and the loop goes on.
    /// The point (the lane's south end) and radius are provisional test values. Nothing marks the point in the scene.
    /// </summary>
    public static class TestAccidentContent
    {
        public const string VictimRole = "victim";
        public static readonly WorldPosition Point = new WorldPosition(0f, 0f, -32f);
        public const float Radius = 3f;
        public static GameTime Time => LoopDefinition.ScheduledAccidentTime;

        public static EventConditionPolicy CreatePolicy(EntityId protagonist) =>
            new EventConditionPolicy(
                new[] { new EventParticipant(VictimRole, protagonist) },
                new[]
                {
                    EventConditionDefinition.Alive("victim.alive", VictimRole),
                    EventConditionDefinition.ProtagonistWithin("victim.at", VictimRole, Point, Radius),
                },
                Array.Empty<EventConditionDefinition>(),
                GameDuration.Zero,
                GameDuration.FromSeconds(1));

        public static ScheduledEventDefinition Create(EntityId protagonist) =>
            new ScheduledEventDefinition(TestAccidentService.EventType, Time, conditions: CreatePolicy(protagonist));
    }
}
