using PastFuture.Application.Loops;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Spatial;

namespace PastFuture.Application.Spatial
{
    /// <summary>
    /// Read-only questions "where is it" over the current world and the loop's city (ADR-627). Results are derived from
    /// committed world positions and the immutable definition; nothing is written or cached, so a save, a load or a new loop
    /// answers from the same data. Does not reveal anything to the player by itself: UI must still go through knowledge.
    /// </summary>
    public static class LocationQueries
    {
        /// <summary>The protagonist's committed position; false without a city, a pose, or outside every site.</summary>
        public static bool TryLocatePlayer(LoopRuntime loop, out LocationRef location)
        {
            location = default;
            var city = loop?.Definition.City;
            var pose = loop?.World.PlayerPose.Current;
            return city != null && pose != null && city.TryLocate(pose.Pose.Position, out location);
        }

        /// <summary>An NPC's logical position at the simulation's current time; false without a city, the NPC, or outside.</summary>
        public static bool TryLocateNpc(LoopRuntime loop, EntityId actor, out LocationRef location)
        {
            location = default;
            var city = loop?.Definition.City;
            return city != null && loop.World.Npcs.TryGet(actor, out var npc) && city.TryLocate(npc.PositionAt(loop.Simulation.Now), out location);
        }
    }
}
