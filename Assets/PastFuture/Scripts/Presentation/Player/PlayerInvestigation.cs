using PastFuture.Application.Commands;
using PastFuture.Application.Investigation;
using PastFuture.Application.Items;
using PastFuture.Application.Knowledge;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Investigation;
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
        private string _pendingName;
        private bool _pendingCard;
        private EntityId _leafedItem;
        private int _leafedIndex;
        private bool _pendingTalk, _pendingAssessor;
        private DialogueTopicDefinition _pendingTopic;
        private int _closedFrame = -1;

        public bool IsInitialized => _investigation?.Definition != null;
        public CommandReceipt LastReceipt { get; private set; }

        /// <summary>What the last finished request showed (learned text or why nothing was learned), for the HUD.</summary>
        public string LastNotice { get; private set; }
        public int NoticeSequence { get; private set; }

        /// <summary>The last notice is the content of a document, which takes longer to read than a short answer (ADR-642).</summary>
        public bool LastNoticeIsDocument { get; private set; }

        /// <summary>Whom the player is talking with (ADR-651), or None. Time goes on, and so does everything else the player does.</summary>
        public EntityId Partner { get; private set; }

        /// <summary>The partner's last answer in this conversation, or null.</summary>
        public string Answer { get; private set; }
        public bool IsConversing => Partner.IsValid;

        /// <summary>What the player can say now; the number keys pick from exactly this list.</summary>
        public System.Collections.Generic.IReadOnlyList<DialogueTopicDefinition> Topics =>
            IsConversing ? _investigation.OpenTopics(Partner) : System.Array.Empty<DialogueTopicDefinition>();
        public bool WasAsked(DialogueTopicDefinition topic) => _investigation.WasAsked(topic);

        public void Initialize(InvestigationService investigation, ItemInteractionService items, ObserverKnowledgeReader reader)
        {
            _investigation = investigation ?? throw new System.ArgumentNullException(nameof(investigation));
            _items = items ?? throw new System.ArgumentNullException(nameof(items));
            _reader = reader ?? throw new System.ArgumentNullException(nameof(reader));
            _rig = GetComponent<FirstPersonPlayerRig>(); _actor = GetComponent<EntityView>();
            _camera = GetComponentInChildren<UnityEngine.Camera>(true).transform;
            _pending = CommandId.None; _leafedItem = EntityId.None; _leafedIndex = 0; _pendingTopic = null; Partner = EntityId.None; Answer = null;
        }

        /// <summary>True when the player is aiming at an NPC that can be asked or that judges the case (ADR-619), within the probe distance.</summary>
        public bool TryGetTalkTarget(out EntityId npc, out float distance)
        {
            npc = EntityId.None; distance = 0;
            if (!IsInitialized || _camera == null) return false;
            if (!UnityEngine.Physics.Raycast(_camera.position, _camera.forward, out var hit, InteractionProbe.ProbeDistance,
                    UnityEngine.Physics.DefaultRaycastLayers, UnityEngine.QueryTriggerInteraction.Ignore)) return false;
            var view = hit.collider.GetComponentInParent<EntityView>();
            if (view == null || !view.IsBound || !(_investigation.CanTalkTo(view.EntityId) || _investigation.HasTopics(view.EntityId) || _investigation.IsAssessor(view.EntityId))) return false;
            npc = view.EntityId; distance = hit.distance;
            return true;
        }

        /// <summary>E is for talking in this frame, also when it ends a conversation: the item interaction leaves it alone (no drop or pick-up).</summary>
        public bool ClaimsInteract => IsConversing || _closedFrame == UnityEngine.Time.frameCount || TryGetTalkTarget(out _, out var distance) && distance <= _investigation.Reach;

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

        /// <summary>
        /// The record R opens next on the item: the first one, then one after another and around (ADR-642). Null for the record
        /// card. The label names it when the item has several, else null.
        /// </summary>
        public DocumentDefinition NextRecord(EntityId item, out string label)
        {
            label = null;
            var records = _investigation.RecordsOn(item);
            if (records.Count == 0) return null;
            var index = item == _leafedItem ? _leafedIndex % records.Count : 0;
            if (records.Count > 1) label = $"{records[index].Name} ({index + 1}/{records.Count})";
            return records[index];
        }

        private void Update()
        {
            if (!IsInitialized || _rig == null) return;
            if (_pending.IsValid) { Finish(); return; }
            if (IsConversing) { Converse(); return; }
            if (_rig.InteractPressedThisFrame && TryGetTalkTarget(out var npc, out var distance) && distance <= _investigation.Reach)
            {
                if (_investigation.IsAssessor(npc)) { Approach(); return; }
                if (_investigation.HasTopics(npc)) { Begin(npc); return; }
                _pendingKey = _investigation.Definition.FindTestimony(npc).Key; _pendingTalk = true; _pendingAssessor = false; _pendingCard = false;
                Track(_investigation.Talk(npc));
            }
            else if (_rig.ReadPressedThisFrame && TryGetReadTarget(out var item, out _, out _))
            {
                var record = NextRecord(item, out var label);
                if (record != null) _pendingKey = record.Key;
                else if (!_investigation.TryGetContentKey(item, out _pendingKey)) { Show("아직 아무 기록도 없는 빈 카드입니다."); return; }
                _pendingName = _investigation.NameOf(item) + (label == null ? "" : " · " + label); _pendingCard = _investigation.IsCard(item); _pendingTalk = false; _pendingAssessor = false;
                Track(_investigation.Read(item, record?.EvidenceId));
                if (record != null && _pending.IsValid) { _leafedIndex = item == _leafedItem ? _leafedIndex + 1 : 1; _leafedItem = item; }
            }
        }

        private void Begin(EntityId npc)
        {
            if (!_investigation.CanConverse(npc)) { Show("지금은 말을 걸 수 없습니다."); return; }
            if (_investigation.OpenTopics(npc).Count == 0) { Show("지금은 물어볼 것이 없습니다."); return; }
            Partner = npc; Answer = null;
        }

        /// <summary>E ends it; so does the partner when it walks off, is hurt or dies, or the player when it walks away.</summary>
        private void Converse()
        {
            if (_rig.InteractPressedThisFrame) { End(); return; }
            if (!_investigation.CanConverse(Partner)) { End(); Show("대화가 끝났습니다."); return; }
            var topics = Topics; var choice = _rig.ChoicePressedThisFrame;
            if (choice == 0 || choice > topics.Count) return;
            _pendingTopic = topics[choice - 1]; _pendingTalk = true; _pendingAssessor = false; _pendingCard = false;
            Track(_investigation.Ask(_pendingTopic));
            if (!_pending.IsValid) _pendingTopic = null;
        }

        private void End() { Partner = EntityId.None; Answer = null; _closedFrame = UnityEngine.Time.frameCount; }

        /// <summary>E at the assessor (ADR-619): hand over the held document, else pass the testimony on, else ask for the judgement.</summary>
        private void Approach()
        {
            _pendingTalk = true; _pendingAssessor = true;
            foreach (var held in _items.GetHeldItems(_actor.EntityId))
                if (_investigation.CanSubmit(held)) { Track(_investigation.Submit(held)); return; }
            if (_investigation.CanReport) Track(_investigation.Report());
            else Show(JudgementText());
        }

        public static string OutcomeText(CaseOutcome outcome) =>
            outcome == CaseOutcome.Proven ? "입증됨" : outcome == CaseOutcome.Insufficient ? "근거 부족" : "비교할 증언을 듣지 못함";

        /// <summary>The assessor's words. Only its standard for what it received; never whether a statement is true.</summary>
        private string JudgementText()
        {
            switch (_investigation.Assessment.Outcome)
            {
                case CaseOutcome.Proven: return "입증됨 · " + _investigation.Definition.Case.VerdictText;
                case CaseOutcome.Insufficient: return "근거 부족 · 조사원: \"증언과 어긋나는 자료가 서로 다른 출처에서 "
                    + _investigation.Definition.Case.RequiredSources.ToString(System.Globalization.CultureInfo.InvariantCulture) + "개는 나와야 합니다.\"";
                default: return "조사원: \"누가 무슨 말을 했는지 먼저 듣고 와서 알려 주세요.\"";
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
            if (_pendingTopic != null)
            {
                var topic = _pendingTopic; _pendingTopic = null;
                if (!receipt.IsCompleted) Show("대답이 없습니다.");
                else foreach (var view in _reader.GetClaims(topic.AnswerKey)) Answer = view.Value;
                return;
            }
            if (receipt.IsCompleted && _pendingAssessor) { Show(JudgementText()); return; }
            if (receipt.IsCompleted)
            {
                string learned = null;
                foreach (var view in _reader.GetClaims(_pendingKey)) learned = _pendingCard ? RecordText(view) : view.Value;
                var hearsay = PlayerHudReader.HearsayLabel(_investigation.HearsayName(_pendingKey));
                Show(learned == null ? "새로 알게 된 것이 없습니다." : (_pendingTalk ? "" : _pendingName + (learned.Contains("\n") ? "\n" : ": ")) + learned + (hearsay == null ? "" : "\n" + hearsay), learned != null && !_pendingTalk);
                return;
            }
            switch (receipt.Violation)
            {
                case WorldRuleViolation.InvestigationOutOfReach: Show(_pendingTalk ? "말을 걸기엔 너무 멉니다." : "읽기엔 너무 멉니다."); break;
                case WorldRuleViolation.TestimonyUnavailable: Show("대답이 없습니다."); break;
                default: Show(_pendingTalk ? "지금은 말을 걸 수 없습니다." : "지금은 읽을 수 없습니다."); break;
            }
        }

        /// <summary>A device's record comes with its exact time (ADR-618, ADR-623).</summary>
        private static string RecordText(KnownClaimView view)
        {
            var time = new Domain.Time.GameTime(view.OccurrenceTime);
            return $"Day {time.Day} {time.Hour:00}:{time.Minute:00} · {view.Value}";
        }

        private void Show(string notice, bool isDocument = false) { LastNotice = notice; LastNoticeIsDocument = isDocument; NoticeSequence++; }

        private void OnDisable() { _pending = CommandId.None; _pendingTopic = null; Partner = EntityId.None; Answer = null; }
    }
}
