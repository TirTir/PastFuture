using System;
using System.Collections.Generic;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Abilities
{
    /// <summary>Provisional one-shot air impulse, not a fluid simulation (ADR-612).</summary>
    public static class AerokinesisAbility
    {
        public static readonly AbilityId Id = new AbilityId("AB_008");
        public const float Range = 6f, InitialRange = 3.5f, Impulse = 12f, InitialImpulse = 0.02f;
        public const float MinDirectionDot = 0.8660254f, MaxVelocityChange = 6f;
        public static bool IsDirection(WorldPosition v) => Math.Abs(v.X*v.X + v.Y*v.Y + v.Z*v.Z - 1f) < 0.001f;
        public static bool Contains(WindBurst burst, WorldPosition point)
        {
            var distance = burst.Origin.DistanceTo(point);
            if (distance > burst.Range || distance < 0.001f) return false;
            if (burst.IsInitial) return true;
            var dot = ((point.X-burst.Origin.X)*burst.Direction.X + (point.Y-burst.Origin.Y)*burst.Direction.Y
                + (point.Z-burst.Origin.Z)*burst.Direction.Z)/distance;
            return dot >= MinDirectionDot;
        }
        public static WorldPosition VelocityChange(WindBurst burst, WorldPosition point, float massKilograms)
        {
            if (float.IsNaN(massKilograms) || float.IsInfinity(massKilograms) || massKilograms <= 0 || !Contains(burst,point))
                throw new ArgumentException("A finite mass and a point in the wind are required.");
            var distance = burst.Origin.DistanceTo(point);
            var speed = Math.Min(MaxVelocityChange, burst.Impulse * Math.Max(0.2f,1f-distance/burst.Range) / massKilograms);
            var direction = burst.IsInitial ? new WorldPosition((point.X-burst.Origin.X)/distance,
                (point.Y-burst.Origin.Y)/distance,(point.Z-burst.Origin.Z)/distance) : burst.Direction;
            return new WorldPosition(direction.X*speed,direction.Y*speed,direction.Z*speed);
        }
    }
    public enum WindBurstStatus { Requested = 1, Applied = 2, NoTargets = 3, Interrupted = 4, TargetLimit = 5 }
    public sealed class WindTarget
    {
        public WindTarget(EntityId item, WorldPosition position) { if(!item.IsValid)throw new ArgumentException("A wind target is required."); Item=item; Position=position; }
        public EntityId Item { get; }
        public WorldPosition Position { get; }
    }
    public sealed class WindBurst
    {
        public WindBurst(long id, EntityId actor, WorldPosition actorPosition, WorldPosition origin, WorldPosition direction,
            bool initial, CommandId command, long activation, GameTime requestedAt, WindBurstStatus status,
            GameTime completedAt, IEnumerable<WindTarget> targets)
        {
            var copy = new List<WindTarget>(targets ?? throw new ArgumentNullException(nameof(targets)));
            if(id<1||!actor.IsValid||!AerokinesisAbility.IsDirection(direction)||!Enum.IsDefined(typeof(WindBurstStatus),status)
                ||(initial ? id!=1||command.IsValid||activation!=0 : !command.IsValid||activation<1)
                ||completedAt<requestedAt||copy.Count>WindBurstStore.MaxTargets
                ||(status==WindBurstStatus.Requested && completedAt!=requestedAt)
                ||(status==WindBurstStatus.Applied ? copy.Count==0 : copy.Count!=0)) throw new ArgumentException("Invalid wind burst.");
            Id=id; Actor=actor; ActorPosition=actorPosition; Origin=origin; Direction=direction; IsInitial=initial; Command=command;
            Activation=activation; RequestedAt=requestedAt; Status=status; CompletedAt=completedAt;
            var ids=new HashSet<EntityId>();
            foreach(var t in copy) if(t==null||!ids.Add(t.Item)||!AerokinesisAbility.Contains(this,t.Position))throw new ArgumentException("Invalid wind target.");
            Targets=copy.AsReadOnly();
        }
        public long Id { get; }
        public EntityId Actor { get; }
        public WorldPosition ActorPosition { get; }
        public WorldPosition Origin { get; }
        public WorldPosition Direction { get; }
        public bool IsInitial { get; }
        public CommandId Command { get; }
        public long Activation { get; }
        public GameTime RequestedAt { get; }
        public WindBurstStatus Status { get; }
        public GameTime CompletedAt { get; }
        public IReadOnlyList<WindTarget> Targets { get; }
        public float Range => IsInitial ? AerokinesisAbility.InitialRange : AerokinesisAbility.Range;
        public float Impulse => IsInitial ? AerokinesisAbility.InitialImpulse : AerokinesisAbility.Impulse;
        public WindBurst Completed(WindBurstStatus status,GameTime time,IEnumerable<WindTarget> targets) =>
            new WindBurst(Id,Actor,ActorPosition,Origin,Direction,IsInitial,Command,Activation,RequestedAt,status,time,targets);
    }
    public sealed class WindBurstStore
    {
        public const int HistoryLimit=32, MaxTargets=64;
        internal WindBurstStore() { }
        public long NextId { get; private set; }=1;
        public IReadOnlyList<WindBurst> Bursts { get; private set; }=Array.Empty<WindBurst>();
        public WindBurst Latest => Bursts.Count==0 ? null : Bursts[Bursts.Count-1];
        public WindBurst Pending => Latest?.Status==WindBurstStatus.Requested ? Latest : null;
        internal void Set(long nextId,IReadOnlyList<WindBurst> bursts) { NextId=nextId; Bursts=bursts; }
        internal void Add(WindBurst burst)
        {
            var copy=new List<WindBurst>(Bursts) { burst };
            if(copy.Count>HistoryLimit)copy.RemoveAt(0);
            Set(checked(burst.Id+1),copy.AsReadOnly());
        }
        internal void Complete(WindBurst burst)
        { var copy=new List<WindBurst>(Bursts); copy[copy.Count-1]=burst; Set(NextId,copy.AsReadOnly()); }
    }
}
