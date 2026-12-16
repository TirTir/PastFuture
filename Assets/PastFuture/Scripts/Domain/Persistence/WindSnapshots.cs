using System;
using System.Collections.Generic;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Persistence
{
    public sealed class WindStoreData
    {
        public long NextId { get; set; }
        public WindBurstData[] Bursts { get; set; }
    }
    public sealed class WindBurstData
    {
        public long Id { get; set; }
        public long Actor { get; set; }
        public PositionData ActorPosition { get; set; }
        public PositionData Origin { get; set; }
        public PositionData Direction { get; set; }
        public bool IsInitial { get; set; }
        public float Range { get; set; }
        public float Impulse { get; set; }
        public long Command { get; set; }
        public long Activation { get; set; }
        public long RequestedAt { get; set; }
        public int Status { get; set; }
        public long CompletedAt { get; set; }
        public WindTargetData[] Targets { get; set; }
    }
    public sealed class WindTargetData
    {
        public long Item { get; set; }
        public PositionData Position { get; set; }
    }
    public static class WindSnapshots
    {
        public static WindStoreData Capture(WindBurstStore store)
        {
            var bursts=new List<WindBurstData>();
            foreach(var b in store.Bursts)
            {
                var targets=new List<WindTargetData>();foreach(var t in b.Targets)targets.Add(new WindTargetData{Item=t.Item.Value,Position=Data(t.Position)});
                bursts.Add(new WindBurstData{Id=b.Id,Actor=b.Actor.Value,ActorPosition=Data(b.ActorPosition),Origin=Data(b.Origin),Direction=Data(b.Direction),
                    IsInitial=b.IsInitial,Range=b.Range,Impulse=b.Impulse,Command=b.Command.Value,Activation=b.Activation,RequestedAt=b.RequestedAt.Milliseconds,
                    Status=(int)b.Status,CompletedAt=b.CompletedAt.Milliseconds,Targets=targets.ToArray()});
            }
            return new WindStoreData{NextId=store.NextId,Bursts=bursts.ToArray()};
        }
        public static void Restore(WindBurstStore store,WindStoreData data)
        {
            WorldSnapshot.Require(data,"wind");
            try
            {
                var bursts=new List<WindBurst>();
                foreach(var d in WorldSnapshot.Require(data.Bursts,"wind bursts"))
                {
                    WorldSnapshot.Require(d,"wind burst");var targets=new List<WindTarget>();
                    foreach(var t in WorldSnapshot.Require(d.Targets,"wind targets"))
                    {WorldSnapshot.Require(t,"wind target");targets.Add(new WindTarget(new EntityId(t.Item),Position(t.Position)));}
                    var b=new WindBurst(d.Id,new EntityId(d.Actor),Position(d.ActorPosition),Position(d.Origin),Position(d.Direction),d.IsInitial,
                        d.Command==0?CommandId.None:new CommandId(d.Command),d.Activation,new GameTime(d.RequestedAt),(WindBurstStatus)d.Status,new GameTime(d.CompletedAt),targets);
                    if(d.Range!=b.Range||d.Impulse!=b.Impulse)throw new SnapshotException("Saved wind parameters differ from this content.");
                    bursts.Add(b);
                }
                store.Set(data.NextId,bursts.AsReadOnly());
            }
            catch(Exception e) when(e is ArgumentException||e is OverflowException) {throw new SnapshotException("Invalid wind snapshot.",e);}
        }
        public static void Validate(RuntimeWorldState world,List<string> errors)
        {
            var s=world.Wind;var uses=world.Activations.GetUseCount(world.Abilities.Selector,AerokinesisAbility.Id);
            var hasInitial=world.Abilities.Selected==AerokinesisAbility.Id&&world.Abilities.InitialEffectOutcome==InitialAbilityEffectOutcome.Applied;
            if(s.NextId<1||s.NextId==long.MaxValue||s.Bursts.Count>WindBurstStore.HistoryLimit
                ||s.Bursts.Count!=Math.Min(s.NextId-1,WindBurstStore.HistoryLimit)||s.NextId!=uses+(hasInitial?2:1))errors.Add("Invalid wind allocator/history/use count.");
            var expected=s.NextId-s.Bursts.Count;
            foreach(var b in s.Bursts)
            {
                if(b.Id!=expected++||b.Actor!=world.Abilities.Selector||world.Abilities.Selected!=AerokinesisAbility.Id
                    ||b.RequestedAt>world.LastCommitTime||b.CompletedAt>world.LastCommitTime
                    ||(!b.IsInitial&&b.Activation!=b.Id-(hasInitial?1:0))
                    ||(b.Status==WindBurstStatus.Requested&&b!=s.Latest))errors.Add("Invalid wind provenance/order/time.");
                if(!b.IsInitial&&world.Activations.TryGetEnded(b.Activation,out var a)
                    &&(a.Ability!=AerokinesisAbility.Id||a.Actor!=b.Actor||a.StartCommand!=b.Command||a.StartTime!=b.RequestedAt))errors.Add("Wind activation differs from its request.");
                if(b.Status!=WindBurstStatus.Requested)
                {
                    if(!world.Causality.TryGetByOccurrence("Aerokinesis.Resolve."+b.Id,out var trace)
                        ||trace.Subject!=b.Actor||trace.Rule!="Aerokinesis.Resolve"||trace.Kind!=b.Status.ToString()
                        ||trace.SourceKey!="Wind."+b.Id||trace.Time!=b.CompletedAt)errors.Add("Wind has no matching physics resolution trace.");
                }
                foreach(var t in b.Targets)
                    if(!world.Items.TryGetPlacement(t.Item,out _)||!world.Items.TryGetMass(t.Item,out _)
                        ||(b.IsInitial&&t.Item==world.Abilities.SelectedItem))errors.Add("Invalid wind item reference.");
            }
        }
        private static PositionData Data(WorldPosition p)=>new PositionData{X=p.X,Y=p.Y,Z=p.Z};
        private static WorldPosition Position(PositionData p)
        {WorldSnapshot.Require(p,"wind position");return new WorldPosition(p.X,p.Y,p.Z);}
    }
}
