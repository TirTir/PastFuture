using PastFuture.Application.Commands;
using PastFuture.Application.Investigation;
using PastFuture.Application.Items;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.World;
using PastFuture.UnityAdapters.Entities;
using PastFuture.UnityAdapters.Items;

namespace PastFuture.Presentation.Player
{
    /// <summary>
    /// Turns E on an NPC into one talk request and R on a held or aimed-at document into one read request (ADR-605).
    /// Both are Player Commands decided by the loop at the next boundary; the view only keeps the pending receipt and,
    /// when it completes, shows what the protagonist actually learned (its own reader), never the definition's text.
    /// Without an investigation in the loop it does nothing.
    /// </summary>
    [UnityEngine.DisallowMultipleComponent]
    public sealed class PlayerInvestigation : UnityEngine.MonoBehaviour
    {
        private const string LogPrefix = "[PastFuture.Presentation]";
        private FirstPersonPlayerRig _rig;
        private EntityView _actor;
        private UnityEngine.Transform _camera;
        private InvestigationService _investigation;
        private ItemInteractionService _items;
        private ObserverKnowledgeReader _reader;
        private CommandId _pending;
        private KnowledgeKey _pendingKey;
        private bool _pendingTalk;

        public bool IsInitialized => _investigation?.Definition != null;
        public CommandReceipt LastReceipt { get; private set; }

        /// <summary>What the last finished request showed (learned text or why nothing was learned), for the HUD.</summary>
        public string LastNotice { get; private set; }
        public int NoticeSequence { get; private set; }

        public void Initialize(InvestigationService investigation, ItemInteractionService items, ObserverKnowledgeReader reader)
        {
            _investigation = investigation ?? throw new System.ArgumentNullException(nameof(investigation));
            _items = items ?? throw new System.ArgumentNullException(nameof(items));
            _reader = reader ?? throw new System.ArgumentNullException(nameof(reader));
            _rig = GetComponent<FirstPersonPlayerRig>(); _actor = GetComponent<EntityView>();
            _camera = GetComponentInChildren<UnityEngine.Camera>(true).transform;
            _pending = CommandId.None;
        }

        /// <summary>True when the player is aiming at an NPC that can be asked, within the probe distance.</summary>
        public bool TryGetTalkTarget(out EntityId npc, out float distance)
        {
            npc = EntityId.None; distance = 0;
            if (!IsInitialized || _camera == null) return false;
            if (!UnityEngine.Physics.Raycast(_camera.position, _camera.forward, out var hit, InteractionProbe.ProbeDistance,
                    UnityEngine.Physics.DefaultRaycastLayers, UnityEngine.QueryTriggerInteraction.Ignore)) return false;
            var view = hit.collider.GetComponentInParent<EntityView>();
            if (view == null || !view.IsBound || !_investigation.CanTalkTo(view.EntityId)) return false;
            npc = view.EntityId; distance = hit.distance;
            return true;
        }

        /// <summary>E is for talking in this frame: the item interaction leaves it alone (no drop or pick-up).</summary>
        public bool ClaimsInteract => TryGetTalkTarget(out _, out var distance) && distance <= _investigation.Reach;

        /// <summary>The document the R key would read: a held one first, otherwise the aimed-at one.</summary>
        public bool TryGetReadTarget(out EntityId item, out float distance, out bool held)
        {
            item = EntityId.None; distance = 0; held = false;
            if (!IsInitialized || _actor == null || !_actor.IsBound) return false;
            foreach (var holding in _items.GetHeldItems(_actor.EntityId))
                if (_investigation.IsDocument(holding)) { item = holding; held = true; return true; }
            if (_camera != null && InteractionProbe.TryFindItem(_camera.position, _camera.forward, out var view, out distance)
                && view.Entity.IsBound && _investigation.IsDocument(view.Entity.EntityId))
            { item = view.Entity.EntityId; return true; }
            return false;
        }

        private void Update()
        {
            if (!IsInitialized || _rig == null) return;
            if (_pending.IsValid) { Finish(); return; }
            if (_rig.InteractPressedThisFrame && TryGetTalkTarget(out var npc, out var distance) && distance <= _investigation.Reach)
            {
                _pendingKey = _investigation.Definition.FindTestimony(npc).Key; _pendingTalk = true;
                Track(_investigation.Talk(npc));
            }
            else if (_rig.ReadPressedThisFrame && TryGetReadTarget(out var item, out _, out _))
            {
                _pendingKey = _investigation.Definition.FindDocument(item).Key; _pendingTalk = false;
                Track(_investigation.Read(item));
            }
        }

        private void Track(CommandSubmission submission)
        {
            UnityEngine.Debug.Log($"{LogPrefix} Investigation request: {submission}", this);
            if (submission.IsAccepted) _pending = submission.Id;
            else Show(_pendingTalk ? "지금은 말을 걸 수 없습니다." : "지금은 읽을 수 없습니다.");
        }

        private void Finish()
        {
            if (!_investigation.TryGetReceipt(_pending, out var receipt)) return;
            _pending = CommandId.None; LastReceipt = receipt;
            UnityEngine.Debug.Log($"{LogPrefix} Investigation result: {receipt}", this);
            if (receipt.IsCompleted)
            {
                string learned = null;
                foreach (var view in _reader.GetClaims(_pendingKey)) learned = view.Value;
                Show(learned == null ? "새로 알게 된 것이 없습니다." : (_pendingTalk ? "" : "쪽지: ") + learned);
                return;
            }
            switch (receipt.Violation)
            {
                case WorldRuleViolation.InvestigationOutOfReach: Show(_pendingTalk ? "말을 걸기엔 너무 멉니다." : "읽기엔 너무 멉니다."); break;
                case WorldRuleViolation.TestimonyUnavailable: Show("대답이 없습니다."); break;
                default: Show(_pendingTalk ? "지금은 말을 걸 수 없습니다." : "지금은 읽을 수 없습니다."); break;
            }
        }

        private void Show(string notice) { LastNotice = notice; NoticeSequence++; }

        private void OnDisable() { _pending = CommandId.None; }
    }
}
