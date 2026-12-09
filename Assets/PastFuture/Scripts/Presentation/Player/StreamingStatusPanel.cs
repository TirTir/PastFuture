using System;
using UnityEngine.UIElements;

namespace PastFuture.Presentation.Player
{
    /// <summary>Transient loading failure UI; receives presentation status, never hidden world data.</summary>
    public sealed class StreamingStatusPanel : UnityEngine.MonoBehaviour
    {
        private Func<string> _error;private Action _retry;private UIDocument _document;
        private PanelSettings _settings;private UnityEngine.Font _font;private VisualElement _panel;
        public void Initialize(Func<string> error,Action retry)
        {
            _error=error;_retry=retry;
            var template=UnityEngine.Resources.Load<PanelSettings>("StreamingPanelSettings");
            if(template==null)throw new InvalidOperationException("Streaming panel settings are missing. Regenerate the slice scenes.");
            _settings=UnityEngine.Object.Instantiate(template);_settings.sortingOrder=100;
            _document=gameObject.AddComponent<UIDocument>();_document.panelSettings=_settings;
        }
        private void Update()
        {
            if(_document==null||_document.rootVisualElement==null)return;
            if(_panel==null)
            {
                _font=UnityEngine.Font.CreateDynamicFontFromOSFont(new[]{"Apple SD Gothic Neo","Malgun Gothic","Noto Sans CJK KR"},24);
                _panel=new VisualElement();_panel.style.position=Position.Absolute;_panel.style.top=80;_panel.style.left=40;
                _panel.style.paddingLeft=20;_panel.style.paddingRight=20;_panel.style.paddingTop=16;_panel.style.paddingBottom=16;
                _panel.style.backgroundColor=new UnityEngine.Color(0.06f,0.06f,0.08f,0.95f);_panel.style.color=UnityEngine.Color.white;
                _panel.style.fontSize=24;if(_font!=null)_panel.style.unityFontDefinition=FontDefinition.FromFont(_font);
                _panel.Add(new Label("지역을 불러오지 못했습니다."));
                var button=new Button(()=>_retry?.Invoke()){text="다시 시도"};button.style.marginTop=12;_panel.Add(button);
                _document.rootVisualElement.Add(_panel);
            }
            _panel.style.display=string.IsNullOrEmpty(_error?.Invoke())?DisplayStyle.None:DisplayStyle.Flex;
        }
        private void OnDestroy()
        {if(_settings!=null)UnityEngine.Object.Destroy(_settings);if(_font!=null)UnityEngine.Object.Destroy(_font);}
    }
}
