using System;
using System.Collections.Generic;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Health;
using PastFuture.Domain.Items;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Physics;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Persistence
{
    /// <summary>Turns event payloads into text and back, per event type (ADR-588). Payload types live outside the Domain.</summary>
    public interface IScheduledEventPayloadCodec
    {
        /// <summary>False if the event type has no codec for this payload: the world cannot be saved then.</summary>
        bool TryEncode(string eventType, IScheduledEventPayload payload, out string data);

        bool TryDecode(string eventType, string data, out IScheduledEventPayload payload);
    }

    /// <summary>A snapshot that cannot be taken, read or trusted (ADR-588). The world it came from is not changed.</summary>
    public sealed class SnapshotException : Exception
    {
        public SnapshotException(string message)
            : base(message)
        {
        }

        public SnapshotException(string message, Exception inner)
            : base(message, inner)
        {
        }
    }

    /// <summary>
    /// Full snapshot of one loop's actual world (Handover 16-16 Full Snapshot, "모든 실제 Store … ID allocator 저장"; ADR-588).
    /// <see cref="Capture"/> copies every store into plain DTOs; it reads the world and never changes it. <see cref="Restore"/>
    /// builds a new world from them, then <see cref="Validate"/> checks its meaning (references, ids, holders, the queue,
    /// the termination) before anyone may use it (16-16 "현 활성 세계 덮어쓰기 전 후보 검증"). Derived data (the event heap
    /// order, lookup indexes) is rebuilt, not stored. The clock is captured by <see cref="CaptureClock"/>; it is not part of
    /// the world (ADR-577).
    /// </summary>
    public static class WorldSnapshot
    {
        /// <summary>Schema of <see cref="WorldSnapshotData"/>. Increase it when a field changes.</summary>
        public const int SchemaVersion = 32;

        public static WorldSnapshotData Capture(RuntimeWorldState world, IScheduledEventPayloadCodec payloads)
        {
            if (world == null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (payloads == null)
            {
                throw new ArgumentNullException(nameof(payloads));
            }

            var entities = new List<EntityData>();
            foreach (var pair in world.Entities.GetAllSorted())
            {
                entities.Add(new EntityData { Id = pair.Key.Value, Kind = (int)pair.Value });
            }

            var detached = world.Items.GetDetachedStateItems();
            if (detached.Count > 0)
            {
                throw new SnapshotException($"Items {string.Join(", ", detached)} have a resting position or mass but no placement.");
            }

            var items = new List<ItemData>();
            foreach (var item in world.Items.GetItemsSorted())
            {
                world.Items.TryGetPlacement(item, out var placement);
                var resting = world.Items.GetRestingPositionOrNull(item);
                world.Items.TryGetSpatial(item,out var spatial);
                items.Add(new ItemData
                {
                    Id = item.Value,
                    Placement = (int)placement.Kind,
                    Holder = placement.Holder.Value,
                    RestingPosition = spatial==null && resting.HasValue ? new PositionData { X = resting.Value.X, Y = resting.Value.Y, Z = resting.Value.Z } : null,
                    Spatial = ItemSpatialSnapshots.Capture(spatial),
                    MassGrams = world.Items.TryGetMass(item, out var mass) ? mass.Grams : (long?)null,
                });
            }

            return new WorldSnapshotData
            {
                Session = world.Session.Value.ToString("D"),
                Loop = world.Loop.Sequence,
                Content = new ContentVersionData { ScenarioId = world.Content.ScenarioId, Version = world.Content.Version },
                Revision = world.Revision,
                LastTransactionId = world.LastTransactionId,
                LastCommitTime = world.LastCommitTime.Milliseconds,
                LastEventSequence = world.LastEventSequence,
                NextDynamicId = world.Ids.NextValue,
                Entities = entities.ToArray(),
                Items = items.ToArray(),
                Schedule = CaptureSchedule(world.Schedule, payloads),
                AbilitySelection = CaptureSelection(world.Abilities),
                Activations = CaptureActivations(world.Activations),
                PhysicalEffects = CapturePhysicalEffects(world.PhysicalEffects),
                Wind = WindSnapshots.Capture(world.Wind),
                TimeStops = TimeStopSnapshots.Capture(world.TimeStops),
                XRay = XRaySnapshots.Capture(world.XRay),
                MemoryReads = MemoryReadingSnapshots.Capture(world.MemoryReads),
                Afterimages = RetrocognitionSnapshots.Capture(world.Afterimages),
                Invisibility = InvisibilitySnapshots.Capture(world.Invisibility),
                Devices = DeviceSnapshots.Capture(world.Devices),
                Facilities = FacilitySnapshots.Capture(world.Facilities),
                Crime = CrimeSnapshots.Capture(world.Crime),
                Transit = TransitSnapshots.Capture(world.Transit),
                LoopState = new LoopStateData
                {
                    Protagonist = world.LoopState.Protagonist.Value,
                    Termination = CaptureTermination(world.LoopState.Termination),
                },
                Deaths = CaptureDeaths(world.Health),
                Knowledge = CaptureKnowledge(world.Knowledge),
                Npcs = CaptureNpcs(world.Npcs),
                KnowledgeSources = KnowledgeSnapshots.CaptureSources(world.KnowledgeSources),
                Communication = KnowledgeSnapshots.CaptureMessages(world.Communication),
                NpcSocial = NpcSocialSnapshots.Capture(world.NpcSocial),
                FallingHazards = FallingHazardSnapshots.Capture(world.FallingHazards),
                Injuries = FallingHazardSnapshots.CaptureInjuries(world.Health),
                Causality = CausalTraceSnapshots.Capture(world.Causality),
                Care = CareSnapshots.Capture(world),
                Appointments = AppointmentSnapshots.Capture(world.Appointments),
                Perception = PerceptionSnapshots.Capture(world.Perception),
                PlayerPose = PlayerPoseSnapshots.Capture(world.PlayerPose),
                Investigation = InvestigationSnapshots.Capture(world.Investigation),
                Commerce = CommerceSnapshots.Capture(world.Commerce),
                Endings = EndingSnapshots.Capture(world.Endings),
            };
        }

        /// <summary>
        /// A new world from <paramref name="data"/>, checked by <see cref="Validate"/>. Throws <see cref="SnapshotException"/>
        /// for missing, malformed or inconsistent data; nothing is filled in by guess (16-16 "근거 없이 기본값 부여 금지").
        /// </summary>
        public static RuntimeWorldState Restore(WorldSnapshotData data, IScheduledEventPayloadCodec payloads)
        {
            if (payloads == null)
            {
                throw new ArgumentNullException(nameof(payloads));
            }

            RuntimeWorldState world;
            try
            {
                world = Build(Require(data, "world"), payloads);
            }
            catch (SnapshotException)
            {
                throw;
            }
            catch (Exception e) when (e is ArgumentException || e is InvalidOperationException || e is FormatException || e is OverflowException)
            {
                throw new SnapshotException("World snapshot is malformed: " + e.Message, e);
            }

            var errors = Validate(world);
            if (errors.Count > 0)
            {
                throw new SnapshotException("World snapshot is inconsistent: " + string.Join("; ", errors));
            }

            return world;
        }

        /// <summary>
        /// Meaning checks of a world (16-16 "체크섬뿐 아니라 … 의미 검사"): every reference names an entity of the right kind,
        /// ids are below their allocators, held items have a living holder within the limit, the event queue holds exactly
        /// the scheduled events, ability controls act on items lying in the world, and the termination matches the deaths.
        /// Empty when consistent.
        /// </summary>
        public static IReadOnlyList<string> Validate(RuntimeWorldState world)
        {
            if (world == null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            var errors = new List<string>();
            var protagonist = world.LoopState.Protagonist;

            foreach (var pair in world.Entities.GetAllSorted())
            {
                if (EntityIdRanges.Classify(pair.Key) == EntityIdRange.Dynamic && !world.Ids.HasAllocated(pair.Key))
                {
                    errors.Add($"{pair.Key} is above the id allocator.");
                }

                if (pair.Value == EntityKind.Item && !world.Items.TryGetPlacement(pair.Key, out _))
                {
                    errors.Add($"Item {pair.Key} has no placement.");
                }
            }

            var heldCounts = new Dictionary<EntityId, int>();
            foreach (var item in world.Items.GetItemsSorted())
            {
                if (!IsKind(world, item, EntityKind.Item))
                {
                    errors.Add($"Placement of {item}, which is not an item.");
                }

                world.Items.TryGetPlacement(item, out var placement);
                if (placement.Kind == ItemPlacementKind.HeldBy)
                {
                    if (!IsKind(world, placement.Holder, EntityKind.Actor))
                    {
                        errors.Add($"{item} is held by {placement.Holder}, which is not an actor.");
                    }

                    heldCounts.TryGetValue(placement.Holder, out var count);
                    heldCounts[placement.Holder] = count + 1;
                    if (world.Items.TryGetRestingPosition(item, out _))
                    {
                        errors.Add($"{item} is held but has a resting position.");
                    }
                }
            }

            foreach (var pair in heldCounts)
            {
                if (pair.Value > ItemPlacementStore.MaxHeldPerActor)
                {
                    errors.Add($"{pair.Key} holds {pair.Value} items.");
                }
            }

            ValidateSchedule(world.Schedule, errors);
            ValidateSelection(world, errors);
            ValidateActivations(world, errors);
            WindSnapshots.Validate(world, errors);
            TimeStopSnapshots.Validate(world, errors);
            XRaySnapshots.Validate(world, errors);
            MemoryReadingSnapshots.Validate(world, errors);
            RetrocognitionSnapshots.Validate(world, errors);
            InvisibilitySnapshots.Validate(world, errors);
            DeviceSnapshots.Validate(world, errors);
            FacilitySnapshots.Validate(world, errors);
            CrimeSnapshots.Validate(world, errors);
            TransitSnapshots.Validate(world, errors);

            foreach (var request in world.PhysicalEffects.GetAll())
            {
                if (request.Id >= world.PhysicalEffects.NextRequestId)
                {
                    errors.Add($"Physical effect {request.Id} is above its allocator.");
                }

                if (!IsKind(world, request.Target, EntityKind.Item))
                {
                    errors.Add($"Physical effect {request.Id} targets {request.Target}, which is not an item.");
                }
            }

            if (!IsKind(world, protagonist, EntityKind.Actor))
            {
                errors.Add($"Protagonist {protagonist} is not an actor of the world.");
            }

            foreach (var death in world.Health.GetDeaths())
            {
                if (!IsKind(world, death.Actor, EntityKind.Actor))
                {
                    errors.Add($"Death of {death.Actor}, which is not an actor.");
                }

                if (death.Time > world.LastCommitTime)
                {
                    errors.Add($"Death of {death.Actor} is after the last commit.");
                }
            }

            var termination = world.LoopState.Termination;
            if (termination != null)
            {
                if (termination.Reason == LoopTerminationReason.PlayerDeath)
                {
                    if (termination.Death.Actor != protagonist
                        || !world.Health.TryGetDeath(protagonist, out var death)
                        || death.Time != termination.Death.Time
                        || death.CauseKey != termination.Death.CauseKey)
                    {
                        errors.Add("The loop ended in a death that the health store does not have.");
                    }
                }
                else if (world.Health.IsDead(protagonist))
                {
                    errors.Add("The protagonist is dead but the loop ended otherwise.");
                }

                if (termination.EffectiveTime > world.LastCommitTime)
                {
                    errors.Add("The termination is after the last commit.");
                }
            }
            else if (world.Health.IsDead(protagonist))
            {
                errors.Add("The protagonist is dead but the loop has not ended.");
            }

            foreach (var record in world.Knowledge.GetAll())
            {
                if (record.Id >= world.Knowledge.NextId)
                {
                    errors.Add($"Knowledge {record.Id} is above its allocator.");
                }

                if (!IsKind(world, record.Owner, EntityKind.Actor))
                {
                    errors.Add($"Knowledge {record.Id} belongs to {record.Owner}, which is not an actor.");
                }
            }

            foreach (var npc in world.Npcs.GetAll())
            {
                if (!IsKind(world, npc.Actor, EntityKind.Actor) || npc.Actor == world.LoopState.Protagonist)
                    errors.Add($"NPC {npc.Actor} is not a non-player actor.");
                if (npc.StartedAt > world.LastCommitTime)
                    errors.Add($"NPC {npc.Actor} started after the latest commit.");
                if (world.Health.IsDead(npc.Actor) && npc.Status != NpcRoutineStatus.Interrupted && npc.Status != NpcRoutineStatus.Completed)
                    errors.Add($"Dead NPC {npc.Actor} still has a routine.");
                if (npc.Status == NpcRoutineStatus.Interrupted && (!world.Health.TryGetDeath(npc.Actor, out var npcDeath) || npcDeath.Time != npc.StartedAt)
                    && !FallingHazardSnapshots.HasInjuryInterruption(world,npc) && !CareSnapshots.HasCareInterruption(world,npc))
                    errors.Add($"NPC {npc.Actor} has no matching interruption cause.");
            }

            KnowledgeSnapshots.Validate(world, errors);
            NpcSocialSnapshots.Validate(world, errors);
            FallingHazardSnapshots.Validate(world,errors);
            CausalTraceSnapshots.Validate(world, errors);
            CareSnapshots.Validate(world, errors);
            AppointmentSnapshots.Validate(world, errors);
            PerceptionSnapshots.Validate(world, errors);
            PlayerPoseSnapshots.Validate(world,errors);
            ItemSpatialSnapshots.Validate(world,errors);
            InvestigationSnapshots.Validate(world, errors);
            CommerceSnapshots.Validate(world, errors);
            EndingSnapshots.Validate(world, errors);
            return errors;
        }

        public static ClockData CaptureClock(GameClock clock)
        {
            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            return new ClockData
            {
                CommittedTime = clock.CommittedTime.Milliseconds,
                PendingTimeBudget = clock.PendingTimeBudget,
                FractionalRemainder = clock.FractionalRemainder,
                Scale = clock.Scale,
                TickIndex = clock.TickIndex,
            };
        }

        /// <summary>A clock from <paramref name="data"/>; its time may not be before the world's last commit.</summary>
        public static GameClock RestoreClock(ClockData data, RuntimeWorldState world)
        {
            try
            {
                Require(data, "clock");
                var clock = GameClock.Restore(new GameTime(data.CommittedTime), data.PendingTimeBudget, data.FractionalRemainder, data.Scale, data.TickIndex);
                // An ended world may be ahead of its clock: the commit that ended it is at the event's own time and the
                // clock does not go on to it (16-15 "종료 시각 이후 진행 금지", LOOP_T011).
                if (world != null && clock.CommittedTime < world.LastCommitTime && !world.LoopState.IsTerminationRequested)
                {
                    throw new SnapshotException($"The clock ({clock.CommittedTime}) is behind the world's last commit ({world.LastCommitTime}).");
                }

                return clock;
            }
            catch (ArgumentException e)
            {
                throw new SnapshotException("Clock snapshot is malformed: " + e.Message, e);
            }
        }

        public static CauseData ToData(CauseRef cause) => new CauseData { Kind = (int)cause.Kind, Id = cause.Id };

        public static CauseRef FromData(CauseData data) => new CauseRef(Enum<CauseKind>(Require(data, "cause").Kind), data.Id);

        public static DeathData ToData(DeathRecord death) =>
            death == null ? null : new DeathData { Actor = death.Actor.Value, Time = death.Time.Milliseconds, CauseKey = death.CauseKey, Cause = ToData(death.Cause) };

        public static DeathRecord FromData(DeathData data) =>
            data == null ? null : new DeathRecord(new EntityId(data.Actor), new GameTime(data.Time), data.CauseKey, FromData(data.Cause));

        /// <summary>The value, or a <see cref="SnapshotException"/> naming what is missing.</summary>
        public static T Require<T>(T value, string what)
            where T : class =>
            value ?? throw new SnapshotException($"Snapshot has no {what}.");

        internal static T Enum<T>(int value)
            where T : struct =>
            System.Enum.IsDefined(typeof(T), value)
                ? (T)System.Enum.ToObject(typeof(T), value)
                : throw new SnapshotException($"{value} is not a {typeof(T).Name}.");

        private static RuntimeWorldState Build(WorldSnapshotData data, IScheduledEventPayloadCodec payloads)
        {
            if (!Guid.TryParseExact(Require(data.Session, "session id"), "D", out var sessionGuid))
            {
                throw new SnapshotException($"'{data.Session}' is not a session id.");
            }

            var content = Require(data.Content, "content version");
            var world = new RuntimeWorldState(
                new SessionId(sessionGuid),
                new LoopId(data.Loop),
                content.ScenarioId == null ? ContentVersion.None : new ContentVersion(content.ScenarioId, content.Version));

            if (data.NextDynamicId < EntityIdRanges.DynamicMin)
            {
                throw new SnapshotException("The dynamic id allocator is below its range.");
            }

            world.Ids.Set(data.NextDynamicId);
            foreach (var entity in Require(data.Entities, "entities"))
            {
                Require(entity, "entity");
                var id = new EntityId(entity.Id);
                if (world.Entities.Contains(id))
                {
                    throw new SnapshotException($"{id} is listed twice.");
                }

                world.Entities.Add(id, Enum<EntityKind>(entity.Kind));
            }

            foreach (var item in Require(data.Items, "items"))
            {
                Require(item, "item");
                var id = new EntityId(item.Id);
                if (world.Items.TryGetPlacement(id, out _))
                {
                    throw new SnapshotException($"Item {id} is listed twice.");
                }

                var kind = Enum<ItemPlacementKind>(item.Placement);
                if (kind == ItemPlacementKind.InWorld || kind == ItemPlacementKind.Destroyed ? item.Holder != 0 : item.Holder <= 0)
                {
                    throw new SnapshotException($"Item {id} has a holder that does not fit its placement.");
                }

                world.Items.SetPlacement(id, kind == ItemPlacementKind.HeldBy ? ItemPlacement.HeldBy(new EntityId(item.Holder))
                    : kind == ItemPlacementKind.SubmittedTo ? ItemPlacement.SubmittedTo(new EntityId(item.Holder))
                    : kind == ItemPlacementKind.KeptBy ? ItemPlacement.KeptBy(new EntityId(item.Holder))
                    : kind == ItemPlacementKind.Destroyed ? ItemPlacement.Destroyed : ItemPlacement.InWorld);
                if(item.Spatial!=null && item.RestingPosition!=null)throw new SnapshotException("Item has two authoritative positions.");
                world.Items.SetSpatial(id,ItemSpatialSnapshots.Restore(item.Spatial));
                if (item.RestingPosition != null)
                {
                    var p = item.RestingPosition;
                    world.Items.SetRestingPosition(id, new WorldPosition(p.X, p.Y, p.Z));
                }

                if (item.MassGrams.HasValue)
                {
                    world.Items.SetMass(id, new ItemMass(item.MassGrams.Value));
                }
            }

            RestoreSchedule(world.Schedule, Require(data.Schedule, "schedule"), payloads);
            world.Abilities.Set(RestoreSelection(Require(data.AbilitySelection, "ability selection")));
            world.Activations.Set(RestoreActivations(Require(data.Activations, "activations")));
            RestorePhysicalEffects(world.PhysicalEffects, Require(data.PhysicalEffects, "physical effects"));

            foreach (var death in Require(data.Deaths, "deaths"))
            {
                var record = FromData(Require(death, "death"));
                if (world.Health.IsDead(record.Actor))
                {
                    throw new SnapshotException($"{record.Actor} died twice.");
                }

                world.Health.Add(record);
            }

            var loopState = Require(data.LoopState, "loop state");
            world.LoopState.SetProtagonist(new EntityId(loopState.Protagonist));
            if (loopState.Termination != null)
            {
                var t = loopState.Termination;
                world.LoopState.SetTermination(new TerminationContext(
                    Enum<LoopTerminationReason>(t.Reason),
                    new GameTime(t.EffectiveTime),
                    FromData(t.Cause),
                    FromData(t.Death),
                    t.SupersededRestart == null ? (CauseRef?)null : FromData(t.SupersededRestart)));
            }

            RestoreKnowledge(world.Knowledge, Require(data.Knowledge, "knowledge"));
            KnowledgeSnapshots.RestoreSources(world.KnowledgeSources, data.KnowledgeSources);
            KnowledgeSnapshots.RestoreMessages(world.Communication, data.Communication);
            NpcSocialSnapshots.Restore(world.NpcSocial, data.NpcSocial);
            FallingHazardSnapshots.Restore(world,data.FallingHazards,data.Injuries);
            CausalTraceSnapshots.Restore(world.Causality, data.Causality);
            CareSnapshots.Restore(world, data.Care);
            AppointmentSnapshots.Restore(world.Appointments, data.Appointments);
            PerceptionSnapshots.Restore(world.Perception, data.Perception);
            PlayerPoseSnapshots.Restore(world.PlayerPose,data.PlayerPose);
            InvestigationSnapshots.Restore(world.Investigation, data.Investigation);
            CommerceSnapshots.Restore(world.Commerce, data.Commerce);
            EndingSnapshots.Restore(world.Endings, data.Endings);
            WindSnapshots.Restore(world.Wind,data.Wind);
            TimeStopSnapshots.Restore(world.TimeStops, data.TimeStops);
            XRaySnapshots.Restore(world.XRay, data.XRay);
            MemoryReadingSnapshots.Restore(world.MemoryReads, data.MemoryReads);
            RetrocognitionSnapshots.Restore(world, data.Afterimages);
            InvisibilitySnapshots.Restore(world.Invisibility, data.Invisibility);
            DeviceSnapshots.Restore(world, data.Devices);
            FacilitySnapshots.Restore(world.Facilities, data.Facilities);
            CrimeSnapshots.Restore(world.Crime, data.Crime);
            TransitSnapshots.Restore(world.Transit, data.Transit);

            foreach (var npc in Require(data.Npcs, "NPCs"))
            {
                Require(npc, "NPC");
                var actor = new EntityId(npc.Actor);
                if (world.Npcs.TryGet(actor, out _)) throw new SnapshotException($"NPC {actor} is listed twice.");
                var origin = Require(npc.Origin, "NPC origin");
                var destination = Require(npc.Destination, "NPC destination");
                var via = new List<WorldPosition>();
                foreach (var corner in Require(npc.Via, "NPC corners"))
                {
                    var c = Require(corner, "NPC corner");
                    via.Add(new WorldPosition(c.X, c.Y, c.Z));
                }

                try
                {
                    world.Npcs.Set(new NpcState(actor, npc.Routine, npc.StepCount, npc.StepIndex, Enum<NpcRoutineStatus>(npc.Status),
                        new WorldPosition(origin.X, origin.Y, origin.Z), new WorldPosition(destination.X, destination.Y, destination.Z),
                        new GameTime(npc.StartedAt), new GameTime(npc.EndsAt), via));
                }
                catch (ArgumentException e)
                {
                    throw new SnapshotException($"NPC {actor}: {e.Message}");
                }
            }

            if (data.Revision < 0 || data.LastTransactionId < 0 || data.LastEventSequence < 0)
            {
                throw new SnapshotException("Commit counters must not be negative.");
            }

            world.RestoreCounters(data.Revision, data.LastTransactionId, new GameTime(data.LastCommitTime), data.LastEventSequence);
            return world;
        }

        private static NpcData[] CaptureNpcs(NpcStore store)
        {
            var records = new List<NpcData>();
            foreach (var npc in store.GetAll())
            {
                records.Add(new NpcData
                {
                    Actor = npc.Actor.Value, Routine = npc.Routine, StepCount = npc.StepCount, StepIndex = npc.StepIndex,
                    Status = (int)npc.Status, StartedAt = npc.StartedAt.Milliseconds, EndsAt = npc.EndsAt.Milliseconds,
                    Origin = new PositionData { X = npc.Origin.X, Y = npc.Origin.Y, Z = npc.Origin.Z },
                    Destination = new PositionData { X = npc.Destination.X, Y = npc.Destination.Y, Z = npc.Destination.Z },
                    Via = Array.ConvertAll(new List<WorldPosition>(npc.Via).ToArray(), c => new PositionData { X = c.X, Y = c.Y, Z = c.Z }),
                });
            }
            return records.ToArray();
        }

        private static ScheduleData CaptureSchedule(EventScheduleStore schedule, IScheduledEventPayloadCodec payloads)
        {
            var events = new List<ScheduledEventData>();
            foreach (var e in schedule.GetAll())
            {
                string payload = null;
                if (e.Payload != null && !payloads.TryEncode(e.EventType, e.Payload, out payload))
                {
                    throw new SnapshotException($"Event {e.Id} ({e.EventType}) has a payload ({e.Payload.GetType().Name}) that cannot be saved.");
                }

                events.Add(new ScheduledEventData
                {
                    Id = e.Id.Value,
                    EventType = e.EventType,
                    OccurrenceIdentity = e.OccurrenceIdentity,
                    Payload = payload,
                    CreatedTime = e.CreatedTime.Milliseconds,
                    OriginalTime = e.OriginalTime.Milliseconds,
                    ScheduledTime = e.ScheduledTime.Milliseconds,
                    Priority = e.Priority,
                    ScheduleVersion = e.ScheduleVersion,
                    Deferrals = e.Deferrals,
                    Status = (int)e.Status,
                    Outcome = (int)e.Outcome,
                    EffectViolation = (int)e.EffectViolation,
                    FinishedTime = e.FinishedTime?.Milliseconds,
                    ExecutionSequence = e.ExecutionSequence,
                    LastEvaluation = CaptureEvaluation(e.LastEvaluation),
                });
            }

            var queue = new List<QueueEntryData>();
            foreach (var entry in schedule.GetLiveEntries())
            {
                queue.Add(new QueueEntryData
                {
                    Time = entry.Time.Milliseconds,
                    Priority = entry.Priority,
                    Sequence = entry.Sequence,
                    EventId = entry.Id.Value,
                    Version = entry.Version,
                });
            }

            return new ScheduleData
            {
                NextId = schedule.NextIdValue,
                NextEntrySequence = schedule.NextEntrySequence,
                Events = events.ToArray(),
                Queue = queue.ToArray(),
            };
        }

        private static void RestoreSchedule(EventScheduleStore schedule, ScheduleData data, IScheduledEventPayloadCodec payloads)
        {
            foreach (var e in Require(data.Events, "scheduled events"))
            {
                Require(e, "scheduled event");
                IScheduledEventPayload payload = null;
                if (e.Payload != null && !payloads.TryDecode(e.EventType, e.Payload, out payload))
                {
                    throw new SnapshotException($"Event {e.Id} ({e.EventType}) has a payload that cannot be read.");
                }

                if (string.IsNullOrEmpty(e.EventType) || string.IsNullOrEmpty(e.OccurrenceIdentity))
                {
                    throw new SnapshotException($"Event {e.Id} has no type or occurrence.");
                }

                var id = new ScheduledEventId(e.Id);
                if (schedule.TryGet(id, out _) || schedule.ContainsOccurrence(e.EventType, e.OccurrenceIdentity))
                {
                    throw new SnapshotException($"Event {id} or its occurrence is listed twice.");
                }

                schedule.Add(new ScheduledEvent(
                    id,
                    e.EventType,
                    e.OccurrenceIdentity,
                    payload,
                    new GameTime(e.CreatedTime),
                    new GameTime(e.OriginalTime),
                    new GameTime(e.ScheduledTime),
                    e.Priority,
                    e.ScheduleVersion,
                    e.Deferrals,
                    Enum<ScheduledEventStatus>(e.Status),
                    e.Outcome == 0 ? ScheduledEventOutcome.None : Enum<ScheduledEventOutcome>(e.Outcome),
                    e.EffectViolation == 0 ? WorldRuleViolation.None : Enum<WorldRuleViolation>(e.EffectViolation),
                    e.FinishedTime.HasValue ? new GameTime(e.FinishedTime.Value) : (GameTime?)null,
                    e.ExecutionSequence,
                    RestoreEvaluation(e.LastEvaluation)));
            }

            schedule.SetNextIdValue(data.NextId);
            schedule.SetNextEntrySequence(data.NextEntrySequence);
            foreach (var entry in Require(data.Queue, "event queue"))
            {
                Require(entry, "queue entry");
                schedule.RestoreEntry(new EventScheduleStore.Entry(new GameTime(entry.Time), entry.Priority, entry.Sequence, new ScheduledEventId(entry.EventId), entry.Version));
            }
        }

        private static EventEvaluationData CaptureEvaluation(EventEvaluation evaluation)
        {
            if (evaluation == null)
            {
                return null;
            }

            var checks = new List<EventConditionCheckData>();
            foreach (var check in evaluation.Checks)
            {
                checks.Add(new EventConditionCheckData
                {
                    ConditionId = check.ConditionId,
                    Result = (int)check.Result,
                    Reason = check.Reason,
                    Actor = check.Actor.Value,
                });
            }

            return new EventEvaluationData { Time = evaluation.Time.Milliseconds, Decision = (int)evaluation.Decision, Checks = checks.ToArray() };
        }

        private static EventEvaluation RestoreEvaluation(EventEvaluationData data)
        {
            if (data == null)
            {
                return null;
            }

            var checks = new List<EventConditionCheck>();
            foreach (var check in Require(data.Checks, "condition checks"))
            {
                Require(check, "condition check");
                try
                {
                    checks.Add(new EventConditionCheck(check.ConditionId, Enum<EventConditionResult>(check.Result), check.Reason, new EntityId(check.Actor)));
                }
                catch (ArgumentException e)
                {
                    throw new SnapshotException($"Invalid condition check: {e.Message}");
                }
            }

            return new EventEvaluation(new GameTime(data.Time), Enum<EventEvaluationDecision>(data.Decision), checks);
        }

        /// <summary>The evaluation decision that matches a finished outcome (ADR-599), or null when any decision but Waiting fits.</summary>
        private static EventEvaluationDecision? DecisionFor(ScheduledEventOutcome outcome)
        {
            switch (outcome)
            {
                case ScheduledEventOutcome.ConditionCancelled: return EventEvaluationDecision.Cancelled;
                case ScheduledEventOutcome.WindowExpired: return EventEvaluationDecision.Expired;
                case ScheduledEventOutcome.ConditionFault: return EventEvaluationDecision.Faulted;
                case ScheduledEventOutcome.Executed:
                case ScheduledEventOutcome.EffectRejected:
                case ScheduledEventOutcome.NoHandler:
                case ScheduledEventOutcome.HandlerFault:
                    return EventEvaluationDecision.Proceed;
                default: return null;
            }
        }

        private static void ValidateEvaluation(ScheduledEvent e, List<string> errors)
        {
            var evaluation = e.LastEvaluation;
            var gateOutcome = e.Outcome == ScheduledEventOutcome.ConditionCancelled || e.Outcome == ScheduledEventOutcome.WindowExpired
                || e.Outcome == ScheduledEventOutcome.ConditionFault;
            if (evaluation == null)
            {
                if (gateOutcome || e.Status == ScheduledEventStatus.Expired)
                {
                    errors.Add($"{e.Id} ended by its conditions without an evaluation.");
                }

                return;
            }

            if (e.Status == ScheduledEventStatus.Scheduled)
            {
                if (evaluation.Decision != EventEvaluationDecision.Waiting || evaluation.Time >= e.ScheduledTime || e.Deferrals == 0)
                {
                    errors.Add($"{e.Id} is scheduled with an evaluation that is not an earlier wait.");
                }

                return;
            }

            if (e.Status == ScheduledEventStatus.Cancelled && e.Outcome == ScheduledEventOutcome.None)
            {
                // Cancelled by an operation after a wait: the last evaluation stays the wait.
                if (evaluation.Decision != EventEvaluationDecision.Waiting)
                {
                    errors.Add($"{e.Id} was cancelled directly but its evaluation is {evaluation.Decision}.");
                }

                return;
            }

            var expected = DecisionFor(e.Outcome);
            if (!expected.HasValue || evaluation.Decision != expected.Value || !e.FinishedTime.HasValue || evaluation.Time != e.FinishedTime.Value)
            {
                errors.Add($"{e.Id} has an evaluation ({evaluation.Decision}) that does not match its outcome {e.Outcome}.");
            }
        }

        private static void ValidateSchedule(EventScheduleStore schedule, List<string> errors)
        {
            var queued = new Dictionary<ScheduledEventId, int>();
            foreach (var entry in schedule.GetLiveEntries())
            {
                queued.TryGetValue(entry.Id, out var count);
                queued[entry.Id] = count + 1;
                if (entry.Sequence >= schedule.NextEntrySequence)
                {
                    errors.Add($"Queue entry {entry.Sequence} is above its allocator.");
                }

                if (schedule.TryGet(entry.Id, out var e) && (entry.Time != e.ScheduledTime || entry.Priority != e.Priority))
                {
                    errors.Add($"Queue entry of {entry.Id} does not match the event.");
                }
            }

            foreach (var e in schedule.GetAll())
            {
                if (e.Id.Value >= schedule.NextIdValue)
                {
                    errors.Add($"{e.Id} is above its allocator.");
                }

                queued.TryGetValue(e.Id, out var count);
                if (e.Status == ScheduledEventStatus.Scheduled)
                {
                    if (count != 1)
                    {
                        errors.Add($"{e.Id} is scheduled but queued {count} times.");
                    }

                    if (e.FinishedTime.HasValue || e.Outcome != ScheduledEventOutcome.None)
                    {
                        errors.Add($"{e.Id} is scheduled but has an outcome.");
                    }
                }
                else if (!e.FinishedTime.HasValue && e.Status != ScheduledEventStatus.Cancelled)
                {
                    errors.Add($"{e.Id} finished without a time.");
                }

                if ((e.Status == ScheduledEventStatus.Expired) != (e.Outcome == ScheduledEventOutcome.WindowExpired)
                    || (e.Outcome == ScheduledEventOutcome.ConditionCancelled && e.Status != ScheduledEventStatus.Cancelled)
                    || (e.Outcome == ScheduledEventOutcome.ConditionFault && e.Status != ScheduledEventStatus.Faulted))
                {
                    errors.Add($"{e.Id} has status {e.Status} with outcome {e.Outcome}.");
                }

                ValidateEvaluation(e, errors);
            }

            if (schedule.QueueLength != CountLive(schedule))
            {
                errors.Add("The event queue has entries of no scheduled event.");
            }
        }

        private static int CountLive(EventScheduleStore schedule) => schedule.GetLiveEntries().Count;

        private static AbilitySelectionData CaptureSelection(AbilitySelectionStore abilities)
        {
            var options = new List<AbilityOptionData>();
            foreach (var option in abilities.Options)
            {
                options.Add(new AbilityOptionData { Ability = option.Ability.Value, SelectionItem = option.SelectionItem.Value });
            }

            return new AbilitySelectionData
            {
                Status = (int)abilities.Status,
                Selector = abilities.Selector.Value,
                Options = options.ToArray(),
                Selected = abilities.Selected.IsValid ? abilities.Selected.Value : null,
                SelectedItem = abilities.SelectedItem.Value,
                SelectionCommand = abilities.SelectionCommand.Value,
                SelectionTime = abilities.SelectionTime.Milliseconds,
                InitialEffectOutcome = (int)abilities.InitialEffectOutcome,
                InitialEffectViolation = (int)abilities.InitialEffectViolation,
                InitialEffectTime = abilities.InitialEffectTime.Milliseconds,
            };
        }

        private static AbilitySelectionStore.State RestoreSelection(AbilitySelectionData data)
        {
            var options = new List<AbilityOption>();
            foreach (var option in Require(data.Options, "ability options"))
            {
                options.Add(new AbilityOption(new AbilityId(Require(option, "ability option").Ability), new EntityId(option.SelectionItem)));
            }

            return new AbilitySelectionStore.State(
                data.Status == 0 ? AbilitySelectionStatus.None : Enum<AbilitySelectionStatus>(data.Status),
                Entity(data.Selector),
                options.ToArray(),
                data.Selected == null ? AbilityId.None : new AbilityId(data.Selected),
                Entity(data.SelectedItem),
                data.SelectionCommand == 0 ? CommandId.None : new CommandId(data.SelectionCommand),
                new GameTime(data.SelectionTime),
                data.InitialEffectOutcome == 0 ? InitialAbilityEffectOutcome.None : Enum<InitialAbilityEffectOutcome>(data.InitialEffectOutcome),
                data.InitialEffectViolation == 0 ? WorldRuleViolation.None : Enum<WorldRuleViolation>(data.InitialEffectViolation),
                new GameTime(data.InitialEffectTime));
        }

        private static void ValidateSelection(RuntimeWorldState world, List<string> errors)
        {
            var abilities = world.Abilities;
            if (abilities.Status != AbilitySelectionStatus.None && !IsKind(world, abilities.Selector, EntityKind.Actor))
            {
                errors.Add($"Ability selector {abilities.Selector} is not an actor.");
            }

            foreach (var option in abilities.Options)
            {
                if (!IsKind(world, option.SelectionItem, EntityKind.Item))
                {
                    errors.Add($"Selection item {option.SelectionItem} is not an item.");
                }
            }

            var chosen = abilities.Status == AbilitySelectionStatus.ApplyingInitialEffect || abilities.Status == AbilitySelectionStatus.Completed;
            if (chosen != abilities.Selected.IsValid)
            {
                errors.Add($"Ability selection {abilities.Status} does not match the selected ability.");
            }
        }

        private static ActivationStoreData CaptureActivations(AbilityActivationStore activations)
        {
            var state = activations.Current;
            var usage = new List<AbilityUsageData>();
            foreach (var entry in state.Usage)
            {
                usage.Add(new AbilityUsageData { Actor = entry.Actor.Value, Ability = entry.Ability.Value, Count = entry.Count });
            }

            return new ActivationStoreData
            {
                NextId = state.NextId,
                Active = Array.ConvertAll(state.Active, ToData),
                RecentlyEnded = Array.ConvertAll(state.Ended, ToData),
                Usage = usage.ToArray(),
            };
        }

        private static AbilityActivationStore.State RestoreActivations(ActivationStoreData data)
        {
            var usage = new List<AbilityActivationStore.Usage>();
            foreach (var entry in Require(data.Usage, "ability usage"))
            {
                Require(entry, "ability usage entry");
                if (entry.Count <= 0)
                {
                    throw new SnapshotException("Use counts are positive.");
                }

                usage.Add(new AbilityActivationStore.Usage(new EntityId(entry.Actor), new AbilityId(entry.Ability), entry.Count));
            }

            return AbilityActivationStore.State.Restored(
                data.NextId,
                Array.ConvertAll(Require(data.Active, "active activations"), FromData),
                Array.ConvertAll(Require(data.RecentlyEnded, "ended activations"), FromData),
                usage.ToArray());
        }

        private static void ValidateActivations(RuntimeWorldState world, List<string> errors)
        {
            var store = world.Activations;
            var targets = new HashSet<EntityId>();
            foreach (var activation in store.Active)
            {
                if (!activation.IsActive)
                {
                    errors.Add($"Activation {activation.Id} is listed as active but has ended.");
                }

                if (!IsKind(world, activation.Actor, EntityKind.Actor))
                {
                    errors.Add($"Activation {activation.Id} has no actor.");
                }

                // AB_002 and AB_006 act on the actor itself; XRaySnapshots and InvisibilitySnapshots check them.
                if (activation.Ability != XRayAbility.Id && activation.Ability != InvisibilityAbility.Id
                    && (!world.Items.TryGetPlacement(activation.Target, out var placement) || placement.Kind != ItemPlacementKind.InWorld))
                {
                    errors.Add($"Activation {activation.Id} controls {activation.Target}, which does not lie in the world.");
                }

                if (!targets.Add(activation.Target))
                {
                    errors.Add($"{activation.Target} is controlled twice.");
                }
            }

            foreach (var activation in store.RecentlyEnded)
            {
                if (activation.IsActive)
                {
                    errors.Add($"Activation {activation.Id} is listed as ended but is active.");
                }
            }

            foreach (var activation in Concat(store.Active, store.RecentlyEnded))
            {
                if (activation.Ability == PrecognitionOperations.Ability || activation.Ability == AerokinesisAbility.Id
                    || activation.Ability == MemoryReadingAbility.Id || activation.Ability == RetrocognitionAbility.Id
                    || activation.Ability == TechnokinesisAbility.Id)
                {
                    if (activation.IsActive || activation.EndReason != AbilityActivationEndReason.InstantUse
                        || activation.Actor != world.Abilities.Selector || world.Abilities.Selected != activation.Ability
                        // AB_004 acts on an NPC and AB_005 on a device; their snapshots match them with what they did.
                        || (activation.Target != activation.Actor) != (activation.Ability == MemoryReadingAbility.Id || activation.Ability == TechnokinesisAbility.Id) || activation.StartTime != activation.EndTime
                        || activation.StartTime > world.LastCommitTime
                        || !activation.StartCommand.IsValid || activation.EndCommand != activation.StartCommand)
                        errors.Add($"Instant ability activation {activation.Id} is inconsistent.");
                }
                else if (activation.EndReason == AbilityActivationEndReason.InstantUse)
                    errors.Add($"Activation {activation.Id} uses another ability's instant end reason.");
                if (activation.Id >= store.NextActivationId)
                {
                    errors.Add($"Activation {activation.Id} is above its allocator.");
                }
            }

            if (store.RecentlyEnded.Count > AbilityActivationStore.HistoryLimit)
            {
                errors.Add("The activation history is longer than its limit.");
            }
        }

        private static ActivationData ToData(AbilityActivation activation) => new ActivationData
        {
            Id = activation.Id,
            Ability = activation.Ability.Value,
            Actor = activation.Actor.Value,
            Target = activation.Target.Value,
            StartTime = activation.StartTime.Milliseconds,
            StartCommand = activation.StartCommand.Value,
            Status = (int)activation.Status,
            EndTime = activation.EndTime.Milliseconds,
            EndReason = (int)activation.EndReason,
            EndCommand = activation.EndCommand.Value,
        };

        private static AbilityActivation FromData(ActivationData data)
        {
            Require(data, "activation");
            return new AbilityActivation(
                data.Id,
                new AbilityId(data.Ability),
                new EntityId(data.Actor),
                new EntityId(data.Target),
                new GameTime(data.StartTime),
                data.StartCommand == 0 ? CommandId.None : new CommandId(data.StartCommand),
                Enum<AbilityActivationStatus>(data.Status),
                new GameTime(data.EndTime),
                data.EndReason == 0 ? AbilityActivationEndReason.None : Enum<AbilityActivationEndReason>(data.EndReason),
                data.EndCommand == 0 ? CommandId.None : new CommandId(data.EndCommand));
        }

        private static PhysicalEffectStoreData CapturePhysicalEffects(PhysicalEffectStore store)
        {
            var requests = new List<PhysicalEffectData>();
            foreach (var request in store.GetAll())
            {
                requests.Add(new PhysicalEffectData
                {
                    Id = request.Id,
                    Kind = (int)request.Kind,
                    Target = request.Target.Value,
                    OccurrenceKey = request.OccurrenceKey,
                    RequestTime = request.RequestTime.Milliseconds,
                    Status = (int)request.Status,
                    CompletedTime = request.CompletedTime.Milliseconds,
                });
            }

            return new PhysicalEffectStoreData { NextId = store.NextRequestId, Requests = requests.ToArray() };
        }

        private static void RestorePhysicalEffects(PhysicalEffectStore store, PhysicalEffectStoreData data)
        {
            foreach (var request in Require(data.Requests, "physical effect requests"))
            {
                Require(request, "physical effect request");
                if (store.TryGet(request.Id, out _) || store.TryGetByOccurrence(request.OccurrenceKey, out _) || string.IsNullOrEmpty(request.OccurrenceKey))
                {
                    throw new SnapshotException($"Physical effect {request.Id} or its occurrence is listed twice or missing.");
                }

                store.Add(new PhysicalEffectRequest(
                    request.Id,
                    Enum<PhysicalEffectKind>(request.Kind),
                    new EntityId(request.Target),
                    request.OccurrenceKey,
                    new GameTime(request.RequestTime),
                    Enum<PhysicalEffectStatus>(request.Status),
                    new GameTime(request.CompletedTime)));
            }

            store.RestoreNextRequestId(data.NextId);
        }

        private static TerminationData CaptureTermination(TerminationContext termination) =>
            termination == null
                ? null
                : new TerminationData
                {
                    Reason = (int)termination.Reason,
                    EffectiveTime = termination.EffectiveTime.Milliseconds,
                    Cause = ToData(termination.Cause),
                    Death = ToData(termination.Death),
                    SupersededRestart = termination.SupersededRestart.HasValue ? ToData(termination.SupersededRestart.Value) : null,
                };

        private static DeathData[] CaptureDeaths(HealthStore health)
        {
            var deaths = new List<DeathData>();
            foreach (var death in health.GetDeaths())
            {
                deaths.Add(ToData(death));
            }

            return deaths.ToArray();
        }

        private static KnowledgeStoreData CaptureKnowledge(KnowledgeStore knowledge)
        {
            var records = new List<KnowledgeRecordData>();
            foreach (var record in knowledge.GetAll())
            {
                records.Add(new KnowledgeRecordData
                {
                    Id = record.Id,
                    Owner = record.Owner.Value,
                    Key = record.Key.Value,
                    Channel = (int)record.Channel,
                    Classification = (int)record.Classification,
                    AcquiredTime = record.AcquiredTime.Milliseconds,
                    ClaimId = record.ClaimId,
                    Verification = (int)record.Verification,
                });
            }

            return new KnowledgeStoreData { NextId = knowledge.NextId, Records = records.ToArray() };
        }

        private static void RestoreKnowledge(KnowledgeStore knowledge, KnowledgeStoreData data)
        {
            var ids = new HashSet<long>();
            foreach (var record in Require(data.Records, "knowledge records"))
            {
                Require(record, "knowledge record");
                var key = new KnowledgeKey(record.Key);
                var owner = new EntityId(record.Owner);
                if (!ids.Add(record.Id) || (record.ClaimId == 0 && knowledge.Knows(owner, key)) || (record.ClaimId > 0 && knowledge.KnowsClaim(owner, record.ClaimId)))
                {
                    throw new SnapshotException($"{owner} knows {key} twice.");
                }

                knowledge.Add(new KnowledgeRecord(
                    record.Id,
                    owner,
                    key,
                    Enum<KnowledgeChannel>(record.Channel),
                    Enum<KnowledgeClassification>(record.Classification),
                    new GameTime(record.AcquiredTime), record.ClaimId, Enum<KnowledgeVerification>(record.Verification)));
            }

            knowledge.RestoreNextId(data.NextId);
        }

        private static bool IsKind(RuntimeWorldState world, EntityId entity, EntityKind kind) =>
            entity.IsValid && world.Entities.TryGetKind(entity, out var actual) && actual == kind;

        private static EntityId Entity(long value) => value == 0 ? EntityId.None : new EntityId(value);

        private static IEnumerable<AbilityActivation> Concat(IReadOnlyList<AbilityActivation> a, IReadOnlyList<AbilityActivation> b)
        {
            foreach (var x in a)
            {
                yield return x;
            }

            foreach (var x in b)
            {
                yield return x;
            }
        }
    }
}
