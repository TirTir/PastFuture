using System;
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
        private UnityEngine.Transform _camera;
        private UIDocument _document;
        private PanelSettings _settings;
        private UnityEngine.Font _font;
        private VisualElement _overlay, _list, _editor, _closeChoices, _hudRoot;
        private Label _clock, _ability, _hint, _dot, _status, _source;
        private TextField _title, _body;
        private bool _shown, _refresh, _dirty, _imeComposing;
        private int _tab;
        private JournalEntry _editing;
        private NotebookInformation _information;
        private object _lastItemResult, _lastTelekinesisReceipt, _lastSelectionReceipt;
        private double _noticeUntil;
        private string _notice;
        private UnityEngine.InputSystem.Keyboard _keyboard;

        public bool IsOpen => _service?.IsOpen == true;
        public bool HasUnappliedDraft => _dirty;
        public string HudText => _clock?.text + "\n" + _ability?.text + "\n" + _hint?.text;
        public string StatusText => _status?.text;

        public void Initialize(NotebookService service, PlayerHudReader hud)
        {
            if (ReferenceEquals(_service, service) && _binding != null) return;
            Release(); _service = service; _hud = hud;
            _rig = GetComponent<FirstPersonPlayerRig>(); _loops = GetComponent<PlayerLoopControls>();
            _selection = GetComponent<PlayerAbilitySelection>(); _items = GetComponent<PlayerItemInteraction>();
            _telekinesis = GetComponent<PlayerTelekinesis>(); _camera = GetComponentInChildren<UnityEngine.Camera>(true).transform;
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
            _hudRoot = new VisualElement { name = "player-hud", pickingMode = PickingMode.Ignore };
            _hudRoot.style.position = Position.Absolute; _hudRoot.style.top = 24; _hudRoot.style.right = 28;
            _hudRoot.style.alignItems = Align.FlexEnd;
            _clock = Text("", "hud-clock"); _ability = Text("", "hud-ability");
            _hudRoot.Add(_clock); _hudRoot.Add(_ability); _hudRoot.Add(Text("[J] 노트", "hud-notebook-hint")); root.Add(_hudRoot);
            _hint = Text("", "hud-interaction"); _hint.style.position = Position.Absolute; _hint.style.bottom = 28; _hint.style.alignSelf = Align.Center; root.Add(_hint);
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
            tabs.Add(Action("닫기 [Esc]", "notebook-close", RequestClose)); _overlay.Add(tabs);
            _status = Text("", "notebook-status"); _overlay.Add(_status);
            _list = new ScrollView { name = "notebook-list" }; _list.style.flexGrow = 1; _overlay.Add(_list);
            _editor = new VisualElement { name = "notebook-editor" };
            _editor.Add(Text("개인 메모 · 사실 확인 아님", "note-classification"));
            _source = Text("", "note-source"); _editor.Add(_source);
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
                if (_shown) { _tab = 0; CancelDraft(); _status.text = "적용한 메모는 다음 게임 저장에 포함됩니다."; _refresh = true; }
                else { CancelDraft(); _list.Clear(); }
            }
            if (_shown && _refresh) { RefreshList(); _refresh = false; }
            if (!_shown) RefreshHud();
        }
        private void RefreshHud()
        {
            var time = _hud.Time; _clock.text = $"Day {time.Day} {time.Hour:00}:{time.Minute:00} · 회차 {_hud.LoopSequence:000}";
            _ability.text = _hud.IsChoosing ? "능력 선택 전" : $"능력: {_hud.AbilityName ?? "없음"}{(_hud.IsControlling ? " · 조작 중" : "")}";
            var selectionShown = _selection != null && !string.IsNullOrEmpty(_selection.Headline);
            var target = EntityId.None; var distance = 0f;
            if (_rig.IsInputCaptured && InteractionProbe.TryFindItem(_camera.position, _camera.forward, _hud.ProbeDistance, out var item, out distance)
                && item.Entity.IsBound) target = item.Entity.EntityId;
            TrackResults();
            var notice = UnityEngine.Time.realtimeSinceStartupAsDouble < _noticeUntil ? _notice : null;
            _hint.text = selectionShown ? "" : notice ?? _hud.Hint(target, distance) ?? "";
            _dot.style.display = !selectionShown && target.IsValid && !string.IsNullOrEmpty(_hud.Hint(target, distance)) ? DisplayStyle.Flex : DisplayStyle.None;
        }
        private void TrackResults()
        {
            if (_items?.LastResult is { } result && !result.IsPending && !Equals(_lastItemResult, result))
            { _lastItemResult = result; Notice(result.IsCompleted ? "물건 상호작용 완료" : "물건에 손이 닿지 않거나 현재 조작할 수 없습니다."); }
            if (_telekinesis?.LastReceipt != null && !ReferenceEquals(_lastTelekinesisReceipt, _telekinesis.LastReceipt))
            { _lastTelekinesisReceipt = _telekinesis.LastReceipt; Notice(_telekinesis.LastReceipt.IsCompleted ? "염력 조작 변경 완료" : "현재 염력을 사용할 수 없습니다."); }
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
            if (_tab < 2)
            {
                var information = _tab == 0 ? journal.Current : journal.Past;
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
                _list.Add(Action("새 메모", "note-new", () => BeginDraft(null, null)));
                if (journal.Entries.Count == 0) _list.Add(Text("개인 메모가 없습니다.", "notebook-empty"));
                foreach (var entry in journal.Entries)
                {
                    var card = new VisualElement(); card.style.marginTop = 14;
                    card.Add(Text(entry.Title.Length == 0 ? "개인 메모" : entry.Title, "note-list-title"));
                    card.Add(Text(entry.Body, "note-list-body"));
                    card.Add(Text($"개인 메모 · 사실 확인 아님 · 작성 회차 {entry.CreatedLoop.Sequence:000} {Format(entry.CreatedAt)} · 수정 회차 {entry.UpdatedLoop.Sequence:000} {Format(entry.UpdatedAt)}", "note-list-meta"));
                    if (entry.Source != null) card.Add(Text(Describe(entry.Source, entry.Source.Loop.Sequence != _hud.LoopSequence), "note-list-source"));
                    var actions = Row(); actions.Add(Action("수정", "note-edit", () => BeginDraft(entry, null)));
                    actions.Add(Action("삭제", "note-delete", () => Delete(entry))); card.Add(actions); _list.Add(card);
                }
            }
        }
        private static string Format(Domain.Time.GameTime time) => $"Day {time.Day} {time.Hour:00}:{time.Minute:00}";
        private static string Describe(JournalSource source, bool past)
        {
            var verification = source.Verification == KnowledgeVerification.DirectObservation ? "직접 관찰" : source.Verification == KnowledgeVerification.Reported ? "전달받음" : "미검증";
            var scope = !source.Scope.HasValue ? "입수 기록" : source.Scope == KnowledgeTemporalScope.Historical ? "과거에 관한 정보" : source.Scope == KnowledgeTemporalScope.Predictive ? "예측에 관한 주장" : "당시 회차에 관한 정보";
            return $"{(past ? "이전 회차의 기억 · 현재 회차 확인 아님 · " : "")}회차 {source.Loop.Sequence:000} · {Format(source.AcquiredAt)} · {verification} · {scope}";
        }
        private void BeginDraft(JournalEntry entry, NotebookInformation information)
        {
            if (!IsOpen) return;
            if (_dirty) { _status.text = "먼저 편집 중인 메모를 적용하거나 취소해 주세요."; return; }
            _editing = entry; _information = information;
            _title.SetValueWithoutNotify(entry?.Title ?? ""); _body.SetValueWithoutNotify(entry?.Body ?? "");
            var source = entry?.Source ?? information?.Source;
            _source.text = source == null ? "자유 메모" : (source.Value ?? "입수 기록") + "\n" + Describe(source, source.Loop.Sequence != _hud.LoopSequence);
            _editor.style.display = DisplayStyle.Flex; _dirty = false; _body.Focus();
        }
        private bool ApplyDraft()
        {
            if (!IsOpen || _editor.style.display == DisplayStyle.None || _imeComposing) return false;
            var journal = _service.Journal;
            var request = _editing == null ? journal.Create(_title.value, _body.value, _information) : journal.Update(_editing.Id, _editing.Revision, _title.value, _body.value);
            var result = journal.Apply(request);
            if (!result.Succeeded)
            {
                _status.text = result.Outcome == JournalEditOutcome.Limit ? "메모는 200개까지 작성할 수 있습니다." : result.Outcome == JournalEditOutcome.Conflict ? "메모가 변경되었습니다. 목록을 다시 확인해 주세요." : "제목은 80자, 본문은 2,000자 이내로 입력하고 본문을 비워 두지 마세요.";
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
            _editing = null; _information = null; _dirty = false;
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
            _keyboard = null; _imeComposing = false; _shown = false; CancelDraft();
            if (_overlay != null) _overlay.style.display = DisplayStyle.None;
        }
        private void OnDisable() { Release(); _service = null; _hud = null; }
        private void OnDestroy()
        { Release(); if (_settings != null) UnityEngine.Object.Destroy(_settings); if (_font != null) UnityEngine.Object.Destroy(_font); }
    }
}
