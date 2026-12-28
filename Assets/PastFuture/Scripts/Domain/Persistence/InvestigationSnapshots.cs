using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Investigation;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Items;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Persistence
{
    public sealed class InvestigationDocumentData
    {
        public long Item { get; set; }
        public string EvidenceId { get; set; }
        public long Claim { get; set; }
    }

    public sealed class InvestigationTestimonyData
    {
        public long Npc { get; set; }
        public long Claim { get; set; }
    }

    public sealed class InvestigationSightingData
    {
        public long Npc { get; set; }
        public int Step { get; set; }
        public bool IsPrivate { get; set; }
        public long Observation { get; set; }
        public long Claim { get; set; }
    }

    /// <summary>World schema 22 (ADR-619). Item is 0 for a testimony passed on by word of mouth.</summary>
    public sealed class InvestigationSubmissionData
    {
        public long Claim { get; set; }
        public long Recipient { get; set; }
        public long Item { get; set; }
        public long At { get; set; }
    }

    /// <summary>World schema 24 (ADR-624): the speaker told the listener its testimony.</summary>
    public sealed class InvestigationRelayData
    {
        public long Listener { get; set; }
        public long Speaker { get; set; }
        public long At { get; set; }
    }

    /// <summary>World schema 32 (ADR-651). Told is 0 when the NPC learned nothing.</summary>
    public sealed class InvestigationDialogueData
    {
        public string Topic { get; set; }
        public long Npc { get; set; }
        public long Answer { get; set; }
        public long Told { get; set; }
        public long At { get; set; }
    }

    /// <summary>World schema 11 (ADR-605). Always present; empty arrays when the loop has no investigation.</summary>
    public sealed class InvestigationData
    {
        public InvestigationDocumentData[] Documents { get; set; }
        public InvestigationTestimonyData[] Testimonies { get; set; }
        public InvestigationSightingData[] Sightings { get; set; }
        public InvestigationSubmissionData[] Submissions { get; set; }
        public InvestigationRelayData[] Relays { get; set; }
        public InvestigationDialogueData[] Dialogues { get; set; }
    }

    internal static class InvestigationSnapshots
    {
        internal static InvestigationData Capture(InvestigationStore store)
        {
            var documents = new List<InvestigationDocumentData>();
            foreach (var d in store.Documents) documents.Add(new InvestigationDocumentData { Item = d.Item.Value, EvidenceId = d.EvidenceId, Claim = d.Claim });
            var testimonies = new List<InvestigationTestimonyData>();
            foreach (var t in store.Testimonies) testimonies.Add(new InvestigationTestimonyData { Npc = t.Npc.Value, Claim = t.Claim });
            var sightings = new List<InvestigationSightingData>();
            foreach (var s in store.Sightings)
                sightings.Add(new InvestigationSightingData { Npc = s.Npc.Value, Step = s.Step, IsPrivate = s.IsPrivate, Observation = s.Observation, Claim = s.Claim });
            var submissions = new List<InvestigationSubmissionData>();
            foreach (var s in store.Submissions)
                submissions.Add(new InvestigationSubmissionData { Claim = s.Claim, Recipient = s.Recipient.Value, Item = s.Item.Value, At = s.At.Milliseconds });
            var relays = new List<InvestigationRelayData>();
            foreach (var r in store.Relays) relays.Add(new InvestigationRelayData { Listener = r.Listener.Value, Speaker = r.Speaker.Value, At = r.At.Milliseconds });
            var dialogues = new List<InvestigationDialogueData>();
            foreach (var d in store.Dialogues) dialogues.Add(new InvestigationDialogueData { Topic = d.Topic, Npc = d.Npc.Value, Answer = d.Answer, Told = d.Told, At = d.At.Milliseconds });
            return new InvestigationData { Dialogues = dialogues.ToArray(), Relays = relays.ToArray(), Documents = documents.ToArray(), Testimonies = testimonies.ToArray(), Sightings = sightings.ToArray(), Submissions = submissions.ToArray() };
        }

        internal static void Restore(InvestigationStore store, InvestigationData data)
        {
            WorldSnapshot.Require(data, "investigation");
            try
            {
                foreach (var d in WorldSnapshot.Require(data.Documents, "investigation documents"))
                {
                    WorldSnapshot.Require(d, "investigation document");
                    if (store.TryGetDocument(new EntityId(d.Item), d.EvidenceId, out _) || store.TryGetDocument(d.Claim, out _)) throw new SnapshotException("A document is listed twice.");
                    store.Add(new DocumentRecord(new EntityId(d.Item), d.EvidenceId, d.Claim));
                }
                foreach (var t in WorldSnapshot.Require(data.Testimonies, "investigation testimonies"))
                {
                    WorldSnapshot.Require(t, "investigation testimony");
                    if (store.TryGetTestimony(new EntityId(t.Npc), out _)) throw new SnapshotException("A testimony is listed twice.");
                    store.Add(new TestimonyRecord(new EntityId(t.Npc), t.Claim));
                }
                foreach (var r in WorldSnapshot.Require(data.Relays, "investigation relays"))
                {
                    WorldSnapshot.Require(r, "investigation relay");
                    if (store.TryGetRelay(new EntityId(r.Listener), out _)) throw new SnapshotException("A relay is listed twice.");
                    store.Add(new RelayRecord(new EntityId(r.Listener), new EntityId(r.Speaker), new GameTime(r.At)));
                }
                foreach (var d in WorldSnapshot.Require(data.Dialogues, "investigation dialogues"))
                {
                    WorldSnapshot.Require(d, "investigation dialogue");
                    if (store.TryGetDialogue(d.Topic, out _)) throw new SnapshotException("A dialogue is listed twice.");
                    store.Add(new DialogueRecord(d.Topic, new EntityId(d.Npc), d.Answer, d.Told, new GameTime(d.At)));
                }
                foreach (var s in WorldSnapshot.Require(data.Sightings, "investigation sightings"))
                {
                    WorldSnapshot.Require(s, "investigation sighting");
                    if (store.TryGetSighting(new EntityId(s.Npc), s.Step, s.IsPrivate, out _)) throw new SnapshotException("A sighting is listed twice.");
                    store.Add(new SightingRecord(new EntityId(s.Npc), s.Step, s.IsPrivate, s.Observation, s.Claim));
                }
                foreach (var s in WorldSnapshot.Require(data.Submissions, "investigation submissions"))
                {
                    WorldSnapshot.Require(s, "investigation submission");
                    if (store.TryGetSubmission(s.Claim, out _)) throw new SnapshotException("A submission is listed twice.");
                    store.Add(new SubmissionRecord(s.Claim, new EntityId(s.Recipient), s.Item == 0 ? EntityId.None : new EntityId(s.Item), new GameTime(s.At)));
                }
            }
            catch (System.ArgumentException e) { throw new SnapshotException("Invalid investigation record.", e); }
        }

        internal static void Validate(RuntimeWorldState world, List<string> errors)
        {
            var store = world.Investigation;
            var claims = new HashSet<long>();
            foreach (var d in store.Documents)
            {
                if (!world.Entities.TryGetKind(d.Item, out var kind) || kind != EntityKind.Item || !claims.Add(d.Claim)
                    || !world.KnowledgeSources.TryGetClaim(d.Claim, out var claim) || claim.Scope != KnowledgeTemporalScope.Historical
                    || claim.ObservationId != 0 || claim.ParentId != 0 || (claim.Speaker != d.Item && (!world.Entities.TryGetKind(claim.Speaker, out var speaker) || speaker != EntityKind.Actor)))
                    errors.Add($"Document {d.Item} has no matching item or historical claim.");
            }
            foreach (var t in store.Testimonies)
            {
                if (!world.Npcs.TryGet(t.Npc, out _) || !claims.Add(t.Claim) || !world.KnowledgeSources.TryGetClaim(t.Claim, out var claim)
                    || claim.Speaker != t.Npc || claim.ObservationId != 0 || claim.ParentId != 0 || claim.Scope == KnowledgeTemporalScope.Predictive
                    || !world.Knowledge.KnowsClaim(t.Npc, t.Claim))
                    errors.Add($"Testimony of {t.Npc} has no matching claim.");
            }
            // ADR-624: the speaker had stated it and both lived; the listener learned it at that moment and tells it only afterwards.
            foreach (var r in store.Relays)
            {
                var valid = world.Npcs.TryGet(r.Listener, out _) && world.Npcs.TryGet(r.Speaker, out _) && !store.TryGetRelay(r.Speaker, out _)
                    && r.At <= world.LastCommitTime && AliveAt(world, r.Listener, r.At) && AliveAt(world, r.Speaker, r.At)
                    && store.TryGetTestimony(r.Speaker, out var told) && Acquired(world, r.Listener, told.Claim, out var learned) && learned == r.At;
                if (valid && store.TryGetTestimony(r.Listener, out var repeated))
                    valid = world.KnowledgeSources.TryGetClaim(repeated.Claim, out var claim) && claim.AssertedAt >= r.At;
                if (!valid) errors.Add($"Relay to {r.Listener} has no matching testimony or receipt.");
            }
            var protagonist = world.LoopState.Protagonist;
            foreach (var s in store.Sightings)
            {
                if (!world.Npcs.TryGet(s.Npc, out var npc) || s.Step >= npc.StepCount || !claims.Add(s.Claim)
                    || !world.KnowledgeSources.TryGetObservation(s.Observation, out var observation) || observation.Observer != protagonist
                    || observation.Occurrence != InvestigationOperations.SightingOccurrence(s.Npc, s.Step, s.IsPrivate)
                    || !world.KnowledgeSources.TryGetClaim(s.Claim, out var claim) || claim.ObservationId != s.Observation || claim.Speaker != protagonist
                    || !world.Knowledge.KnowsClaim(protagonist, s.Claim))
                    errors.Add($"Sighting of {s.Npc} step {s.Step} has no matching observation.");
            }

            // ADR-619: a submission is either the real item now kept by the recipient, or a testimony the protagonist had heard.
            var submitted = new HashSet<EntityId>();
            foreach (var s in store.Submissions)
            {
                var valid = world.Npcs.TryGet(s.Recipient, out _) && s.At <= world.LastCommitTime
                    && Acquired(world, s.Recipient, s.Claim, out var received) && received == s.At
                    && world.KnowledgeSources.TryGetClaim(s.Claim, out var claim) && claim.Speaker != s.Recipient;
                if (s.IsStatement)
                    valid = valid && world.KnowledgeSources.TryGetClaim(s.Claim, out claim) && store.TryGetTestimony(claim.Speaker, out var testimony)
                        && testimony.Claim == s.Claim && Acquired(world, protagonist, s.Claim, out var heard) && heard <= s.At;
                else
                    valid = valid && submitted.Add(s.Item)
                        && (store.IsDocument(s.Item) ? store.TryGetDocument(s.Claim, out var document) && document.Item == s.Item : s.Item == world.Devices.Card && s.Claim == world.Devices.CardClaim)
                        && world.Items.TryGetPlacement(s.Item, out var placement) && placement.Equals(ItemPlacement.SubmittedTo(s.Recipient));
                if (!valid) errors.Add($"Submission of claim {s.Claim} has no matching item, testimony or receipt.");
            }

            // ADR-651: both learned from each other at that moment, and the NPC lived; the shown document's claim can be told to several people.
            var last = GameTime.Start;
            foreach (var d in store.Dialogues)
            {
                var valid = world.Npcs.TryGet(d.Npc, out _) && d.At >= last && d.At <= world.LastCommitTime && AliveAt(world, d.Npc, d.At) && claims.Add(d.Answer)
                    && world.KnowledgeSources.TryGetClaim(d.Answer, out var answer) && answer.Speaker == d.Npc && answer.AssertedAt == d.At && answer.ObservationId == 0 && answer.ParentId == 0
                    && Acquired(world, d.Npc, d.Answer, out var said) && said == d.At && Acquired(world, protagonist, d.Answer, out var heard) && heard == d.At;
                if (valid && d.Told != 0)
                    valid = world.KnowledgeSources.TryGetClaim(d.Told, out var told) && Acquired(world, d.Npc, d.Told, out var learned) && learned == d.At
                        && (store.TryGetDocument(d.Told, out _) || (claims.Add(d.Told) && told.Speaker == protagonist && told.AssertedAt == d.At));
                if (!valid) errors.Add($"Dialogue {d.Topic} has no matching claims.");
                last = d.At;
            }

            foreach (var item in world.Items.GetItemsSorted())
                if (world.Items.TryGetPlacement(item, out var held) && held.Kind == ItemPlacementKind.KeptBy && (!store.IsDocument(item) || !world.Npcs.TryGet(held.Holder, out _)))
                    errors.Add($"{item} is kept by nobody who could.");
            foreach (var item in world.Items.GetItemsSorted())
                if (world.Items.TryGetPlacement(item, out var kept) && kept.Kind == ItemPlacementKind.SubmittedTo && !submitted.Contains(item))
                    errors.Add($"{item} was handed over without a submission.");
        }

        /// <summary>The claim of a document whose writer nobody knows: the document itself is its source (ADR-650).</summary>
        internal static bool IsUnsigned(RuntimeWorldState world, ClaimRecord claim) =>
            world.Investigation.TryGetDocument(claim.Id, out var document) && document.Item == claim.Speaker;

        private static bool AliveAt(RuntimeWorldState world, EntityId actor, GameTime time) =>
            !world.Health.TryGetDeath(actor, out var death) || death.Time >= time;

        private static bool Acquired(RuntimeWorldState world, EntityId owner, long claim, out GameTime at)
        {
            foreach (var k in world.Knowledge.GetKnowledgeOf(owner))
                if (k.ClaimId == claim) { at = k.AcquiredTime; return true; }
            at = default;
            return false;
        }
    }
}
