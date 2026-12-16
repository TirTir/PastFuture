using System.Collections.Generic;
using PastFuture.Domain.Abilities;

namespace PastFuture.UnityAdapters.Items
{
    /// <summary>
    /// Measures what stands between the eye and an object, for drawing only (AB_002, ADR-614). Range and thickness are the
    /// Domain's; the colliders are the loaded scenes'.
    /// </summary>
    public static class XRayProbe
    {
        /// <summary>
        /// True when <paramref name="target"/> is hidden from <paramref name="eye"/> by obstacles the sight passes through.
        /// False when it is in plain view, too far or behind too much. <paramref name="self"/> (the viewer) never hides.
        /// </summary>
        public static bool IsSeenThrough(UnityEngine.Vector3 eye, UnityEngine.Vector3 point, UnityEngine.Transform target, UnityEngine.Transform self)
        {
            var line = point - eye;
            var length = line.magnitude;
            if (length > XRayAbility.Range || length < 0.01f)
            {
                return false;
            }

            var direction = line / length;
            var spans = new Dictionary<UnityEngine.Collider, (double Enter, double Exit)>();
            foreach (var hit in Cast(eye, direction, length))
            {
                if (Counts(hit.collider, target, self))
                {
                    spans[hit.collider] = (hit.distance, length);
                }
            }

            // From the other side: where each obstacle ends. One that contains the eye has no entry from this side.
            foreach (var hit in Cast(point, -direction, length))
            {
                if (Counts(hit.collider, target, self))
                {
                    var enter = spans.TryGetValue(hit.collider, out var span) ? span.Enter : 0;
                    spans[hit.collider] = (enter, length - hit.distance);
                }
            }

            return spans.Count > 0 && XRayAbility.Thickness(new List<(double, double)>(spans.Values)) <= XRayAbility.MaxThickness;
        }

        private static UnityEngine.RaycastHit[] Cast(UnityEngine.Vector3 origin, UnityEngine.Vector3 direction, float length) =>
            UnityEngine.Physics.RaycastAll(origin, direction, length, UnityEngine.Physics.DefaultRaycastLayers, UnityEngine.QueryTriggerInteraction.Ignore);

        private static bool Counts(UnityEngine.Collider collider, UnityEngine.Transform target, UnityEngine.Transform self) =>
            !collider.transform.IsChildOf(target) && !collider.transform.IsChildOf(self);
    }
}
