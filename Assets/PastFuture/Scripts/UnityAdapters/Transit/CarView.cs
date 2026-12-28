using PastFuture.Application.Transit;
using PastFuture.Domain.Spatial;

namespace PastFuture.UnityAdapters.Transit
{
    /// <summary>
    /// Greybox of the driven car (ADR-649): a closed body, so that nobody inside can be seen. It shows where the loop puts the car
    /// and never changes anything; whether it strikes somebody is the loop's rule. Solid while it stands. While it moves it has no
    /// collider, or it would push the player's body around before the rule has seen the collision.
    /// </summary>
    [UnityEngine.DisallowMultipleComponent]
    public sealed class CarView : UnityEngine.MonoBehaviour
    {
        /// <summary>The carriageway lies 5 cm below the pavements, whose height the world uses.</summary>
        private const float RoadDepth = 0.05f;

        private static readonly int BaseColor = UnityEngine.Shader.PropertyToID("_BaseColor");
        private static readonly UnityEngine.Color Paint = new UnityEngine.Color(0.32f, 0.33f, 0.36f), Glass = new UnityEngine.Color(0.08f, 0.09f, 0.1f),
            Tyre = new UnityEngine.Color(0.05f, 0.05f, 0.05f), Lamp = new UnityEngine.Color(0.95f, 0.93f, 0.8f);

        private VehicleRunService _run;
        private UnityEngine.BoxCollider _solid;

        public bool IsSolid => _solid != null && _solid.enabled;

        public void Initialize(VehicleRunService run)
        {
            _run = run ?? throw new System.ArgumentNullException(nameof(run));
            var definition = run.Definition ?? throw new System.ArgumentException("The loop has no car.", nameof(run));
            var s = definition.BodySize;
            var way = Vector(definition.To) - Vector(definition.From);
            transform.rotation = UnityEngine.Quaternion.LookRotation(way);
            var body = gameObject.AddComponent<UnityEngine.Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            _solid = gameObject.AddComponent<UnityEngine.BoxCollider>();
            _solid.center = new UnityEngine.Vector3(0, s.Y / 2, 0);
            _solid.size = new UnityEngine.Vector3(s.X, s.Y, s.Z);
            Part("Body", new UnityEngine.Vector3(0, 0.625f, 0), new UnityEngine.Vector3(s.X, 0.85f, s.Z), Paint);
            Part("Windows", new UnityEngine.Vector3(0, 1.4f, -0.2f), new UnityEngine.Vector3(s.X - 0.1f, 0.7f, s.Z - 0.7f), Glass);
            Part("Roof", new UnityEngine.Vector3(0, (1.75f + s.Y) / 2, -0.2f), new UnityEngine.Vector3(s.X - 0.06f, s.Y - 1.75f, s.Z - 0.6f), Paint);
            foreach (var side in new[] { -1f, 1f })
            {
                Part("Lamp", new UnityEngine.Vector3(side * (s.X / 2 - 0.25f), 0.7f, s.Z / 2), new UnityEngine.Vector3(0.3f, 0.15f, 0.04f), Lamp);
                foreach (var end in new[] { -1f, 1f })
                    Part("Wheel", new UnityEngine.Vector3(side * (s.X / 2 - 0.12f), 0.3f - RoadDepth, end * (s.Z / 2 - 0.7f)), new UnityEngine.Vector3(0.22f, 0.6f, 0.6f), Tyre);
            }

            Step();
        }

        /// <summary>Puts the view where the car is in this frame.</summary>
        public void Step()
        {
            if (_run == null) return;
            transform.position = Vector(_run.ShownPosition);
            _solid.enabled = !_run.IsShownMoving;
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
