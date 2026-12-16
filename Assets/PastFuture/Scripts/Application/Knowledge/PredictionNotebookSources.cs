using System.Collections.Generic;
using PastFuture.Application.Prediction;
using PastFuture.Domain.Knowledge;

namespace PastFuture.Application.Knowledge
{
    public sealed class NotebookPrediction
    {
        internal NotebookPrediction(JournalWorkspace workspace, PredictionNote note, PredictionFreshness freshness)
        { Workspace = workspace; Note = note; Freshness = freshness; }
        internal JournalWorkspace Workspace { get; }
        public PredictionNote Note { get; }
        public PredictionFreshness Freshness { get; }
        public IReadOnlyList<NotebookInformation> Fragments
        {
            get
            {
                var result = new List<NotebookInformation>();
                if (!Workspace.IsActive) return result.AsReadOnly();
                for (var i = 0; i < Note.Fragments.Count; i++) result.Add(new NotebookInformation(Workspace, PredictionNotebookSources.Source(Note, i)));
                return result.AsReadOnly();
            }
        }
    }

    internal static class PredictionNotebookSources
    {
        internal static JournalSource Source(PredictionNote note, int index)
        {
            var fragment = note.Fragments[index];
            var ownDeath = fragment.Kind == PredictionFragmentKind.OwnDeath;
            return new JournalSource(note.Session, note.Loop, note.Owner,
                ownDeath ? new KnowledgeKey("Prediction.OwnDeath") : fragment.Key,
                ownDeath ? "예측 속에서 자신이 사망하는 단편을 보았다." : fragment.Value,
                note.Owner, note.RecordedAt, KnowledgeVerification.Unverified, KnowledgeTemporalScope.Predictive,
                fragment.Time.Milliseconds, note.Id, index);
        }
    }
}
