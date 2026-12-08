using System;
using System.Globalization;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Knowledge
{
    public static class ClaimOperations
    {
        public static KnowledgeKey ArrivalKey(EntityId actor, int step) => new KnowledgeKey("Npc.Arrival." + actor.Value.ToString(CultureInfo.InvariantCulture) + "." + step.ToString(CultureInfo.InvariantCulture));
        public static WorldOperation Assert(EntityId speaker, KnowledgeKey key, string value, KnowledgeTemporalScope scope, long occurrenceTime) =>
            new AssertOperation(speaker, key, value, scope, occurrenceTime);

        internal static void LearnClaim(RuntimeWorldState world, WorldOperationContext context, EntityId owner, ClaimRecord claim, KnowledgeChannel channel, KnowledgeVerification verification)
        {
            if (world.Knowledge.KnowsClaim(owner, claim.Id)) return;
            var classification = claim.Scope == KnowledgeTemporalScope.Historical ? KnowledgeClassification.Historical
                : claim.Scope == KnowledgeTemporalScope.Predictive ? KnowledgeClassification.Predictive : KnowledgeClassification.LoopSpecific;
            var record = new KnowledgeRecord(world.Knowledge.NextId, owner, claim.Key, channel, classification, context.Time, claim.Id, verification);
            world.Knowledge.Add(record);
            context.RecordUndo(() => world.Knowledge.Remove(record));
            context.Emit(WorldEventType.KnowledgeAcquired, owner);
        }

        internal static void AddClaim(RuntimeWorldState world, WorldOperationContext context, ClaimRecord claim)
        {
            world.KnowledgeSources.Add(claim);
            context.RecordUndo(() => world.KnowledgeSources.RemoveClaim(claim.Id));
            context.Emit(WorldEventType.ClaimRecorded, claim.Speaker);
        }

        /// <summary>Called only when an NPC actually arrives. It knows its own location, not anyone else's private actions.</summary>
        internal static void ObserveArrival(RuntimeWorldState world, WorldOperationContext context, NpcState state)
        {
            var occurrence = "Npc.Arrival." + state.Actor.Value.ToString(CultureInfo.InvariantCulture) + "." + state.StepIndex.ToString(CultureInfo.InvariantCulture)
                + "." + context.Time.Milliseconds.ToString(CultureInfo.InvariantCulture);
            if (world.KnowledgeSources.HasOccurrence(state.Actor, occurrence)) return;
            var key = ArrivalKey(state.Actor, state.StepIndex);
            var p = state.Destination;
            var value = p.X.ToString("R", CultureInfo.InvariantCulture) + "," + p.Y.ToString("R", CultureInfo.InvariantCulture) + "," + p.Z.ToString("R", CultureInfo.InvariantCulture);
            var observation = new ObservationRecord(world.KnowledgeSources.NextObservationId, state.Actor, key, value, context.Time, p, occurrence);
            world.KnowledgeSources.Add(observation);
            context.RecordUndo(() => world.KnowledgeSources.RemoveObservation(observation.Id));
            context.Emit(WorldEventType.ObservationRecorded, state.Actor);
            var id = world.KnowledgeSources.NextClaimId;
            var claim = new ClaimRecord(id, key, value, state.Actor, context.Time, KnowledgeTemporalScope.CurrentLoop, context.Time.Milliseconds, observation.Id, 0, id);
            AddClaim(world, context, claim);
            LearnClaim(world, context, state.Actor, claim, KnowledgeChannel.Observation, KnowledgeVerification.DirectObservation);
        }

        private sealed class AssertOperation : WorldOperation
        {
            private readonly EntityId _speaker;
            private readonly KnowledgeKey _key;
            private readonly string _value;
            private readonly KnowledgeTemporalScope _scope;
            private readonly long _time;
            public AssertOperation(EntityId speaker, KnowledgeKey key, string value, KnowledgeTemporalScope scope, long time)
            {
                if (!key.IsValid || string.IsNullOrEmpty(value) || !Enum.IsDefined(typeof(KnowledgeTemporalScope), scope)) throw new ArgumentException("Invalid assertion.");
                _speaker = speaker; _key = key; _value = value; _scope = scope; _time = time;
            }
            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (!world.Entities.TryGetKind(_speaker, out var kind) || kind != EntityKind.Actor) return WorldRuleViolation.InvalidActor;
                if (world.Health.IsDead(_speaker)) return WorldRuleViolation.ActorDead;
                if ((_scope == KnowledgeTemporalScope.Historical ? _time > 0 : _time < 0)
                    || (_scope != KnowledgeTemporalScope.Predictive && _time > context.Time.Milliseconds)) return WorldRuleViolation.InvalidClaim;
                var id = world.KnowledgeSources.NextClaimId;
                var claim = new ClaimRecord(id, _key, _value, _speaker, context.Time, _scope, _time, 0, 0, id);
                AddClaim(world, context, claim);
                LearnClaim(world, context, _speaker, claim, KnowledgeChannel.Communication, KnowledgeVerification.Unverified);
                return WorldRuleViolation.None;
            }
        }
    }
}
