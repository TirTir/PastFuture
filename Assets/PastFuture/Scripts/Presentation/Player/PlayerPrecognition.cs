using System.Text;
using PastFuture.Application.Abilities;
using PastFuture.Application.Commands;
using PastFuture.Application.Knowledge;
using PastFuture.Application.Prediction;
using PastFuture.Domain.Commands;
using UnityEngine.UIElements;

namespace PastFuture.Presentation.Player
{
    /// <summary>F input and a passive, observer-scoped preview. Never reads a raw prediction or writes world state.</summary>
    [UnityEngine.DisallowMultipleComponent]
    [UnityEngine.DefaultExecutionOrder(210)]
    public sealed class PlayerPrecognition : UnityEngine.MonoBehaviour
    {
        private PrecognitionService _ability;
        private PrecognitionPreviewService _preview;
        private IGameplayPauseState _pause;
        private FirstPersonPlayerRig _rig;
        private PlayerLoopControls _loops;
        private UIDocument _document;
        private PanelSettings _settings;
        private UnityEngine.Font _font;
        private Label _label;
        private int _dismissedVersion;
        private CommandId _pending;

        public CommandReceipt LastReceipt { get; private set; }
        public bool IsShown => _label != null && _label.style.display == DisplayStyle.Flex;
        public string ShownText => IsShown ? _label.text : string.Empty;

        public void Initialize(PrecognitionService ability, PrecognitionPreviewService preview, IGameplayPauseState pause)
        {
            _ability = ability; _preview = preview; _pause = pause;
            _rig = GetComponent<FirstPersonPlayerRig>(); _loops = GetComponent<PlayerLoopControls>();
            _dismissedVersion = 0; _pending = CommandId.None; LastReceipt = null;
        }

        private bool Blocked => _pause?.IsPaused == true || _rig == null || _rig.IsStreamingInputBlocked || _rig.IsNotebookInputBlocked || _rig.IsInputResumePending
            || (_loops != null && _loops.IsAskingToRestart);

        private void Update()
        {
            if (_ability == null || _preview == null) return;
            if (_pending.IsValid && _ability.TryGetReceipt(_pending, out var receipt))
            { LastReceipt = receipt; _pending = CommandId.None; }
            if (Blocked) return;
            if (_rig.CloseNotebookPressedThisFrame) _dismissedVersion = _preview.Version;
            if (_rig.AbilityPressedThisFrame && _ability.IsAvailable && !_ability.HasPending && !_pending.IsValid)
            {
                var request = _ability.Activate(_rig.GetComponent<PastFuture.UnityAdapters.Entities.EntityView>().EntityId);
                if (request.IsAccepted) _pending = request.Id;
            }
        }

        private void LateUpdate()
        {
            if (_preview == null) return;
            EnsureDocument();
            if (_label == null) return;
            var shown = !Blocked && _preview.IsActive && _preview.Version > 0 && _preview.Version != _dismissedVersion;
            _label.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            if (shown) _label.text = Describe();
        }

        private string Describe()
        {
            var text = new StringBuilder(_preview.IsInitial ? "미래 예지 · 첫 예지\n" : "미래 예지\n");
            var result = _preview.Result;
            if (_preview.Failure != PrecognitionPreviewFailure.None || result == null)
                return text.Append("예지를 볼 수 없었습니다. [F]로 다시 시도할 수 있습니다.\n[Esc] 안내 닫기").ToString();
            text.Append($"예지 당시 {result.Source.Time} · 앞으로 10분\n");
            text.Append("같은 자리에 머무를 때의 미래입니다. 충돌·낙하는 예측하지 못합니다.\n");
            text.Append("예측 속 관찰 · 실제 세계 미확인\n");
            if (_preview.Freshness != PredictionFreshness.Current)
                text.Append("시간이나 상황이 달라졌습니다. 아래는 예지 당시의 미래입니다.\n");
            if (_preview.NoteOutcome == JournalEditOutcome.Applied || _preview.NoteOutcome == JournalEditOutcome.Duplicate)
                text.Append("[J] 노트의 예지 기록에 추가했습니다.\n");
            else if (_preview.NoteOutcome == JournalEditOutcome.Limit)
                text.Append("예지 기록 상한에 도달해 이번 단편은 노트에 남기지 못했습니다.\n");
            else if (_preview.NoteOutcome.HasValue)
                text.Append("이번 단편을 노트에 남기지 못했습니다.\n");
            if (result.Status == PredictionStatus.Faulted || result.Status == PredictionStatus.Refused)
                text.Append("미래를 볼 수 없었습니다.\n");
            else
            {
                if (result.Status == PredictionStatus.PhysicsUnavailable) text.Append("물리 결과를 알 수 없어 일부 미래는 보이지 않습니다.\n");
                if (result.Status == PredictionStatus.BudgetExceeded || result.Status == PredictionStatus.TimeHeld)
                    text.Append($"예지를 끝까지 보지 못했습니다. 관찰은 {result.ReachedTime}까지입니다.\n");
                if (result.Fragments.Count == 0) text.Append("보이는 단편이 없습니다. 안전하다는 뜻은 아닙니다.\n");
                foreach (var fragment in result.Fragments)
                    text.Append(fragment.Time).Append(" · ").Append(fragment.Kind == PredictedKnowledgeFragmentKind.OwnDeath
                        ? "자신이 사망하는 단편을 보았다." : fragment.Value).Append('\n');
            }
            return text.Append("[F] 다시 예지   [Esc] 안내 닫기").ToString();
        }

        private void EnsureDocument()
        {
            if (_document == null)
            {
                var template = UnityEngine.Resources.Load<PanelSettings>("StreamingPanelSettings");
                if (template == null) return;
                _settings = UnityEngine.Object.Instantiate(template); _settings.sortingOrder = 19;
                var ui = new UnityEngine.GameObject("UI_Precognition"); ui.transform.SetParent(transform, false);
                _document = ui.AddComponent<UIDocument>(); _document.panelSettings = _settings;
            }
            if (_label != null || _document.rootVisualElement == null) return;
            _font = UnityEngine.Font.CreateDynamicFontFromOSFont(new[] { "Apple SD Gothic Neo", "Malgun Gothic", "Noto Sans CJK KR", "Noto Sans KR" }, 24);
            _label = new Label { name = "precognition-preview", enableRichText = false, pickingMode = PickingMode.Ignore };
            _label.style.position = Position.Absolute; _label.style.top = 100; _label.style.left = 24; _label.style.width = 520;
            _label.style.paddingLeft = 18; _label.style.paddingRight = 18; _label.style.paddingTop = 14; _label.style.paddingBottom = 14;
            _label.style.fontSize = 22; _label.style.whiteSpace = WhiteSpace.Normal;
            _label.style.color = new UnityEngine.Color(0.88f, 0.94f, 1);
            _label.style.backgroundColor = new UnityEngine.Color(0.04f, 0.07f, 0.12f, 0.92f);
            if (_font != null) _label.style.unityFontDefinition = FontDefinition.FromFont(_font);
            _document.rootVisualElement.pickingMode = PickingMode.Ignore;
            _document.rootVisualElement.Add(_label);
        }

        private void OnDisable() { if (_label != null) _label.style.display = DisplayStyle.None; }
        private void OnDestroy()
        {
            if (_document != null) UnityEngine.Object.Destroy(_document.gameObject);
            if (_settings != null) UnityEngine.Object.Destroy(_settings);
            if (_font != null) UnityEngine.Object.Destroy(_font);
        }
    }
}
