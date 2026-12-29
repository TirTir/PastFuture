using System;
using System.Collections.Generic;
using PastFuture.Application.Knowledge;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.UnityAdapters.Items;
using UnityEngine.UIElements;

namespace PastFuture.Presentation.Player
{
    /// <summary>HUD and dedicated journal. Receives only player-scoped readers and an ephemeral notebook binding.</summary>
    [UnityEngine.DisallowMultipleComponent]
    [UnityEngine.DefaultExecutionOrder(200)]
    public sealed class PlayerNotebookPanel : UnityEngine.MonoBehaviour
    {
        private NotebookService _service;
        private PlayerHudReader _hud;
        private NotebookBinding _binding;
        private FirstPersonPlayerRig _rig;
        private PlayerLoopControls _loops;
        private PlayerAbilitySelection _selection;
        private PlayerItemInteraction _items;
        private PlayerTelekinesis _telekinesis;
        private PlayerAerokinesis _wind;
        private string _lastWindNotice;
        private PlayerTimeControl _timeControl;
        private int _lastTimeNotice;
        private PlayerXRay _xray;
        private int _lastXRayNotice;
        private PlayerMemoryReading _memory;
        private int _lastMemoryNotice;
        private PlayerRetrocognition _past;
        private int _lastPastNotice;
        private PlayerInvisibility _invisibility;
        private int _lastInvisibilityNotice;
        private PlayerDevices _devices;
        private int _lastDeviceNotice;
        private PlayerFacilities _facilities;
        private int _lastFacilityNotice;
        private PlayerTransit _transit;
        private int _lastTransitNotice;
        private VisualElement _veil;
        private PlayerInvestigation _investigation;
        private int _lastInvestigationNotice;
        private int _lastShopNotice;
        private int _lastEndingCount;
        private UnityEngine.Transform _camera;
        private UIDocument _document;
        private PanelSettings _settings;
        private UnityEngine.Font _font;
        private VisualElement _overlay, _list, _editor, _closeChoices, _hudRoot, _linkPicker, _statusRow;
        private Label _clock, _ability, _hint, _reading, _conversation, _dot, _status, _source, _classification;
        private JournalEntryKind _draftKind = JournalEntryKind.Memo;
        private HypothesisStatus _draftStatus = HypothesisStatus.Considering;
        private readonly List<NotebookInformation> _draftLinks = new List<NotebookInformation>();
        private readonly List<NotebookInformation> _board = new List<NotebookInformation>();
        private bool _draftFromBoard;
        private TextField _title, _body;
        private bool _shown, _refresh, _dirty, _imeComposing;
        private int _tab;
        private JournalEntry _editing;
        private NotebookInformation _information;
        private object _lastItemResult, _lastTelekinesisReceipt, _lastSelectionReceipt;
        private double _noticeUntil, _readingUntil;
        private string _notice;
        private UnityEngine.InputSystem.Keyboard _keyboard;

        public bool IsOpen => _service?.IsOpen == true;
        public bool HasUnappliedDraft => _dirty;
        public string HudText => _clock?.text + "\n" + _ability?.text + "\n" + _hint?.text
            + (_reading != null && _reading.style.display == DisplayStyle.Flex ? "\n" + _reading.text : "");
        /// <summary>The conversation as it is shown (ADR-651), or null while there is none.</summary>
        public string ConversationText => _conversation != null && _conversation.style.display == DisplayStyle.Flex ? _conversation.text : null;
        public string StatusText => _status?.text;

        public void Initialize(NotebookService service, PlayerHudReader hud)
        {
            if (ReferenceEquals(_service, service) && _binding != null) return;
            Release(); _service = service; _hud = hud; _lastEndingCount = hud.EndingCount;
            _rig = GetComponent<FirstPersonPlayerRig>(); _loops = GetComponent<PlayerLoopControls>();
            _selection = GetComponent<PlayerAbilitySelection>(); _items = GetComponent<PlayerItemInteraction>();
            _telekinesis = GetComponent<PlayerTelekinesis>(); _wind = GetComponent<PlayerAerokinesis>(); _timeControl = GetComponent<PlayerTimeControl>(); _xray = GetComponent<PlayerXRay>(); _memory = GetComponent<PlayerMemoryReading>(); _past = GetComponent<PlayerRetrocognition>(); _invisibility = GetComponent<PlayerInvisibility>(); _devices = GetComponent<PlayerDevices>(); _facilities = GetComponent<PlayerFacilities>(); _transit = GetComponent<PlayerTransit>(); _investigation = GetComponent<PlayerInvestigation>(); _camera = GetComponentInChildren<UnityEngine.Camera>(true).transform;
            _binding = service.Bind(() => _rig != null && _rig.isActiveAndEnabled && !_rig.IsStreamingInputBlocked
                && _hud.IsActive && (_loops == null || !_loops.IsAskingToRestart));
            EnsureDocument();
        }

        private void EnsureDocument()
        {
            if (_document != null) return;
            var template = UnityEngine.Resources.Load<PanelSettings>("StreamingPanelSettings");
            if (template == null) throw new InvalidOperationException("Runtime UI settings are missing. Regenerate the slice scenes.");
            _settings = UnityEngine.Object.Instantiate(template); _settings.sortingOrder = 20;
            var ui = new UnityEngine.GameObject("UI_HudNotebook"); ui.transform.SetParent(transform, false);
            _document = ui.AddComponent<UIDocument>(); _document.panelSettings = _settings;
        }

        private void Build()
        {
            var root = _document.rootVisualElement;
            if (root == null) return;
            root.Clear(); root.pickingMode = PickingMode.Ignore;
            _font ??= UnityEngine.Font.CreateDynamicFontFromOSFont(new[] { "Apple SD Gothic Neo", "Malgun Gothic", "Noto Sans CJK KR", "Noto Sans KR" }, 24);
            root.style.fontSize = 22; root.style.color = UnityEngine.Color.white;
            if (_font != null) root.style.unityFontDefinition = FontDefinition.FromFont(_font);
            // AB_006 (ADR-617): the player has no visible body, so a pale rim shows that nobody sees it.
            _veil = new VisualElement { name = "invisibility-veil", pickingMode = PickingMode.Ignore };
            _veil.style.position = Position.Absolute; _veil.style.left = 0; _veil.style.right = 0; _veil.style.top = 0; _veil.style.bottom = 0;
            _veil.style.borderLeftWidth = 18; _veil.style.borderRightWidth = 18; _veil.style.borderTopWidth = 18; _veil.style.borderBottomWidth = 18;
            var rim = new UnityEngine.Color(0.65f, 0.85f, 1f, 0.28f);
            _veil.style.borderLeftColor = rim; _veil.style.borderRightColor = rim; _veil.style.borderTopColor = rim; _veil.style.borderBottomColor = rim;
            _veil.style.display = DisplayStyle.None; root.Add(_veil);
            _hudRoot = new VisualElement { name = "player-hud", pickingMode = PickingMode.Ignore };
            _hudRoot.style.position = Position.Absolute; _hudRoot.style.top = 24; _hudRoot.style.right = 28;
            _hudRoot.style.alignItems = Align.FlexEnd;
            _clock = Text("", "hud-clock"); _ability = Text("", "hud-ability");
            _hudRoot.Add(_clock); _hudRoot.Add(_ability); _hudRoot.Add(Text("[J] 노트", "hud-notebook-hint")); root.Add(_hudRoot);
            _hint = Text("", "hud-interaction"); _hint.style.position = Position.Absolute; _hint.style.bottom = 28; _hint.style.alignSelf = Align.Center; root.Add(_hint);
            // ADR-642: what a document says, apart from the one-line hints, on a dark ground so that it stays readable.
            _reading = Text("", "hud-document"); _reading.style.position = Position.Absolute; _reading.style.top = Length.Percent(12); _reading.style.alignSelf = Align.Center;
            // The width is fixed: with only a maximum the last line could fall below the background.
            _reading.style.width = Length.Percent(60); _reading.style.paddingLeft = 24; _reading.style.paddingRight = 24; _reading.style.paddingTop = 16; _reading.style.paddingBottom = 16;
            _reading.style.backgroundColor = new UnityEngine.Color(0.07f, 0.08f, 0.10f, 0.92f); _reading.style.display = DisplayStyle.None; root.Add(_reading);
            // ADR-651: the answer and what can be said, above the hint line and below what a document says.
            // The width is fixed: with only a maximum the last line could fall below the background.
            _conversation = Text("", "hud-conversation"); _conversation.style.position = Position.Absolute; _conversation.style.bottom = 84; _conversation.style.alignSelf = Align.Center;
            _conversation.style.width = Length.Percent(60); _conversation.style.paddingLeft = 24; _conversation.style.paddingRight = 24; _conversation.style.paddingTop = 14; _conversation.style.paddingBottom = 14;
            _conversation.style.backgroundColor = new UnityEngine.Color(0.07f, 0.08f, 0.10f, 0.92f); _conversation.style.display = DisplayStyle.None; root.Add(_conversation);
            _dot = Text("·", "hud-crosshair"); _dot.style.position = Position.Absolute; _dot.style.top = Length.Percent(50); _dot.style.left = Length.Percent(50); root.Add(_dot);

            _overlay = new VisualElement { name = "notebook", pickingMode = PickingMode.Position };
            _overlay.style.position = Position.Absolute; _overlay.style.left = 70; _overlay.style.right = 70; _overlay.style.top = 60; _overlay.style.bottom = 60;
            _overlay.style.paddingLeft = 24; _overlay.style.paddingRight = 24; _overlay.style.paddingTop = 20; _overlay.style.paddingBottom = 20;
            _overlay.style.backgroundColor = new UnityEngine.Color(0.07f, 0.08f, 0.10f, 0.98f);
            _overlay.Add(Text("조사 노트 · 일시정지", "notebook-title"));
            var tabs = Row();
            tabs.Add(Action("현재 회차 정보", "tab-current", () => ChangeTab(0)));
            tabs.Add(Action("이전 회차 기억", "tab-past", () => ChangeTab(1)));
            tabs.Add(Action("개인 메모", "tab-notes", () => ChangeTab(2)));
            tabs.Add(Action("기록", "tab-endings", () => ChangeTab(3)));
            tabs.Add(Action("예지 기록", "tab-predictions", () => ChangeTab(4)));
            tabs.Add(Action("추리 보드", "tab-board", () => ChangeTab(5)));
            tabs.Add(Action("닫기 [Esc]", "notebook-close", RequestClose)); _overlay.Add(tabs);
            _status = Text("", "notebook-status"); _overlay.Add(_status);
            _list = new ScrollView { name = "notebook-list" }; _list.style.flexGrow = 1; _overlay.Add(_list);
            _editor = new VisualElement { name = "notebook-editor" };
            _classification = Text("개인 메모 · 사실 확인 아님", "note-classification"); _editor.Add(_classification);
            _source = Text("", "note-source"); _editor.Add(_source);
            _statusRow = Row(); _statusRow.name = "hypothesis-status"; _editor.Add(_statusRow);
            _linkPicker = new VisualElement { name = "hypothesis-links" }; _editor.Add(_linkPicker);
            _title = new TextField("제목") { name = "note-title", isDelayed = false };
            _body = new TextField("본문") { name = "note-body", multiline = true, isDelayed = false };
            _body.style.minHeight = 130;
            _title.RegisterValueChangedCallback(_ => _dirty = true); _body.RegisterValueChangedCallback(_ => _dirty = true);
            _editor.Add(_title); _editor.Add(_body);
            var editActions = Row(); editActions.Add(Action("적용", "note-apply", () => ApplyDraft()));
            editActions.Add(Action("취소", "note-cancel", CancelDraft)); _editor.Add(editActions); _overlay.Add(_editor);
            _closeChoices = Row(); _closeChoices.name = "note-close-choices";
            _closeChoices.Add(Action("적용 후 닫기", "note-apply-close", () => { if (ApplyDraft()) CloseNow(); }));
            _closeChoices.Add(Action("버리기", "note-discard-close", () => { CancelDraft(); CloseNow(); }));
            _closeChoices.Add(Action("계속 편집", "note-continue", () => _closeChoices.style.display = DisplayStyle.None));
            _overlay.Add(_closeChoices); root.Add(_overlay);
            _overlay.style.display = DisplayStyle.None; _editor.style.display = DisplayStyle.None; _closeChoices.style.display = DisplayStyle.None;
        }
        private static VisualElement Row()
        { var row = new VisualElement(); row.style.flexDirection = FlexDirection.Row; row.style.flexWrap = Wrap.Wrap; row.style.marginTop = 8; row.style.marginBottom = 8; return row; }
        private static Label Text(string value, string name)
        { var label = new Label(value) { name = name, enableRichText = false, pickingMode = PickingMode.Ignore }; label.style.whiteSpace = WhiteSpace.Normal; label.style.marginBottom = 6; return label; }
        private static Button Action(string text, string name, System.Action action)
        { var button = new Button(action) { text = text, name = name }; button.style.marginRight = 10; button.style.minHeight = 36; return button; }

        private void Update()
        {
            if (_service == null || _document == null) return;
            if (_overlay == null) Build();
            if (_overlay == null) return;
            TrackKeyboard();
            if (!IsOpen)
            {
                if (_rig.IsInputCaptured && _rig.NotebookPressedThisFrame) _binding.RequestOpen();
            }
            else
            {
                if (_rig.CloseNotebookPressedThisFrame && !_imeComposing) RequestClose();
                else if (_rig.NotebookPressedThisFrame && !EditingText()) RequestClose();
            }
        }
        private void LateUpdate()
        {
            if (_service == null || _overlay == null) return;
            if (_shown != IsOpen)
            {
                _shown = IsOpen; _rig.SetNotebookInputBlocked(_shown);
                _overlay.style.display = _shown ? DisplayStyle.Flex : DisplayStyle.None;
                _hudRoot.style.display = _shown ? DisplayStyle.None : DisplayStyle.Flex;
                _hint.style.display = _shown ? DisplayStyle.None : DisplayStyle.Flex;
                if (_shown) _readingUntil = 0;
                _board.Clear();
                if (_shown) { _tab = 0; CancelDraft(); _status.text = "적용한 메모는 다음 게임 저장에 포함됩니다."; _refresh = true; }
                else { CancelDraft(); _list.Clear(); }
            }
            _veil.style.display = !_shown && _hud.IsInvisible ? DisplayStyle.Flex : DisplayStyle.None;
            if (_shown && _refresh) { RefreshList(); _refresh = false; }
            if (!_shown) RefreshHud();
            var conversing = !_shown && _investigation != null && _investigation.IsConversing;
            if (conversing) { _conversation.text = Conversation(); _readingUntil = 0; }
            _conversation.style.display = conversing ? DisplayStyle.Flex : DisplayStyle.None;
            _reading.style.display = !_shown && UnityEngine.Time.realtimeSinceStartupAsDouble < _readingUntil ? DisplayStyle.Flex : DisplayStyle.None;
        }
        /// <summary>The last answer, then what can be said now under its number key. It does not say what else there would be to say.</summary>
        private string Conversation()
        {
            var text = _investigation.Answer == null ? "" : _investigation.Answer + "\n";
            var topics = _investigation.Topics;
            for (var i = 0; i < topics.Count; i++)
                text += "\n[" + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + "] " + topics[i].Prompt + (_investigation.WasAsked(topics[i]) ? " (물어봄)" : "");
            return text.TrimStart('\n');
        }
        private void RefreshHud()
        {
            var time = _hud.Time; _clock.text = $"Day {time.Day} {time.Hour:00}:{time.Minute:00} · 회차 {_hud.LoopSequence:000}";
            if (_hud.MoneyText != null) _clock.text += " · " + _hud.MoneyText;
            if (_hud.CustodyText != null) _clock.text += " · " + _hud.CustodyText;
            if (_hud.RideText != null) _clock.text += " · " + _hud.RideText;
            _ability.text = _hud.IsChoosing ? "능력 선택 전" : $"능력: {_hud.AbilityName ?? "없음"}{(_hud.IsControlling ? " · 조작 중" : "")}";
            if (_hud.AbilityHint != null) _ability.text += " · " + _hud.AbilityHint;
            var selectionShown = _selection != null && !string.IsNullOrEmpty(_selection.Headline);
            var target = EntityId.None; var distance = 0f;
            if (_rig.IsInputCaptured && InteractionProbe.TryFindItem(_camera.position, _camera.forward, _hud.ProbeDistance, out var item, out distance)
                && item.Entity.IsBound) target = item.Entity.EntityId;
            TrackResults();
            var notice = UnityEngine.Time.realtimeSinceStartupAsDouble < _noticeUntil ? _notice : null;
            var hint = _hud.Hint(target, distance);
            string read = null;
            if (_rig.IsInputCaptured && _investigation != null)
            {
                // ADR-605: talk/read hints come from what the probe actually hit and the loop's reach rule.
                if (_investigation.TryGetTalkTarget(out var npc, out var npcDistance)) hint = _hud.TalkHint(npc, npcDistance) ?? _hud.AssessorHint(npc, npcDistance) ?? hint;
                if (_investigation.TryGetReadTarget(out var document, out var documentDistance, out var held))
                {
                    _investigation.NextRecord(document, out var record);
                    read = _hud.ReadHint(document, documentDistance, held, record);
                    if (read != null) hint = string.IsNullOrEmpty(hint) ? read : hint + "   " + read;
                }
            }
            var shop = GetComponent<PlayerCommerce>();
            if (_rig.IsInputCaptured && shop != null && shop.IsInitialized)
            {
                // ADR-606: work/buy hints for what the probe actually hit.
                if (shop.TryGetWorkTarget(out var keeper, out var keeperDistance)) hint = _hud.WorkHint(keeper, keeperDistance) ?? hint;
                if (shop.TryGetProductTarget(out var product, out var productDistance)) hint = _hud.BuyHint(product, productDistance) ?? hint;
            }
            if (_rig.IsInputCaptured && _devices != null && _devices.TryGetTarget(out var device)) hint = _hud.DeviceHint(device) ?? hint;
            if (_rig.IsInputCaptured && _facilities != null && _facilities.TryGetTarget(out var facility)) hint = _hud.FacilityDoorHint(facility) ?? hint;
            if (_rig.IsInputCaptured && _transit != null)
            {
                // ADR-634: at the open door the bus takes E; elsewhere at a stop its timetable shows when nothing else does.
                var aiming = _transit.ClaimsInteract;
                var stop = _hud.StopHint(aiming);
                if (stop != null && (aiming || string.IsNullOrEmpty(hint))) hint = stop;
                else if (_hud.RideText != null) hint = null;
            }
            if (_rig.IsInputCaptured && _memory != null && _memory.CanReadTarget)
                hint = hint == null || hint.StartsWith("[F]", System.StringComparison.Ordinal) ? "[F] 기억 읽기" : hint + "   [F] 기억 읽기";
            if (_investigation != null && _investigation.IsConversing) { hint = "[E] 대화 끝내기"; notice = null; }
            // ADR-642: before the choice only reading is offered, above the selection panel.
            var choosing = selectionShown && _hud.IsChoosing;
            _hint.style.bottom = choosing ? 200 : 28;
            _hint.text = choosing ? read ?? "" : selectionShown ? "" : notice ?? hint ?? "";
            _dot.style.display = (choosing ? read != null : !selectionShown) && !string.IsNullOrEmpty(hint) ? DisplayStyle.Flex : DisplayStyle.None;
        }
        private void TrackResults()
        {
            if (_items?.LastResult is { } result && !result.IsPending && !Equals(_lastItemResult, result))
            { _lastItemResult = result; Notice(result.IsCompleted ? "물건 상호작용 완료" : "물건에 손이 닿지 않거나 현재 조작할 수 없습니다."); }
            if (_wind?.NoticeText != null && _lastWindNotice != _wind.NoticeText)
            { _lastWindNotice = _wind.NoticeText; Notice(_lastWindNotice); }
            if (_timeControl != null && _timeControl.NoticeSequence != _lastTimeNotice)
            { _lastTimeNotice = _timeControl.NoticeSequence; Notice(_timeControl.LastNotice); }
            if (_xray != null && _xray.NoticeSequence != _lastXRayNotice)
            { _lastXRayNotice = _xray.NoticeSequence; Notice(_xray.LastNotice); }
            if (_memory != null && _memory.NoticeSequence != _lastMemoryNotice)
            { _lastMemoryNotice = _memory.NoticeSequence; Notice(_memory.LastNotice); _noticeUntil += 3; }
            if (_past != null && _past.NoticeSequence != _lastPastNotice)
            { _lastPastNotice = _past.NoticeSequence; Notice(_past.LastNotice); _noticeUntil += 3; }
            if (_invisibility != null && _invisibility.NoticeSequence != _lastInvisibilityNotice)
            { _lastInvisibilityNotice = _invisibility.NoticeSequence; Notice(_invisibility.LastNotice); _noticeUntil += 3; }
            if (_devices != null && _devices.NoticeSequence != _lastDeviceNotice)
            { _lastDeviceNotice = _devices.NoticeSequence; Notice(_devices.LastNotice); _noticeUntil += 3; }
            if (_facilities != null && _facilities.NoticeSequence != _lastFacilityNotice)
            { _lastFacilityNotice = _facilities.NoticeSequence; Notice(_facilities.LastNotice); _noticeUntil += 3; }
            if (_transit != null && _transit.NoticeSequence != _lastTransitNotice)
            { _lastTransitNotice = _transit.NoticeSequence; Notice(_transit.LastNotice); _noticeUntil += 3; }
            if (_telekinesis?.LastReceipt != null && !ReferenceEquals(_lastTelekinesisReceipt, _telekinesis.LastReceipt))
            { _lastTelekinesisReceipt = _telekinesis.LastReceipt; Notice(_telekinesis.LastReceipt.IsCompleted ? "염력 조작 변경 완료" : "현재 염력을 사용할 수 없습니다."); }
            if (_investigation != null && _investigation.NoticeSequence != _lastInvestigationNotice)
            {
                _lastInvestigationNotice = _investigation.NoticeSequence; var text = _investigation.LastNotice;
                if (_investigation.LastNoticeIsDocument)
                {
                    // About ten characters a second, never shorter than other notices; the notebook keeps the text.
                    _reading.text = text;
                    _readingUntil = UnityEngine.Time.realtimeSinceStartupAsDouble + System.Math.Max(6, text.Length / 10.0);
                }
                else { Notice(text); _noticeUntil += 3; }
            }
            var shop = GetComponent<PlayerCommerce>();
            if (shop != null && shop.NoticeSequence != _lastShopNotice)
            { _lastShopNotice = shop.NoticeSequence; Notice(shop.LastNotice); _noticeUntil += 3; }
            if (_hud != null && _hud.EndingCount != _lastEndingCount)
            {
                if (_hud.EndingCount > _lastEndingCount) { Notice("기록: " + _hud.LatestEnding); _noticeUntil += 3; }
                _lastEndingCount = _hud.EndingCount;
            }
            if (_selection?.LastReceipt != null && !ReferenceEquals(_lastSelectionReceipt, _selection.LastReceipt))
            { _lastSelectionReceipt = _selection.LastReceipt; Notice(_selection.LastReceipt.IsCompleted ? "능력을 선택했습니다." : "능력을 선택하지 못했습니다."); }
        }
        private void Notice(string value) { _notice = value; _noticeUntil = UnityEngine.Time.realtimeSinceStartupAsDouble + 3; }
        private bool EditingText()
        {
            var element = _document.rootVisualElement.focusController?.focusedElement as VisualElement;
            return element != null && ((_title != null && (element == _title || _title.Contains(element))) || (_body != null && (element == _body || _body.Contains(element))));
        }
        private void ChangeTab(int tab)
        {
            if (_dirty) { _status.text = "편집한 메모를 적용하거나 취소한 뒤 목록을 바꾸세요."; return; }
            _tab = tab; CancelDraft(); _refresh = true;
        }
        private void RefreshList()
        {
            _list.Clear(); var journal = _service.Journal; if (journal == null) return;
            if (_tab == 5) RefreshBoard(journal);
            else if (_tab == 4)
            {
                var predictions = journal.Predictions;
                if (predictions.Count == 0) _list.Add(Text("단편이 있는 예지가 아직 기록되지 않았습니다.", "predictions-empty"));
                foreach (var prediction in predictions)
                {
                    var note = prediction.Note;
                    var card = new VisualElement { name = "prediction-note" }; card.style.marginTop = 14;
                    card.Add(Text($"{(note.IsInitial ? "첫 예지" : "직접 예지")} · 회차 {note.Loop.Sequence:000} · 예지 당시 {note.SourceTime} · 기록 {note.RecordedAt}", "prediction-source"));
                    var scope = note.Loop.Sequence != _hud.LoopSequence ? "이전 회차의 예지 · 현재 회차 확인 아님"
                        : prediction.Freshness == PastFuture.Application.Prediction.PredictionFreshness.OtherExecutionGeneration ? "저장 이전 실행의 예지 · 현재 확인 아님"
                        : prediction.Freshness == PastFuture.Application.Prediction.PredictionFreshness.Current ? "예지 당시 상태 기준 · 실제 세계 미확인"
                        : "이전 상태의 예지 · 현재 확인 아님";
                    card.Add(Text("예측 · 미검증 · " + scope, "prediction-scope"));
                    card.Add(Text($"앞으로 {note.Horizon.Milliseconds / 1000}초 · 도달 {note.ReachedTime}\n같은 자리에 머무는 가정 · 충돌/낙하는 예측하지 못함", "prediction-assumptions"));
                    if (note.Status == PredictionNoteStatus.BudgetExceeded || note.Status == PredictionNoteStatus.PhysicsUnavailable)
                        card.Add(Text("일부 미래만 관찰한 기록입니다.", "prediction-partial"));
                    foreach (var info in prediction.Fragments)
                    {
                        var fragment = info;
                        card.Add(Text(info.Source.Value, "prediction-value"));
                        card.Add(Text(Describe(info.Source, note.Loop.Sequence != _hud.LoopSequence), "prediction-fragment-source"));
                        card.Add(Action("이 단편에 메모", "prediction-memo", () => BeginDraft(null, fragment)));
                    }
                    var current = prediction;
                    card.Add(Action("예지 기록 삭제", "prediction-delete", () =>
                    {
                        if (_dirty) { _status.text = "편집한 메모를 먼저 적용하거나 취소해 주세요."; return; }
                        var outcome = journal.DeletePrediction(current);
                        _status.text = outcome == JournalEditOutcome.Referenced ? "연결된 메모나 가설을 먼저 정리해 주세요."
                            : outcome == JournalEditOutcome.Applied ? "예지 기록을 삭제했습니다." : "예지 기록을 다시 확인해 주세요.";
                        _refresh = true;
                    }));
                    _list.Add(card);
                }
            }
            else if (_tab == 3)
            {
                // ADR-607: endings the protagonist actually had in this session; nothing about the ones not reached.
                if (journal.Endings.Count == 0) _list.Add(Text("아직 남은 기록이 없습니다.", "notebook-empty"));
                foreach (var ending in journal.Endings)
                    _list.Add(Text($"{PastFuture.Domain.Endings.EndingCatalog.DisplayName(ending.Id)} · 회차 {ending.Loop.Sequence:000} · {Format(ending.Time)}"
                        + (ending.Loop.Sequence == _hud.LoopSequence ? " · 이번 회차" : ""), "ending-item"));
            }
            else if (_tab < 2)
            {
                var information = _tab == 0 ? journal.Current : journal.Past;
                if (_tab == 0)
                {
                    // ADR-605: only documents this protagonist has read; whether the actual item is held now.
                    foreach (var evidence in journal.Evidence)
                        _list.Add(Text($"자료 · {evidence.Name} · " + (evidence.Status == NotebookEvidenceStatus.HeldNow ? "현재 소지 중"
                            : evidence.Status == NotebookEvidenceStatus.Submitted ? "이번 회차에 제출함 · 현재 소지하지 않음"
                            : evidence.Status == NotebookEvidenceStatus.ReadNotHeld ? "이번 회차에 읽음 · 현재 소지하지 않음"
                            : "이전 회차에 읽음 · 현재 회차에서 확보하지 않음"), "evidence-item"));
                    if (journal.Case != null)
                        _list.Add(Text($"제출 · {journal.Case.Assessor} · 받은 자료 {journal.Case.Documents}개 · 조사원의 판단: {PlayerInvestigation.OutcomeText(journal.Case.Assessment.Outcome)} · 사실 확인 아님", "case-item"));
                }
                if (information.Count == 0) _list.Add(Text(_tab == 0 ? "이 회차에서 얻은 정보가 없습니다." : "이전 회차에 남긴 정보가 없습니다.", "notebook-empty"));
                foreach (var info in information)
                {
                    var card = new VisualElement(); card.style.marginTop = 14;
                    card.Add(Text(info.Source.Value ?? "내용 없는 입수 기록", "information-value"));
                    card.Add(Text(Describe(info.Source, _tab == 1), "information-source"));
                    card.Add(Action("이 정보에 메모", "information-note", () => BeginDraft(null, info))); _list.Add(card);
                }
            }
            else
            {
                var newRow = Row(); newRow.Add(Action("새 메모", "note-new", () => BeginDraft(null, null)));
                newRow.Add(Action("새 가설", "hypothesis-new", () => BeginDraft(null, null, JournalEntryKind.Hypothesis))); _list.Add(newRow);
                if (journal.Entries.Count == 0) _list.Add(Text("개인 메모가 없습니다.", "notebook-empty"));
                foreach (var entry in journal.Entries)
                {
                    var card = new VisualElement(); card.style.marginTop = 14;
                    card.Add(Text(entry.Title.Length == 0 ? "개인 메모" : entry.Title, "note-list-title"));
                    card.Add(Text(entry.Body, "note-list-body"));
                    if (entry.Kind == JournalEntryKind.Hypothesis)
                    {
                        card.Add(Text($"가설 · 사실 확인 아님 · 내 판단: {JudgementText(entry.Status)}", "hypothesis-status-label"));
                        foreach (var link in entry.Links)
                            card.Add(Text("- " + (link.Value ?? "입수 기록") + " (" + Describe(link, link.Loop.Sequence != _hud.LoopSequence) + ")", "hypothesis-link"));
                    }
                    card.Add(Text($"{(entry.Kind == JournalEntryKind.Hypothesis ? "가설" : "개인 메모")} · 사실 확인 아님 · 작성 회차 {entry.CreatedLoop.Sequence:000} {Format(entry.CreatedAt)} · 수정 회차 {entry.UpdatedLoop.Sequence:000} {Format(entry.UpdatedAt)}", "note-list-meta"));
                    if (entry.Source != null) card.Add(Text(Describe(entry.Source, entry.Source.Loop.Sequence != _hud.LoopSequence), "note-list-source"));
                    var actions = Row(); actions.Add(Action("수정", "note-edit", () => BeginDraft(entry, null)));
                    actions.Add(Action("삭제", "note-delete", () => Delete(entry))); card.Add(actions); _list.Add(card);
                }
            }
        }
        /// <summary>
        /// ADR-621: the chosen cards side by side with where each came from and when. No verdict, colour, count of what is
        /// missing or suggested pair; shared sources are stated because copies of one source are not independent.
        /// </summary>
        private void RefreshBoard(JournalWorkspace journal)
        {
            _list.Add(Text("알고 있는 정보를 나란히 놓고 비교합니다. 맞는지 틀린지는 알려 주지 않습니다.", "board-help"));
            var known = Known(journal);
            if (_board.Count == 0) _list.Add(Text($"아래에서 비교할 정보를 {InvestigationBoard.MaxCards}개까지 올리세요.", "board-empty"));
            else if (!journal.TryCompare(_board, out var board)) { _board.Clear(); _list.Add(Text("정보를 다시 골라 주세요.", "board-empty")); }
            else
            {
                var row = Row(); row.name = "board-cards"; _list.Add(row);
                for (var i = 0; i < board.Cards.Count; i++)
                {
                    var info = _board[i];
                    row.Add(BoardCardView(i + 1, board.Cards[i], () => { _board.Remove(info); _refresh = true; }));
                }
                foreach (var notice in board.Notices) _list.Add(Text(NoticeText(board, notice), "board-notice"));
                var actions = Row();
                if (_board.Count >= JournalEntry.MinHypothesisLinks)
                    actions.Add(Action("이 카드들로 가설 만들기", "board-hypothesis", () => BeginDraft(null, null, JournalEntryKind.Hypothesis, _board)));
                actions.Add(Action("보드 비우기", "board-clear", () => { _board.Clear(); _refresh = true; })); _list.Add(actions);
            }

            foreach (var entry in journal.Entries)
            {
                if (entry.Kind != JournalEntryKind.Hypothesis) continue;
                var links = entry.Links;
                var card = Row();
                card.Add(Text($"내 가설 · {(entry.Title.Length == 0 ? entry.Body : entry.Title)} · 내 판단: {JudgementText(entry.Status)} · 사실 확인 아님 ", "board-hypothesis-item"));
                card.Add(Action("보드에 펼치기", "board-open", () => OpenOnBoard(links))); _list.Add(card);
            }

            if (known.Count == 0) _list.Add(Text("아직 알고 있는 정보가 없습니다.", "board-known-empty"));
            foreach (var option in known)
            {
                var info = option;
                if (OnBoard(info.Source)) continue;
                var item = new VisualElement(); item.style.marginTop = 14;
                item.Add(Text(info.Source.Value ?? "내용 없는 입수 기록", "board-option-value"));
                item.Add(Text(Describe(info.Source, info.Source.Loop.Sequence != _hud.LoopSequence), "board-option-source"));
                item.Add(Action("보드에 올리기", "board-add", () =>
                {
                    if (_board.Count >= InvestigationBoard.MaxCards) { _status.text = $"보드에는 {InvestigationBoard.MaxCards}개까지 올릴 수 있습니다. 먼저 하나를 내려 주세요."; return; }
                    if (!OnBoard(info.Source)) _board.Add(info);
                    _refresh = true;
                }));
                _list.Add(item);
            }
        }
        private bool OnBoard(JournalSource source) => _board.Exists(chosen => chosen.Source.Equals(source));
        private void OpenOnBoard(IReadOnlyList<JournalSource> links)
        {
            var known = Known(_service.Journal); _board.Clear();
            foreach (var link in links)
            {
                var info = known.Find(candidate => candidate.Source.Equals(link));
                if (info != null) _board.Add(info);
            }
            _refresh = true;
        }
        private static List<NotebookInformation> Known(JournalWorkspace journal)
        {
            var known = new List<NotebookInformation>(journal.Current); known.AddRange(journal.Past);
            foreach (var prediction in journal.Predictions) known.AddRange(prediction.Fragments);
            return known;
        }
        private VisualElement BoardCardView(int number, BoardCard card, System.Action remove)
        {
            var view = new VisualElement { name = "board-card" };
            view.style.width = Length.Percent(23); view.style.minWidth = 240; view.style.marginRight = 12; view.style.marginBottom = 12;
            view.style.paddingLeft = 12; view.style.paddingRight = 12; view.style.paddingTop = 10; view.style.paddingBottom = 10;
            view.style.backgroundColor = new UnityEngine.Color(0.15f, 0.17f, 0.20f, 1f);
            view.Add(Text($"{number}. {card.Source.Value ?? "내용 없는 입수 기록"}", "board-card-value"));
            view.Add(Text("출처 · " + (card.IsPrediction ? "나의 예지" : card.Source.Verification == KnowledgeVerification.DeviceRecord ? "CCTV" : card.IsOwn ? "나" : card.SpeakerName ?? "이름을 알 수 없음"), "board-card-speaker"));
            view.Add(Text("얻은 방법 · " + (card.IsPrediction ? "예측 · 미검증" : Acquisition(card.Source)), "board-card-verification"));
            view.Add(Text("내용의 때 · " + BoardTime(card), "board-card-time"));
            view.Add(Text($"알게 된 때 · 회차 {card.Source.Loop.Sequence:000} {Format(card.Source.AcquiredAt)}" + (card.IsPastLoop ? " · 이전 회차 · 현재 회차 확인 아님" : ""), "board-card-acquired"));
            view.Add(Action("내리기", "board-remove", remove));
            return view;
        }
        private static string BoardTime(BoardCard card)
        {
            switch (card.TimeKind)
            {
                case BoardTimeKind.BeforeLoop: return "그 회차가 시작되기 전 · 정확한 때는 알 수 없음";
                case BoardTimeKind.AboutHour: return $"Day {card.Time.Day} {card.Time.Hour:00}시 무렵";
                case BoardTimeKind.Stated: return Format(card.Time) + " · 말한 내용 기준";
                case BoardTimeKind.Recorded: return Format(card.Time);
                case BoardTimeKind.Predicted: return Format(card.Time) + " · 예측";
                default: return "알 수 없음";
            }
        }
        private static string NoticeText(InvestigationBoard board, BoardNotice notice)
        {
            var cards = new List<string>();
            foreach (var index in notice.Cards) cards.Add((index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
            return "카드 " + string.Join("·", cards) + (notice.Relation == BoardRelation.SamePerson
                ? board.Cards[notice.Cards[0]].Source.Verification == KnowledgeVerification.DeviceRecord ? " · 같은 CCTV에서 나온 정보입니다." : " · 같은 사람에게서 나온 정보입니다."
                : " · 같은 정보를 여러 번 얻은 것이며, 따로 확인한 것이 아닙니다.");
        }
        private static string JudgementText(HypothesisStatus status) =>
            status == HypothesisStatus.Supported ? "지지" : status == HypothesisStatus.Rejected ? "기각" : "검토 중";
        private static string Format(Domain.Time.GameTime time) => $"Day {time.Day} {time.Hour:00}:{time.Minute:00}";
        /// <summary>How it was learned; words that reached the player by way of someone else say so (ADR-624).</summary>
        private string Acquisition(JournalSource source) => _hud.HearsayText(source.Key) ?? (source.Verification == KnowledgeVerification.Reported && source.Speaker == source.Owner ? "내가 남긴 기록" : null) ?? VerificationText(source.Verification);
        private static string VerificationText(KnowledgeVerification verification) =>
            verification == KnowledgeVerification.DirectObservation ? "직접 관찰" : verification == KnowledgeVerification.Reported ? "전달받음" : verification == KnowledgeVerification.Recalled ? "타인의 기억 · 불완전할 수 있음" : verification == KnowledgeVerification.Afterimage ? "과거의 잔상 · 현재 목격 아님" : verification == KnowledgeVerification.DeviceRecord ? "CCTV 기록 · 직접 목격 아님" : "미검증";
        private string Describe(JournalSource source, bool past)
        {
            if (source.PredictionNoteId > 0)
                return $"{(past ? "이전 회차의 예지 · 현재 회차 확인 아님 · " : "")}예측 · 미검증 · 실제 세계 미확인 · 회차 {source.Loop.Sequence:000} · 기록 {Format(source.AcquiredAt)} · 예측 대상 {new Domain.Time.GameTime(source.OccurrenceTime)}";
            var verification = Acquisition(source);
            var scope = !source.Scope.HasValue ? "입수 기록" : source.Scope == KnowledgeTemporalScope.Historical ? "과거에 관한 정보" : source.Scope == KnowledgeTemporalScope.Predictive ? "예측에 관한 주장" : "당시 회차에 관한 정보";
            return $"{(past ? "이전 회차의 기억 · 현재 회차 확인 아님 · " : "")}회차 {source.Loop.Sequence:000} · {Format(source.AcquiredAt)} · {verification} · {scope}";
        }
        private void BeginDraft(JournalEntry entry, NotebookInformation information, JournalEntryKind kind = JournalEntryKind.Memo, IReadOnlyList<NotebookInformation> board = null)
        {
            if (!IsOpen) return;
            if (_dirty) { _status.text = "먼저 편집 중인 메모를 적용하거나 취소해 주세요."; return; }
            _editing = entry; _information = information; _draftKind = entry?.Kind ?? kind;
            _draftStatus = entry?.Kind == JournalEntryKind.Hypothesis ? entry.Status : HypothesisStatus.Considering; _draftLinks.Clear();
            _draftFromBoard = board != null; if (_draftFromBoard) _draftLinks.AddRange(board);
            _title.SetValueWithoutNotify(entry?.Title ?? ""); _body.SetValueWithoutNotify(entry?.Body ?? "");
            var hypothesis = _draftKind == JournalEntryKind.Hypothesis;
            _classification.text = hypothesis ? "가설 · 사실 확인 아님 · 정답 판정 없음" : "개인 메모 · 사실 확인 아님";
            var source = entry?.Source ?? information?.Source;
            _source.text = hypothesis ? (_draftFromBoard ? $"보드의 카드 {_draftLinks.Count}개를 연결합니다." : entry == null ? "연결할 정보 2~4개를 고르세요." : "연결한 정보는 바꿀 수 없습니다.")
                : source == null ? "자유 메모" : (source.Value ?? "입수 기록") + "\n" + Describe(source, source.Loop.Sequence != _hud.LoopSequence);
            BuildHypothesisControls(hypothesis, entry == null && !_draftFromBoard);
            _editor.style.display = DisplayStyle.Flex; _dirty = _draftFromBoard; _body.Focus();
        }
        private void BuildHypothesisControls(bool hypothesis, bool pickLinks)
        {
            _statusRow.Clear(); _linkPicker.Clear();
            _statusRow.style.display = hypothesis ? DisplayStyle.Flex : DisplayStyle.None;
            _linkPicker.style.display = hypothesis && pickLinks ? DisplayStyle.Flex : DisplayStyle.None;
            if (!hypothesis) return;
            foreach (var status in new[] { HypothesisStatus.Considering, HypothesisStatus.Supported, HypothesisStatus.Rejected })
            {
                var value = status;
                _statusRow.Add(Action((_draftStatus == value ? "● " : "○ ") + JudgementText(value), "hypothesis-status-" + (int)value,
                    () => { _draftStatus = value; _dirty = true; BuildHypothesisControls(true, _editing == null && !_draftFromBoard); }));
            }
            if (!pickLinks) return;
            var journal = _service.Journal;
            var options = Known(journal);
            if (options.Count < JournalEntry.MinHypothesisLinks) _linkPicker.Add(Text("가설에 연결할 정보가 아직 2개보다 적습니다.", "hypothesis-links-empty"));
            foreach (var option in options)
            {
                var info = option;
                var toggle = new Toggle((info.Source.Value ?? "입수 기록") + " · " + Describe(info.Source, info.Source.Loop.Sequence != _hud.LoopSequence))
                { name = "hypothesis-link-option", value = _draftLinks.Exists(chosen => chosen.Source.Equals(info.Source)) };
                toggle.RegisterValueChangedCallback(e =>
                {
                    if (e.newValue) { if (!_draftLinks.Exists(chosen => chosen.Source.Equals(info.Source))) _draftLinks.Add(info); }
                    else _draftLinks.RemoveAll(chosen => chosen.Source.Equals(info.Source));
                    _dirty = true;
                });
                _linkPicker.Add(toggle);
            }
        }
        private bool ApplyDraft()
        {
            if (!IsOpen || _editor.style.display == DisplayStyle.None || _imeComposing) return false;
            var journal = _service.Journal;
            var hypothesis = _draftKind == JournalEntryKind.Hypothesis;
            if (hypothesis && _editing == null && (_draftLinks.Count < JournalEntry.MinHypothesisLinks || _draftLinks.Count > JournalEntry.MaxHypothesisLinks))
            { _status.text = "가설에는 알고 있는 정보 2~4개를 연결해 주세요."; return false; }
            var request = hypothesis
                ? (_editing == null ? journal.CreateHypothesis(_title.value, _body.value, _draftLinks, _draftStatus)
                    : journal.UpdateHypothesis(_editing.Id, _editing.Revision, _title.value, _body.value, _draftStatus))
                : _editing == null ? journal.Create(_title.value, _body.value, _information) : journal.Update(_editing.Id, _editing.Revision, _title.value, _body.value);
            var result = journal.Apply(request);
            if (!result.Succeeded)
            {
                _status.text = result.Outcome == JournalEditOutcome.Stale ? "연결한 정보를 다시 확인해 주세요." : result.Outcome == JournalEditOutcome.Limit ? "메모는 200개까지 작성할 수 있습니다." : result.Outcome == JournalEditOutcome.Conflict ? "메모가 변경되었습니다. 목록을 다시 확인해 주세요." : "제목은 80자, 본문은 2,000자 이내로 입력하고 본문을 비워 두지 마세요.";
                return false;
            }
            _status.text = "메모를 적용했습니다. 다음 게임 저장에 포함됩니다."; CancelDraft(); _refresh = true; return true;
        }
        private void Delete(JournalEntry entry)
        {
            if (!IsOpen || _dirty) { if (_dirty) _status.text = "편집 중인 메모를 먼저 적용하거나 취소해 주세요."; return; }
            var journal = _service.Journal; var result = journal.Apply(journal.Delete(entry.Id, entry.Revision));
            _status.text = result.Succeeded ? "메모를 삭제했습니다. 다음 게임 저장에 포함됩니다." : "삭제하지 못했습니다. 목록을 확인해 주세요.";
            CancelDraft(); _refresh = true;
        }
        private void CancelDraft()
        {
            _editing = null; _information = null; _dirty = false; _draftKind = JournalEntryKind.Memo; _draftLinks.Clear(); _draftFromBoard = false;
            if (_editor != null) _editor.style.display = DisplayStyle.None;
            if (_closeChoices != null) _closeChoices.style.display = DisplayStyle.None;
        }
        public void RequestClose()
        {
            if (!IsOpen) return;
            if (_dirty) { _closeChoices.style.display = DisplayStyle.Flex; _status.text = "적용하지 않은 메모가 있습니다."; }
            else CloseNow();
        }
        private void CloseNow() { _binding?.Close(); _rig.SetNotebookInputBlocked(false); }
        private void TrackKeyboard()
        {
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard == _keyboard) return;
            if (_keyboard != null) _keyboard.onIMECompositionChange -= CompositionChanged;
            _keyboard = keyboard; if (_keyboard != null) _keyboard.onIMECompositionChange += CompositionChanged;
        }
        private void CompositionChanged(UnityEngine.InputSystem.LowLevel.IMECompositionString composition) => _imeComposing = composition.Count > 0;
        private void Release()
        {
            _binding?.Dispose(); _binding = null;
            if (_rig != null) _rig.SetNotebookInputBlocked(false);
            if (_keyboard != null) _keyboard.onIMECompositionChange -= CompositionChanged;
            _keyboard = null; _imeComposing = false; _shown = false; _readingUntil = 0; _board.Clear(); CancelDraft();
            if (_overlay != null) _overlay.style.display = DisplayStyle.None;
        }
        private void OnDisable() { Release(); _service = null; _hud = null; }
        private void OnDestroy()
        { Release(); if (_settings != null) UnityEngine.Object.Destroy(_settings); if (_font != null) UnityEngine.Object.Destroy(_font); }
    }
}
