using System;
using System.Collections.Generic;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Loops
{
    /// <summary>
    /// Builds a new candidate world for a loop from its definitions (Handover 16-15 InitialWorldFactory, ADR-581 subset).
    /// The world is always made fresh from the definition, never by cloning or resetting a previous world. Contents so far:
    /// the protagonist (Actor), the start-room selection objects (Items lying in the world), the ability choice and the
    /// initial events. Everything is one system change set at Day 1 07:00, committed on the new world before any
    /// SimulationCoordinator exists: the initial state is not something that happened, so its world events are not
    /// delivered to anyone. Then <see cref="Validate"/> checks the result; a candidate that fails is never returned.
    /// </summary>
    public static class InitialWorldBuilder
    {
        public static RuntimeWorldState Build(SessionId session, LoopId loop, SessionDefinition definition)
        {
            if (definition == null)
            {
                throw new ArgumentNullException(nameof(definition));
            }

            var loopDefinition = definition.Loop;
            var world = new RuntimeWorldState(session, loop, definition.Content);
            var change = world.BeginChange(LoopDefinition.StartTime)
                .Add(EntityOperations.Register(loopDefinition.Protagonist, EntityKind.Actor));

            var options = new List<AbilityOption>();
            foreach (var ability in loopDefinition.Abilities)
            {
                change.Add(EntityOperations.Register(ability.SelectionItem, EntityKind.Item))
                    .Add(ItemOperations.PlaceInWorld(ability.SelectionItem));
                options.Add(ability.ToOption());
            }

            change.Add(loopDefinition.SelectionPolicy == AbilitySelectionPolicy.ChooseOne
                ? AbilitySelectionOperations.Offer(loopDefinition.Protagonist, options)
                : AbilitySelectionOperations.OfferNothing(loopDefinition.Protagonist));

            foreach (var initial in loopDefinition.InitialEvents)
            {
                change.Add(ScheduleOperations.Schedule(initial.EventType, initial.OccurrenceIdentity, initial.Time, initial.Priority, initial.Payload));
            }

            var result = world.Commit(change.Build());
            if (!result.IsCommitted)
            {
                throw new InvalidOperationException($"The initial world of {loopDefinition} was refused: {result}.");
            }

            var problems = Validate(world, definition);
            if (problems.Count > 0)
            {
                throw new InvalidOperationException($"The initial world of {loopDefinition} is invalid: {string.Join("; ", problems)}");
            }

            return world;
        }

        /// <summary>
        /// Checks that <paramref name="world"/> is the untouched initial state of <paramref name="definition"/>
        /// (16-15 "초기 Entity ... 초기 Event/Clock ... 검증"). Returns the problems found; empty means valid.
        /// </summary>
        public static IReadOnlyList<string> Validate(RuntimeWorldState world, SessionDefinition definition)
        {
            if (world == null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (definition == null)
            {
                throw new ArgumentNullException(nameof(definition));
            }

            var problems = new List<string>();
            var loop = definition.Loop;
            if (world.Content != definition.Content)
            {
                problems.Add($"content {world.Content} is not {definition.Content}");
            }

            if (world.Revision != 1 || world.LastCommitTime != LoopDefinition.StartTime)
            {
                problems.Add($"expected one commit at {LoopDefinition.StartTime}, found r{world.Revision} at {world.LastCommitTime}");
            }

            if (!world.Entities.TryGetKind(loop.Protagonist, out var protagonistKind) || protagonistKind != EntityKind.Actor)
            {
                problems.Add($"protagonist {loop.Protagonist} is not an actor");
            }

            foreach (var ability in loop.Abilities)
            {
                if (!world.Entities.TryGetKind(ability.SelectionItem, out var kind) || kind != EntityKind.Item
                    || !world.Items.TryGetPlacement(ability.SelectionItem, out var placement) || placement.Kind != ItemPlacementKind.InWorld)
                {
                    problems.Add($"selection object {ability.SelectionItem} of {ability.Id} is not an item lying in the world");
                }

                if (!world.Abilities.TryGetOptionByItem(ability.SelectionItem, out var option) || option.Ability != ability.Id)
                {
                    problems.Add($"{ability.Id} is not offered through {ability.SelectionItem}");
                }
            }

            var expectedEntities = 1 + loop.Abilities.Count;
            if (world.Entities.Count != expectedEntities)
            {
                problems.Add($"expected {expectedEntities} entities, found {world.Entities.Count}");
            }

            var expectedStatus = loop.SelectionPolicy == AbilitySelectionPolicy.ChooseOne
                ? AbilitySelectionStatus.AwaitingSelection
                : AbilitySelectionStatus.NotOffered;
            if (world.Abilities.Status != expectedStatus || world.Abilities.Selector != loop.Protagonist
                || world.Abilities.Options.Count != loop.Abilities.Count || world.Abilities.Selected.IsValid)
            {
                problems.Add($"ability selection is {world.Abilities.Status} for {world.Abilities.Selector}, expected {expectedStatus} for {loop.Protagonist}");
            }

            foreach (var initial in loop.InitialEvents)
            {
                if (!world.Schedule.TryGetByOccurrence(initial.EventType, initial.OccurrenceIdentity, out var scheduled)
                    || scheduled.Status != ScheduledEventStatus.Scheduled
                    || scheduled.ScheduledTime != initial.Time
                    || scheduled.Priority != initial.Priority)
                {
                    problems.Add($"initial event {initial} is not scheduled as defined");
                }
            }

            if (world.Schedule.Count != loop.InitialEvents.Count)
            {
                problems.Add($"expected {loop.InitialEvents.Count} scheduled events, found {world.Schedule.Count}");
            }

            return problems;
        }
    }
}
