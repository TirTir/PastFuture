using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Investigation;
using PastFuture.Domain.Knowledge;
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
        public long Observation { get; set; }
        public long Claim { get; set; }
    }

    /// <summary>World schema 11 (ADR-605). Always present; empty arrays when the loop has no investigation.</summary>
    public sealed class InvestigationData
    {
        public InvestigationDocumentData[] Documents { get; set; }
        public InvestigationTestimonyData[] Testimonies { get; set; }
        public InvestigationSightingData[] Sightings { get; set; }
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
                sightings.Add(new InvestigationSightingData { Npc = s.Npc.Value, Step = s.Step, Observation = s.Observation, Claim = s.Claim });
            return new InvestigationData { Documents = documents.ToArray(), Testimonies = testimonies.ToArray(), Sightings = sightings.ToArray() };
        }

        internal static void Restore(InvestigationStore store, InvestigationData data)
        {
            WorldSnapshot.Require(data, "investigation");
            try
            {
                foreach (var d in WorldSnapshot.Require(data.Documents, "investigation documents"))
                {
                    WorldSnapshot.Require(d, "investigation document");
                    if (store.TryGetDocument(new EntityId(d.Item), out _)) throw new SnapshotException("A document is listed twice.");
                    store.Add(new DocumentRecord(new EntityId(d.Item), d.EvidenceId, d.Claim));
                }
                foreach (var t in WorldSnapshot.Require(data.Testimonies, "investigation testimonies"))
                {
                    WorldSnapshot.Require(t, "investigation testimony");
                    if (store.TryGetTestimony(new EntityId(t.Npc), out _)) throw new SnapshotException("A testimony is listed twice.");
                    store.Add(new TestimonyRecord(new EntityId(t.Npc), t.Claim));
                }
                foreach (var s in WorldSnapshot.Require(data.Sightings, "investigation sightings"))
                {
                    WorldSnapshot.Require(s, "investigation sighting");
                    if (store.TryGetSighting(new EntityId(s.Npc), s.Step, out _)) throw new SnapshotException("A sighting is listed twice.");
                    store.Add(new SightingRecord(new EntityId(s.Npc), s.Step, s.Observation, s.Claim));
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
                    || claim.ObservationId != 0 || claim.ParentId != 0 || !world.Entities.TryGetKind(claim.Speaker, out var speaker) || speaker != EntityKind.Actor)
                    errors.Add($"Document {d.Item} has no matching item or historical claim.");
            }
            foreach (var t in store.Testimonies)
            {
                if (!world.Npcs.TryGet(t.Npc, out _) || !claims.Add(t.Claim) || !world.KnowledgeSources.TryGetClaim(t.Claim, out var claim)
                    || claim.Speaker != t.Npc || claim.ObservationId != 0 || claim.ParentId != 0 || claim.Scope == KnowledgeTemporalScope.Predictive
                    || !world.Knowledge.KnowsClaim(t.Npc, t.Claim))
                    errors.Add($"Testimony of {t.Npc} has no matching claim.");
            }
            var protagonist = world.LoopState.Protagonist;
            foreach (var s in store.Sightings)
            {
                if (!world.Npcs.TryGet(s.Npc, out var npc) || s.Step >= npc.StepCount || !claims.Add(s.Claim)
                    || !world.KnowledgeSources.TryGetObservation(s.Observation, out var observation) || observation.Observer != protagonist
                    || observation.Occurrence != "Investigation.Sighting." + s.Npc.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        + "." + s.Step.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    || !world.KnowledgeSources.TryGetClaim(s.Claim, out var claim) || claim.ObservationId != s.Observation || claim.Speaker != protagonist
                    || !world.Knowledge.KnowsClaim(protagonist, s.Claim))
                    errors.Add($"Sighting of {s.Npc} step {s.Step} has no matching observation.");
            }
        }
    }
}
