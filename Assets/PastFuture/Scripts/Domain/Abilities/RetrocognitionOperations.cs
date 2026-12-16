using System;
using System.Collections.Generic;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Investigation;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Abilities
{
    /// <summary>
    /// Change-set operations of AB_003 (ADR-616). One use shows the newest unseen event that really happened within reach and
    /// is over. An attempt that finds nothing changes nothing and is not a use.
    /// </summary>
    public static class RetrocognitionOperations
    {
        public static WorldOperation Observe(EntityId viewer, IReadOnlyList<AfterimageDefinition> afterimages, CommandId command) =>
            new ObserveOperation(viewer, afterimages, command);

        /// <summary>The initial effect of the choice: the protagonist's own afterimage where the loop began.</summary>
        public static WorldOperation ShowOwnAfterimage(EntityId viewer) => new OwnAfterimageOperation(viewer);

        private static WorldRuleViolation Check(RuntimeWorldState world, EntityId viewer, AbilitySelectionStatus status)
        {
            if (world.Abilities.Selector != viewer)
            {
                return WorldRuleViolation.NotAbilityOwner;
            }

            if (world.Abilities.Selected != RetrocognitionAbility.Id || world.Abilities.Status != status)
            {
                return WorldRuleViolation.AbilityNotAvailable;
            }

            return world.Health.IsDead(viewer) ? WorldRuleViolation.ActorDead : WorldRuleViolation.None;
        }

        private sealed class ObserveOperation : WorldOperation
        {
            private readonly EntityId _viewer;
            private readonly IReadOnlyList<AfterimageDefinition> _afterimages;
            private readonly CommandId _command;

            public ObserveOperation(EntityId viewer, IReadOnlyList<AfterimageDefinition> afterimages, CommandId command)
            {
                if (!command.IsValid)
                {
                    throw new ArgumentException("Seeing an afterimage needs its Command.", nameof(command));
                }

                _viewer = viewer;
                _afterimages = afterimages ?? throw new ArgumentNullException(nameof(afterimages));
                _command = command;
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var violation = Check(world, _viewer, AbilitySelectionStatus.Completed);
                if (violation != WorldRuleViolation.None)
                {
                    return violation;
                }

                if (!InvestigationOperations.TryGetPlayerPosition(world, _viewer, out var feet)
                    || !TryFindNewest(world, context, feet, out var afterimage, out var past))
                {
                    return WorldRuleViolation.NoAfterimageHere;
                }

                // The viewer's own statement about the past, without an observation: it is not a present sighting.
                var id = world.KnowledgeSources.NextClaimId;
                var claim = new ClaimRecord(id, afterimage.Key, afterimage.Text, _viewer, context.Time, KnowledgeTemporalScope.CurrentLoop,
                    MemoryReadingAbility.HazyTime(past.Time), 0, 0, id);
                ClaimOperations.AddClaim(world, context, claim);
                ClaimOperations.LearnClaim(world, context, _viewer, claim, KnowledgeChannel.Ability, KnowledgeVerification.Afterimage);
                var record = new AfterimageRecord(afterimage.Npc, afterimage.Step, past, claim);
                world.Afterimages.Add(record);
                context.RecordUndo(() => world.Afterimages.Remove(record));

                var activations = world.Activations;
                var before = activations.Current;
                var use = new AbilityActivation(before.NextId, RetrocognitionAbility.Id, _viewer, _viewer, context.Time, _command,
                    AbilityActivationStatus.Active, context.Time, AbilityActivationEndReason.None, CommandId.None);
                activations.Set(before.Started(use).Finished(use.Ended(context.Time, AbilityActivationEndReason.InstantUse, _command)));
                context.RecordUndo(() => activations.Set(before));
                context.Emit(WorldEventType.AbilityActivationStarted, _viewer, _viewer);
                context.Emit(WorldEventType.AbilityActivationEnded, _viewer, _viewer);
                return WorldRuleViolation.None;
            }

            /// <summary>Only an arrival that was really recorded at the place counts; a plan or a place left out does not.</summary>
            private bool TryFindNewest(RuntimeWorldState world, WorldOperationContext context, WorldPosition feet,
                out AfterimageDefinition afterimage, out ObservationRecord past)
            {
                afterimage = null;
                past = null;
                foreach (var candidate in _afterimages)
                {
                    if (world.Afterimages.Contains(candidate.Npc, candidate.Step) || !world.Npcs.TryGet(candidate.Npc, out var npc))
                    {
                        continue;
                    }

                    var key = ClaimOperations.ArrivalKey(candidate.Npc, candidate.Step);
                    foreach (var observation in world.KnowledgeSources.Observations)
                    {
                        if (observation.Observer == candidate.Npc && observation.Key == key
                            && Horizontal(feet, observation.Position) <= RetrocognitionAbility.Reach
                            && Horizontal(npc.PositionAt(context.Time), observation.Position) > RetrocognitionAbility.StillThere
                            && (past == null || observation.Time > past.Time))
                        {
                            afterimage = candidate;
                            past = observation;
                        }
                    }
                }

                return afterimage != null;
            }

            private static double Horizontal(WorldPosition a, WorldPosition b)
            {
                var x = (double)a.X - b.X;
                var z = (double)a.Z - b.Z;
                return Math.Sqrt(x * x + z * z);
            }
        }

        private sealed class OwnAfterimageOperation : WorldOperation
        {
            private readonly EntityId _viewer;

            public OwnAfterimageOperation(EntityId viewer) => _viewer = viewer;

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var violation = Check(world, _viewer, AbilitySelectionStatus.ApplyingInitialEffect);
                if (violation != WorldRuleViolation.None)
                {
                    return violation;
                }

                world.Afterimages.SetInitial(context.Time);
                context.RecordUndo(() => world.Afterimages.SetInitial(null));
                return WorldRuleViolation.None;
            }
        }
    }
}
