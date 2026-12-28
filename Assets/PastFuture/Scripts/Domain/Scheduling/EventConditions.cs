using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.Transit;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Scheduling
{
    /// <summary>Result of one condition read (Handover 16-4 "Satisfied/Unsatisfied/Unavailable/Error", ADR-599).</summary>
    public enum EventConditionResult
    {
        Satisfied = 1,
        Unsatisfied = 2,

        /// <summary>The fact cannot be read (e.g. no logical position). Never counted as satisfied.</summary>
        Unavailable = 3,

        /// <summary>The condition is malformed for this world. Never counted as satisfied; the event faults.</summary>
        Error = 4,
    }

    /// <summary>What one condition reads (ADR-599). Only world facts that already exist; no beliefs, no TruthCatalog.</summary>
    public enum EventConditionKind
    {
        /// <summary>No confirmed death of the participant.</summary>
        ParticipantAlive = 1,

        /// <summary>A confirmed death of the participant.</summary>
        ParticipantDead = 2,

        /// <summary>Alive and not incapacitated by an unrecovered injury (ADR-596/597).</summary>
        ParticipantCapable = 3,

        /// <summary>The participant's logical NPC position (<c>NpcState.PositionAt</c>) is within the radius of a point.</summary>
        ParticipantWithin = 4,

        /// <summary>
        /// The protagonist's last recorded pose (<c>PlayerPoseStore</c>, ADR-602) is within the radius of a point (ADR-607).
        /// Unavailable without a recorded pose; an Error when the role is bound to anyone but the protagonist.
        /// </summary>
        ProtagonistWithin = 5,

        /// <summary>
        /// No call reaches the participant (ADR-648): dead, incapacitated, or the named event, in which it cut itself off, has
        /// happened. Derived, never saved. About the world only: a caller learns no more than that nobody answered.
        /// </summary>
        ParticipantUnreachable = 6,

        /// <summary>
        /// The moving car meets the protagonist where it last was recorded (ADR-649, <c>VehicleRunDefinition.Strikes</c>). Unavailable
        /// and Error as <see cref="ProtagonistWithin"/>.
        /// </summary>
        ProtagonistStruck = 7,

        /// <summary>
        /// The item does not lie in the site: it is held, handed over, destroyed or somewhere else (ADR-650). The role is who
        /// looks for it there. Unavailable for an item without a place.
        /// </summary>
        ItemMissing = 8,
    }

    /// <summary>A role of an event bound to one actor (16-4 Bindings). Immutable.</summary>
    public sealed class EventParticipant
    {
        public EventParticipant(string role, EntityId actor)
        {
            if (string.IsNullOrWhiteSpace(role)) throw new ArgumentException("Role must not be empty.", nameof(role));
            if (!actor.IsValid) throw new ArgumentException("Participant must be a valid entity.", nameof(actor));
            Role = role;
            Actor = actor;
        }

        public string Role { get; }
        public EntityId Actor { get; }
        public override string ToString() => $"{Role}={Actor}";
    }

    /// <summary>One authored condition (16-4 Preconditions/CancelConditions, ADR-599 subset). Pure read. Immutable.</summary>
    public sealed class EventConditionDefinition
    {
        private EventConditionDefinition(string id, EventConditionKind kind, string role, WorldPosition position, float radius, string eventType = null, VehicleRunDefinition run = null,
            EntityId item = default, SiteDefinition site = null)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Condition id must not be empty.", nameof(id));
            if (string.IsNullOrWhiteSpace(role)) throw new ArgumentException("Condition role must not be empty.", nameof(role));
            if (!Enum.IsDefined(typeof(EventConditionKind), kind)) throw new ArgumentOutOfRangeException(nameof(kind));
            if ((kind == EventConditionKind.ParticipantWithin || kind == EventConditionKind.ProtagonistWithin) && !(radius > 0f && !float.IsInfinity(radius)))
                throw new ArgumentOutOfRangeException(nameof(radius), radius, "A radius must be positive and finite.");
            Id = id;
            Kind = kind;
            Role = role;
            Position = position;
            if ((kind == EventConditionKind.ParticipantUnreachable) != !string.IsNullOrEmpty(eventType)) throw new ArgumentException("Only an unreachable participant names an event.", nameof(eventType));
            if ((kind == EventConditionKind.ProtagonistStruck) != (run != null)) throw new ArgumentException("Only a collision names a car.", nameof(run));
            Radius = radius;
            EventType = eventType;
            Run = run;
            if ((kind == EventConditionKind.ItemMissing) != (item.IsValid && site != null)) throw new ArgumentException("Only a missing item names an item and a site.", nameof(item));
            Item = item;
            Site = site;
        }

        public string Id { get; }
        public EventConditionKind Kind { get; }
        public string Role { get; }

        /// <summary>The point of <see cref="EventConditionKind.ParticipantWithin"/>; unused otherwise.</summary>
        public WorldPosition Position { get; }

        public float Radius { get; }

        /// <summary>The event of <see cref="EventConditionKind.ParticipantUnreachable"/>, scheduled once by the initial world; null otherwise.</summary>
        public string EventType { get; }

        /// <summary>The car of <see cref="EventConditionKind.ProtagonistStruck"/>; null otherwise.</summary>
        public VehicleRunDefinition Run { get; }

        /// <summary>The item and the site of <see cref="EventConditionKind.ItemMissing"/>; none otherwise.</summary>
        public EntityId Item { get; }
        public SiteDefinition Site { get; }

        public static EventConditionDefinition Alive(string id, string role) => new EventConditionDefinition(id, EventConditionKind.ParticipantAlive, role, default, 0f);
        public static EventConditionDefinition Dead(string id, string role) => new EventConditionDefinition(id, EventConditionKind.ParticipantDead, role, default, 0f);
        public static EventConditionDefinition Capable(string id, string role) => new EventConditionDefinition(id, EventConditionKind.ParticipantCapable, role, default, 0f);
        public static EventConditionDefinition Within(string id, string role, WorldPosition position, float radius) =>
            new EventConditionDefinition(id, EventConditionKind.ParticipantWithin, role, position, radius);
        public static EventConditionDefinition ProtagonistWithin(string id, string role, WorldPosition position, float radius) =>
            new EventConditionDefinition(id, EventConditionKind.ProtagonistWithin, role, position, radius);

        public static EventConditionDefinition Unreachable(string id, string role, string eventType) =>
            new EventConditionDefinition(id, EventConditionKind.ParticipantUnreachable, role, default, 0f, eventType);

        public static EventConditionDefinition Struck(string id, string role, VehicleRunDefinition run) =>
            new EventConditionDefinition(id, EventConditionKind.ProtagonistStruck, role, default, 0f, run: run);

        public static EventConditionDefinition ItemMissing(string id, string role, EntityId item, SiteDefinition site) =>
            new EventConditionDefinition(id, EventConditionKind.ItemMissing, role, default, 0f, item: item, site: site);

        /// <summary>Reads the world at <paramref name="time"/>; changes nothing.</summary>
        public EventConditionCheck Evaluate(RuntimeWorldState world, IReadOnlyList<EventParticipant> participants, GameTime time)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            EventParticipant bound = null;
            if (participants != null)
                foreach (var participant in participants)
                    if (participant.Role == Role) { bound = participant; break; }

            if (bound == null) return new EventConditionCheck(Id, EventConditionResult.Error, "UnboundRole", EntityId.None);
            var actor = bound.Actor;
            if (!world.Entities.TryGetKind(actor, out var kind) || kind != EntityKind.Actor)
                return new EventConditionCheck(Id, EventConditionResult.Error, "UnknownActor", actor);

            var dead = world.Health.IsDead(actor);
            switch (Kind)
            {
                case EventConditionKind.ParticipantAlive:
                    return Check(actor, !dead, dead ? "Dead" : "Alive");
                case EventConditionKind.ParticipantDead:
                    return Check(actor, dead, dead ? "Dead" : "Alive");
                case EventConditionKind.ParticipantCapable:
                    if (dead) return Check(actor, false, "Dead");
                    return world.Health.IsIncapacitated(actor) ? Check(actor, false, "Incapacitated") : Check(actor, true, "Capable");
                case EventConditionKind.ParticipantUnreachable:
                    if (dead) return Check(actor, true, "Dead");
                    if (world.Health.IsIncapacitated(actor)) return Check(actor, true, "Incapacitated");
                    var cutOff = world.Schedule.TryGetByOccurrence(EventType, ScheduledEventDefinition.InitialOccurrence, out var gone)
                        && gone.Outcome == ScheduledEventOutcome.Executed;
                    return Check(actor, cutOff, cutOff ? "CutOff" : "Reachable");
                case EventConditionKind.ParticipantWithin:
                    if (!world.Npcs.TryGet(actor, out var npc))
                        return new EventConditionCheck(Id, EventConditionResult.Unavailable, "NoLogicalPosition", actor);
                    return Inside(actor, npc.PositionAt(time));
                case EventConditionKind.ItemMissing:
                    if (!world.Items.TryGetPlacement(Item, out var placement) || !world.Items.TryGetSpatial(Item, out var spatial))
                        return new EventConditionCheck(Id, EventConditionResult.Unavailable, "NoItemPosition", actor);
                    var there = placement.Kind == PastFuture.Domain.Items.ItemPlacementKind.InWorld && Site.Contains(spatial.Pose.Position);
                    return Check(actor, !there, there ? "InPlace" : "Missing");
                case EventConditionKind.ProtagonistWithin:
                case EventConditionKind.ProtagonistStruck:
                    if (actor != world.LoopState.Protagonist)
                        return new EventConditionCheck(Id, EventConditionResult.Error, "NotProtagonist", actor);
                    var pose = world.PlayerPose.Current;
                    if (pose == null || pose.Actor != actor)
                        return new EventConditionCheck(Id, EventConditionResult.Unavailable, "NoPlayerPose", actor);
                    if (Kind == EventConditionKind.ProtagonistWithin) return Inside(actor, pose.Pose.Position);
                    var struck = Run.Strikes(world, time, pose.Pose.Position);
                    return Check(actor, struck, struck ? "Struck" : "Clear");
                default:
                    return new EventConditionCheck(Id, EventConditionResult.Error, "UnknownKind", actor);
            }
        }

        private EventConditionCheck Inside(EntityId actor, WorldPosition at)
        {
            var dx = at.X - Position.X;
            var dy = at.Y - Position.Y;
            var dz = at.Z - Position.Z;
            var inside = dx * dx + dy * dy + dz * dz <= Radius * Radius;
            return Check(actor, inside, inside ? "Inside" : "Outside");
        }

        private EventConditionCheck Check(EntityId actor, bool satisfied, string reason) =>
            new EventConditionCheck(Id, satisfied ? EventConditionResult.Satisfied : EventConditionResult.Unsatisfied, reason, actor);

        public override string ToString() => $"{Id}:{Kind}({Role})";
    }

    /// <summary>
    /// How a scheduled event is gated by real world state (Handover 16-4 subset, ADR-599): the bound participants,
    /// cancel conditions (any satisfied → Cancelled), preconditions (all satisfied → runs), and how long it may wait
    /// after its original time (window) with the retry interval. Not yet: triggers other than AtGameTime, replacement,
    /// follow-up events. Immutable.
    /// </summary>
    public sealed class EventConditionPolicy
    {
        private readonly EventParticipant[] _participants;
        private readonly EventConditionDefinition[] _preconditions;
        private readonly EventConditionDefinition[] _cancelConditions;

        public EventConditionPolicy(
            IEnumerable<EventParticipant> participants,
            IEnumerable<EventConditionDefinition> preconditions,
            IEnumerable<EventConditionDefinition> cancelConditions,
            GameDuration window,
            GameDuration retryInterval,
            bool testTraceOnlyEffect = false,
            EventMemory memory = null,
            EventMessage message = null,
            EntityId destroys = default)
        {
            _participants = Copy(participants, nameof(participants));
            _preconditions = Copy(preconditions, nameof(preconditions));
            _cancelConditions = Copy(cancelConditions, nameof(cancelConditions));
            if (_participants.Length == 0) throw new ArgumentException("A gated event needs participants.", nameof(participants));
            var roles = new HashSet<string>(StringComparer.Ordinal);
            var actors = new HashSet<EntityId>();
            foreach (var participant in _participants)
                if (!roles.Add(participant.Role) || !actors.Add(participant.Actor))
                    throw new ArgumentException("Participant roles and actors must be distinct.", nameof(participants));
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var condition in Concat())
            {
                if (!ids.Add(condition.Id)) throw new ArgumentException($"Condition {condition.Id} is defined twice.");
                if (!roles.Contains(condition.Role)) throw new ArgumentException($"Condition {condition} names an unknown role.");
            }

            if (window.Milliseconds < 0) throw new ArgumentOutOfRangeException(nameof(window), window, "The window must not be negative.");
            if (retryInterval.Milliseconds <= 0) throw new ArgumentOutOfRangeException(nameof(retryInterval), retryInterval, "Retries need a positive interval.");
            Window = window;
            RetryInterval = retryInterval;
            if ((testTraceOnlyEffect ? 1 : 0) + (memory != null ? 1 : 0) + (message != null ? 1 : 0) + (destroys.IsValid ? 1 : 0) > 1) throw new ArgumentException("An event has one effect.", nameof(memory));
            if (memory?.Role != null && !roles.Contains(memory.Role)) throw new ArgumentException("The memory names an unknown role.", nameof(memory));
            if (message != null && (!roles.Contains(message.SenderRole) || !roles.Contains(message.RecipientRole))) throw new ArgumentException("The message names an unknown role.", nameof(message));
            TestTraceOnlyEffect = testTraceOnlyEffect;
            Memory = memory;
            Message = message;
            Destroys = destroys;
        }

        public IReadOnlyList<EventParticipant> Participants => _participants;
        public IReadOnlyList<EventConditionDefinition> Preconditions => _preconditions;
        public IReadOnlyList<EventConditionDefinition> CancelConditions => _cancelConditions;

        /// <summary>How long after the original time the preconditions may still be met.</summary>
        public GameDuration Window { get; }

        public GameDuration RetryInterval { get; }

        /// <summary>
        /// Test fixtures only (ADR-599): when the conditions hold, the event's only effect is a causal trace fact that it
        /// was held by its participants. Formal content never uses it; formal events without an authored effect are not
        /// scheduled at all.
        /// </summary>
        public bool TestTraceOnlyEffect { get; }

        /// <summary>
        /// The effect of a formal event that is only known to have happened (ADR-647): each participant remembers it, and the
        /// causal trace says it was held. Null when the event has another effect.
        /// </summary>
        public EventMemory Memory { get; }

        /// <summary>The effect of a formal event that is news from one participant to another (ADR-648), or null.</summary>
        public EventMessage Message { get; }

        /// <summary>The effect of a formal event in which the first participant destroys an item (ADR-650), or None.</summary>
        public EntityId Destroys { get; }

        public EntityId ActorOf(string role)
        {
            foreach (var participant in _participants) if (participant.Role == role) return participant.Actor;
            return EntityId.None;
        }

        private IEnumerable<EventConditionDefinition> Concat()
        {
            foreach (var c in _preconditions) yield return c;
            foreach (var c in _cancelConditions) yield return c;
        }

        private static T[] Copy<T>(IEnumerable<T> values, string name) where T : class
        {
            var list = new List<T>(values ?? Array.Empty<T>());
            foreach (var value in list) if (value == null) throw new ArgumentException("Null entry.", name);
            return list.ToArray();
        }
    }

    /// <summary>What the participants of an event remember of it (ADR-647). Immutable.</summary>
    public sealed class EventMemory
    {
        /// <param name="role">The only participant who remembers it (ADR-648), e.g. who called in vain; null for all of them.</param>
        public EventMemory(KnowledgeKey key, string value, string role = null)
        {
            if (!key.IsValid || string.IsNullOrEmpty(value) || role == string.Empty) throw new ArgumentException("A memory needs a key and a value.");
            Role = role;
            Key = key;
            Value = value;
        }

        public KnowledgeKey Key { get; }
        public string Value { get; }
        public string Role { get; }
    }

    /// <summary>
    /// What one participant writes to another when the event happens (ADR-648). The sender states it from its own situation; the
    /// recipient knows it only after it has arrived and been read. Immutable.
    /// </summary>
    public sealed class EventMessage
    {
        public EventMessage(string senderRole, string recipientRole, KnowledgeKey key, string value, GameDuration delay)
        {
            if (string.IsNullOrEmpty(senderRole) || string.IsNullOrEmpty(recipientRole) || senderRole == recipientRole || !key.IsValid
                || string.IsNullOrEmpty(value) || delay.Milliseconds <= 0) throw new ArgumentException("A message needs two people, words and time to arrive.");
            SenderRole = senderRole;
            RecipientRole = recipientRole;
            Key = key;
            Value = value;
            Delay = delay;
        }

        public string SenderRole { get; }
        public string RecipientRole { get; }
        public KnowledgeKey Key { get; }
        public string Value { get; }
        public GameDuration Delay { get; }
    }

    /// <summary>One condition read during an evaluation. Immutable and saved with the event (ADR-599).</summary>
    public sealed class EventConditionCheck
    {
        public EventConditionCheck(string conditionId, EventConditionResult result, string reason, EntityId actor)
        {
            if (string.IsNullOrWhiteSpace(conditionId)) throw new ArgumentException("Condition id must not be empty.", nameof(conditionId));
            if (!Enum.IsDefined(typeof(EventConditionResult), result)) throw new ArgumentOutOfRangeException(nameof(result));
            if (string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("Reason must not be empty.", nameof(reason));
            ConditionId = conditionId;
            Result = result;
            Reason = reason;
            Actor = actor;
        }

        public string ConditionId { get; }
        public EventConditionResult Result { get; }
        public string Reason { get; }

        /// <summary>The bound participant it read, or None when the role was unbound.</summary>
        public EntityId Actor { get; }

        public override string ToString() => $"{ConditionId}={Result}({Reason})";
    }

    /// <summary>What the evaluation decided for the event (ADR-599).</summary>
    public enum EventEvaluationDecision
    {
        Proceed = 1,

        /// <summary>Preconditions not met yet; deferred within the window.</summary>
        Waiting = 2,

        Cancelled = 3,
        Expired = 4,
        Faulted = 5,
    }

    /// <summary>The last evaluation of a gated event (16-4 LastEvaluation). Immutable; saved with the event.</summary>
    public sealed class EventEvaluation
    {
        private readonly EventConditionCheck[] _checks;

        public EventEvaluation(GameTime time, EventEvaluationDecision decision, IEnumerable<EventConditionCheck> checks)
        {
            if (!Enum.IsDefined(typeof(EventEvaluationDecision), decision)) throw new ArgumentOutOfRangeException(nameof(decision));
            var list = new List<EventConditionCheck>(checks ?? throw new ArgumentNullException(nameof(checks)));
            foreach (var check in list) if (check == null) throw new ArgumentException("Null check.", nameof(checks));
            Time = time;
            Decision = decision;
            _checks = list.ToArray();
        }

        public GameTime Time { get; }
        public EventEvaluationDecision Decision { get; }
        public IReadOnlyList<EventConditionCheck> Checks => _checks;

        public override string ToString() => $"{Decision}@{Time} [{string.Join(", ", (object[])_checks)}]";
    }
}
