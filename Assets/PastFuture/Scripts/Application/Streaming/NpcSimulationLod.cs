using System;
using PastFuture.Application.Loops;
using PastFuture.Domain.Entities;

namespace PastFuture.Application.Streaming
{
    /// <summary>
    /// Simulation LOD of an NPC (ADR-630, Handover 16-6 복원 요약 "SLOD0 상세 물리 … 2 원거리 논리"). Only two levels exist
    /// so far: <see cref="Detailed"/> (SLOD0) while the NPC stands in an active region, where a body follows it, and
    /// <see cref="Logical"/> (SLOD2) everywhere else. SLOD1 and SLOD3 are not made.
    /// </summary>
    public enum NpcSimulationLevel { Detailed = 0, Logical = 2 }

    /// <summary>
    /// Computes an NPC's level from where its one logical position is now and which regions are active. Nothing is stored
    /// and the world never reads it: the level only says whether presentation gives the NPC a body. The routine, its walk,
    /// its arrival and everything it causes are the same at either level (16-6 "씬 해제 및 LOD가 사망/삭제/순간이동을 의미하지
    /// 않음"; P0 "LOD 인계와 물리·관측 동일성").
    /// </summary>
    public static class NpcSimulationLod
    {
        public static NpcSimulationLevel For(LoopRuntime loop, RegionStreamingPolicy policy, EntityId npc)
        {
            if (loop == null) throw new ArgumentNullException(nameof(loop));
            if (policy == null) throw new ArgumentNullException(nameof(policy));
            if (!loop.World.Npcs.TryGet(npc, out var state)) throw new ArgumentException($"{npc} is not an NPC.", nameof(npc));
            var region = SliceRegions.At(state.PositionAt(loop.Simulation.Now));
            return policy.Get(region).Status == RegionStatus.Active ? NpcSimulationLevel.Detailed : NpcSimulationLevel.Logical;
        }
    }
}
