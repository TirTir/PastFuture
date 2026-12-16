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
    /// Change-set operations of AB_004 (ADR-615). One use gives the protagonist the newest unread experience of one NPC in
    /// reach, as the NPC's recollection. An attempt that finds nothing changes nothing and is not a use.
    /// </summary>
    public static class MemoryReadingOperations
    {
        public static WorldOperation Read(EntityId reader, EntityId npc, IReadOnlyList<MemoryDefinition> memories, CommandId command) =>
            new ReadOperation(reader, npc, memories, command);

        /// <summary>The initial effect of the choice: the old memory left in the chosen object.</summary>
        public static WorldOperation RecallOldMemory(EntityId reader, OldMemoryDefinition memory) => new RecallOperation(reader, memory);

        private static WorldRuleViolation Check(RuntimeWorldState world, EntityId reader, AbilitySelectionStatus status)
        {
            if (world.Abilities.Selector != reader)
            {
                return WorldRuleViolation.NotAbilityOwner;
            }

            if (world.Abilities.Selected != MemoryReadingAbility.Id || world.Abilities.Status != status)
            {
                return WorldRuleViolation.AbilityNotAvailable;
            }

            return world.Health.IsDead(reader) ? WorldRuleViolation.ActorDead : WorldRuleViolation.None;
        }

        private static long Learn(RuntimeWorldState world, WorldOperationContext context, EntityId reader, EntityId owner, KnowledgeKey key,
            string text, KnowledgeTemporalScope scope, long occurrenceTime)
        {
            var id = world.KnowledgeSources.NextClaimId;
            var claim = new ClaimRecord(id, key, text, owner, context.Time, scope, occurrenceTime, 0, 0, id);
            ClaimOperations.AddClaim(world, context, claim);
            ClaimOperations.LearnClaim(world, context, reader, claim, KnowledgeChannel.Ability, KnowledgeVerification.Recalled);
            return id;
        }

        private sealed class ReadOperation : WorldOperation
        {
            private readonly EntityId _reader;
            private readonly EntityId _npc;
            private readonly IReadOnlyList<MemoryDefinition> _memories;
            private readonly CommandId _command;

            public ReadOperation(EntityId reader, EntityId npc, IReadOnlyList<MemoryDefinition> memories, CommandId command)
            {
                if (!command.IsValid)
                {
                    throw new ArgumentException("Reading a memory needs its Command.", nameof(command));
                }

                _reader = reader;
                _npc = npc;
                _memories = memories ?? throw new ArgumentNullException(nameof(memories));
                _command = command;
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var violation = Check(world, _reader, AbilitySelectionStatus.Completed);
                if (violation != WorldRuleViolation.None)
                {
                    return violation;
                }

                if (!world.Npcs.TryGet(_npc, out var state))
                {
                    return WorldRuleViolation.UnknownNpc;
                }

                if (world.Health.IsDead(_npc))
                {
                    return WorldRuleViolation.ActorDead;
                }

                if (!InvestigationOperations.TryGetPlayerPosition(world, _reader, out var feet)
                    || !(Horizontal(feet, state.PositionAt(context.Time)) <= MemoryReadingAbility.Reach))
                {
                    return WorldRuleViolation.MemoryOutOfReach;
                }

                if (!TryFindNewest(world, out var memory, out var experience))
                {
                    return WorldRuleViolation.NoMemoryToRead;
                }

                var claim = Learn(world, context, _reader, _npc, memory.Key, memory.Text, KnowledgeTemporalScope.CurrentLoop,
                    MemoryReadingAbility.HazyTime(experience.Time));
                var record = new MemoryReadRecord(_npc, memory.Step, experience.Id, claim);
                world.MemoryReads.Add(record);
                context.RecordUndo(() => world.MemoryReads.Remove(record));

                var activations = world.Activations;
                var before = activations.Current;
                var use = new AbilityActivation(before.NextId, MemoryReadingAbility.Id, _reader, _npc, context.Time, _command,
                    AbilityActivationStatus.Active, context.Time, AbilityActivationEndReason.None, CommandId.None);
                activations.Set(before.Started(use).Finished(use.Ended(context.Time, AbilityActivationEndReason.InstantUse, _command)));
                context.RecordUndo(() => activations.Set(before));
                context.Emit(WorldEventType.AbilityActivationStarted, _npc, _reader);
                context.Emit(WorldEventType.AbilityActivationEnded, _npc, _reader);
                return WorldRuleViolation.None;
            }

            /// <summary>Only what the NPC itself observed counts; a planned step it never reached is no memory.</summary>
            private bool TryFindNewest(RuntimeWorldState world, out MemoryDefinition memory, out ObservationRecord experience)
            {
                memory = null;
                experience = null;
                foreach (var candidate in _memories)
                {
                    if (candidate.Npc != _npc || world.MemoryReads.Contains(_npc, candidate.Step))
                    {
                        continue;
                    }

                    var key = ClaimOperations.ArrivalKey(_npc, candidate.Step);
                    foreach (var observation in world.KnowledgeSources.Observations)
                    {
                        if (observation.Observer == _npc && observation.Key == key && (experience == null || observation.Time > experience.Time))
                        {
                            memory = candidate;
                            experience = observation;
                        }
                    }
                }

                return memory != null;
            }

            private static double Horizontal(WorldPosition a, WorldPosition b)
            {
                var x = (double)a.X - b.X;
                var z = (double)a.Z - b.Z;
                return Math.Sqrt(x * x + z * z);
            }
        }

        private sealed class RecallOperation : WorldOperation
        {
            private readonly EntityId _reader;
            private readonly OldMemoryDefinition _memory;

            public RecallOperation(EntityId reader, OldMemoryDefinition memory)
            {
                _reader = reader;
                _memory = memory ?? throw new ArgumentNullException(nameof(memory));
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var violation = Check(world, _reader, AbilitySelectionStatus.ApplyingInitialEffect);
                if (violation != WorldRuleViolation.None)
                {
                    return violation;
                }

                if (world.MemoryReads.InitialClaim != 0)
                {
                    return WorldRuleViolation.NoMemoryToRead;
                }

                world.MemoryReads.SetInitial(Learn(world, context, _reader, _memory.Owner, _memory.Key, _memory.Text,
                    KnowledgeTemporalScope.Historical, _memory.OccurrenceTime));
                context.RecordUndo(() => world.MemoryReads.SetInitial(0));
                return WorldRuleViolation.None;
            }
        }
    }
}
