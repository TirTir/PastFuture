using PastFuture.Application.Abilities;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Physics;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Application.Content
{
    /// <summary>M3 physical accident fixture, explicitly selected by tests. No formal NPC/EVT ids or default scene change.</summary>
    public static class FallingPotTestContent
    {
        public static readonly EntityId Player=new EntityId(900001);
        public static readonly EntityId Npc=new EntityId(900301);
        public static readonly EntityId OtherNpc=new EntityId(900302);
        public static readonly EntityId Pot=new EntityId(900401);
        // Provisional: 4 kg, impact speed >= 3 m/s. One nonfatal disabling injury, no HP/death formula.
        public static SessionDefinition CreateSession()=>new SessionDefinition(new ContentVersion("PastFuture.Test.FallingPot",1),
            new LoopDefinition("Loop.Test.FallingPot",Player,AbilitySelectionPolicy.PreselectedTestOnly,
                new[]{new AbilityDefinition(TelekinesisAbility.Id,new EntityId(900109),"Test Pencil Holder","Telekinesis")},null,new[]{Npc,OtherNpc},new[]{
                    new NpcRoutineDefinition("Test.Pot.Walk",Npc,new WorldPosition(0,0,0),new[]{
                        new NpcRoutineStep("Test.Walk",new GameTime(1000),new WorldPosition(0.1f,0,0),new GameDuration(30000),new GameDuration(1000))}),
                    new NpcRoutineDefinition("Test.Pot.Other",OtherNpc,new WorldPosition(4,0,0),new[]{
                        new NpcRoutineStep("Test.Wait",new GameTime(1000),new WorldPosition(4,0,0),new GameDuration(30000),new GameDuration(1000))})},
                new[]{new FallingHazardDefinition(Pot,new GameTime(5000),new HazardBodyState(new WorldPosition(0,5,0),BodyRotation.Identity,
                    new WorldPosition(0,0,0),new WorldPosition(0,0,0)),new ItemMass(4000),3f)}));
    }
}
