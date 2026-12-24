using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Knowledge
{
    /// <summary>Values of a previously acquired claim and its provenance, scoped by the enclosing origin session/loop. Never current references.</summary>
    public sealed class PersistentClaimSnapshot
    {
        public PersistentClaimSnapshot(EntityId owner, IEnumerable<ClaimRecord> chain, ObservationRecord observation, GameTime acquiredAt,
            KnowledgeChannel channel, KnowledgeVerification verification)
        {
            var copy = new List<ClaimRecord>(chain ?? throw new ArgumentNullException(nameof(chain)));
            if (!owner.IsValid || copy.Count == 0 || copy.Contains(null) || !Enum.IsDefined(typeof(KnowledgeChannel), channel)
                || !Enum.IsDefined(typeof(KnowledgeVerification), verification)) throw new ArgumentException("Invalid persistent claim.");
            var root = copy[0];
            if (root.ParentId != 0 || root.RootId != root.Id || (root.ObservationId > 0 ? !KnowledgeSnapshots.Matches(observation, root) : observation != null))
                throw new ArgumentException("Invalid persistent root provenance.");
            for (var i = 1; i < copy.Count; i++)
            {
                var parent = copy[i - 1]; var child = copy[i];
                if (child.ParentId != parent.Id || child.RootId != root.Id || !KnowledgeSnapshots.SameContent(child, parent) || child.AssertedAt < parent.AssertedAt)
                    throw new ArgumentException("Broken persistent claim chain.");
            }
            var last = copy[copy.Count - 1];
            // ADR-623: a recording read from the card is the camera's record; read with AB_005 it is the reader's own (ADR-618).
            var fromCard = verification == KnowledgeVerification.DeviceRecord && channel == KnowledgeChannel.Document;
            if (acquiredAt < last.AssertedAt
                || (verification == KnowledgeVerification.DirectObservation && (last.ObservationId == 0 || last.Speaker != owner || channel != KnowledgeChannel.Observation))
                || (verification == KnowledgeVerification.Reported && !(last.ParentId > 0 ? channel == KnowledgeChannel.Communication
                    // ADR-605: someone else's root claim heard face to face (testimony) or read (document), never observed.
                    // ADR-642: one's own only as a record from before the loop that was read back.
                    : last.ObservationId == 0 && (channel == KnowledgeChannel.Document ? last.Speaker != owner || last.Scope == KnowledgeTemporalScope.Historical
                        : channel == KnowledgeChannel.Communication && last.Speaker != owner)))
                || ((verification == KnowledgeVerification.Recalled || verification == KnowledgeVerification.Afterimage || (verification == KnowledgeVerification.DeviceRecord && !fromCard)) != (channel == KnowledgeChannel.Ability))
                || (verification == KnowledgeVerification.Recalled && (last.ObservationId > 0 || last.ParentId > 0 || last.Speaker == owner))
                || ((verification == KnowledgeVerification.Unverified || verification == KnowledgeVerification.Afterimage || verification == KnowledgeVerification.DeviceRecord) && (last.ObservationId > 0 || last.ParentId > 0 || (last.Speaker != owner) != fromCard)))
                throw new ArgumentException("Invalid persistent acquisition.");
            Owner = owner; Chain = copy.AsReadOnly(); Observation = observation; AcquiredAt = acquiredAt; Channel = channel; Verification = verification;
        }
        public EntityId Owner { get; }
        public IReadOnlyList<ClaimRecord> Chain { get; }
        public ClaimRecord Claim => Chain[Chain.Count - 1];
        public ObservationRecord Observation { get; }
        public GameTime AcquiredAt { get; }
        public KnowledgeChannel Channel { get; }
        public KnowledgeVerification Verification { get; }

        internal static PersistentClaimSnapshot Capture(RuntimeWorldState world, KnowledgeRecord knowledge)
        {
            var chain = new List<ClaimRecord>();
            var id = knowledge.ClaimId;
            while (id > 0)
            {
                if (!world.KnowledgeSources.TryGetClaim(id, out var claim)) throw new InvalidOperationException("Missing inherited claim source.");
                chain.Add(claim); id = claim.ParentId;
            }
            chain.Reverse();
            ObservationRecord observation = null;
            if (chain[0].ObservationId > 0 && !world.KnowledgeSources.TryGetObservation(chain[0].ObservationId, out observation))
                throw new InvalidOperationException("Missing inherited observation.");
            return new PersistentClaimSnapshot(knowledge.Owner, chain, observation, knowledge.AcquiredTime, knowledge.Channel, knowledge.Verification);
        }
    }
}
