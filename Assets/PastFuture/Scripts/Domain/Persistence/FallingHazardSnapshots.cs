using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Health;
using PastFuture.Domain.Items;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Physics;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Persistence
{
    public sealed class HazardBodyData
    {
        public PositionData Position { get; set; }
        public float[] Rotation { get; set; }
        public PositionData Velocity { get; set; }
        public PositionData AngularVelocity { get; set; }
    }
    public sealed class FallingHazardData
    {
        public long Item { get; set; }
        public long ReleaseAt { get; set; }
        public HazardBodyData InitialBody { get; set; }
        public long Mass { get; set; }
        public float MinimumImpactSpeed { get; set; }
        public int Status { get; set; }
        public HazardBodyData Body { get; set; }
        public long Sequence { get; set; }
        public long ObservedAt { get; set; }
        public long ReleaseEvent { get; set; }
    }
    public sealed class InjuryData
    {
        public long Actor { get; set; }
        public long Hazard { get; set; }
        public long Observation { get; set; }
        public long ReleaseEvent { get; set; }
        public long ObservedAt { get; set; }
        public long Time { get; set; }
        public float ImpactSpeed { get; set; }
        public PositionData Position { get; set; }
    }

    internal static class FallingHazardSnapshots
    {
        private static PositionData Position(WorldPosition p)=>new PositionData{X=p.X,Y=p.Y,Z=p.Z};
        private static WorldPosition Position(PositionData p)
        { WorldSnapshot.Require(p,"body vector"); return new WorldPosition(p.X,p.Y,p.Z); }
        private static HazardBodyData Body(HazardBodyState b)=>new HazardBodyData{Position=Position(b.Position),
            Rotation=new[]{b.Rotation.X,b.Rotation.Y,b.Rotation.Z,b.Rotation.W},Velocity=Position(b.Velocity),AngularVelocity=Position(b.AngularVelocity)};
        private static HazardBodyState Body(HazardBodyData b)
        {
            WorldSnapshot.Require(b,"hazard body");
            if(WorldSnapshot.Require(b.Rotation,"body rotation").Length!=4)throw new SnapshotException("Invalid quaternion.");
            return new HazardBodyState(Position(b.Position),new BodyRotation(b.Rotation[0],b.Rotation[1],b.Rotation[2],b.Rotation[3]),Position(b.Velocity),Position(b.AngularVelocity));
        }
        internal static FallingHazardData[] Capture(FallingHazardStore store)
        {
            var data=new List<FallingHazardData>();
            foreach(var s in store.GetAll())data.Add(new FallingHazardData{Item=s.Item.Value,ReleaseAt=s.Definition.ReleaseAt.Milliseconds,
                InitialBody=Body(s.Definition.InitialBody),Mass=s.Definition.Mass.Grams,MinimumImpactSpeed=s.Definition.MinimumImpactSpeed,
                Status=(int)s.Status,Body=Body(s.Body),Sequence=s.Sequence,ObservedAt=s.ObservedAt.Milliseconds,ReleaseEvent=s.ReleaseEvent});
            return data.ToArray();
        }
        internal static InjuryData[] CaptureInjuries(HealthStore health)
        {
            var data=new List<InjuryData>();
            foreach(var i in health.GetInjuries())data.Add(new InjuryData{Actor=i.Actor.Value,Hazard=i.Hazard.Value,Observation=i.Observation,
                ReleaseEvent=i.ReleaseEvent,ObservedAt=i.ObservedAt.Milliseconds,Time=i.Time.Milliseconds,ImpactSpeed=i.ImpactSpeed,Position=Position(i.Position)});
            return data.ToArray();
        }
        internal static void Restore(RuntimeWorldState world,FallingHazardData[] hazards,InjuryData[] injuries)
        {
            foreach(var d in WorldSnapshot.Require(hazards,"falling hazards"))
            {
                WorldSnapshot.Require(d,"falling hazard");var item=new EntityId(d.Item);
                if(world.FallingHazards.TryGet(item,out _))throw new SnapshotException("Duplicate falling hazard.");
                var definition=new FallingHazardDefinition(item,new GameTime(d.ReleaseAt),Body(d.InitialBody),new ItemMass(d.Mass),d.MinimumImpactSpeed);
                world.FallingHazards.Set(new FallingHazardState(definition,WorldSnapshot.Enum<FallingHazardStatus>(d.Status),Body(d.Body),d.Sequence,new GameTime(d.ObservedAt),d.ReleaseEvent));
            }
            foreach(var d in WorldSnapshot.Require(injuries,"injuries"))
            {
                WorldSnapshot.Require(d,"injury");var actor=new EntityId(d.Actor);var hazard=new EntityId(d.Hazard);
                if(world.Health.TryGetInjury(actor,hazard,out _))throw new SnapshotException("Duplicate injury.");
                world.Health.AddInjury(new InjuryRecord(actor,hazard,d.Observation,d.ReleaseEvent,new GameTime(d.ObservedAt),new GameTime(d.Time),d.ImpactSpeed,Position(d.Position)));
            }
        }
        internal static void Validate(RuntimeWorldState world,List<string> errors)
        {
            foreach(var s in world.FallingHazards.GetAll())
            {
                if(!world.Items.TryGetMass(s.Item,out var mass)||!mass.Equals(s.Definition.Mass)||s.Sequence<0||s.ObservedAt>world.LastCommitTime
                    ||!world.Schedule.TryGetByOccurrence(FallingHazardDefinition.EventType,s.Definition.Occurrence,out var e)
                    ||e.OriginalTime!=s.Definition.ReleaseAt||!(e.Payload is FallingHazardReleasePayload p)||p.Item!=s.Item)
                {errors.Add("Invalid hazard source/state.");continue;}
                if(s.Status==FallingHazardStatus.Settled&&(s.Body.Velocity.DistanceTo(new WorldPosition(0,0,0))>0.05f
                    ||s.Body.AngularVelocity.DistanceTo(new WorldPosition(0,0,0))>0.1f))errors.Add("Moving hazard marked settled.");
                var armed=s.Status==FallingHazardStatus.Armed;
                if(armed?s.ReleaseEvent!=0:s.ReleaseEvent!=e.Id.Value||e.Outcome!=ScheduledEventOutcome.Executed)
                    errors.Add("Invalid hazard release.");
                if((s.Status==FallingHazardStatus.Falling||s.Status==FallingHazardStatus.Settled)
                    &&(s.Sequence==0||s.ObservedAt<s.Definition.ReleaseAt))errors.Add("Invalid flight observation.");
            }
            foreach(var i in world.Health.GetInjuries())
            {
                if(!world.Npcs.TryGet(i.Actor,out var npc)||!world.FallingHazards.TryGet(i.Hazard,out var hazard)
                    ||i.Observation<=0||i.Observation>hazard.Sequence||i.ReleaseEvent<=0||i.ReleaseEvent!=hazard.ReleaseEvent
                    ||i.ObservedAt<hazard.Definition.ReleaseAt||i.ObservedAt>i.Time||i.Time>world.LastCommitTime
                    ||float.IsNaN(i.ImpactSpeed)||float.IsInfinity(i.ImpactSpeed)||i.ImpactSpeed<hazard.Definition.MinimumImpactSpeed
                    ||(world.Health.TryGetDeath(i.Actor,out var death)&&death.Time<i.Time)
                    ||(npc.Status!=NpcRoutineStatus.Interrupted&&npc.Status!=NpcRoutineStatus.Completed
                        &&!(world.Care.TryGet(i.Actor,i.Hazard,out var care)&&care.Status!=Medical.CareStatus.NeedsRequest)))
                    errors.Add("Invalid contact injury.");
            }
        }
        internal static bool HasInjuryInterruption(RuntimeWorldState world,NpcState npc)
        {
            foreach(var i in world.Health.GetInjuries())if(i.Actor==npc.Actor&&i.Time==npc.StartedAt&&i.Position.Equals(npc.Origin))return true;
            return false;
        }
    }
}
