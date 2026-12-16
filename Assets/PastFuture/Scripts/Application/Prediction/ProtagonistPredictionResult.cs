using System;
using System.Collections.Generic;
using PastFuture.Application.Loops;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Time;

namespace PastFuture.Application.Prediction
{
    /// <summary>Permitted experiences inside a prediction, not actual-world facts (ADR-609). Not saved.</summary>
    public enum PredictedKnowledgeFragmentKind
    {
        OwnDeath = 1,
        DirectExperience = 2,
    }

    /// <summary>
    /// A value copy of the protagonist's experience in the sandbox. It contains no sandbox entity, claim, observation,
    /// event or private provenance reference. Even direct experience there remains unverified prediction here.
    /// </summary>
    public sealed class PredictedKnowledgeFragment
    {
        internal PredictedKnowledgeFragment(PredictedKnowledgeFragmentKind kind, GameTime time, KnowledgeKey key, string value)
        {
            Kind = kind;
            Time = time;
            Key = key;
            Value = value;
        }

        public PredictedKnowledgeFragmentKind Kind { get; }
        public GameTime Time { get; }
        /// <summary>Only for DirectExperience; OwnDeath carries no key or cause.</summary>
        public KnowledgeKey Key { get; }
        /// <summary>The statement already visible to the protagonist's reader; null for OwnDeath.</summary>
        public string Value { get; }
        public KnowledgeClassification Classification => KnowledgeClassification.Predictive;
        public KnowledgeTemporalScope Scope => KnowledgeTemporalScope.Predictive;
        public KnowledgeVerification Verification => KnowledgeVerification.Unverified;
    }

    /// <summary>
    /// Observer-scoped output of the same sandbox calculation as PredictionResult (ADR-609). Only immutable copies
    /// are kept. No raw result, exception text or world/view reference is available. Empty fragments do not mean safety;
    /// status, reached time and assumptions retain the calculation's limits. Never merged into Knowledge or saves.
    /// </summary>
    public sealed class ProtagonistPredictionResult
    {
        internal ProtagonistPredictionResult(PredictionResult result, IEnumerable<PredictedKnowledgeFragment> fragments)
        {
            Id = result.Id;
            Source = result.Source;
            Horizon = result.Horizon;
            Assumptions = new List<string>(result.Assumptions).AsReadOnly();
            Status = result.Status;
            Refusal = result.Refusal;
            ReachedTime = result.ReachedTime;
            Boundaries = result.Boundaries;
            Fragments = new List<PredictedKnowledgeFragment>(fragments).AsReadOnly();
        }

        public long Id { get; }
        public PredictionSource Source { get; }
        public GameDuration Horizon { get; }
        public IReadOnlyList<string> Assumptions { get; }
        public PredictionStatus Status { get; }
        public PredictionRefusal Refusal { get; }
        public GameTime ReachedTime { get; }
        public long Boundaries { get; }
        public IReadOnlyList<PredictedKnowledgeFragment> Fragments { get; }

        public PredictionFreshness CheckFreshness(LoopRuntime loop) => Source.CheckFreshness(loop);

        public override string ToString() =>
            $"Protagonist prediction #{Id} {Status} ({Refusal}) from {Source} +{Horizon} → {ReachedTime}, {Fragments.Count} fragment(s)";
    }
}
