using System;
using PastFuture.Domain.Causality;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Health;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Medical
{
    public static class CareOperations
    {
        public static WorldOperation Discover(CareProfile profile,EntityId hazard,long executionSequence)=>new DiscoverOperation(profile,hazard,executionSequence);
        public static WorldOperation Request(EntityId actor,string key,long executionSequence)=>new RequestOperation(actor,key,executionSequence);
        public static WorldOperation Advance(string key,CareStatus expected,long executionSequence)=>new AdvanceOperation(key,expected,executionSequence);
        private static WorldRuleViolation Trace(RuntimeWorldState w,WorldOperationContext c,CareCase care,string stage,string kind,long seq,string parent=null)
        {
            var parents=Array.Empty<long>();
            if(parent!=null)
            {
                if(!w.Causality.TryGetByOccurrence(care.TraceOccurrence(parent),out var p))return WorldRuleViolation.InvalidCare;
                parents=new[]{p.Id};
            }
            return CausalTraceOperations.Record(care.TraceOccurrence(stage),"Medical.Fixture",kind,care.Actor,care.Hazard,care.Key,seq,parents).Apply(w,c);
        }
        private static void Replace(RuntimeWorldState w,WorldOperationContext c,CareCase before,CareCase after)
        {w.Care.Set(after);c.RecordUndo(()=>w.Care.Set(before));c.Emit(WorldEventType.CareChanged,after.Actor,after.Hazard);}
        private static void Npc(RuntimeWorldState w,WorldOperationContext c,NpcState before,NpcState after)
        {w.Npcs.Set(after);c.RecordUndo(()=>w.Npcs.Set(before));c.Emit(WorldEventType.NpcRoutineInterrupted,after.Actor);}
        internal static void InterruptForDeath(RuntimeWorldState w,WorldOperationContext c,EntityId actor)
        {
            foreach(var before in w.Care.GetCases())
                if(before.Actor==actor&&(before.IsRunning||before.Status==CareStatus.NeedsRequest))
                    Replace(w,c,before,new CareCase(before.Profile,before.Hazard,CareStatus.Aborted,before.Origin,before.ResumeStep,before.CreatedAt,c.Time,c.Time));
        }
        private sealed class DiscoverOperation:WorldOperation
        {
            private readonly CareProfile _profile;private readonly EntityId _hazard;private readonly long _seq;
            public DiscoverOperation(CareProfile profile,EntityId hazard,long seq){_profile=profile??throw new ArgumentNullException(nameof(profile));_hazard=hazard;_seq=seq;}
            internal override WorldRuleViolation Apply(RuntimeWorldState w,WorldOperationContext c)
            {
                if(w.Care.TryGet(_profile.Actor,_hazard,out _))return WorldRuleViolation.None;
                if(!w.Health.TryGetInjury(_profile.Actor,_hazard,out var injury)||w.Health.TryGetRecovery(_profile.Actor,_hazard,out _)
                    ||w.Health.IsDead(_profile.Actor)||!w.Npcs.TryGet(_profile.Actor,out var npc)||w.Care.HasActiveCase(_profile.Actor))return WorldRuleViolation.InvalidCare;
                var care=new CareCase(_profile,_hazard,CareStatus.NeedsRequest,injury.Position,npc.StepIndex,c.Time,c.Time,c.Time);
                w.Care.Set(care);c.RecordUndo(()=>w.Care.Remove(care.Key));c.Emit(WorldEventType.CareChanged,care.Actor,_hazard);
                return Trace(w,c,care,"injury","CareInjury",_seq);
            }
        }
        private sealed class RequestOperation:WorldOperation
        {
            private readonly EntityId _actor;private readonly string _key;private readonly long _seq;
            public RequestOperation(EntityId actor,string key,long seq){_actor=actor;_key=key;_seq=seq;}
            internal override WorldRuleViolation Apply(RuntimeWorldState w,WorldOperationContext c)
            {
                if(!w.Care.TryGet(_key,out var before)||before.Actor!=_actor||before.Status!=CareStatus.NeedsRequest||w.Health.IsDead(_actor)
                    ||!w.Health.IsIncapacitated(_actor))return WorldRuleViolation.InvalidCare;
                var after=new CareCase(before.Profile,before.Hazard,CareStatus.Waiting,before.Origin,before.ResumeStep,before.CreatedAt,c.Time,c.Time+before.Profile.Wait);
                Replace(w,c,before,after);return Trace(w,c,after,"requested","CareRequested",_seq,"injury");
            }
        }
        private sealed class AdvanceOperation:WorldOperation
        {
            private readonly string _key;private readonly CareStatus _expected;private readonly long _seq;
            public AdvanceOperation(string key,CareStatus expected,long seq){_key=key;_expected=expected;_seq=seq;}
            internal override WorldRuleViolation Apply(RuntimeWorldState w,WorldOperationContext c)
            {
                if(!w.Care.TryGet(_key,out var before)||before.Status!=_expected||!before.IsRunning||before.DueAt>c.Time
                    ||w.Health.IsDead(before.Actor)||!w.Npcs.TryGet(before.Actor,out var npc))return WorldRuleViolation.InvalidCare;
                CareCase after;string stage,parent,kind;
                if(before.Status==CareStatus.Waiting)
                {
                    after=new CareCase(before.Profile,before.Hazard,CareStatus.Transporting,before.Origin,before.ResumeStep,before.CreatedAt,c.Time,c.Time+before.Profile.Transport);
                    Npc(w,c,npc,new NpcState(npc.Actor,npc.Routine,npc.StepCount,npc.StepIndex,NpcRoutineStatus.Transporting,
                        npc.PositionAt(c.Time),before.Profile.Hospital,c.Time,after.DueAt));
                    stage="transport";parent="requested";kind="CareTransport";
                }
                else if(before.Status==CareStatus.Transporting)
                {
                    after=new CareCase(before.Profile,before.Hazard,CareStatus.Treating,before.Origin,before.ResumeStep,before.CreatedAt,c.Time,c.Time+before.Profile.Treatment);
                    Npc(w,c,npc,new NpcState(npc.Actor,npc.Routine,npc.StepCount,npc.StepIndex,NpcRoutineStatus.Treating,
                        before.Profile.Hospital,before.Profile.Hospital,c.Time,after.DueAt));
                    stage="treating";parent="transport";kind="CareTreating";
                }
                else
                {
                    if(npc.Status!=NpcRoutineStatus.Treating||!npc.Origin.Equals(before.Profile.Hospital))return WorldRuleViolation.InvalidCare;
                    var recoveryResult=HealthOperations.RecoverFromCare(before.Actor,before.Hazard).Apply(w,c);
                    if(recoveryResult!=WorldRuleViolation.None)return recoveryResult;
                    after=new CareCase(before.Profile,before.Hazard,CareStatus.Completed,before.Origin,before.ResumeStep,before.CreatedAt,c.Time,c.Time);
                    if(!w.Health.IsIncapacitated(before.Actor))
                    {
                        w.Care.TryGetOverride(before.Actor,out var previous);
                        var replace=new NpcScheduleOverride(before.Actor,before.Hazard,before.ResumeStep,before.Profile.Hospital,c.Time,before.Profile.ReturnTravel);
                        w.Care.Set(replace);c.RecordUndo(()=>{if(previous==null)w.Care.RemoveOverride(before.Actor);else w.Care.Set(previous);});
                        Npc(w,c,npc,new NpcState(npc.Actor,npc.Routine,npc.StepCount,before.ResumeStep,
                            before.ResumeStep==npc.StepCount?NpcRoutineStatus.Completed:NpcRoutineStatus.Waiting,
                            before.Profile.Hospital,before.Profile.Hospital,c.Time,c.Time));
                    }
                    else Npc(w,c,npc,new NpcState(npc.Actor,npc.Routine,npc.StepCount,npc.StepIndex,NpcRoutineStatus.Interrupted,
                        before.Profile.Hospital,before.Profile.Hospital,c.Time,c.Time));
                    stage="completed";parent="treating";kind="CareCompleted";
                }
                Replace(w,c,before,after);var trace=Trace(w,c,after,stage,kind,_seq,parent);
                if(trace!=WorldRuleViolation.None)return trace;
                if(stage=="completed"&&!w.Health.IsIncapacitated(before.Actor))return Trace(w,c,after,"resumed","CareResumed",_seq,"completed");
                return WorldRuleViolation.None;
            }
        }
    }
}
