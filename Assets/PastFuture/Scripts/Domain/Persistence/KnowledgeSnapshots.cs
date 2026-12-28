using System;
using System.Collections.Generic;
using PastFuture.Domain.Communication;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Persistence
{
    internal static class KnowledgeSnapshots
    {
        internal static ClaimData ToData(ClaimRecord c) => new ClaimData
        { Id = c.Id, Key = c.Key.Value, Value = c.Value, Speaker = c.Speaker.Value, AssertedAt = c.AssertedAt.Milliseconds,
          Scope = (int)c.Scope, OccurrenceTime = c.OccurrenceTime, ObservationId = c.ObservationId, ParentId = c.ParentId, RootId = c.RootId, MessageId = c.MessageId };
        internal static ClaimRecord FromData(ClaimData c)
        {
            WorldSnapshot.Require(c, "claim");
            return new ClaimRecord(c.Id, new KnowledgeKey(c.Key), c.Value, new EntityId(c.Speaker), new GameTime(c.AssertedAt),
                WorldSnapshot.Enum<KnowledgeTemporalScope>(c.Scope), c.OccurrenceTime, c.ObservationId, c.ParentId, c.RootId, c.MessageId);
        }
        internal static ObservationData ToData(ObservationRecord o) => o == null ? null : new ObservationData
        { Id = o.Id, Observer = o.Observer.Value, Key = o.Key.Value, Value = o.Value, Time = o.Time.Milliseconds,
          Position = new PositionData { X = o.Position.X, Y = o.Position.Y, Z = o.Position.Z }, Occurrence = o.Occurrence };
        internal static ObservationRecord FromData(ObservationData o)
        {
            if (o == null) return null;
            var p = WorldSnapshot.Require(o.Position, "observation position");
            return new ObservationRecord(o.Id, new EntityId(o.Observer), new KnowledgeKey(o.Key), o.Value, new GameTime(o.Time), new WorldPosition(p.X, p.Y, p.Z), o.Occurrence);
        }
        internal static KnowledgeSourcesData CaptureSources(KnowledgeSourceStore sources)
        {
            var observations = new List<ObservationData>();
            var claims = new List<ClaimData>();
            foreach (var o in sources.Observations) observations.Add(ToData(o));
            foreach (var c in sources.Claims) claims.Add(ToData(c));
            return new KnowledgeSourcesData { NextObservationId = sources.NextObservationId, NextClaimId = sources.NextClaimId, Observations = observations.ToArray(), Claims = claims.ToArray() };
        }
        internal static void RestoreSources(KnowledgeSourceStore store, KnowledgeSourcesData data)
        {
            WorldSnapshot.Require(data, "knowledge sources");
            foreach (var o in WorldSnapshot.Require(data.Observations, "observations")) store.Add(FromData(WorldSnapshot.Require(o, "observation")));
            foreach (var c in WorldSnapshot.Require(data.Claims, "claims")) store.Add(FromData(c));
            store.RestoreCounters(data.NextObservationId, data.NextClaimId);
        }
        internal static CommunicationData CaptureMessages(CommunicationStore store)
        {
            var messages = new List<MessageData>();
            foreach (var m in store.GetAll()) messages.Add(new MessageData { Id = m.Id, Sender = m.Sender.Value, Recipient = m.Recipient.Value,
                ClaimId = m.ClaimId, SentAt = m.SentAt.Milliseconds, DueAt = m.DueAt.Milliseconds, Status = (int)m.Status,
                DeliveredAt = m.DeliveredAt?.Milliseconds, ReadAt = m.ReadAt?.Milliseconds, ReadClaimId = m.ReadClaimId, ReplyToMessageId = m.ReplyToMessageId });
            return new CommunicationData { NextId = store.NextId, Messages = messages.ToArray() };
        }
        internal static void RestoreMessages(CommunicationStore store, CommunicationData data)
        {
            WorldSnapshot.Require(data, "communication");
            foreach (var m in WorldSnapshot.Require(data.Messages, "messages"))
            {
                WorldSnapshot.Require(m, "message");
                store.Add(new MessageRecord(m.Id, new EntityId(m.Sender), new EntityId(m.Recipient), m.ClaimId, new GameTime(m.SentAt), new GameTime(m.DueAt),
                    WorldSnapshot.Enum<MessageStatus>(m.Status), m.DeliveredAt.HasValue ? new GameTime(m.DeliveredAt.Value) : (GameTime?)null,
                    m.ReadAt.HasValue ? new GameTime(m.ReadAt.Value) : (GameTime?)null, m.ReadClaimId, m.ReplyToMessageId));
            }
            store.RestoreNextId(data.NextId);
        }

        internal static bool SameContent(ClaimRecord a, ClaimRecord b) => a.Key == b.Key && a.Value == b.Value && a.Scope == b.Scope && a.OccurrenceTime == b.OccurrenceTime;

        internal static PersistentClaimData ToData(PersistentClaimSnapshot snapshot)
        {
            var chain = new List<ClaimData>();
            foreach (var c in snapshot.Chain) chain.Add(ToData(c));
            return new PersistentClaimData { Owner = snapshot.Owner.Value, Chain = chain.ToArray(), Observation = ToData(snapshot.Observation),
                AcquiredAt = snapshot.AcquiredAt.Milliseconds, Channel = (int)snapshot.Channel, Verification = (int)snapshot.Verification };
        }
        internal static PersistentClaimSnapshot FromData(PersistentClaimData data)
        {
            WorldSnapshot.Require(data, "persistent claim");
            var chain = new List<ClaimRecord>();
            foreach (var c in WorldSnapshot.Require(data.Chain, "persistent provenance")) chain.Add(FromData(c));
            return new PersistentClaimSnapshot(new EntityId(data.Owner), chain, FromData(data.Observation), new GameTime(data.AcquiredAt),
                WorldSnapshot.Enum<KnowledgeChannel>(data.Channel), WorldSnapshot.Enum<KnowledgeVerification>(data.Verification));
        }
        internal static bool Matches(ObservationRecord o, ClaimRecord c) => o != null && o.Id == c.ObservationId && o.Observer == c.Speaker
            && o.Key == c.Key && o.Value == c.Value && c.Scope == KnowledgeTemporalScope.CurrentLoop && c.OccurrenceTime == o.Time.Milliseconds && c.AssertedAt >= o.Time;

        internal static void Validate(RuntimeWorldState world, List<string> errors)
        {
            bool Actor(EntityId id) => world.Entities.TryGetKind(id, out var kind) && kind == EntityKind.Actor;
            var sources = world.KnowledgeSources;
            if (sources.NextClaimId < 1 || sources.NextObservationId < 1 || world.Communication.NextId < 1 || world.Knowledge.NextId < 1) errors.Add("Invalid knowledge or communication allocator.");
            var occurrences = new HashSet<(EntityId, string)>();
            foreach (var o in sources.Observations)
            {
                if (o.Id >= sources.NextObservationId || !Actor(o.Observer) || o.Time > world.LastCommitTime || !occurrences.Add((o.Observer, o.Occurrence))) errors.Add($"Invalid observation {o.Id}.");
            }
            foreach (var c in sources.Claims)
            {
                if (c.Id >= sources.NextClaimId || (!Actor(c.Speaker) && !DeviceSnapshots.IsCopy(world, c) && !InvestigationSnapshots.IsUnsigned(world, c)) || c.AssertedAt > world.LastCommitTime) errors.Add($"Invalid claim {c.Id}.");
                if (!sources.TryGetClaim(c.RootId, out var root) || root.ParentId != 0 || root.RootId != root.Id) errors.Add($"Missing root of claim {c.Id}.");
                if (c.ObservationId > 0 && (!sources.TryGetObservation(c.ObservationId, out var o) || !Matches(o, c))) errors.Add($"Invalid observation source of claim {c.Id}.");
                if (c.ParentId > 0)
                {
                    if (!sources.TryGetClaim(c.ParentId, out var parent) || !SameContent(c, parent) || c.RootId != parent.RootId || c.AssertedAt < parent.AssertedAt)
                        errors.Add($"Invalid parent of claim {c.Id}.");
                    if (!world.Communication.TryGet(c.MessageId, out var m) || m.Status != MessageStatus.Read || m.ReadClaimId != c.Id
                        || m.ClaimId != c.ParentId || m.Sender != c.Speaker || m.SentAt != c.AssertedAt) errors.Add($"Invalid message source of claim {c.Id}.");
                }
            }
            var known = new HashSet<(EntityId, long)>();
            foreach (var k in world.Knowledge.GetAll())
            {
                if (k.AcquiredTime > world.LastCommitTime) errors.Add($"Future knowledge {k.Id}.");
                if (k.ClaimId == 0) continue; // Legacy Test/debug key: explicitly unverified, never a fabricated observation.
                if (!known.Add((k.Owner, k.ClaimId)) || !sources.TryGetClaim(k.ClaimId, out var c) || c.Key != k.Key || c.AssertedAt > k.AcquiredTime)
                { errors.Add($"Invalid acquired claim {k.Id}."); continue; }
                var expectedClass = c.Scope == KnowledgeTemporalScope.Historical ? KnowledgeClassification.Historical : c.Scope == KnowledgeTemporalScope.Predictive ? KnowledgeClassification.Predictive : KnowledgeClassification.LoopSpecific;
                if (k.Classification != expectedClass) errors.Add($"Wrong temporal classification of knowledge {k.Id}.");
                switch (k.Verification)
                {
                    case KnowledgeVerification.DirectObservation:
                        if (c.ObservationId == 0 || c.Speaker != k.Owner || k.Channel != KnowledgeChannel.Observation) errors.Add($"Knowledge {k.Id} is not a direct observation.");
                        break;
                    case KnowledgeVerification.Unverified:
                        if (c.ObservationId > 0 || c.ParentId > 0 || c.Speaker != k.Owner) errors.Add($"Invalid own assertion {k.Id}.");
                        break;
                    case KnowledgeVerification.Recalled:
                        if (k.Owner != world.LoopState.Protagonist || k.Channel != KnowledgeChannel.Ability || c.Speaker == k.Owner || c.ObservationId > 0
                            || c.ParentId > 0 || !MemoryReadingSnapshots.IsSource(world, c.Id)) errors.Add($"Knowledge {k.Id} is not a read memory.");
                        break;
                    case KnowledgeVerification.Afterimage:
                        if (k.Owner != world.LoopState.Protagonist || k.Channel != KnowledgeChannel.Ability || c.Speaker != k.Owner || c.ObservationId > 0
                            || c.ParentId > 0 || !RetrocognitionSnapshots.IsSource(world, c.Id)) errors.Add($"Knowledge {k.Id} is not an afterimage.");
                        break;
                    case KnowledgeVerification.DeviceRecord:
                        // ADR-623: read from the card as an object. ADR-618: read with AB_005.
                        if (k.Owner == world.LoopState.Protagonist && k.Channel == KnowledgeChannel.Document && DeviceSnapshots.IsCopy(world, c)) break;
                        if (k.Owner != world.LoopState.Protagonist || k.Channel != KnowledgeChannel.Ability || c.Speaker != k.Owner || c.ObservationId > 0
                            || c.ParentId > 0 || !DeviceSnapshots.IsSource(world, c.Id)) errors.Add($"Knowledge {k.Id} is not a device record.");
                        break;
                    case KnowledgeVerification.Reported:
                        if (InvestigationSource(world, k, c)) break;
                        if (!world.Communication.TryGet(c.MessageId, out var m) || m.Recipient != k.Owner || m.ReadAt != k.AcquiredTime || k.Channel != KnowledgeChannel.Communication) errors.Add($"Knowledge {k.Id} was not read by its owner.");
                        break;
                }
            }
            foreach (var m in world.Communication.GetAll())
            {
                if(m.ReplyToMessageId>0&&(!world.Communication.TryGet(m.ReplyToMessageId,out var request)||request.Sender!=m.Recipient||request.Recipient!=m.Sender
                    ||request.Status!=MessageStatus.Read||request.ReadAt>m.SentAt))errors.Add($"Message {m.Id} has an invalid conversation reference.");
                if (m.Id >= world.Communication.NextId || !Actor(m.Sender) || !Actor(m.Recipient) || m.SentAt > world.LastCommitTime
                    || !sources.TryGetClaim(m.ClaimId, out _) || !world.Knowledge.KnowsClaim(m.Sender, m.ClaimId)) errors.Add($"Invalid message {m.Id}.");
                var acquiredBeforeSend = false;
                foreach (var k in world.Knowledge.GetKnowledgeOf(m.Sender)) if (k.ClaimId == m.ClaimId && k.AcquiredTime <= m.SentAt) acquiredBeforeSend = true;
                if (!acquiredBeforeSend) errors.Add($"Message {m.Id} predates its sender's knowledge.");
                if (!world.Schedule.TryGetByOccurrence(MessageDelivery.EventType, MessageDelivery.Occurrence(m.Id), out var delivery)
                    || delivery.ScheduledTime != m.DueAt || !(delivery.Payload is MessageDeliveryPayload payload) || payload.MessageId != m.Id
                    || (m.Status == MessageStatus.Sent ? delivery.Status != ScheduledEventStatus.Scheduled : delivery.Status != ScheduledEventStatus.Completed || delivery.Outcome != ScheduledEventOutcome.Executed))
                    errors.Add($"Message {m.Id} has an inconsistent delivery event.");
                if (m.Status == MessageStatus.Sent && m.DueAt <= world.LastCommitTime) errors.Add($"Message {m.Id} missed its delivery.");
                if (m.Status == MessageStatus.Failed && (!world.Health.TryGetDeath(m.Recipient, out var death) || death.Time > m.DueAt)) errors.Add($"Message {m.Id} has no delivery failure cause.");
                if (m.ReadAt > world.LastCommitTime || m.DeliveredAt > world.LastCommitTime) errors.Add($"Message {m.Id} has a future receipt.");
                if (m.Status == MessageStatus.Read && (!world.Knowledge.KnowsClaim(m.Recipient, m.ReadClaimId) || !sources.TryGetClaim(m.ReadClaimId, out _))) errors.Add($"Message {m.Id} was read without acquisition.");
            }
            foreach (var scheduled in world.Schedule.GetAll())
                if (scheduled.EventType == MessageDelivery.EventType && (!(scheduled.Payload is MessageDeliveryPayload payload)
                    || !world.Communication.TryGet(payload.MessageId, out _) || scheduled.OccurrenceIdentity != MessageDelivery.Occurrence(payload.MessageId)))
                    errors.Add($"Delivery {scheduled.Id} has no matching message.");
        }
    
        /// <summary>
        /// ADR-605: the protagonist hears an NPC's testimony face to face (Communication) or reads a document (Document).
        /// Both are a claim from outside, so Reported, but with no message: they must match the investigation record.
        /// </summary>
        private static bool InvestigationSource(RuntimeWorldState world, KnowledgeRecord k, ClaimRecord c)
        {
            if (c.ParentId > 0 || c.ObservationId > 0) return false;
            // ADR-642: the protagonist can read back a record it made before the loop; nothing else of one's own is reported.
            if (c.Speaker == k.Owner)
                return k.Owner == world.LoopState.Protagonist && k.Channel == KnowledgeChannel.Document && world.Investigation.TryGetDocument(c.Id, out _);
            // ADR-619: an assessor knows what was actually handed over or told to it.
            if (world.Investigation.TryGetSubmission(c.Id, out var submission) && submission.Recipient == k.Owner)
                return submission.At == k.AcquiredTime && k.Channel == (submission.IsStatement ? KnowledgeChannel.Communication : KnowledgeChannel.Document);
            // ADR-624: an NPC knows another's testimony because that one told it.
            if (world.Investigation.TryGetRelay(k.Owner, out var relay) && world.Investigation.TryGetTestimony(relay.Speaker, out var told) && told.Claim == c.Id)
                return relay.At == k.AcquiredTime && k.Channel == KnowledgeChannel.Communication;
            // ADR-651: an NPC knows what the protagonist told or showed it.
            foreach (var dialogue in world.Investigation.Dialogues)
                if (dialogue.Npc == k.Owner && dialogue.Told == c.Id)
                    return dialogue.At == k.AcquiredTime && k.Channel == (world.Investigation.TryGetDocument(c.Id, out _) ? KnowledgeChannel.Document : KnowledgeChannel.Communication);
            if (k.Owner != world.LoopState.Protagonist) return false;
            if (k.Channel == KnowledgeChannel.Communication)
                foreach (var dialogue in world.Investigation.Dialogues)
                    if (dialogue.Answer == c.Id) return dialogue.At == k.AcquiredTime;
            if (k.Channel == KnowledgeChannel.Communication)
                return world.Investigation.TryGetTestimony(c.Speaker, out var testimony) && testimony.Claim == c.Id;
            if (k.Channel == KnowledgeChannel.Document)
                return world.Investigation.TryGetDocument(c.Id, out _);
            return false;
        }
}
}
