using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Npcs
{
    /// <summary>
    /// The life of an NPC who keeps a workplace (ADR-630, Handover 16-6 복원 요약 "장기 일정은 실제 직업/주거 … 기반"): a home,
    /// the workplace's door and a post inside, the working days, when to be at the door to open and when to be there again to
    /// close. <see cref="Generate"/> turns it into an ordinary <see cref="NpcRoutineDefinition"/> with the walks the city's
    /// routes and the pace give: nothing new is saved, and the same life always gives the same routine.
    /// <para>
    /// Each working day has four steps: 0 walk from home to the door and open it, 1 work at the post, 2 walk to the door and
    /// close it, 3 walk home and rest until the next working day.
    /// </para>
    /// </summary>
    public sealed class NpcWorkLife
    {
        public const int StepsPerDay = 4;
        public const int OpenStep = 0, WorkStep = 1, CloseStep = 2;
        private static readonly GameDuration Minute = new GameDuration(GameTime.MillisecondsPerMinute);

        public NpcWorkLife(string id, EntityId actor, string activityPrefix, WorldPosition home, WorldPosition door, WorldPosition post,
            int firstDay, int lastDay, int atDoorToOpenMinute, int atDoorToCloseMinute)
        {
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(activityPrefix)) throw new ArgumentException("A life needs an id and activity names.");
            if (!actor.IsValid) throw new ArgumentException("A life needs an actor.", nameof(actor));
            if (firstDay < 1 || lastDay < firstDay) throw new ArgumentException("Working days must be ordered from Day 1.");
            if (atDoorToOpenMinute < 0 || atDoorToCloseMinute >= 24 * 60 || atDoorToCloseMinute <= atDoorToOpenMinute + 2)
                throw new ArgumentException("The door is opened before it is closed, on the same day.");
            Id = id;
            Actor = actor;
            ActivityPrefix = activityPrefix;
            Home = home;
            Door = door;
            Post = post;
            FirstDay = firstDay;
            LastDay = lastDay;
            AtDoorToOpenMinute = atDoorToOpenMinute;
            AtDoorToCloseMinute = atDoorToCloseMinute;
        }

        public string Id { get; }
        public EntityId Actor { get; }
        public string ActivityPrefix { get; }
        public WorldPosition Home { get; }
        public WorldPosition Door { get; }
        public WorldPosition Post { get; }
        public int FirstDay { get; }
        public int LastDay { get; }
        public int AtDoorToOpenMinute { get; }
        public int AtDoorToCloseMinute { get; }

        public GameTime AtDoorToOpenOn(int day) => GameTime.At(day, AtDoorToOpenMinute / 60, AtDoorToOpenMinute % 60);
        public GameTime AtDoorToCloseOn(int day) => GameTime.At(day, AtDoorToCloseMinute / 60, AtDoorToCloseMinute % 60);

        /// <summary>Step index of the opening walk on <paramref name="day"/>.</summary>
        public int OpenStepOn(int day) => ((day - FirstDay) * StepsPerDay) + OpenStep;

        /// <summary>Step index of the work at the post on <paramref name="day"/> (ADR-631 pays for it).</summary>
        public int WorkStepOn(int day) => ((day - FirstDay) * StepsPerDay) + WorkStep;

        /// <summary>Step index of the closing walk on <paramref name="day"/>.</summary>
        public int CloseStepOn(int day) => ((day - FirstDay) * StepsPerDay) + CloseStep;

        /// <summary>The walk from home to the door: its route through the city's portals and its whole-minute time.</summary>
        public GameDuration CommuteTime(CityDefinition city, NpcWalkingPace pace) => Walk(city, pace, Home, Door);

        /// <summary>
        /// The routine of this life. <paramref name="lateBy"/> delays the first day's departure (tests only). Throws when a
        /// position is outside the city's sites or no route joins them.
        /// </summary>
        public NpcRoutineDefinition Generate(CityDefinition city, NpcWalkingPace pace, GameDuration lateBy = default)
        {
            if (city == null) throw new ArgumentNullException(nameof(city));
            if (pace == null) throw new ArgumentNullException(nameof(pace));
            var toWork = Walk(city, pace, Home, Door);
            var toHome = Walk(city, pace, Door, Home);
            var toPost = Walk(city, pace, Door, Post);
            var toDoor = Walk(city, pace, Post, Door);
            var steps = new List<NpcRoutineStep>();
            for (var day = FirstDay; day <= LastDay; day++)
            {
                var atDoor = AtDoorToOpenOn(day);
                var leaves = Before(atDoor, toWork) + (day == FirstDay ? lateBy : GameDuration.Zero);
                steps.Add(new NpcRoutineStep(ActivityPrefix + ".Open", leaves, Door, toWork, Minute));
                var arrives = leaves + toWork;
                var inside = (arrives.Milliseconds > atDoor.Milliseconds ? arrives : atDoor) + Minute;
                var leavesPost = Before(AtDoorToCloseOn(day), toDoor);
                if (leavesPost <= inside + toPost) throw new ArgumentException("The working day is too short for the walks.");
                steps.Add(new NpcRoutineStep(ActivityPrefix + ".Work", inside, Post, toPost, leavesPost - (inside + toPost)));
                steps.Add(new NpcRoutineStep(ActivityPrefix + ".Close", leavesPost, Door, toDoor, Minute));
                var leavesDoor = AtDoorToCloseOn(day) + Minute;
                var home = leavesDoor + toHome;
                var nextLeaves = day < LastDay ? Before(AtDoorToOpenOn(day + 1), toWork) : home + new GameDuration(36L * 60 * GameTime.MillisecondsPerMinute);
                if (nextLeaves <= home) throw new ArgumentException("The night is too short for the walks.");
                var rest = nextLeaves - home;
                steps.Add(new NpcRoutineStep(ActivityPrefix + ".Home", leavesDoor, Home, toHome, rest));
            }

            return new NpcRoutineDefinition(Id, Actor, Home, steps);
        }

        private static GameTime Before(GameTime time, GameDuration duration)
        {
            if (time.Milliseconds < duration.Milliseconds) throw new ArgumentException("A walk would start before the loop.");
            return new GameTime(time.Milliseconds - duration.Milliseconds);
        }

        private static GameDuration Walk(CityDefinition city, NpcWalkingPace pace, WorldPosition from, WorldPosition to)
        {
            if (!city.TryFindWalkingRoute(from, to, out var route)) throw new ArgumentException($"No walking route joins {from} and {to}.");
            return pace.WholeMinutes(route);
        }
    }
}
