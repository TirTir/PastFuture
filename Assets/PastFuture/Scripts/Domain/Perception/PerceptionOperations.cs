using System;
using System.Collections.Generic;
using System.Globalization;
using PastFuture.Domain.Causality;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Physics;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Perception
{
    /// <summary>
    /// Witnessing and perceived rescue (ADR-600). A stimulus is recorded by the operation that makes the phenomenon real
    /// (hazard flight, contact injury, telekinesis on a hazard). In phase 3 <see cref="Resolve"/> decides who actually saw
    /// it from logical positions and the profile's occluders, and gives each witness its own direct observation. A witness
    /// that saw the actor of anomalous motion during a fall credits that actor once, but only when the hazard actually
    /// settled without injuring anyone (<see cref="CreditRescue"/>). Nobody learns the ability's name or rules.
    /// </summary>
    public static class PerceptionOperations
    {
        public const string Rule = "Perception.Witness";
        public const string RescueRule = "Perception.Rescue";

        public static KnowledgeKey PhenomenonKey(StimulusKind kind, EntityId source) =>
            new KnowledgeKey("Perception." + kind + "." + source.Value.ToString(CultureInfo.InvariantCulture));

        public static KnowledgeKey ActorKey(EntityId source) =>
            new KnowledgeKey("Perception.ActorNear." + source.Value.ToString(CultureInfo.InvariantCulture));

        public static WorldOperation Initialize(PerceptionProfile profile) => new InitializeOperation(profile);
        public static WorldOperation Resolve(long stimulus, long executionSequence) => new ResolveOperation(stimulus, executionSequence);
        public static WorldOperation CreditRescue(EntityId hazard, long executionSequence) => new CreditOperation(hazard, executionSequence);

        /// <summary>Records a phenomenon when the loop defines perception; otherwise does nothing.</summary>
        internal static void RecordStimulus(RuntimeWorldState world, WorldOperationContext context, StimulusKind kind, EntityId source,
            EntityId subject, WorldPosition location, WorldPosition? actorPosition, GameTime time, bool duringFall)
        {
            var store = world.Perception;
            if (store.Profile == null) return;
            var previousNext = store.NextStimulusId;
            var stimulus = new StimulusRecord(previousNext, kind, source, subject, location, actorPosition, time, duringFall, 0);
            store.Set(stimulus);
            context.RecordUndo(() => store.RemoveStimulus(stimulus.Id, previousNext));
            context.Emit(WorldEventType.PerceptionChanged, source, subject);
        }

        /// <summary>Hazards whose actual flight ended without injury and whose rescue some living witness saw but has not credited.</summary>
        public static IReadOnlyList<EntityId> PendingRescues(RuntimeWorldState world)
        {
            var result = new List<EntityId>();
            if (world.Perception.Profile == null) return result;
            foreach (var hazard in world.FallingHazards.GetAll())
            {
                if (!IsRescued(world, hazard.Item)) continue;
                foreach (var candidate in Candidates(world, hazard.Item))
                    if (!world.Perception.TryGetCredit(hazard.Item, candidate.Record.Witness, out _)) { result.Add(hazard.Item); break; }
            }
            return result;
        }

        /// <summary>The hazard settled and hurt nobody: the actual outcome a rescue credit requires.</summary>
        public static bool IsRescued(RuntimeWorldState world, EntityId hazard)
        {
            if (!world.FallingHazards.TryGet(hazard, out var state) || state.Status != FallingHazardStatus.Settled) return false;
            foreach (var injury in world.Health.GetInjuries()) if (injury.Hazard == hazard) return false;
            return true;
        }

        /// <summary>First sighting of the actor per witness, over anomalous motion during the fall, in stimulus order.</summary>
        internal static IReadOnlyList<(StimulusRecord Stimulus, WitnessRecord Record)> Candidates(RuntimeWorldState world, EntityId hazard)
        {
            var result = new List<(StimulusRecord, WitnessRecord)>();
            var seen = new HashSet<EntityId>();
            foreach (var stimulus in world.Perception.Stimuli)
            {
                if (stimulus.Kind != StimulusKind.AnomalousMotion || stimulus.Source != hazard || !stimulus.DuringFall || !stimulus.IsResolved) continue;
                foreach (var record in world.Perception.Witnesses)
                    if (record.Stimulus == stimulus.Id && record.SawActor && !world.Health.IsDead(record.Witness) && seen.Add(record.Witness))
                        result.Add((stimulus, record));
            }
            return result;
        }

        private static long Observe(RuntimeWorldState world, WorldOperationContext context, EntityId observer, KnowledgeKey key, string value,
            WorldPosition position, string occurrence)
        {
            var observation = new ObservationRecord(world.KnowledgeSources.NextObservationId, observer, key, value, context.Time, position, occurrence);
            world.KnowledgeSources.Add(observation);
            context.RecordUndo(() => world.KnowledgeSources.RemoveObservation(observation.Id));
            context.Emit(WorldEventType.ObservationRecorded, observer);
            var id = world.KnowledgeSources.NextClaimId;
            var claim = new ClaimRecord(id, key, value, observer, context.Time, KnowledgeTemporalScope.CurrentLoop, context.Time.Milliseconds, observation.Id, 0, id);
            ClaimOperations.AddClaim(world, context, claim);
            ClaimOperations.LearnClaim(world, context, observer, claim, KnowledgeChannel.Observation, KnowledgeVerification.DirectObservation);
            return observation.Id;
        }

        private static string Text(WorldPosition p) => p.X.ToString("R", CultureInfo.InvariantCulture) + "," + p.Y.ToString("R", CultureInfo.InvariantCulture)
            + "," + p.Z.ToString("R", CultureInfo.InvariantCulture);

        private static string Id(EntityId id) => id.Value.ToString(CultureInfo.InvariantCulture);

        private static WorldRuleViolation Trace(RuntimeWorldState world, WorldOperationContext context, string occurrence, string rule, string kind,
            EntityId subject, EntityId related, string sourceKey, long sequence, long[] parents, out long node)
        {
            node = 0;
            var violation = CausalTraceOperations.Record(occurrence, rule, kind, subject, related, sourceKey, sequence, parents).Apply(world, context);
            if (violation != WorldRuleViolation.None) return violation;
            if (!world.Causality.TryGetByOccurrence(occurrence, out var recorded)) return WorldRuleViolation.InvalidCausalTrace;
            node = recorded.Id;
            return WorldRuleViolation.None;
        }

        private sealed class InitializeOperation : WorldOperation
        {
            private readonly PerceptionProfile _profile;
            public InitializeOperation(PerceptionProfile profile) => _profile = profile ?? throw new ArgumentNullException(nameof(profile));
            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (world.Perception.Profile != null) return WorldRuleViolation.InvalidPerception;
                world.Perception.SetProfile(_profile);
                context.RecordUndo(() => world.Perception.SetProfile(null));
                return WorldRuleViolation.None;
            }
        }

        private sealed class ResolveOperation : WorldOperation
        {
            private readonly long _stimulus, _sequence;
            public ResolveOperation(long stimulus, long sequence) { _stimulus = stimulus; _sequence = sequence; }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var store = world.Perception;
                var profile = store.Profile;
                if (profile == null || _sequence <= 0 || !store.TryGetStimulus(_stimulus, out var stimulus) || stimulus.IsResolved
                    || stimulus.Time > context.Time)
                    return WorldRuleViolation.InvalidPerception;

                var subject = stimulus.Subject.IsValid ? stimulus.Subject : stimulus.Source;
                var related = stimulus.Subject.IsValid ? stimulus.Source : EntityId.None;
                var violation = Trace(world, context, stimulus.Occurrence, Rule, stimulus.Kind.ToString(), subject, related, stimulus.Occurrence,
                    _sequence, Array.Empty<long>(), out var stimulusNode);
                if (violation != WorldRuleViolation.None) return violation;

                var phenomenon = stimulus.Kind == StimulusKind.ActorInjured ? Id(stimulus.Subject) : Text(stimulus.Location);
                foreach (var npc in world.Npcs.GetAll())
                {
                    if (world.Health.IsDead(npc.Actor) || npc.Actor == stimulus.Subject) continue;
                    var feet = npc.PositionAt(stimulus.Time);
                    var eye = profile.Eye(feet);
                    if (!profile.CanSee(eye, stimulus.Location)) continue;
                    var sawActor = stimulus.Kind == StimulusKind.AnomalousMotion && stimulus.ActorPosition.HasValue
                        && profile.CanSee(eye, profile.Body(stimulus.ActorPosition.Value));
                    var observation = Observe(world, context, npc.Actor, PhenomenonKey(stimulus.Kind, stimulus.Source), phenomenon, feet, stimulus.Occurrence);
                    var actorObservation = sawActor
                        ? Observe(world, context, npc.Actor, ActorKey(stimulus.Source), Id(stimulus.Subject), feet, stimulus.Occurrence + ".Actor")
                        : 0;
                    var occurrence = "Perception.Witness." + stimulus.Id.ToString(CultureInfo.InvariantCulture) + "." + Id(npc.Actor);
                    violation = Trace(world, context, occurrence, Rule, "Witnessed", npc.Actor, subject, stimulus.Occurrence, _sequence,
                        new[] { stimulusNode }, out var witnessNode);
                    if (violation != WorldRuleViolation.None) return violation;
                    var record = new WitnessRecord(stimulus.Id, npc.Actor, feet, observation, actorObservation, witnessNode);
                    store.Add(record);
                    context.RecordUndo(() => store.Remove(record));
                }

                var previous = stimulus;
                store.Set(stimulus.Resolved(stimulusNode));
                context.RecordUndo(() => store.Set(previous));
                context.Emit(WorldEventType.PerceptionChanged, stimulus.Source, stimulus.Subject);
                return WorldRuleViolation.None;
            }
        }

        private sealed class CreditOperation : WorldOperation
        {
            private readonly EntityId _hazard;
            private readonly long _sequence;
            public CreditOperation(EntityId hazard, long sequence) { _hazard = hazard; _sequence = sequence; }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var store = world.Perception;
                if (store.Profile == null || _sequence <= 0 || !IsRescued(world, _hazard)) return WorldRuleViolation.InvalidPerception;
                foreach (var candidate in Candidates(world, _hazard))
                {
                    var record = candidate.Record;
                    if (store.TryGetCredit(_hazard, record.Witness, out _)) continue;
                    var rescuer = candidate.Stimulus.Subject;
                    long claim = 0;
                    foreach (var c in world.KnowledgeSources.Claims) if (c.ObservationId == record.ActorObservation) claim = c.Id;
                    if (claim == 0) return WorldRuleViolation.InvalidPerception;

                    var social = world.NpcSocial;
                    var memory = new NpcMemoryRecord(social.NextMemoryId, record.Witness, rescuer, NpcMemoryKind.RescueWitnessed, 0, claim, "", context.Time);
                    social.Add(memory);
                    context.RecordUndo(() => social.RemoveMemory(memory.Id));
                    context.Emit(WorldEventType.NpcMemoryRecorded, record.Witness, rescuer);

                    var exists = social.TryGetRelationship(record.Witness, rescuer, out var before);
                    var initial = exists ? before.InitialTrust : NpcSocialStore.DefaultTrust;
                    var trust = exists ? before.Trust : initial;
                    social.Set(new NpcRelationship(record.Witness, rescuer, initial, Math.Min(100, trust + store.Profile.RescueTrustReward), memory.Id));
                    context.RecordUndo(() => { if (exists) social.Set(before); else social.RemoveRelationship(record.Witness, rescuer); });
                    context.Emit(WorldEventType.NpcRelationshipChanged, record.Witness, rescuer);

                    var occurrence = "Perception.Rescue." + Id(_hazard) + "." + Id(record.Witness);
                    var violation = Trace(world, context, occurrence, RescueRule, "RescuePerceived", record.Witness, rescuer, candidate.Stimulus.Occurrence,
                        _sequence, new[] { record.Trace }, out var node);
                    if (violation != WorldRuleViolation.None) return violation;
                    var credit = new RescueCredit(_hazard, record.Witness, rescuer, candidate.Stimulus.Id, memory.Id, node, context.Time);
                    store.Add(credit);
                    context.RecordUndo(() => store.Remove(credit));
                }
                return WorldRuleViolation.None;
            }
        }
    }
}
