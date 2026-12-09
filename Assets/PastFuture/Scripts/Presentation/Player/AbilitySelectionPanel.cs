namespace PastFuture.Presentation.Player
{
    /// <summary>
    /// Minimal start-room prompt in UI Toolkit (M4 step 1, ADR-601; UI framework chosen 2026-12-09, user approval): shows
    /// what <see cref="PlayerAbilitySelection"/> says, at the bottom of the screen. Display only; it reads the selection
    /// component and never the world. The visual tree is built in code until UXML/USS assets are designed (M4 step 4 HUD).
    /// <para>
    /// Font (provisional): the default runtime theme font has no Hangul, so a dynamic OS font with Korean glyphs is used
    /// (macOS Apple SD Gothic Neo, Windows Malgun Gothic). A project font asset is a later decision (licence, Handover 3절).
    /// </para>
    /// </summary>
    [UnityEngine.DisallowMultipleComponent]
    [UnityEngine.RequireComponent(typeof(UnityEngine.UIElements.UIDocument))]
    public sealed class AbilitySelectionPanel : UnityEngine.MonoBehaviour
    {
        public const string PanelName = "ability-selection-panel";
        public const string HeadlineName = "ability-selection-headline";
        public const string DetailName = "ability-selection-detail";

        private static readonly string[] KoreanFontCandidates =
        {
            "Apple SD Gothic Neo", "AppleSDGothicNeo-Regular", "AppleGothic", "Malgun Gothic", "Noto Sans CJK KR", "Noto Sans KR",
        };

        [UnityEngine.SerializeField] private PlayerAbilitySelection selection;

        private UnityEngine.UIElements.VisualElement _panel;
        private UnityEngine.UIElements.Label _headline;
        private UnityEngine.UIElements.Label _detail;
        private UnityEngine.Font _font;

        /// <summary>Whether the panel is shown now (for tests).</summary>
        public bool IsShown => _panel != null && _panel.style.display == UnityEngine.UIElements.DisplayStyle.Flex;

        /// <summary>Text shown now, headline and detail joined by a newline; empty when hidden (for tests).</summary>
        public string ShownText => IsShown ? (_headline.text + (_detail.style.display == UnityEngine.UIElements.DisplayStyle.Flex ? "\n" + _detail.text : string.Empty)) : string.Empty;

        private void OnEnable()
        {
            var document = GetComponent<UnityEngine.UIElements.UIDocument>();
            var root = document.rootVisualElement;
            if (root == null)
            {
                return;
            }

            _font ??= UnityEngine.Font.CreateDynamicFontFromOSFont(KoreanFontCandidates, 28);

            _panel = new UnityEngine.UIElements.VisualElement { name = PanelName, pickingMode = UnityEngine.UIElements.PickingMode.Ignore };
            _panel.style.position = UnityEngine.UIElements.Position.Absolute;
            _panel.style.left = 0;
            _panel.style.right = 0;
            _panel.style.bottom = 48;
            _panel.style.alignItems = UnityEngine.UIElements.Align.Center;

            _headline = Label(HeadlineName, 26);
            _detail = Label(DetailName, 30);
            _detail.style.color = new UnityEngine.Color(1f, 0.92f, 0.6f);
            _panel.Add(_headline);
            _panel.Add(_detail);
            root.Add(_panel);
            Show(null, null);
        }

        private void OnDisable()
        {
            _panel?.RemoveFromHierarchy();
            _panel = null;
        }

        private void LateUpdate()
        {
            if (_panel == null)
            {
                return;
            }

            Show(selection != null ? selection.Headline : null, selection != null ? selection.Detail : null);
        }

        private void Show(string headline, string detail)
        {
            var visible = !string.IsNullOrEmpty(headline) || !string.IsNullOrEmpty(detail);
            _panel.style.display = visible ? UnityEngine.UIElements.DisplayStyle.Flex : UnityEngine.UIElements.DisplayStyle.None;
            _headline.text = headline ?? string.Empty;
            _detail.text = detail ?? string.Empty;
            _detail.style.display = string.IsNullOrEmpty(detail) ? UnityEngine.UIElements.DisplayStyle.None : UnityEngine.UIElements.DisplayStyle.Flex;
        }

        private UnityEngine.UIElements.Label Label(string name, int size)
        {
            var label = new UnityEngine.UIElements.Label { name = name, pickingMode = UnityEngine.UIElements.PickingMode.Ignore };
            label.style.fontSize = size;
            label.style.color = UnityEngine.Color.white;
            label.style.backgroundColor = new UnityEngine.Color(0f, 0f, 0f, 0.55f);
            label.style.paddingLeft = 14;
            label.style.paddingRight = 14;
            label.style.paddingTop = 6;
            label.style.paddingBottom = 6;
            label.style.marginTop = 6;
            label.style.unityTextAlign = UnityEngine.TextAnchor.MiddleCenter;
            if (_font != null)
            {
                label.style.unityFontDefinition = UnityEngine.UIElements.FontDefinition.FromFont(_font);
            }

            return label;
        }
    }
}
