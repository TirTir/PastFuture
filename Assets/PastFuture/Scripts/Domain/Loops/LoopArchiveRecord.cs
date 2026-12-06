using System;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Health;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Loops
{
    /// <summary>
    /// The final record of one finished loop (Handover 16-15 LoopArchiveRecord, GDD 6.2 "이전 회차 기록", "경험한 ...
    /// 미래 기록"; ADR-585 subset): loop, content, chosen ability, start and final game time, final revision, why it
    /// ended, the death if it was one, and how much the protagonist learned. Milestones, endings, life archive and outcome
    /// snapshots come later. Final records are never changed (16-15 "최종 기록 불변"). Immutable.
    /// </summary>
    public sealed class LoopArchiveRecord
    {
        private LoopArchiveRecord(
            long transitionId,
            SessionId session,
            LoopId loop,
            ContentVersion content,
            AbilityId selectedAbility,
            GameTime startTime,
            GameTime finalTime,
            long finalRevision,
            LoopTerminationReason reason,
            DeathRecord death,
            int knowledgeAcquired)
        {
            TransitionId = transitionId;
            Session = session;
            Loop = loop;
            Content = content;
            SelectedAbility = selectedAbility;
            StartTime = startTime;
            FinalTime = finalTime;
            FinalRevision = finalRevision;
            Reason = reason;
            Death = death;
            KnowledgeAcquired = knowledgeAcquired;
        }

        /// <summary>The transition that finalized the loop.</summary>
        public long TransitionId { get; }

        public SessionId Session { get; }

        public LoopId Loop { get; }

        public ContentVersion Content { get; }

        /// <summary>The ability chosen in the loop, or None if none was chosen.</summary>
        public AbilityId SelectedAbility { get; }

        public GameTime StartTime { get; }

        /// <summary>The effective time of the termination; the world did not go past it.</summary>
        public GameTime FinalTime { get; }

        public long FinalRevision { get; }

        public LoopTerminationReason Reason { get; }

        /// <summary>The protagonist's death, the actual cause recorded (LOOP_T011, T012); null for a restart.</summary>
        public DeathRecord Death { get; }

        /// <summary>How many things the protagonist learned in the loop.</summary>
        public int KnowledgeAcquired { get; }

        /// <summary>Records <paramref name="world"/>, whose termination must have been requested.</summary>
        /// <summary>A record read back from a save (ADR-588). Final records do not change; this only rebuilds one.</summary>
        internal static LoopArchiveRecord Restore(
            long transitionId,
            SessionId session,
            LoopId loop,
            ContentVersion content,
            AbilityId selectedAbility,
            GameTime startTime,
            GameTime finalTime,
            long finalRevision,
            LoopTerminationReason reason,
            DeathRecord death,
            int knowledgeAcquired)
        {
            if (transitionId <= 0 || !session.IsValid || !loop.IsValid || finalRevision < 0 || knowledgeAcquired < 0
                || !Enum.IsDefined(typeof(LoopTerminationReason), reason)
                || (reason == LoopTerminationReason.PlayerDeath) != (death != null))
            {
                throw new ArgumentException("Archive record values are not consistent.");
            }

            return new LoopArchiveRecord(transitionId, session, loop, content, selectedAbility, startTime, finalTime, finalRevision, reason, death, knowledgeAcquired);
        }

        public static LoopArchiveRecord Finalize(long transitionId, RuntimeWorldState world)
        {
            if (world == null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            var termination = world.LoopState.Termination
                              ?? throw new InvalidOperationException($"{world} has not ended; only ended loops are archived.");
            return new LoopArchiveRecord(
                transitionId,
                world.Session,
                world.Loop,
                world.Content,
                world.Abilities.Selected,
                LoopDefinition.StartTime,
                termination.EffectiveTime,
                world.Revision,
                termination.Reason,
                termination.Death,
                world.Knowledge.GetKnowledgeOf(world.LoopState.Protagonist).Count);
        }

        public override string ToString() => $"Archive {Loop} {Reason} @{FinalTime} r{FinalRevision}";
    }
}
