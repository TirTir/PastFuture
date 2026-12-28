using System;
using System.Collections.Generic;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Perception;
using PastFuture.Domain.Physics;
using PastFuture.Domain.Player;
using PastFuture.Domain.Medical;
using PastFuture.Domain.Appointments;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
using PastFuture.Domain.Items;

namespace PastFuture.Domain.Loops
{
    /// <summary>How a loop offers its ability (16-15 AbilitySelectionPolicy, ADR-582).</summary>
    public enum AbilitySelectionPolicy
    {
        /// <summary>The start-room objects are offered and exactly one must be chosen before free play (Handover 1절).</summary>
        ChooseOne = 1,

        /// <summary>
        /// Test fixtures only (e.g. the M1 test room): no choice, the loop runs at once. Not a game route; whether a loop
        /// without an ability exists is undecided (Handover 1절, GDD 5.1).
        /// </summary>
        NotOfferedTestOnly = 2,

        /// <summary>
        /// Test fixtures only (ADR-583): the loop's single defined ability is already chosen, no choice is offered, its
        /// selection object is not placed and its initial effect does not run. Lets a test room use an ability at once.
        /// </summary>
        PreselectedTestOnly = 3,
    }

    /// <summary>
    /// Immutable definition of how a loop starts (Handover 16-15 LoopDefinition, ADR-581 subset): start time, the
    /// scheduled accident time (reference), the protagonist, the other actors present at the start (ADR-585; NPCs come
    /// with M3), the ability selection policy with its abilities, and the initial events. Start Day 1 07:00 and accident Day 2 19:00 are fixed game rules (Handover 1절), so they are not
    /// parameters. Initial player location, snapshot refs and randomization/termination policies come with the scenes,
    /// RNG and step 6.
    /// </summary>
    public sealed class LoopDefinition
    {
        private readonly AbilityDefinition[] _abilities;
        private readonly ScheduledEventDefinition[] _initialEvents;
        private readonly EntityId[] _initialActors;

        public LoopDefinition(
            string id,
            EntityId protagonist,
            AbilitySelectionPolicy selectionPolicy,
            IEnumerable<AbilityDefinition> abilities,
            IEnumerable<ScheduledEventDefinition> initialEvents,
            IEnumerable<EntityId> initialActors = null,
            IEnumerable<NpcRoutineDefinition> npcs = null,
            IEnumerable<FallingHazardDefinition> fallingHazards = null,
            IEnumerable<CareProfile> careProfiles = null,
            IEnumerable<AppointmentDefinition> appointments = null,
            PerceptionProfile perception = null,
            PlayerPose playerStart = null,
            IEnumerable<ItemSpatialDefinition> spatialItems = null,
            PastFuture.Domain.Investigation.InvestigationDefinition investigation = null,
            PastFuture.Domain.Commerce.CommerceDefinition commerce = null,
            PastFuture.Domain.Devices.DeviceNetworkDefinition devices = null,
            PastFuture.Domain.Spatial.CityDefinition city = null,
            IEnumerable<PastFuture.Domain.Facilities.FacilityDefinition> facilities = null,
            NpcWalkingPace npcPace = null,
            PastFuture.Domain.Commerce.EconomyDefinition economy = null,
            PastFuture.Domain.Crime.CrimeDefinition crime = null,
            PastFuture.Domain.Transit.TransitDefinition transit = null,
            IEnumerable<PastFuture.Domain.Knowledge.InitialClaimDefinition> initialClaims = null,
            PastFuture.Domain.Transit.VehicleRunDefinition vehicleRun = null)
        {
            if (string.IsNullOrEmpty(id))
            {
                throw new ArgumentException("Loop definition id must not be empty.", nameof(id));
            }

            if (!protagonist.IsValid)
            {
                throw new ArgumentException("Protagonist must be a valid entity.", nameof(protagonist));
            }

            if (!Enum.IsDefined(typeof(AbilitySelectionPolicy), selectionPolicy))
            {
                throw new ArgumentOutOfRangeException(nameof(selectionPolicy), selectionPolicy, "Unknown selection policy.");
            }

            _abilities = Copy(abilities, nameof(abilities));
            _initialEvents = Copy(initialEvents, nameof(initialEvents));

            if (selectionPolicy == AbilitySelectionPolicy.ChooseOne && _abilities.Length == 0)
            {
                throw new ArgumentException("A loop that offers a choice needs abilities.", nameof(abilities));
            }

            if (selectionPolicy == AbilitySelectionPolicy.NotOfferedTestOnly && _abilities.Length > 0)
            {
                throw new ArgumentException("A loop without a choice offers no abilities.", nameof(abilities));
            }

            if (selectionPolicy == AbilitySelectionPolicy.PreselectedTestOnly && _abilities.Length != 1)
            {
                throw new ArgumentException("A preselected test loop defines exactly one ability.", nameof(abilities));
            }

            var abilityIds = new HashSet<AbilityId>();
            var items = new HashSet<EntityId> { protagonist };
            foreach (var ability in _abilities)
            {
                if (!abilityIds.Add(ability.Id))
                {
                    throw new ArgumentException($"Ability {ability.Id} is defined twice.", nameof(abilities));
                }

                if (!items.Add(ability.SelectionItem))
                {
                    throw new ArgumentException($"{ability.SelectionItem} is used twice.", nameof(abilities));
                }
            }

            _initialActors = initialActors == null ? Array.Empty<EntityId>() : new List<EntityId>(initialActors).ToArray();
            foreach (var actor in _initialActors)
            {
                if (!actor.IsValid || !items.Add(actor))
                {
                    throw new ArgumentException($"Initial actor {actor} is invalid or used twice.", nameof(initialActors));
                }
            }

            var routines = new List<NpcRoutineDefinition>(npcs ?? Array.Empty<NpcRoutineDefinition>());
            var npcActors = new HashSet<EntityId>();
            var routineIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var npc in routines)
            {
                if (npc == null || Array.IndexOf(_initialActors, npc.Actor) < 0
                    || !npcActors.Add(npc.Actor) || !routineIds.Add(npc.Id))
                    throw new ArgumentException("NPC routines must have unique ids and name distinct initial actors.", nameof(npcs));
            }
            routines.Sort((left, right) => left.Actor.CompareTo(right.Actor));
            Npcs = routines.AsReadOnly();
            bool IsActor(EntityId actor) => actor == protagonist || Array.IndexOf(_initialActors,actor) >= 0;
            foreach (var npc in routines)
            {
                if (npc.Social == null) continue;
                foreach (var goal in npc.Social.Goals) if (!IsActor(goal.Peer)) throw new ArgumentException("Unknown goal peer.",nameof(npcs));
                foreach (var rule in npc.Social.Disclosures) if (!IsActor(rule.Peer)) throw new ArgumentException("Unknown disclosure peer.",nameof(npcs));
                foreach (var seed in npc.Social.InitialTrust) if (!IsActor(seed.Key)) throw new ArgumentException("Unknown relationship peer.",nameof(npcs));
            }

            // ADR-647: what others know from before the loop. The protagonist's knowledge is the session's (ADR-586).
            var claims = new List<PastFuture.Domain.Knowledge.InitialClaimDefinition>(initialClaims ?? Array.Empty<PastFuture.Domain.Knowledge.InitialClaimDefinition>());
            var claimed = new HashSet<(EntityId, PastFuture.Domain.Knowledge.KnowledgeKey)>();
            foreach (var claim in claims)
                if (claim == null || Array.IndexOf(_initialActors, claim.Owner) < 0 || !claimed.Add((claim.Owner, claim.Key)))
                    throw new ArgumentException("Initial claims must be distinct and belong to initial actors other than the protagonist.", nameof(initialClaims));
            InitialClaims = claims.AsReadOnly();

            var hazards = new List<FallingHazardDefinition>(fallingHazards ?? Array.Empty<FallingHazardDefinition>());
            foreach(var hazard in hazards)
                if(hazard==null || !items.Add(hazard.Item)) throw new ArgumentException("Hazard ids must be distinct items.",nameof(fallingHazards));
            hazards.Sort((a,b)=>a.Item.CompareTo(b.Item));
            FallingHazards=hazards.AsReadOnly();
            var profiles=new List<CareProfile>(careProfiles??Array.Empty<CareProfile>());
            var careActors=new HashSet<EntityId>();
            foreach(var profile in profiles)
                if(profile==null||!npcActors.Contains(profile.Actor)||!careActors.Add(profile.Actor))throw new ArgumentException("Invalid care profile actor.",nameof(careProfiles));
            profiles.Sort((a,b)=>a.Actor.CompareTo(b.Actor));CareProfiles=profiles.AsReadOnly();
            var meetings=new List<AppointmentDefinition>(appointments??Array.Empty<AppointmentDefinition>());
            var meetingIds=new HashSet<string>(StringComparer.Ordinal);
            foreach(var meeting in meetings)
                if(meeting==null||!npcActors.Contains(meeting.Sender)||!npcActors.Contains(meeting.Recipient)||!meetingIds.Add(meeting.Id))
                    throw new ArgumentException("Invalid appointment participants/id.",nameof(appointments));
            meetings.Sort((a,b)=>string.CompareOrdinal(a.Id,b.Id));Appointments=meetings.AsReadOnly();
            var occurrences = new HashSet<string>(StringComparer.Ordinal);
            foreach(var hazard in hazards) occurrences.Add(FallingHazardDefinition.EventType+"\n"+hazard.Occurrence);
            foreach (var initial in _initialEvents)
            {
                if (initial.Time <= StartTime)
                {
                    // The schedule takes only future times (ADR-580); what happens at the start is part of the initial
                    // state or of the lifecycle (ADR-581).
                    throw new ArgumentException($"Initial event {initial} must be later than the loop start.", nameof(initialEvents));
                }

                if (!occurrences.Add(initial.EventType + "\n" + initial.OccurrenceIdentity))
                {
                    throw new ArgumentException($"Initial event {initial} is defined twice.", nameof(initialEvents));
                }

                if (initial.Conditions != null)
                {
                    // The gate is keyed by event type (ADR-599): one gated definition per type, no ungated sibling.
                    foreach (var other in _initialEvents)
                        if (!ReferenceEquals(other, initial) && other.EventType == initial.EventType)
                            throw new ArgumentException($"Gated event type {initial.EventType} must have exactly one definition.", nameof(initialEvents));
                    foreach (var participant in initial.Conditions.Participants)
                        if (!IsActor(participant.Actor))
                            throw new ArgumentException($"Participant {participant} of {initial} is not an actor of the loop.", nameof(initialEvents));
                    var message = initial.Conditions.Message;
                    if (message != null && (!npcActors.Contains(initial.Conditions.ActorOf(message.SenderRole)) || !npcActors.Contains(initial.Conditions.ActorOf(message.RecipientRole))))
                        throw new ArgumentException($"The message of {initial} must be between NPCs.", nameof(initialEvents));
                    foreach (var condition in initial.Conditions.Preconditions) CheckNamedEvent(condition);
                    foreach (var condition in initial.Conditions.CancelConditions) CheckNamedEvent(condition);
                    void CheckNamedEvent(EventConditionDefinition condition)
                    {
                        if (condition.EventType != null && !Array.Exists(_initialEvents, e => e.EventType == condition.EventType && e.OccurrenceIdentity == ScheduledEventDefinition.InitialOccurrence))
                            throw new ArgumentException($"Condition {condition} of {initial} names an event that is not in the loop.", nameof(initialEvents));
                    }
                }
            }

            // Investigation content (ADR-605): documents are new items written by initial actors; testimonies and
            // sightings name NPCs with routines (a sighting names one of the routine's steps).
            if (investigation != null)
            {
                foreach (var document in investigation.Documents)
                    // Several records can be on one new item (ADR-642); the protagonist can have written its own.
                    if ((ReferenceEquals(investigation.FindDocument(document.Item), document) && !items.Add(document.Item))
                        || (document.Author.IsValid && document.Author != protagonist && Array.IndexOf(_initialActors, document.Author) < 0))
                        throw new ArgumentException("Documents must be new items written by the protagonist or initial actors.", nameof(investigation));
                foreach (var testimony in investigation.Testimonies)
                    if (!npcActors.Contains(testimony.Npc) || testimony.AvailableFrom <= StartTime)
                        throw new ArgumentException("Testimonies must belong to NPCs and be available after the start.", nameof(investigation));
                if (investigation.Case != null && (!npcActors.Contains(investigation.Case.Assessor) || playerStart == null))
                    throw new ArgumentException("The assessor must be an NPC, and the player needs a pose.", nameof(investigation));
                foreach (var topic in investigation.Topics)
                    if (!npcActors.Contains(topic.Npc) || playerStart == null)
                        throw new ArgumentException("Topics must belong to NPCs, and the player needs a pose.", nameof(investigation));
                foreach (var sighting in investigation.Sightings)
                {
                    var routine = routines.Find(r => r.Actor == sighting.Npc);
                    if (routine == null || sighting.Step >= routine.Steps.Count)
                        throw new ArgumentException("Sightings must name a step of an NPC routine.", nameof(investigation));
                }

                foreach (var memory in investigation.Memories)
                {
                    var routine = routines.Find(r => r.Actor == memory.Npc);
                    if (routine == null || memory.Step >= routine.Steps.Count)
                        throw new ArgumentException("Memories must name a step of an NPC routine.", nameof(investigation));
                }

                foreach (var afterimage in investigation.Afterimages)
                {
                    var routine = routines.Find(r => r.Actor == afterimage.Npc);
                    if (routine == null || afterimage.Step >= routine.Steps.Count)
                        throw new ArgumentException("Afterimages must name a step of an NPC routine.", nameof(investigation));
                }

                if (investigation.OldMemory != null && (investigation.OldMemory.Owner == protagonist || Array.IndexOf(_initialActors, investigation.OldMemory.Owner) < 0))
                    throw new ArgumentException("The old memory must belong to another initial actor.", nameof(investigation));
            }

            // The test shop (ADR-606): its keeper is an NPC attending a step of its routine; products are new items.
            if (commerce != null)
            {
                var keeper = routines.Find(r => r.Actor == commerce.Keeper);
                var lastPost = commerce.PostSteps[commerce.PostSteps.Count - 1];
                if (keeper == null || lastPost >= keeper.Steps.Count || playerStart == null)
                    throw new ArgumentException("The shopkeeper must be an NPC with the post steps, and the player needs a pose.", nameof(commerce));
                foreach (var product in commerce.Products)
                    if (!items.Add(product.Item)) throw new ArgumentException("Products must be distinct items.", nameof(commerce));
            }

            // Devices (ADR-618) are new entities; a camera can record only a step of an NPC routine.
            if (devices != null)
            {
                foreach (var device in devices.Devices)
                    if (!items.Add(device.Id) || playerStart == null) throw new ArgumentException("Devices must be distinct entities, and the player needs a pose.", nameof(devices));
                foreach (var recording in devices.Recordings)
                {
                    var routine = routines.Find(r => r.Actor == recording.Npc);
                    if (routine == null || recording.Step >= routine.Steps.Count)
                        throw new ArgumentException("Recordings must name a step of an NPC routine.", nameof(devices));
                }

                if (devices.Card != null && !items.Add(devices.Card.Item))
                    throw new ArgumentException("The record card must be a new item.", nameof(devices));
            }

            // A case can only ask for a recording that can be copied onto the card (ADR-623).
            if (investigation?.Case != null)
                foreach (var key in investigation.Case.ContradictingRecords)
                {
                    var recorded = false;
                    if (devices?.Card != null)
                        foreach (var recording in devices.Recordings) recorded |= recording.Camera == devices.Card.Camera && recording.Key == key;
                    if (!recorded) throw new ArgumentException("A case names a recording that no card can hold.", nameof(investigation));
                }

            Devices = devices;
            Commerce = commerce;
            Investigation = investigation;
            PlayerStart = playerStart;
            var spatial=new List<ItemSpatialDefinition>(spatialItems??Array.Empty<ItemSpatialDefinition>());
            var spatialIds=new HashSet<EntityId>();
            foreach(var item in spatial)
                if(item==null||!spatialIds.Add(item.Item)||!(Array.Exists(_abilities,a=>a.SelectionItem==item.Item&&a.SelectionItemMass.HasValue)
                        ||investigation?.FindDocument(item.Item)!=null||commerce?.FindProduct(item.Item)!=null||(devices?.Card!=null&&devices.Card.Item==item.Item))
                    ||selectionPolicy!=AbilitySelectionPolicy.ChooseOne)throw new ArgumentException("Spatial items must be distinct offered items, documents, products or the record card.",nameof(spatialItems));
            if (investigation != null)
                foreach (var topic in investigation.Topics)
                    if (topic.Puts.IsValid && !spatialIds.Contains(topic.Puts)) throw new ArgumentException("What is put down needs a place.", nameof(investigation));
            spatial.Sort((a,b)=>a.Item.CompareTo(b.Item));
            SpatialItems=spatial.AsReadOnly();
            if (city != null)
            {
                // ADR-627: every authored start position must lie in an authored site; nothing is placed outside the city.
                if (playerStart == null || !city.TryLocate(playerStart.Position, out _))
                    throw new ArgumentException("The player must start inside a site of the city.", nameof(city));
                foreach (var item in spatial)
                    if (!city.TryLocate(item.Initial.Position, out _))
                        throw new ArgumentException("Every spatial item must start inside a site of the city.", nameof(city));
                foreach (var npc in Npcs)
                {
                    if (!city.TryLocate(npc.InitialPosition, out _))
                        throw new ArgumentException("Every NPC must start inside a site of the city.", nameof(city));
                    var from = npc.InitialPosition;
                    foreach (var step in npc.Steps)
                    {
                        if (!city.TryLocate(step.Destination, out _))
                            throw new ArgumentException("Every NPC routine destination must lie inside a site of the city.", nameof(city));
                        // ADR-630: NPCs walk the city's routes through its portals; a walk must have one, and with a pace it
                        // may not be faster than that pace.
                        if (!city.TryFindWalkingRoute(from, step.Destination, out var route))
                            throw new ArgumentException("Every NPC walk must have a route through the city's portals.", nameof(city));
                        // The one ride of the car's driver is no walk (ADR-649).
                        if (npcPace != null && vehicleRun?.IsRide(npc.Actor, from, step) != true && step.TravelTime.CompareTo(npcPace.Shortest(route)) < 0)
                            throw new ArgumentException($"NPC {npc.Actor} walks to {step.Destination} faster than the city's pace.", nameof(npcPace));
                        from = step.Destination;
                    }
                }
            }

            // Facilities (ADR-629) are new entities; their keeper is an NPC with the unlock and lock steps. With a city, the
            // facility is a site of it and its door a portal of that site.
            var facilityList = new List<PastFuture.Domain.Facilities.FacilityDefinition>(facilities ?? Array.Empty<PastFuture.Domain.Facilities.FacilityDefinition>());
            foreach (var facility in facilityList)
            {
                if (facility == null || !items.Add(facility.Id))
                    throw new ArgumentException("Facilities must be distinct new entities.", nameof(facilities));
                var keeper = routines.Find(r => r.Actor == facility.Keeper);
                if (keeper == null || facility.UnlockSteps[facility.UnlockSteps.Count - 1] >= keeper.Steps.Count
                    || facility.LockSteps[facility.LockSteps.Count - 1] >= keeper.Steps.Count)
                    throw new ArgumentException("A facility's keeper must be an NPC with its unlock and lock steps.", nameof(facilities));
                if (city != null)
                {
                    var site = city.FindSite(facility.Site);
                    var portal = new List<PastFuture.Domain.Spatial.SitePortal>(city.Portals).Find(p => p.Id == facility.Entrance.Portal);
                    if (site == null || portal == null || !portal.Joins(facility.Site))
                        throw new ArgumentException("A facility must be a site of the city with its door at a portal of that site.", nameof(facilities));
                }
            }

            facilityList.Sort((a, b) => a.Id.CompareTo(b.Id));
            Facilities = facilityList.AsReadOnly();
            City = city;
            if (npcPace != null && city == null) throw new ArgumentException("An NPC pace needs a city.", nameof(npcPace));
            NpcPace = npcPace;

            // ADR-634: the bus is a new entity; its stops, passengers' places and doors lie in the stops' sites of the city.
            if (transit != null)
            {
                if (!items.Add(transit.Bus) || city == null || playerStart == null)
                    throw new ArgumentException("A bus must be a new entity in a city with a player pose.", nameof(transit));
                foreach (var stop in transit.Stops)
                {
                    var site = city.FindSite(stop.Site);
                    var seat = new PastFuture.Domain.Spatial.WorldPosition(stop.Bus.X + transit.Seat.X, stop.Bus.Y + transit.Seat.Y, stop.Bus.Z + transit.Seat.Z);
                    if (site == null || !site.Contains(stop.Bus) || !site.Contains(stop.Door) || !site.Contains(stop.Alight.Position) || !site.Contains(seat))
                        throw new ArgumentException($"Stop {stop.Id} must lie inside its site.", nameof(transit));
                }

                // Getting off must never strand anyone: the stops are also joined on foot.
                if (!city.TryFindWalkingRoute(transit.First.Alight.Position, transit.Second.Alight.Position, out _))
                    throw new ArgumentException("The stops of a line must be joined on foot.", nameof(transit));
            }

            Transit = transit;

            // ADR-649: the car is a new entity on one site of the city; its driver is an NPC who takes the ride as a step of its
            // routine, and the event that sets it in motion is due at its departure. A collision is with this car.
            if (vehicleRun != null)
            {
                var start = city != null && city.TryLocate(vehicleRun.From, out var place) ? city.FindSite(place.Site) : null;
                var driver = routines.Find(r => r.Actor == vehicleRun.Driver);
                var rides = 0;
                for (var i = 1; driver != null && i < driver.Steps.Count; i++) if (vehicleRun.IsRide(driver.Actor, driver.Steps[i - 1].Destination, driver.Steps[i])) rides++;
                if (!items.Add(vehicleRun.Vehicle) || playerStart == null || start == null || !start.Contains(vehicleRun.To) || rides != 1
                    || !Array.Exists(_initialEvents, e => e.EventType == vehicleRun.DepartureEvent && e.Time == vehicleRun.Departs && e.Conditions != null
                        && e.OccurrenceIdentity == ScheduledEventDefinition.InitialOccurrence))
                    throw new ArgumentException("A driven car needs a new entity, a way inside one site, a driver's ride and its departure event.", nameof(vehicleRun));
            }

            foreach (var initial in _initialEvents)
                if (initial.Conditions != null)
                    foreach (var condition in initial.Conditions.Preconditions)
                        if (condition.Run != null && !ReferenceEquals(condition.Run, vehicleRun))
                            throw new ArgumentException($"{condition} names a car that is not the loop's.", nameof(initialEvents));
            VehicleRun = vehicleRun;

            // ADR-650: only a document with a place in the city can be destroyed or looked for by an event, and an NPC destroys it.
            var destroyed = new HashSet<EntityId>();
            foreach (var initial in _initialEvents)
            {
                if (initial.Conditions == null) continue;
                var target = initial.Conditions.Destroys;
                if (target.IsValid && (!IsPlacedDocument(target) || !destroyed.Add(target) || !npcActors.Contains(initial.Conditions.Participants[0].Actor)))
                    throw new ArgumentException($"{initial} must destroy a document of the loop once, by an NPC.", nameof(initialEvents));
                foreach (var condition in initial.Conditions.Preconditions) CheckItem(condition);
                foreach (var condition in initial.Conditions.CancelConditions) CheckItem(condition);
                void CheckItem(EventConditionDefinition condition)
                {
                    if (!condition.Item.IsValid) return;
                    var site = city?.FindSite(condition.Site.Id);
                    if (!IsPlacedDocument(condition.Item) || site == null || !site.Min.Equals(condition.Site.Min) || !site.Max.Equals(condition.Site.Max))
                        throw new ArgumentException($"{condition} must name a document and a site of the loop.", nameof(initialEvents));
                }
            }

            bool IsPlacedDocument(EntityId item) => investigation?.FindDocument(item) != null && spatialIds.Contains(item);

            // ADR-631: accounts belong to initial actors or facilities and do not reuse the shop's ids; an employee is an
            // NPC whose routine is its contract's work life.
            if (economy != null)
            {
                foreach (var account in economy.Accounts)
                {
                    if ((commerce != null && (account.Id == PastFuture.Domain.Commerce.CommerceDefinition.PlayerAccount
                            || account.Id == PastFuture.Domain.Commerce.CommerceDefinition.TillAccount))
                        || (Array.IndexOf(_initialActors, account.Owner) < 0 && facilityList.Find(f => f.Id == account.Owner) == null && account.Owner != (transit?.Bus ?? EntityId.None)))
                        throw new ArgumentException($"Account {account.Id} must be new and owned by an initial actor, a facility or the bus.", nameof(economy));
                }

                foreach (var contract in economy.Contracts)
                {
                    var routine = routines.Find(r => r.Actor == contract.Employee);
                    var days = contract.LastDay - contract.FirstDay + 1;
                    if (contract.Employee == protagonist || routine == null || routine.Id != contract.Life.Id
                        || routine.Steps.Count != days * NpcWorkLife.StepsPerDay)
                        throw new ArgumentException($"Contract {contract.Id} needs an NPC living its work life.", nameof(economy));
                }
            }

            Economy = economy;

            // ADR-634: fares go into an account of the bus.
            if (transit != null && economy?.FindAccount(transit.FareAccount)?.Owner != transit.Bus)
                throw new ArgumentException("A bus needs its own fare account.", nameof(transit));

            // ADR-632: a trespass is in a facility of this loop; the officer is an NPC (not the protagonist) whose routine
            // is its work life, and is not a witness of its own reports.
            if (crime != null)
            {
                foreach (var trespass in crime.Trespasses)
                {
                    var facility = facilityList.Find(f => f.Id == trespass.Facility);
                    if (facility == null || facility.Keeper == crime.Police.Officer)
                        throw new ArgumentException($"Trespass at {trespass.Facility} needs a facility of the loop kept by someone else than the officer.", nameof(crime));
                }

                var life = crime.Police.Life;
                var officerRoutine = routines.Find(r => r.Actor == life.Actor);
                if (life.Actor == protagonist || officerRoutine == null || officerRoutine.Id != life.Id
                    || officerRoutine.Steps.Count != (life.LastDay - life.FirstDay + 1) * NpcWorkLife.StepsPerDay || city == null || npcPace == null)
                    throw new ArgumentException("The officer needs an NPC living its work life in the city.", nameof(crime));

                // ADR-633: the cell is a site of the city behind its portal, and fines go into an account the officer's police
                // owns. Without a wallet (no shop) every fine is recorded unpaid.
                var custody = crime.Custody;
                if (custody != null)
                {
                    PastFuture.Domain.Spatial.SitePortal portal = null;
                    foreach (var candidate in city.Portals) if (candidate.Id == custody.Portal) portal = candidate;
                    var fineAccount = economy?.FindAccount(custody.FineAccount);
                    if (city.FindSite(custody.Site) == null || portal == null || (portal.SiteA != custody.Site && portal.SiteB != custody.Site)
                        || !city.FindSite(custody.Site).Contains(custody.Cell.Position) || fineAccount == null
                        || fineAccount.Owner != crime.Police.Officer)
                        throw new ArgumentException("Custody needs a cell site with its portal and a fine account of the officer.", nameof(crime));
                }
            }

            Crime = crime;
            Id = id;
            Protagonist = protagonist;
            SelectionPolicy = selectionPolicy;
            Perception = perception;
        }

        /// <summary>Day 1 07:00 (Handover 1절).</summary>
        public static GameTime StartTime => GameTime.Start;

        /// <summary>Day 2 19:00, the accident of the default future (Handover 1절). A reference, not a timer (GDD 6.1).</summary>
        public static GameTime ScheduledAccidentTime => GameTime.At(2, 19, 0);

        public string Id { get; }

        /// <summary>The player's actor entity.</summary>
        public EntityId Protagonist { get; }

        public AbilitySelectionPolicy SelectionPolicy { get; }

        public IReadOnlyList<AbilityDefinition> Abilities => _abilities;

        public IReadOnlyList<ScheduledEventDefinition> InitialEvents => _initialEvents;

        /// <summary>Actors other than the protagonist present at the start (alive). None in the main scenario yet (M3).</summary>
        public IReadOnlyList<EntityId> InitialActors => _initialActors;

        public IReadOnlyList<NpcRoutineDefinition> Npcs { get; }

        /// <summary>The walking pace every NPC walk of the city is checked against (ADR-630); null without a city.</summary>
        public NpcWalkingPace NpcPace { get; }

        /// <summary>The loop's accounts besides the test shop's and its employment contracts (ADR-631), or null.</summary>
        public PastFuture.Domain.Commerce.EconomyDefinition Economy { get; }

        /// <summary>The loop's crimes and police (ADR-632), or null.</summary>
        public PastFuture.Domain.Crime.CrimeDefinition Crime { get; }

        /// <summary>The loop's bus line (ADR-634), or null.</summary>
        public PastFuture.Domain.Transit.TransitDefinition Transit { get; }

        /// <summary>The loop's driven car (ADR-649), or null.</summary>
        public PastFuture.Domain.Transit.VehicleRunDefinition VehicleRun { get; }

        public IReadOnlyList<FallingHazardDefinition> FallingHazards { get; }
        public IReadOnlyList<CareProfile> CareProfiles { get; }
        public IReadOnlyList<AppointmentDefinition> Appointments { get; }
        /// <summary>What initial actors know from before the loop (ADR-647), in authored order.</summary>
        public IReadOnlyList<PastFuture.Domain.Knowledge.InitialClaimDefinition> InitialClaims { get; }

        /// <summary>The loop's witness rule (ADR-600); null when nothing is perceived (all earlier fixtures).</summary>
        public PerceptionProfile Perception { get; }
        public PlayerPose PlayerStart { get; }

        /// <summary>The loop's test investigation (ADR-605); null when the loop has none (every earlier fixture).</summary>
        public PastFuture.Domain.Investigation.InvestigationDefinition Investigation { get; }
        public IReadOnlyList<ItemSpatialDefinition> SpatialItems { get; }

        /// <summary>The loop's test shop and job (ADR-606); null when the loop has none.</summary>
        public PastFuture.Domain.Commerce.CommerceDefinition Commerce { get; }

        /// <summary>The loop's devices (ADR-618); null when the loop has none.</summary>
        public PastFuture.Domain.Devices.DeviceNetworkDefinition Devices { get; }

        /// <summary>The city's districts and sites (ADR-627); null when the loop has no city (every fixture but Main).</summary>
        public PastFuture.Domain.Spatial.CityDefinition City { get; }

        /// <summary>The loop's facilities (ADR-629); empty in every loop but Main.</summary>
        public IReadOnlyList<PastFuture.Domain.Facilities.FacilityDefinition> Facilities { get; }

        public PastFuture.Domain.Facilities.FacilityDefinition FindFacility(EntityId id)
        {
            foreach (var facility in Facilities) if (facility.Id == id) return facility;
            return null;
        }

        public override string ToString() => $"LoopDefinition {Id}";

        private static T[] Copy<T>(IEnumerable<T> source, string name)
            where T : class
        {
            if (source == null)
            {
                return Array.Empty<T>();
            }

            var list = new List<T>(source);
            if (list.Contains(null))
            {
                throw new ArgumentException("Definitions must not contain null.", name);
            }

            return list.ToArray();
        }
    }

    /// <summary>
    /// Immutable definition of a session (Handover 16-15 SessionDefinition, ADR-581 subset): the content version and the
    /// loop definition. Historical truth, prologue and persistence/archive policies come later (prologue and Loop 000 are
    /// out of scope, 2026-12-05).
    /// </summary>
    public sealed class SessionDefinition
    {
        public SessionDefinition(ContentVersion content, LoopDefinition loop)
        {
            if (!content.IsValid)
            {
                throw new ArgumentException("Content version must be valid.", nameof(content));
            }

            Content = content;
            Loop = loop ?? throw new ArgumentNullException(nameof(loop));
        }

        public ContentVersion Content { get; }

        public LoopDefinition Loop { get; }
    }
}
