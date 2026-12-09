using System.Collections.Generic;
using PastFuture.Application.Entities;
using PastFuture.Application.Physics;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Physics;
using PastFuture.UnityAdapters.Entities;
using PastFuture.UnityAdapters.Items;

namespace PastFuture.UnityAdapters.Physics
{
    /// <summary>
    /// Carries out the Domain's one-time physical effects on the bound item views (Handover 16-17 "Domain 승인 → adapter
    /// 힘/제약 → 실제 충돌 → observation"; ADR-584). Call <see cref="Step"/> once per physics step. For each pending request
    /// whose target has a bound <see cref="ItemView"/>: apply the effect once, then report Applied, or TargetUnavailable if
    /// the item is held. A request whose target is not presented waits until a scene shows it. A report the simulation
    /// rejects (for example a stale binding after a scene reload) lets the request be tried again; one that completes
    /// removes it, so the effect never repeats. Main thread only.
    /// </summary>
    public sealed class PhysicalEffectApplier
    {
        private readonly PhysicalEffectService _effects;
        private readonly IEntityPresentationRegistry _presentations;
        private readonly PastFuture.Application.Knowledge.IGameplayPauseState _pause;
        private readonly Dictionary<long, CommandId> _reported = new Dictionary<long, CommandId>();
        private readonly List<long> _finished = new List<long>();

        public PhysicalEffectApplier(PhysicalEffectService effects, IEntityPresentationRegistry presentations, PastFuture.Application.Knowledge.IGameplayPauseState pause = null)
        {
            _effects = effects ?? throw new System.ArgumentNullException(nameof(effects));
            _presentations = presentations ?? throw new System.ArgumentNullException(nameof(presentations));
            _pause = pause;
        }

        /// <summary>How many effects this applier has carried out, for debugging and tests.</summary>
        public int AppliedCount { get; private set; }

        public void Step()
        {
            if (_pause?.IsPaused == true) return;
            ForgetFinishedReports();
            foreach (var request in _effects.GetPending())
            {
                if (_reported.ContainsKey(request.Id) || !TryGetItemView(request, out var view))
                {
                    continue;
                }

                var outcome = PhysicalEffectStatus.TargetUnavailable;
                if (request.Kind == PhysicalEffectKind.TelekineticLift && view.TryApplyLift())
                {
                    outcome = PhysicalEffectStatus.Applied;
                    AppliedCount++;
                }

                var submission = _effects.Complete(request.Id, view.Entity.Binding, outcome);
                if (submission.IsAccepted)
                {
                    _reported[request.Id] = submission.Id;
                }
            }
        }

        private void ForgetFinishedReports()
        {
            _finished.Clear();
            foreach (var pair in _reported)
            {
                if (_effects.IsPending(pair.Value))
                {
                    continue;
                }

                var stillRequested = _effects.TryGet(pair.Key, out var request) && request.IsPending;
                if (!stillRequested || (_effects.TryGetReceipt(pair.Value, out var receipt) && !receipt.IsCompleted))
                {
                    _finished.Add(pair.Key);
                }
            }

            foreach (var id in _finished)
            {
                _reported.Remove(id);
            }
        }

        private bool TryGetItemView(PhysicalEffectRequest request, out ItemView view)
        {
            view = null;
            return _presentations.TryGetPresentation(request.Target, out var presentation)
                   && presentation is EntityView entityView
                   && entityView.IsBound
                   && (view = entityView.GetComponent<ItemView>()) != null;
        }
    }
}
