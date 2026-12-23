using PastFuture.Application.Crime;
using PastFuture.Domain.Crime;

namespace PastFuture.UnityAdapters.Facilities
{
    /// <summary>
    /// Greybox door of the test holding cell (ADR-633). The object stands at the hinge, the north edge of a door in a wall that
    /// runs along z; its slab swings 90 degrees into the cell (-x) while nobody is held. It shows the loop's custody and never
    /// changes it: the door is shut while anyone is held and opens at the release.
    /// </summary>
    [UnityEngine.DisallowMultipleComponent]
    public sealed class CellDoorView : UnityEngine.MonoBehaviour
    {
        private static readonly int BaseColor = UnityEngine.Shader.PropertyToID("_BaseColor");
        private static readonly UnityEngine.Color Steel = new UnityEngine.Color(0.35f, 0.37f, 0.4f);

        private CrimeService _crime;

        /// <summary>What the last frame showed.</summary>
        public bool ShowsOpen { get; private set; }

        public void Initialize(CrimeService crime)
        {
            _crime = crime ?? throw new System.ArgumentNullException(nameof(crime));
            var custody = crime.Definition?.Custody ?? throw new System.ArgumentException("The loop has no holding cell.", nameof(crime));
            var size = custody.DoorSize;
            var slab = UnityEngine.GameObject.CreatePrimitive(UnityEngine.PrimitiveType.Cube);
            slab.name = "Slab";
            slab.transform.SetParent(transform, false);
            slab.transform.localScale = new UnityEngine.Vector3(size.X, size.Y, size.Z);
            slab.transform.localPosition = new UnityEngine.Vector3(0, 0, -size.Z / 2f);
            var block = new UnityEngine.MaterialPropertyBlock();
            block.SetColor(BaseColor, Steel);
            slab.GetComponent<UnityEngine.Renderer>().SetPropertyBlock(block);
            Show();
        }

        /// <summary>The hinge of the door: the closed body's centre moved half its width north.</summary>
        public static UnityEngine.Vector3 Hinge(CustodyDefinition custody)
        {
            var c = custody.DoorCentre;
            return new UnityEngine.Vector3(c.X, c.Y, c.Z + custody.DoorSize.Z / 2f);
        }

        private void LateUpdate()
        {
            if (_crime != null)
            {
                Show();
            }
        }

        private void Show()
        {
            ShowsOpen = _crime.IsCellDoorOpen;
            transform.localRotation = UnityEngine.Quaternion.Euler(0, ShowsOpen ? 90f : 0f, 0);
        }
    }
}
