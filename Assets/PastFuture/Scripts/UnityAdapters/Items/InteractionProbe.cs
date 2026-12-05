namespace PastFuture.UnityAdapters.Items
{
    /// <summary>
    /// Finds the item the player is looking at (Handover 16-17 Player Rig "InteractionProbe").
    /// Reports what it observed (the view and the distance); whether that is in reach is decided by the
    /// Application handler. Triggers are ignored. A ray that starts inside a collider (the player's own
    /// CharacterController) does not hit it.
    /// </summary>
    public static class InteractionProbe
    {
        /// <summary>How far the probe looks. Larger than the reach rule so that out-of-reach is reported, not hidden.</summary>
        public const float ProbeDistance = 5f;

        public static bool TryFindItem(UnityEngine.Vector3 origin, UnityEngine.Vector3 direction, out ItemView item, out float distance) =>
            TryFindItem(origin, direction, ProbeDistance, out item, out distance);

        /// <summary>Same, looking as far as <paramref name="maxDistance"/> (telekinesis looks farther, ADR-583).</summary>
        public static bool TryFindItem(UnityEngine.Vector3 origin, UnityEngine.Vector3 direction, float maxDistance, out ItemView item, out float distance)
        {
            item = null;
            distance = 0f;
            if (!UnityEngine.Physics.Raycast(origin, direction, out var hit, maxDistance,
                    UnityEngine.Physics.DefaultRaycastLayers, UnityEngine.QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            item = hit.collider.GetComponentInParent<ItemView>();
            distance = hit.distance;
            return item != null;
        }
    }
}
