using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Npcs
{
    /// <summary>One part of an ordinary day (ADR-643): be at <see cref="Place"/> from one minute of the day to another.</summary>
    public sealed class NpcStay
    {
        public NpcStay(string activity, WorldPosition place, int arriveMinute, int leaveMinute)
        {
            if (string.IsNullOrEmpty(activity)) throw new ArgumentException("A stay needs a name.", nameof(activity));
            if (arriveMinute < 0 || leaveMinute >= 24 * 60 || leaveMinute <= arriveMinute + 1) throw new ArgumentException("A stay ends after it begins, on the same day.");
            Activity = activity;
            Place = place;
            ArriveMinute = arriveMinute;
            LeaveMinute = leaveMinute;
        }

        public string Activity { get; }
        public WorldPosition Place { get; }
        public int ArriveMinute { get; }
        public int LeaveMinute { get; }
    }

    /// <summary>
    /// The life of an NPC who keeps no door (ADR-643; <see cref="NpcWorkLife"/> is for those who do): a home and the stays of
    /// an ordinary day, in order, with other stays for single days that differ (ADR-645). <see cref="Generate"/> turns it into an ordinary <see cref="NpcRoutineDefinition"/>. Walks take the
    /// time the city's routes and the pace give and set out early enough to arrive on time, so nothing new is saved and the
    /// same life always gives the same routine.
    /// <para>
    /// Each day has one step per stay and a last one home. Every activity ends a minute before the next walk sets out: arrivals
    /// are confirmed at heartbeats, and the spare minute keeps those moments from adding up over the days.
    /// </para>
    /// </summary>
    public sealed class NpcDailyLife
    {
        private const long MinuteMs = GameTime.MillisecondsPerMinute;
        private readonly List<NpcStay> _stays;
        private readonly SortedDictionary<int, List<NpcStay>> _otherDays = new SortedDictionary<int, List<NpcStay>>();

        public NpcDailyLife(string id, EntityId actor, string homeActivity, WorldPosition home, int firstDay, int lastDay, IEnumerable<NpcStay> stays,
            IReadOnlyDictionary<int, NpcStay[]> otherDays = null)
        {
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(homeActivity)) throw new ArgumentException("A life needs an id and activity names.");
            if (!actor.IsValid) throw new ArgumentException("A life needs an actor.", nameof(actor));
            if (firstDay < 1 || lastDay < firstDay) throw new ArgumentException("Days must be ordered from Day 1.");
            _stays = new List<NpcStay>(stays ?? throw new ArgumentNullException(nameof(stays)));
            if (_stays.Count == 0 || _stays.Contains(null)) throw new ArgumentException("A day needs at least one stay.", nameof(stays));
            if (otherDays != null)
            {
                foreach (var other in otherDays)
                {
                    if (other.Key < firstDay || other.Key > lastDay) throw new ArgumentException("Another day must be one of the life's days.", nameof(otherDays));
                    if (other.Value == null || other.Value.Length == 0 || Array.IndexOf(other.Value, null) >= 0) throw new ArgumentException("A day needs at least one stay.", nameof(otherDays));
                    _otherDays.Add(other.Key, new List<NpcStay>(other.Value));
                }
            }

            Id = id;
            Actor = actor;
            HomeActivity = homeActivity;
            Home = home;
            FirstDay = firstDay;
            LastDay = lastDay;
        }

        public string Id { get; }
        public EntityId Actor { get; }
        public string HomeActivity { get; }
        public WorldPosition Home { get; }
        public int FirstDay { get; }
        public int LastDay { get; }

        /// <summary>The stays of <paramref name="day"/>: its own when it differs, else the ordinary ones.</summary>
        public IReadOnlyList<NpcStay> StaysOn(int day) => _otherDays.TryGetValue(day, out var other) ? other : _stays;

        /// <summary>Step index of stay <paramref name="stay"/> on <paramref name="day"/>; the day's stay count gives the way home.</summary>
        public int StepOn(int day, int stay)
        {
            var step = stay;
            for (var before = FirstDay; before < day; before++) step += StaysOn(before).Count + 1;
            return step;
        }

        /// <summary>Throws when a walk has no route, would start before the loop, or does not fit between two stays.</summary>
        public NpcRoutineDefinition Generate(CityDefinition city, NpcWalkingPace pace)
        {
            if (city == null) throw new ArgumentNullException(nameof(city));
            if (pace == null) throw new ArgumentNullException(nameof(pace));
            var steps = new List<NpcRoutineStep>();
            for (var day = FirstDay; day <= LastDay; day++)
            {
                var from = Home;
                var stays = StaysOn(day);
                for (var i = 0; i < stays.Count; i++)
                {
                    var stay = stays[i];
                    var walk = Walk(city, pace, from, stay.Place);
                    var leaves = Departure(day, stay, walk);
                    if (i > 0 && leaves < At(day, stays[i - 1].LeaveMinute)) throw new ArgumentException($"There is no time to walk to {stay.Activity}.");
                    steps.Add(new NpcRoutineStep(stay.Activity, leaves, stay.Place, walk,
                        new GameDuration((stay.LeaveMinute - stay.ArriveMinute - 1) * MinuteMs)));
                    from = stay.Place;
                }

                var toHome = Walk(city, pace, from, Home);
                var leavesLast = At(day, stays[stays.Count - 1].LeaveMinute);
                var home = leavesLast + toHome;
                var rest = 36L * 60 * MinuteMs;
                if (day < LastDay)
                {
                    var next = StaysOn(day + 1)[0];
                    rest = Departure(day + 1, next, Walk(city, pace, Home, next.Place)).Milliseconds - home.Milliseconds - MinuteMs;
                    if (rest <= 0) throw new ArgumentException("The night is too short for the walks.");
                }

                steps.Add(new NpcRoutineStep(HomeActivity, leavesLast, Home, toHome, new GameDuration(rest)));
            }

            return new NpcRoutineDefinition(Id, Actor, Home, steps);
        }

        private static GameTime At(int day, int minute) => GameTime.At(day, minute / 60, minute % 60);

        private static GameTime Departure(int day, NpcStay stay, GameDuration walk)
        {
            var arrives = At(day, stay.ArriveMinute);
            if (arrives.Milliseconds < walk.Milliseconds) throw new ArgumentException("A walk would start before the loop.");
            return new GameTime(arrives.Milliseconds - walk.Milliseconds);
        }

        private static GameDuration Walk(CityDefinition city, NpcWalkingPace pace, WorldPosition from, WorldPosition to)
        {
            if (!city.TryFindWalkingRoute(from, to, out var route)) throw new ArgumentException($"No walking route joins {from} and {to}.");
            return pace.WholeMinutes(route);
        }
    }
}
