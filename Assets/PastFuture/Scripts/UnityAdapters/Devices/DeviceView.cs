using PastFuture.Application.Devices;
using PastFuture.Domain.Devices;
using PastFuture.UnityAdapters.Entities;

namespace PastFuture.UnityAdapters.Devices
{
    /// <summary>
    /// Greybox body of one device (ADR-618): a light with a lamp, a camera or a recorder (ADR-623) with a small lamp, or a
    /// breaker with a handle. It shows the loop's device state and never changes it. The test devices' front faces +x.
    /// </summary>
    [UnityEngine.DisallowMultipleComponent]
    public sealed class DeviceView : UnityEngine.MonoBehaviour
    {
        private static readonly int BaseColor = UnityEngine.Shader.PropertyToID("_BaseColor");
        private static readonly UnityEngine.Color LampOn = new UnityEngine.Color(1f, 0.95f, 0.75f);
        private static readonly UnityEngine.Color LampOff = new UnityEngine.Color(0.2f, 0.2f, 0.18f);
        private static readonly UnityEngine.Color Casing = new UnityEngine.Color(0.25f, 0.27f, 0.3f);
        private static readonly UnityEngine.Color Recording = new UnityEngine.Color(0.95f, 0.1f, 0.1f);
        private static readonly UnityEngine.Color Dark = new UnityEngine.Color(0.05f, 0.05f, 0.05f);

        private DeviceService _devices;
        private DeviceFunction _function;
        private EntityView _entity;
        private UnityEngine.Light _lamp;
        private UnityEngine.Renderer _part;
        private UnityEngine.MaterialPropertyBlock _block;

        /// <summary>What the last frame showed: lit, recording, or (a breaker) up.</summary>
        public bool ShowsOn { get; private set; }

        public void Initialize(DeviceService devices, DeviceDefinition definition)
        {
            _devices = devices ?? throw new System.ArgumentNullException(nameof(devices));
            _function = definition.Function;
            _entity = GetComponent<EntityView>();
            _block = new UnityEngine.MaterialPropertyBlock();
            if (_function == DeviceFunction.Light)
            {
                var lamp = new UnityEngine.GameObject("Lamp");
                lamp.transform.SetParent(transform, false);
                _lamp = lamp.AddComponent<UnityEngine.Light>();
                _lamp.type = UnityEngine.LightType.Point;
                _lamp.range = 6f;
                _lamp.intensity = 4f;
                _lamp.color = LampOn;
                _lamp.shadows = UnityEngine.LightShadows.None;
                _part = GetComponent<UnityEngine.Renderer>();
            }
            else
            {
                Paint(GetComponent<UnityEngine.Renderer>(), Casing);
                var part = UnityEngine.GameObject.CreatePrimitive(UnityEngine.PrimitiveType.Cube);
                part.name = _function == DeviceFunction.Breaker ? "Handle" : "RecordingLight";
                var body = part.GetComponent<UnityEngine.Collider>();
                body.enabled = false;
                Destroy(body);
                part.transform.SetParent(transform, false);
                part.transform.localScale = _function == DeviceFunction.Breaker ? new UnityEngine.Vector3(0.5f, 0.2f, 0.3f) : new UnityEngine.Vector3(0.1f, 0.3f, 0.3f);
                part.transform.localPosition = new UnityEngine.Vector3(_function == DeviceFunction.Breaker ? 0.7f : 0.52f, 0, 0);
                _part = part.GetComponent<UnityEngine.Renderer>();
            }

            Show();
        }

        private void LateUpdate()
        {
            if (_devices != null)
            {
                Show();
            }
        }

        private void Show()
        {
            ShowsOn = _devices.LooksOn(_entity.EntityId);
            switch (_function)
            {
                case DeviceFunction.Light:
                    _lamp.enabled = ShowsOn;
                    Paint(_part, ShowsOn ? LampOn : LampOff);
                    break;
                case DeviceFunction.Camera:
                    Paint(_part, ShowsOn ? Recording : Dark);
                    break;
                case DeviceFunction.Recorder:
                    Paint(_part, ShowsOn ? LampOn : Dark);
                    break;
                default:
                    _part.transform.localPosition = new UnityEngine.Vector3(0.7f, ShowsOn ? 0.25f : -0.25f, 0);
                    Paint(_part, ShowsOn ? LampOn : Recording);
                    break;
            }
        }

        private void Paint(UnityEngine.Renderer target, UnityEngine.Color color)
        {
            _block.SetColor(BaseColor, color);
            target.SetPropertyBlock(_block);
        }
    }
}
