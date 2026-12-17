using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;

namespace PastFuture.Domain.Investigation
{
    /// <summary>
    /// One question an assessor NPC judges (ADR-619): does the received material speak against one NPC's testimony? It
    /// names the documents that do and how many different sources are needed. It is the assessor's standard, not the truth.
    /// </summary>
    public sealed class CaseDefinition
    {
        public CaseDefinition(string id, EntityId assessor, string assessorName, EntityId witness, IEnumerable<EntityId> contradicting,
            int requiredSources, KnowledgeKey verdictKey, string verdictText)
        {
            var items = new List<EntityId>(contradicting ?? throw new ArgumentNullException(nameof(contradicting)));
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(assessorName) || !assessor.IsValid || !witness.IsValid || assessor == witness
                || requiredSources < 1 || !verdictKey.IsValid || string.IsNullOrEmpty(verdictText)
                || new HashSet<EntityId>(items).Count != items.Count)
                throw new ArgumentException("Invalid case.");
            Id = id; Assessor = assessor; AssessorName = assessorName; Witness = witness; Contradicting = items.AsReadOnly();
            RequiredSources = requiredSources; VerdictKey = verdictKey; VerdictText = verdictText;
        }

        public string Id { get; }
        public EntityId Assessor { get; }
        public string AssessorName { get; }

        /// <summary>The NPC whose testimony is in question.</summary>
        public EntityId Witness { get; }

        /// <summary>The document items whose content speaks against the testimony.</summary>
        public IReadOnlyList<EntityId> Contradicting { get; }

        /// <summary>How many different authors the contradicting documents need. Copies of one source count once.</summary>
        public int RequiredSources { get; }
        public KnowledgeKey VerdictKey { get; }

        /// <summary>What the assessor says once the case is proven to it: its own claim.</summary>
        public string VerdictText { get; }

        public bool Contradicts(EntityId item)
        {
            foreach (var i in Contradicting) if (i == item) return true;
            return false;
        }
    }

    public enum CaseOutcome
    {
        /// <summary>The assessor does not know the testimony yet, so nothing is compared.</summary>
        NoStatement = 1,

        /// <summary>Fewer different sources than the assessor asks for.</summary>
        Insufficient = 2,

        Proven = 3,
    }

    /// <summary>
    /// The assessor's judgement, always derived from what it actually received in this loop (ADR-619 ProofAssessment subset).
    /// </summary>
    public readonly struct CaseAssessment
    {
        private CaseAssessment(CaseOutcome outcome, int sources) { Outcome = outcome; Sources = sources; }
        public CaseOutcome Outcome { get; }

        /// <summary>Different authors among the received documents that speak against the testimony.</summary>
        public int Sources { get; }

        public static CaseAssessment Of(KnowledgeSourceStore claims, InvestigationStore store, CaseDefinition definition)
        {
            if (claims == null || store == null || definition == null) throw new ArgumentNullException(nameof(definition));
            var told = false;
            var sources = new HashSet<EntityId>();
            foreach (var submission in store.Submissions)
            {
                if (submission.Recipient != definition.Assessor || !claims.TryGetClaim(submission.Claim, out var claim)) continue;
                if (submission.IsStatement) told |= claim.Speaker == definition.Witness;
                else if (definition.Contradicts(submission.Item)) sources.Add(claim.Speaker);
            }

            return new CaseAssessment(!told ? CaseOutcome.NoStatement : sources.Count >= definition.RequiredSources ? CaseOutcome.Proven : CaseOutcome.Insufficient, sources.Count);
        }
    }
}
