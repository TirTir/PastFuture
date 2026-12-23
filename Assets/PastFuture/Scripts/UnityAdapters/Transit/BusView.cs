using PastFuture.Application.Transit;
using PastFuture.Domain.Spatial;

namespace PastFuture.UnityAdapters.Transit
{
    /// <summary>
    /// Greybox of the test bus (ADR-634): floor, roof, posts and low side panels, so a passenger can see out. It shows where the
    /// timetable puts the bus and never changes anything. The world moves in heartbeats of one game second (50 ms at 20x), so the
    /// view glides from one to the next. It has no colliders: nothing collides with the bus in this step.
    /// </summary>
    [UnityEngine.DisallowMultipleComponent]
    public sealed class BusView : UnityEngine.MonoBehaviour
    {
        /// <summary>A longer step than this is a load or a fast-forward, not a drive: the view goes there at once.</summary>
        private const float JumpMetres = 5f;

        private static readonly int BaseColor = UnityEngine.Shader.PropertyToID("_BaseColor");
        private static readonly UnityEngine.Color Paint = new UnityEngine.Color(0.2f, 0.45f, 0.6f), Seats = new UnityEngine.Color(0.35f, 0.3f, 0.28f);

        private TransitService _transit;
        private UnityEngine.Vector3 _from, _to;
        private float _elapsed, _interval;
        private int _frame = -1;

        public void Initialize(TransitService transit)
        {
            _transit = transit ?? throw new System.ArgumentNullException(nameof(transit));
            var definition = transit.Definition ?? throw new System.ArgumentException("The loop has no bus.", nameof(transit));
            var s = definition.BodySize;
            const float t = 0.08f;
            Part("Floor", new UnityEngine.Vector3(0, 0.08f, 0), new UnityEngine.Vector3(s.X, 0.1f, s.Z), Paint);
            Part("Roof", new UnityEngine.Vector3(0, s.Y - (t / 2), 0), new UnityEngine.Vector3(s.X, t, s.Z), Paint);
            foreach (var side in new[] { -1f, 1f })
            {
                var z = side * ((s.Z - t) / 2);
                Part("Side", new UnityEngine.Vector3(0, 0.5f, z), new UnityEngine.Vector3(s.X, 0.75f, t), Paint);
                Part("End", new UnityEngine.Vector3(side * ((s.X - t) / 2), 0.5f, 0), new UnityEngine.Vector3(t, 0.75f, s.Z), Paint);
                foreach (var x in new[] { -0.5f, -0.2f, 0.2f, 0.5f })
                    Part("Post", new UnityEngine.Vector3(x * (s.X - t), s.Y / 2, z), new UnityEngine.Vector3(t, s.Y, t), Paint);
            }

            foreach (var x in new[] { -2.4f, 2.4f })
                Part("Bench", new UnityEngine.Vector3(x, 0.45f, -0.6f), new UnityEngine.Vector3(0.5f, 0.6f, 1f), Seats);
            _from = _to = Vector(transit.BusPosition);
            transform.position = _to;
        }

        /// <summary>Moves the view on; once a frame, whoever asks first (the passenger's body or the view itself).</summary>
        public void Step()
        {
            if (_transit == null || _frame == UnityEngine.Time.frameCount) return;
            _frame = UnityEngine.Time.frameCount;
            _elapsed += UnityEngine.Time.deltaTime;
            var now = Vector(_transit.BusPosition);
            if (now != _to)
            {
                _interval = UnityEngine.Mathf.Clamp(_elapsed, 0.01f, 0.25f);
                _from = UnityEngine.Vector3.Distance(now, transform.position) > JumpMetres ? now : transform.position;
                _to = now;
                _elapsed = 0;
            }

            transform.position = _interval <= 0 ? _to : UnityEngine.Vector3.Lerp(_from, _to, _elapsed / _interval);
        }

        /// <summary>Whether a line of sight meets the bus body, and how far away.</summary>
        public bool IsAimedAt(UnityEngine.Ray ray, out float distance)
        {
            var s = _transit.Definition.BodySize;
            return new UnityEngine.Bounds(transform.position + new UnityEngine.Vector3(0, s.Y / 2, 0), new UnityEngine.Vector3(s.X, s.Y, s.Z)).IntersectRay(ray, out distance);
        }

        private void LateUpdate() => Step();

        private void Part(string partName, UnityEngine.Vector3 centre, UnityEngine.Vector3 size, UnityEngine.Color color)
        {
            var part = UnityEngine.GameObject.CreatePrimitive(UnityEngine.PrimitiveType.Cube);
            part.name = partName;
            var body = part.GetComponent<UnityEngine.Collider>();
            body.enabled = false;
            UnityEngine.Object.Destroy(body);
            part.transform.SetParent(transform, false);
            part.transform.localPosition = centre;
            part.transform.localScale = size;
            var block = new UnityEngine.MaterialPropertyBlock();
            block.SetColor(BaseColor, color);
            part.GetComponent<UnityEngine.Renderer>().SetPropertyBlock(block);
        }

        private static UnityEngine.Vector3 Vector(WorldPosition p) => new UnityEngine.Vector3(p.X, p.Y, p.Z);
    }
}
