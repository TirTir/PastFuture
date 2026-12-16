using System;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Abilities
{
    public enum AbilityActivationStatus
    {
        Active = 1,
        Ended = 2,
    }

    /// <summary>Why an ability activation ended (ADR-583). Stored values; never renumber.</summary>
    public enum AbilityActivationEndReason
    {
        None = 0,

        /// <summary>The actor let go.</summary>
        Released = 1,

        /// <summary>The physics adapter observed the target beyond the ability's range (blocked or pulled away).</summary>
        OutOfRange = 2,

        /// <summary>Someone picked the target up; holding by hand ends telekinetic control.</summary>
        TargetPickedUp = 3,

        /// <summary>An approved one-shot use ended; this does not guarantee a forecast or physical outcome (ADR-610·612).</summary>
        InstantUse = 4,

        /// <summary>The use lasted its full game time (AB_001, ADR-613; AB_002, ADR-614).</summary>
        DurationElapsed = 5,
    }

    /// <summary>
    /// One use of an ability by an actor on a target (Handover 16-9 AbilityActivation subset, ADR-583): id, ability, actor,
    /// target, start time and Command, status, and when, why and by which Command it ended. Domain clock, effect refs,
    /// remaining duration and effect keys come with durations and costs (undecided, Handover 3절 P2). Immutable.
    /// </summary>
    public sealed class AbilityActivation
    {
        internal AbilityActivation(
            long id,
            AbilityId ability,
            EntityId actor,
            EntityId target,
            GameTime startTime,
            CommandId startCommand,
            AbilityActivationStatus status,
            GameTime endTime,
            AbilityActivationEndReason endReason,
            CommandId endCommand)
        {
            Id = id;
            Ability = ability;
            Actor = actor;
            Target = target;
            StartTime = startTime;
            StartCommand = startCommand;
            Status = status;
            EndTime = endTime;
            EndReason = endReason;
            EndCommand = endCommand;
        }

        /// <summary>Increasing per loop, from 1.</summary>
        public long Id { get; }

        public AbilityId Ability { get; }

        public EntityId Actor { get; }

        public EntityId Target { get; }

        public GameTime StartTime { get; }

        /// <summary>The Command that started it (None for system starts).</summary>
        public CommandId StartCommand { get; }

        public AbilityActivationStatus Status { get; }

        public bool IsActive => Status == AbilityActivationStatus.Active;

        /// <summary>Meaningful only when ended.</summary>
        public GameTime EndTime { get; }

        public AbilityActivationEndReason EndReason { get; }

        /// <summary>The Command whose change ended it, if it ended through its own Command; else None.</summary>
        public CommandId EndCommand { get; }

        internal AbilityActivation Ended(GameTime time, AbilityActivationEndReason reason, CommandId command)
        {
            if (!IsActive)
            {
                throw new InvalidOperationException($"Activation {Id} has already ended.");
            }

            return new AbilityActivation(Id, Ability, Actor, Target, StartTime, StartCommand, AbilityActivationStatus.Ended, time, reason, command);
        }

        public override string ToString() =>
            IsActive
                ? $"Activation {Id} {Ability} {Actor}→{Target} since {StartTime}"
                : $"Activation {Id} {Ability} {Actor}→{Target} {StartTime}–{EndTime} ({EndReason})";
    }
}
