using PastFuture.Application.Facilities;
using PastFuture.Domain.Facilities;
using PastFuture.UnityAdapters.Entities;

namespace PastFuture.UnityAdapters.Facilities
{
    /// <summary>
    /// Greybox door of one facility (ADR-629). The object stands at the hinge, the north edge of a door in a wall that runs
    /// along z; its slab swings 90 degrees into the facility (+x) while the loop says the door is open. It shows the loop's
    /// state and never changes it. The lock is not drawn: it is found by trying the door.
    /// </summary>
    [UnityEngine.DisallowMultipleComponent]
    public sealed class FacilityDoorView : UnityEngine.MonoBehaviour
    {
        private static readonly int BaseColor = UnityEngine.Shader.PropertyToID("_BaseColor");
        private static readonly UnityEngine.Color Wood = new UnityEngine.Color(0.45f, 0.32f, 0.2f);

        private FacilityService _facilities;
        private FacilityDefinition _definition;

        /// <summary>What the last frame showed.</summary>
        public bool ShowsOpen { get; private set; }

        public void Initialize(FacilityService facilities, FacilityDefinition definition)
        {
            _facilities = facilities ?? throw new System.ArgumentNullException(nameof(facilities));
            _definition = definition ?? throw new System.ArgumentNullException(nameof(definition));
            var size = definition.Entrance.Size;
            var slab = UnityEngine.GameObject.CreatePrimitive(UnityEngine.PrimitiveType.Cube);
            slab.name = "Slab";
            slab.transform.SetParent(transform, false);
            slab.transform.localScale = new UnityEngine.Vector3(size.X, size.Y, size.Z);
            slab.transform.localPosition = new UnityEngine.Vector3(0, 0, -size.Z / 2f);
            var block = new UnityEngine.MaterialPropertyBlock();
            block.SetColor(BaseColor, Wood);
            slab.GetComponent<UnityEngine.Renderer>().SetPropertyBlock(block);
            Show();
        }

        /// <summary>The hinge of the door: the closed body's centre moved half its width north.</summary>
        public static UnityEngine.Vector3 Hinge(FacilityDefinition definition)
        {
            var c = definition.Entrance.Centre;
            return new UnityEngine.Vector3(c.X, c.Y, c.Z + definition.Entrance.Size.Z / 2f);
        }

        private void LateUpdate()
        {
            if (_facilities != null)
            {
                Show();
            }
        }

        private void Show()
        {
            ShowsOpen = _facilities.IsDoorOpen(_definition.Id);
            transform.localRotation = UnityEngine.Quaternion.Euler(0, ShowsOpen ? -90f : 0f, 0);
        }
    }
}
