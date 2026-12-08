using System;
using System.Collections.Generic;
using PastFuture.Domain.Causality;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Health;
using PastFuture.Domain.Medical;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Persistence
{
    public sealed class CareData
    {
        public CareCaseData[] Cases { get; set; }
        public NpcScheduleOverrideData[] Overrides { get; set; }
        public InjuryRecoveryData[] Recoveries { get; set; }
    }
    public sealed class CareCaseData
    {
        public long Actor { get; set; }
        public PositionData Hospital { get; set; }
        public long Wait { get; set; }
        public long Transport { get; set; }
        public long Treatment { get; set; }
        public long ReturnTravel { get; set; }
        public long Hazard { get; set; }
        public int Status { get; set; }
        public PositionData Origin { get; set; }
        public int ResumeStep { get; set; }
        public long CreatedAt { get; set; }
        public long ChangedAt { get; set; }
        public long DueAt { get; set; }
    }
    public sealed class NpcScheduleOverrideData
    {
        public long Actor { get; set; }
        public long Hazard { get; set; }
        public int Step { get; set; }
        public PositionData Origin { get; set; }
        public long ResumedAt { get; set; }
        public long Travel { get; set; }
    }
    public sealed class InjuryRecoveryData
    {
        public long Actor { get; set; }
        public long Hazard { get; set; }
        public long Time { get; set; }
    }

    internal static class CareSnapshots
    {
        private static readonly string[] Stages = { "injury", "requested", "transport", "treating", "completed", "aborted", "resumed" };
        private static readonly string[] Kinds = { "CareInjury", "CareRequested", "CareTransport", "CareTreating", "CareCompleted", "CareAborted", "CareResumed" };
        private static PositionData Position(WorldPosition p) => new PositionData { X=p.X, Y=p.Y, Z=p.Z };
        private static WorldPosition Position(PositionData p)
        { WorldSnapshot.Require(p,"care position"); return new WorldPosition(p.X,p.Y,p.Z); }

        internal static CareData Capture(RuntimeWorldState world)
        {
            var cases=new List<CareCaseData>();
            var overrides=new List<NpcScheduleOverrideData>();
            var recoveries=new List<InjuryRecoveryData>();
            foreach(var c in world.Care.GetCases())
                cases.Add(new CareCaseData { Actor=c.Actor.Value,Hospital=Position(c.Profile.Hospital),Wait=c.Profile.Wait.Milliseconds,
                    Transport=c.Profile.Transport.Milliseconds,Treatment=c.Profile.Treatment.Milliseconds,ReturnTravel=c.Profile.ReturnTravel.Milliseconds,
                    Hazard=c.Hazard.Value,Status=(int)c.Status,Origin=Position(c.Origin),ResumeStep=c.ResumeStep,
                    CreatedAt=c.CreatedAt.Milliseconds,ChangedAt=c.ChangedAt.Milliseconds,DueAt=c.DueAt.Milliseconds });
            foreach(var o in world.Care.GetOverrides())
                overrides.Add(new NpcScheduleOverrideData { Actor=o.Actor.Value,Hazard=o.Hazard.Value,Step=o.Step,Origin=Position(o.Origin),
                    ResumedAt=o.ResumedAt.Milliseconds,Travel=o.Travel.Milliseconds });
            foreach(var recovery in world.Health.GetRecoveries())
                recoveries.Add(new InjuryRecoveryData { Actor=recovery.Actor.Value,Hazard=recovery.Hazard.Value,Time=recovery.Time.Milliseconds });
            return new CareData { Cases=cases.ToArray(),Overrides=overrides.ToArray(),Recoveries=recoveries.ToArray() };
        }

        internal static void Restore(RuntimeWorldState world,CareData data)
        {
            WorldSnapshot.Require(data,"medical care");
            foreach(var value in WorldSnapshot.Require(data.Cases,"care cases"))
            {
                var c=WorldSnapshot.Require(value,"care case");var actor=new EntityId(c.Actor);var hazard=new EntityId(c.Hazard);
                if(world.Care.TryGet(actor,hazard,out _))throw new SnapshotException("Duplicate care case.");
                var profile=new CareProfile(actor,Position(c.Hospital),new GameDuration(c.Wait),new GameDuration(c.Transport),
                    new GameDuration(c.Treatment),new GameDuration(c.ReturnTravel));
                world.Care.Set(new CareCase(profile,hazard,WorldSnapshot.Enum<CareStatus>(c.Status),Position(c.Origin),c.ResumeStep,
                    new GameTime(c.CreatedAt),new GameTime(c.ChangedAt),new GameTime(c.DueAt)));
            }
            foreach(var value in WorldSnapshot.Require(data.Overrides,"NPC schedule overrides"))
            {
                var o=WorldSnapshot.Require(value,"NPC schedule override");var actor=new EntityId(o.Actor);
                if(world.Care.TryGetOverride(actor,out _))throw new SnapshotException("Duplicate schedule override.");
                world.Care.Set(new NpcScheduleOverride(actor,new EntityId(o.Hazard),o.Step,Position(o.Origin),new GameTime(o.ResumedAt),new GameDuration(o.Travel)));
            }
            foreach(var value in WorldSnapshot.Require(data.Recoveries,"injury recoveries"))
            {
                var recovery=WorldSnapshot.Require(value,"injury recovery");var actor=new EntityId(recovery.Actor);var hazard=new EntityId(recovery.Hazard);
                if(world.Health.TryGetRecovery(actor,hazard,out _))throw new SnapshotException("Duplicate injury recovery.");
                world.Health.AddRecovery(new InjuryRecovery(actor,hazard,new GameTime(recovery.Time)));
            }
        }

        /// <summary>A completed care that ended while another unrecovered injury still disables the actor.</summary>
        internal static bool HasCareInterruption(RuntimeWorldState world,NpcState npc)
        {
            if(npc.Status!=NpcRoutineStatus.Interrupted||!world.Health.IsIncapacitated(npc.Actor))return false;
            foreach(var care in world.Care.GetCases())
                if(care.Actor==npc.Actor&&care.Status==CareStatus.Completed&&care.ChangedAt==npc.StartedAt&&npc.Origin.Equals(care.Profile.Hospital))return true;
            return false;
        }

        private static bool IsDue(GameTime changed,GameDuration duration,GameTime due) =>
            due>=changed && due.Milliseconds-changed.Milliseconds==duration.Milliseconds;
        private static bool AtLeastAfter(CausalTraceNode later,CausalTraceNode earlier,GameDuration duration) =>
            later!=null && earlier!=null && later.Time>=earlier.Time && later.Time.Milliseconds-earlier.Time.Milliseconds>=duration.Milliseconds;
        private static CausalTraceNode Node(RuntimeWorldState world,CareCase care,string stage) =>
            world.Causality.TryGetByOccurrence(care.TraceOccurrence(stage),out var node)?node:null;
        private static bool ParentIs(CausalTraceNode node,CausalTraceNode parent) =>
            node!=null && parent!=null && node.ParentIds.Count==1 && node.ParentIds[0]==parent.Id;

        internal static void Validate(RuntimeWorldState world,List<string> errors)
        {
            var activeActors=new HashSet<EntityId>();
            foreach(var care in world.Care.GetCases())
            {
                if(!world.Npcs.TryGet(care.Actor,out var npc)||!world.Health.TryGetInjury(care.Actor,care.Hazard,out var injury)
                    ||care.CreatedAt<injury.Time||care.CreatedAt>care.ChangedAt||care.ChangedAt>world.LastCommitTime
                    ||care.DueAt<care.ChangedAt||care.ResumeStep<0||care.ResumeStep>npc.StepCount||!care.Origin.Equals(injury.Position))
                {errors.Add("Care case has an invalid injury, NPC, origin or timeline.");continue;}
                var hasRecovery=world.Health.TryGetRecovery(care.Actor,care.Hazard,out var recovery);
                var isDead=world.Health.TryGetDeath(care.Actor,out var death);
                var nodes=new CausalTraceNode[Stages.Length];
                for(var i=0;i<Stages.Length;i++)nodes[i]=Node(world,care,Stages[i]);
                var source=nodes[0];var requested=nodes[1];var transport=nodes[2];var treating=nodes[3];var completed=nodes[4];var aborted=nodes[5];var resumed=nodes[6];
                if(source==null||source.Time!=care.CreatedAt||source.ParentIds.Count!=0)errors.Add("Care case has no matching injury trace.");
                if(requested!=null&&(!ParentIs(requested,source)||requested.Time<care.CreatedAt))errors.Add("Care request trace has another cause.");
                if(transport!=null&&(!ParentIs(transport,requested)||!AtLeastAfter(transport,requested,care.Profile.Wait)))errors.Add("Care transport has no completed wait.");
                if(treating!=null&&(!ParentIs(treating,transport)||!AtLeastAfter(treating,transport,care.Profile.Transport)))errors.Add("Care treatment has no completed transport.");
                if(completed!=null&&(!ParentIs(completed,treating)||!AtLeastAfter(completed,treating,care.Profile.Treatment)
                    ||!hasRecovery||recovery.Time!=completed.Time))errors.Add("Care completion has no completed treatment or recovery.");
                if(resumed!=null&&(!ParentIs(resumed,completed)||resumed.Time!=completed.Time||resumed.TransactionId!=completed.TransactionId))
                    errors.Add("Care resumption has no matching recovery transaction.");
                if(aborted!=null&&(!ParentIs(aborted,treating??transport??requested??source)||!isDead||aborted.Time<death.Time
                    ||completed!=null||resumed!=null))errors.Add("Care abort has no matching death and interrupted stage.");

                if(care.Status!=CareStatus.Completed&&hasRecovery)errors.Add("Unfinished care has a recovery.");
                if(care.Status!=CareStatus.Aborted&&aborted!=null)errors.Add("Live care has an abort trace.");
                if(care.Status!=CareStatus.Completed&&(completed!=null||resumed!=null))errors.Add("Unfinished care has completion traces.");
                switch(care.Status)
                {
                    case CareStatus.NeedsRequest:
                        if(care.ChangedAt!=care.CreatedAt||care.DueAt!=care.CreatedAt||requested!=null||transport!=null||treating!=null)
                            errors.Add("Care request availability has progressed without a request.");
                        break;
                    case CareStatus.Waiting:
                        if(requested==null||requested.Time!=care.ChangedAt||!IsDue(care.ChangedAt,care.Profile.Wait,care.DueAt)
                            ||transport!=null||treating!=null)errors.Add("Care wait differs from its request.");
                        break;
                    case CareStatus.Transporting:
                        if(transport==null||transport.Time!=care.ChangedAt||!IsDue(care.ChangedAt,care.Profile.Transport,care.DueAt)||treating!=null
                            ||npc.Status!=NpcRoutineStatus.Transporting||npc.StepIndex!=care.ResumeStep||npc.StartedAt!=care.ChangedAt
                            ||npc.EndsAt!=care.DueAt||!npc.Destination.Equals(care.Profile.Hospital))errors.Add("Medical transport has another NPC movement authority.");
                        break;
                    case CareStatus.Treating:
                        if(treating==null||treating.Time!=care.ChangedAt||!IsDue(care.ChangedAt,care.Profile.Treatment,care.DueAt)
                            ||npc.Status!=NpcRoutineStatus.Treating||npc.StepIndex!=care.ResumeStep||npc.StartedAt!=care.ChangedAt
                            ||npc.EndsAt!=care.DueAt||!npc.Origin.Equals(care.Profile.Hospital)||!npc.Destination.Equals(care.Profile.Hospital))
                            errors.Add("Treatment differs from the NPC hospital action.");
                        break;
                    case CareStatus.Completed:
                        if(completed==null||completed.Time!=care.ChangedAt||care.DueAt!=care.ChangedAt||!hasRecovery||recovery.Time!=care.ChangedAt)
                            errors.Add("Completed care has no matching recovery.");
                        break;
                    case CareStatus.Aborted:
                        if(!isDead||death.Time!=care.ChangedAt||care.DueAt!=care.ChangedAt||hasRecovery)
                            errors.Add("Aborted care has no matching death.");
                        break;
                    default:errors.Add("Unknown care status.");break;
                }
                if(care.IsRunning||care.Status==CareStatus.NeedsRequest)
                {
                    if(isDead||hasRecovery||!world.Health.IsIncapacitated(care.Actor)||!activeActors.Add(care.Actor))
                        errors.Add("Care has no unique living, incapacitated participant.");
                    if((care.Status==CareStatus.Waiting||care.Status==CareStatus.NeedsRequest)
                        &&npc.Status!=NpcRoutineStatus.Interrupted&&npc.Status!=NpcRoutineStatus.Completed)
                        errors.Add("Waiting for care did not suspend the original routine.");
                }
            }

            foreach(var recovery in world.Health.GetRecoveries())
            {
                if(!world.Health.TryGetInjury(recovery.Actor,recovery.Hazard,out var injury)||recovery.Time<injury.Time||recovery.Time>world.LastCommitTime
                    ||!world.Care.TryGet(recovery.Actor,recovery.Hazard,out var care)||care.Status!=CareStatus.Completed||care.ChangedAt!=recovery.Time
                    ||(world.Health.TryGetDeath(recovery.Actor,out var death)&&death.Time<recovery.Time))errors.Add("Recovery has no actual completed care source.");
            }
            foreach(var value in world.Care.GetOverrides())
            {
                if(!world.Care.TryGet(value.Actor,value.Hazard,out var care)||care.Status!=CareStatus.Completed
                    ||!world.Health.TryGetRecovery(value.Actor,value.Hazard,out var recovery)||value.ResumedAt!=recovery.Time
                    ||value.ResumedAt!=care.ChangedAt||value.Step!=care.ResumeStep||!value.Origin.Equals(care.Profile.Hospital)
                    ||value.Travel!=care.Profile.ReturnTravel||!world.Npcs.TryGet(value.Actor,out var npc)||value.Step<0||value.Step>npc.StepCount
                    ||Node(world,care,"resumed")==null)errors.Add("Schedule override has no matching medical resumption.");
                else
                    foreach(var other in world.Care.GetCases())
                        if(other.Actor==value.Actor&&Node(world,other,"resumed") is CausalTraceNode later&&later.Time>value.ResumedAt)
                            errors.Add("Schedule override is older than a later resumption.");
            }
            foreach(var npc in world.Npcs.GetAll())
                if(npc.Status==NpcRoutineStatus.Transporting||npc.Status==NpcRoutineStatus.Treating)
                {
                    var found=false;
                    foreach(var care in world.Care.GetCases())
                        if(care.Actor==npc.Actor&&((npc.Status==NpcRoutineStatus.Transporting&&care.Status==CareStatus.Transporting)
                            ||(npc.Status==NpcRoutineStatus.Treating&&care.Status==CareStatus.Treating)))found=true;
                    if(!found)errors.Add("NPC medical action has no owning care case.");
                }
            ValidateTraceSources(world,errors);
        }

        private static void ValidateTraceSources(RuntimeWorldState world,List<string> errors)
        {
            foreach(var node in world.Causality.Nodes)
            {
                if(node.Rule!="Medical.Fixture"&&!node.Occurrence.StartsWith("care/",StringComparison.Ordinal))continue;
                if(node.Rule!="Medical.Fixture"||!world.Care.TryGet(node.SourceKey,out var care)
                    ||node.Subject!=care.Actor||node.Related!=care.Hazard)
                {errors.Add("Medical trace has no owning care case.");continue;}
                var valid=false;
                for(var i=0;i<Stages.Length;i++)
                    if(node.Occurrence==care.TraceOccurrence(Stages[i])&&node.Kind==Kinds[i]){valid=true;break;}
                if(!valid)errors.Add("Medical trace kind or occurrence has another source.");
            }
        }
    }
}
