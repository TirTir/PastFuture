using System;
using System.Collections.Generic;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Player;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Perception;
using PastFuture.Domain.Physics;
using PastFuture.Domain.Appointments;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Loops
{
    /// <summary>
    /// Builds a new candidate world for a loop from its definitions (Handover 16-15 InitialWorldFactory, ADR-581 subset).
    /// The world is always made fresh from the definition, never by cloning or resetting a previous world. Contents so far:
    /// the protagonist (Actor) set as the loop's protagonist, the other initial actors, the start-room selection objects (Items lying in the world), the ability choice and the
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
                .Add(EntityOperations.Register(loopDefinition.Protagonist, EntityKind.Actor))
                .Add(LoopOperations.Initialize(loopDefinition.Protagonist));
            if(loopDefinition.PlayerStart!=null)change.Add(PlayerPoseOperations.Initialize(loopDefinition.Protagonist,loopDefinition.PlayerStart));
            foreach (var actor in loopDefinition.InitialActors)
            {
                change.Add(EntityOperations.Register(actor, EntityKind.Actor));
            }

            switch (loopDefinition.SelectionPolicy)
            {
                case AbilitySelectionPolicy.ChooseOne:
                    var options = new List<AbilityOption>();
                    foreach (var ability in loopDefinition.Abilities)
                    {
                        change.Add(EntityOperations.Register(ability.SelectionItem, EntityKind.Item))
                            .Add(ItemOperations.PlaceInWorld(ability.SelectionItem));
                        if (ability.SelectionItemMass.HasValue)
                        {
                            // The object's mass is content (ADR-601), not something a scene declares.
                            change.Add(ItemOperations.DeclareMass(ability.SelectionItem, ability.SelectionItemMass.Value));
                        }

                        options.Add(ability.ToOption());
                    }

                    change.Add(AbilitySelectionOperations.Offer(loopDefinition.Protagonist, options));
                    break;
                case AbilitySelectionPolicy.PreselectedTestOnly:
                    change.Add(AbilitySelectionOperations.PreselectForTest(loopDefinition.Protagonist, loopDefinition.Abilities[0].Id));
                    break;
                default:
                    change.Add(AbilitySelectionOperations.OfferNothing(loopDefinition.Protagonist));
                    break;
            }

            if (loopDefinition.Investigation != null)
            {
                // Documents are actual items with authored content (ADR-605); their spatial state follows below.
                foreach (var document in loopDefinition.Investigation.Documents)
                {
                    // One item can carry several records (ADR-642); it is registered once.
                    if (ReferenceEquals(loopDefinition.Investigation.FindDocument(document.Item), document))
                        change.Add(EntityOperations.Register(document.Item, EntityKind.Item))
                            .Add(ItemOperations.PlaceInWorld(document.Item))
                            .Add(ItemOperations.DeclareMass(document.Item, document.Mass));
                    change.Add(PastFuture.Domain.Investigation.InvestigationOperations.InitializeDocument(document));
                }
            }

            if (loopDefinition.Commerce != null)
            {
                foreach (var product in loopDefinition.Commerce.Products)
                    change.Add(EntityOperations.Register(product.Item, EntityKind.Item))
                        .Add(ItemOperations.PlaceInWorld(product.Item))
                        .Add(ItemOperations.DeclareMass(product.Item, product.Mass));
                change.Add(PastFuture.Domain.Commerce.CommerceOperations.Initialize(loopDefinition.Protagonist, loopDefinition.Commerce));
            }

            if (loopDefinition.Devices != null)
            {
                foreach (var device in loopDefinition.Devices.Devices)
                    change.Add(EntityOperations.Register(device.Id, EntityKind.Device)).Add(PastFuture.Domain.Devices.DeviceOperations.Initialize(device));
                var card = loopDefinition.Devices.Card;
                if (card != null)
                    change.Add(EntityOperations.Register(card.Item, EntityKind.Item))
                        .Add(ItemOperations.PlaceInWorld(card.Item))
                        .Add(ItemOperations.DeclareMass(card.Item, card.Mass))
                        .Add(PastFuture.Domain.Devices.DeviceOperations.InitializeCard(card));
            }

            // ADR-647: statements about the fixed past, dated to the start because the source gives no date.
            foreach (var claim in loopDefinition.InitialClaims)
                change.Add(PastFuture.Domain.Knowledge.ClaimOperations.Assert(claim.Owner, claim.Key, claim.Value, PastFuture.Domain.Knowledge.KnowledgeTemporalScope.Historical, 0));
            foreach(var item in loopDefinition.SpatialItems)change.Add(ItemSpatialOperations.Initialize(item.Item,item.Initial));
            // ADR-651: after its place is known, whoever keeps a document takes it out of sight.
            if (loopDefinition.Investigation != null)
                foreach (var topic in loopDefinition.Investigation.Topics)
                    if (topic.Puts.IsValid) change.Add(ItemOperations.Keep(topic.Puts, topic.Npc));
            foreach (var npc in loopDefinition.Npcs) change.Add(NpcOperations.Initialize(npc));
            foreach(var appointment in loopDefinition.Appointments)change.Add(AppointmentOperations.Initialize(appointment));
            if (loopDefinition.Perception != null) change.Add(PerceptionOperations.Initialize(loopDefinition.Perception));

            foreach (var hazard in loopDefinition.FallingHazards)
            {
                change.Add(EntityOperations.Register(hazard.Item,EntityKind.Item))
                    .Add(ItemOperations.PlaceInWorld(hazard.Item)).Add(ItemOperations.DeclareMass(hazard.Item,hazard.Mass))
                    .Add(FallingHazardOperations.Initialize(hazard))
                    .Add(ScheduleOperations.Schedule(FallingHazardDefinition.EventType,hazard.Occurrence,hazard.ReleaseAt,0,new FallingHazardReleasePayload(hazard.Item)));
            }

            foreach (var initial in loopDefinition.InitialEvents)
            {
                change.Add(ScheduleOperations.Schedule(initial.EventType, initial.OccurrenceIdentity, initial.Time, initial.Priority, initial.Payload));
            }

            // ADR-629: closed, locked and shut at the start; every opening and closing is scheduled at its exact time.
            foreach (var facility in loopDefinition.Facilities)
            {
                change.Add(EntityOperations.Register(facility.Id, EntityKind.Facility)).Add(PastFuture.Domain.Facilities.FacilityOperations.Initialize(facility));
                foreach (var transition in facility.Transitions)
                    change.Add(ScheduleOperations.Schedule(transition.EventType, transition.Occurrence, transition.Time));
            }

            // ADR-634: the bus exists; where it is follows from its timetable.
            if (loopDefinition.Transit != null) change.Add(EntityOperations.Register(loopDefinition.Transit.Bus, EntityKind.Vehicle));

            // ADR-649: the car exists; where it is follows from its departure event.
            if (loopDefinition.VehicleRun != null) change.Add(EntityOperations.Register(loopDefinition.VehicleRun.Vehicle, EntityKind.Vehicle));

            // ADR-631: the loop's other accounts open at their balances (after the facilities that own them) and every
            // contract day's settlement is scheduled.
            if (loopDefinition.Economy != null)
            {
                change.Add(PastFuture.Domain.Commerce.CommerceOperations.InitializeEconomy(loopDefinition.Economy));
                foreach (var settlement in loopDefinition.Economy.Settlements)
                    change.Add(ScheduleOperations.Schedule(settlement.EventType, settlement.Occurrence, settlement.Time));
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

            if (world.LoopState.Protagonist != loop.Protagonist || world.LoopState.IsTerminationRequested)
            {
                problems.Add($"loop state is {world.LoopState.Protagonist} (terminating: {world.LoopState.IsTerminationRequested}), expected {loop.Protagonist} running");
            }

            foreach (var actor in loop.InitialActors)
            {
                if (!world.Entities.TryGetKind(actor, out var actorKind) || actorKind != EntityKind.Actor)
                {
                    problems.Add($"initial actor {actor} is not an actor");
                }
            }

            if (world.Health.DeathCount != 0 || world.Knowledge.Count != loop.InitialClaims.Count)
            {
                // Everyone starts alive and nothing has been learned in a new loop (1절 회차 초기화, 16-15); others may know the past (ADR-647).
                problems.Add("deaths or knowledge exist in the initial world");
            }

            foreach (var known in loop.InitialClaims)
            {
                var found = 0;
                foreach (var record in world.Knowledge.GetKnowledgeOf(known.Owner))
                    if (record.Key == known.Key && record.Verification == PastFuture.Domain.Knowledge.KnowledgeVerification.Unverified
                        && world.KnowledgeSources.TryGetClaim(record.ClaimId, out var claim) && claim.Value == known.Value && claim.Speaker == known.Owner
                        && claim.Scope == PastFuture.Domain.Knowledge.KnowledgeTemporalScope.Historical) found++;
                if (found != 1) problems.Add($"{known.Owner} does not know {known.Key} as defined.");
            }

            var offers = loop.SelectionPolicy == AbilitySelectionPolicy.ChooseOne;
            foreach (var ability in offers ? loop.Abilities : Array.Empty<AbilityDefinition>())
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

                var hasMass = world.Items.TryGetMass(ability.SelectionItem, out var mass);
                if (hasMass != ability.SelectionItemMass.HasValue || (hasMass && mass != ability.SelectionItemMass.Value))
                {
                    problems.Add($"selection object {ability.SelectionItem} of {ability.Id} has mass {(hasMass ? mass.ToString() : "unknown")}, expected {(ability.SelectionItemMass.HasValue ? ability.SelectionItemMass.Value.ToString() : "unknown")}");
                }
            }

            if((world.PlayerPose.Current==null)!=(loop.PlayerStart==null)
                ||(world.PlayerPose.Current!=null&&(!world.PlayerPose.Current.Pose.Equals(loop.PlayerStart)||world.PlayerPose.Current.Sequence!=0)))
                problems.Add("Player initial pose differs from the definition.");
            var documents = loop.Investigation?.Documents ?? (IReadOnlyList<PastFuture.Domain.Investigation.DocumentDefinition>)Array.Empty<PastFuture.Domain.Investigation.DocumentDefinition>();
            var documentItems = new HashSet<EntityId>();
            foreach (var document in documents) documentItems.Add(document.Item);
            var expectedEntities = 1 + loop.InitialActors.Count + (offers ? loop.Abilities.Count : 0) + loop.FallingHazards.Count + documentItems.Count
                + (loop.Commerce?.Products.Count ?? 0) + (loop.Devices?.Devices.Count ?? 0) + (loop.Devices?.Card != null ? 1 : 0)
                + loop.Facilities.Count + (loop.Transit != null ? 1 : 0) + (loop.VehicleRun != null ? 1 : 0);
            if (world.Facilities.Facilities.Count != loop.Facilities.Count)
                problems.Add("Invalid initial facility state.");
            foreach (var facility in loop.Facilities)
            {
                var start = LoopDefinition.StartTime;
                if (!world.Facilities.TryGet(facility.Id, out var state) || !world.Entities.TryGetKind(facility.Id, out var kind) || kind != EntityKind.Facility
                    || state.Operating != (facility.IsWithinHours(start) ? PastFuture.Domain.Facilities.FacilityOperatingStatus.Open : PastFuture.Domain.Facilities.FacilityOperatingStatus.Closed)
                    || state.IsLocked != facility.InitiallyLocked || state.IsDoorOpen || state.OperatingChanges != 0 || state.LockChanges != 0 || state.DoorChanges != 0)
                    problems.Add($"Facility {facility.Id} is not in its defined initial state.");
            }
            if (world.Devices.Card != (loop.Devices?.Card?.Item ?? EntityId.None) || world.Devices.CardClaim != 0 || world.Devices.Copies.Count != 0)
                problems.Add("The record card is not blank.");
            if (world.Devices.Devices.Count != (loop.Devices?.Devices.Count ?? 0) || world.Devices.Recordings.Count != 0 || world.Devices.FlickerStartedAt.HasValue)
                problems.Add("Invalid initial device state.");
            foreach (var device in world.Devices.Devices)
            {
                var defined = loop.Devices?.Find(device.Id);
                if (defined == null || device.Function != defined.Function || device.PowerSource != defined.PowerSource || device.IsOn != defined.IsOn || device.Switches != 0)
                    problems.Add($"Device {device.Id} is not in its defined initial state.");
            }
            var investigation = world.Investigation;
            if (investigation.Documents.Count != documents.Count || investigation.Testimonies.Count != 0 || investigation.Sightings.Count != 0 || investigation.Submissions.Count != 0 || investigation.Relays.Count != 0 || investigation.Dialogues.Count != 0
                || world.KnowledgeSources.Claims.Count != documents.Count + loop.InitialClaims.Count || world.KnowledgeSources.Observations.Count != 0)
                problems.Add("Invalid initial investigation state.");
            foreach (var document in documents)
            {
                if (!investigation.TryGetDocument(document.Item, document.EvidenceId, out var record)
                    || !world.KnowledgeSources.TryGetClaim(record.Claim, out var claim) || claim.Key != document.Key || claim.Value != document.Text
                    || claim.Speaker != document.Source || claim.Scope != PastFuture.Domain.Knowledge.KnowledgeTemporalScope.Historical
                    || claim.OccurrenceTime != document.WrittenAt || claim.ObservationId != 0 || claim.ParentId != 0
                    || !world.Items.TryGetPlacement(document.Item, out var placement)
                    || !placement.Equals(loop.Investigation.FindKeeping(document.Item) is { } keeping ? ItemPlacement.KeptBy(keeping.Npc) : ItemPlacement.InWorld)
                    || !world.Items.TryGetMass(document.Item, out var mass) || mass != document.Mass)
                    problems.Add($"Document {document.Item} is not in its defined initial state.");
            }
            var commerce = world.Commerce;
            var shop = loop.Commerce;
            var economy = loop.Economy;
            if (commerce.Transactions.Count != 0 || commerce.Shifts.Count != 0 || commerce.Obligations.Count != 0
                || commerce.Work.Status != PastFuture.Domain.Commerce.WorkStatus.Idle
                || commerce.Accounts.Count != (shop == null ? 0 : 2) + (economy?.Accounts.Count ?? 0) || commerce.Products.Count != (shop?.Products.Count ?? 0))
                problems.Add("Invalid initial commerce state.");
            if (economy != null)
                foreach (var account in economy.Accounts)
                    if (!commerce.TryGetAccount(account.Id, out var opened) || opened.Owner != account.Owner || opened.Kind != account.Kind
                        || opened.Opening != account.Opening || opened.Balance != account.Opening)
                        problems.Add($"Account {account.Id} is not opened as defined.");
            if (world.Endings.Records.Count != 0) problems.Add("A new loop has no ending records yet.");
            if (world.Crime.Crimes.Count != 0 || world.Crime.Witnesses.Count != 0 || world.Crime.Cases.Count != 0 || world.Crime.Dispatches.Count != 0
                || world.Crime.Custodies.Count != 0)
                problems.Add("A new loop has no crimes, reports or cases yet.");
            if (world.Transit.Rides.Count != 0 || (loop.Transit != null && (!world.Entities.TryGetKind(loop.Transit.Bus, out var vehicle) || vehicle != EntityKind.Vehicle)))
                problems.Add("A new loop has its bus and no rides yet.");
            if (loop.VehicleRun != null && (!world.Entities.TryGetKind(loop.VehicleRun.Vehicle, out var car) || car != EntityKind.Vehicle))
                problems.Add("A new loop has its car.");
            if (shop != null)
            {
                if (!commerce.TryGetAccount(PastFuture.Domain.Commerce.CommerceDefinition.PlayerAccount, out var wallet) || wallet.Owner != loop.Protagonist
                    || wallet.Balance != shop.OpeningPlayerBalance
                    || !commerce.TryGetAccount(PastFuture.Domain.Commerce.CommerceDefinition.TillAccount, out var till) || till.Owner != shop.Keeper
                    || till.Balance != shop.OpeningShopBalance)
                    problems.Add("Initial balances differ from the definition.");
                foreach (var product in shop.Products)
                    if (!commerce.IsForSale(product.Item) || !world.Items.TryGetMass(product.Item, out var mass) || mass != product.Mass)
                        problems.Add($"Product {product.Item} is not in its defined initial state.");
            }

            foreach(var item in loop.SpatialItems)
                if(!world.Items.TryGetSpatial(item.Item,out var state)||!state.Pose.Equals(item.Initial)||state.Sequence!=0)
                    problems.Add("Initial item spatial state differs from the definition.");
            if(world.FallingHazards.Count!=loop.FallingHazards.Count || world.Health.InjuryCount!=0) problems.Add("Invalid initial hazards/injuries.");
            if(!Equals(world.Perception.Profile,loop.Perception) || world.Perception.Stimuli.Count!=0) problems.Add("Invalid initial perception.");
            if (world.Npcs.Count != loop.Npcs.Count) problems.Add("NPC count differs from the definition.");
            foreach (var npc in loop.Npcs)
            {
                if (!world.Npcs.TryGet(npc.Actor, out var state) || state.Routine != npc.Id || state.StepCount != npc.Steps.Count
                    || state.StepIndex != 0 || state.Status != NpcRoutineStatus.Waiting || !state.Origin.Equals(npc.InitialPosition))
                    problems.Add($"NPC {npc.Actor} is not in its defined initial state.");
            }
            if (world.Entities.Count != expectedEntities)
            {
                problems.Add($"expected {expectedEntities} entities, found {world.Entities.Count}");
            }

            AbilitySelectionStatus expectedStatus;
            var expectedSelected = AbilityId.None;
            switch (loop.SelectionPolicy)
            {
                case AbilitySelectionPolicy.ChooseOne:
                    expectedStatus = AbilitySelectionStatus.AwaitingSelection;
                    break;
                case AbilitySelectionPolicy.PreselectedTestOnly:
                    expectedStatus = AbilitySelectionStatus.Completed;
                    expectedSelected = loop.Abilities[0].Id;
                    break;
                default:
                    expectedStatus = AbilitySelectionStatus.NotOffered;
                    break;
            }

            if (world.Abilities.Status != expectedStatus || world.Abilities.Selector != loop.Protagonist
                || world.Abilities.Options.Count != (offers ? loop.Abilities.Count : 0) || world.Abilities.Selected != expectedSelected)
            {
                problems.Add($"ability selection is {world.Abilities.Status} for {world.Abilities.Selector}, expected {expectedStatus} for {loop.Protagonist}");
            }

            if (world.Activations.Active.Count != 0 || world.Activations.NextActivationId != 1 || world.PhysicalEffects.Count != 0)
            {
                problems.Add("ability activations or physical effects exist in the initial world");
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

            var transitions = 0;
            foreach (var facility in loop.Facilities)
            {
                foreach (var transition in facility.Transitions)
                {
                    transitions++;
                    if (!world.Schedule.TryGetByOccurrence(transition.EventType, transition.Occurrence, out var scheduled)
                        || scheduled.Status != ScheduledEventStatus.Scheduled || scheduled.ScheduledTime != transition.Time)
                        problems.Add($"facility transition {transition.Occurrence} is not scheduled as defined");
                }
            }

            var settlements = 0;
            if (loop.Economy != null)
                foreach (var settlement in loop.Economy.Settlements)
                {
                    settlements++;
                    if (!world.Schedule.TryGetByOccurrence(settlement.EventType, settlement.Occurrence, out var scheduled)
                        || scheduled.Status != ScheduledEventStatus.Scheduled || scheduled.ScheduledTime != settlement.Time)
                        problems.Add($"payroll settlement {settlement.Occurrence} is not scheduled as defined");
                }

            if (world.Schedule.Count != loop.InitialEvents.Count + loop.FallingHazards.Count + transitions + settlements)
            {
                problems.Add($"expected {loop.InitialEvents.Count} scheduled events, found {world.Schedule.Count}");
            }

            return problems;
        }
    }
}
