using System;
using System.Collections.Generic;
using System.Globalization;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Medical
{
    /// <summary>Authored fixture care service, not a production medical/vehicle model.</summary>
    public sealed class CareProfile
    {
        public CareProfile(EntityId actor,WorldPosition hospital,GameDuration wait,GameDuration transport,GameDuration treatment,GameDuration returnTravel)
        {
            if(!actor.IsValid||wait==GameDuration.Zero||transport==GameDuration.Zero||treatment==GameDuration.Zero||returnTravel==GameDuration.Zero)
                throw new ArgumentException("Care durations and actor must be valid.");
            Actor=actor; Hospital=hospital; Wait=wait; Transport=transport; Treatment=treatment; ReturnTravel=returnTravel;
        }
        public EntityId Actor { get; }
        public WorldPosition Hospital { get; }
        public GameDuration Wait { get; }
        public GameDuration Transport { get; }
        public GameDuration Treatment { get; }
        public GameDuration ReturnTravel { get; }
    }
    public enum CareStatus { NeedsRequest=1,Waiting=2,Transporting=3,Treating=4,Completed=5,Aborted=6 }
    public sealed class CareCase
    {
        internal CareCase(CareProfile profile,EntityId hazard,CareStatus status,WorldPosition origin,int resumeStep,GameTime createdAt,GameTime changedAt,GameTime dueAt)
        { Profile=profile; Hazard=hazard; Status=status; Origin=origin; ResumeStep=resumeStep; CreatedAt=createdAt; ChangedAt=changedAt; DueAt=dueAt; }
        public CareProfile Profile { get; }
        public EntityId Actor=>Profile.Actor;
        public EntityId Hazard { get; }
        public string Key=>KeyOf(Actor,Hazard);
        public CareStatus Status { get; }
        public WorldPosition Origin { get; }
        public int ResumeStep { get; }
        public GameTime CreatedAt { get; }
        public GameTime ChangedAt { get; }
        public GameTime DueAt { get; }
        public bool IsRunning=>Status==CareStatus.Waiting||Status==CareStatus.Transporting||Status==CareStatus.Treating;
        public static string KeyOf(EntityId actor,EntityId hazard)=>actor.Value.ToString(CultureInfo.InvariantCulture)+":"+hazard.Value.ToString(CultureInfo.InvariantCulture);
        public string TraceOccurrence(string stage)=>"care/"+Key+"/"+stage;
    }
    public sealed class NpcScheduleOverride
    {
        internal NpcScheduleOverride(EntityId actor,EntityId hazard,int step,WorldPosition origin,GameTime resumedAt,GameDuration travel)
        { Actor=actor; Hazard=hazard; Step=step; Origin=origin; ResumedAt=resumedAt; Travel=travel; }
        public EntityId Actor { get; }
        public EntityId Hazard { get; }
        public int Step { get; }
        public WorldPosition Origin { get; }
        public GameTime ResumedAt { get; }
        public GameDuration Travel { get; }
    }
    public sealed class CareStore
    {
        private readonly SortedDictionary<string,CareCase> _cases=new SortedDictionary<string,CareCase>(StringComparer.Ordinal);
        private readonly SortedDictionary<EntityId,NpcScheduleOverride> _overrides=new SortedDictionary<EntityId,NpcScheduleOverride>();
        internal CareStore() { }
        public IReadOnlyList<CareCase> GetCases()=>new List<CareCase>(_cases.Values).AsReadOnly();
        public IReadOnlyList<NpcScheduleOverride> GetOverrides()=>new List<NpcScheduleOverride>(_overrides.Values).AsReadOnly();
        public bool TryGet(EntityId actor,EntityId hazard,out CareCase c)=>_cases.TryGetValue(CareCase.KeyOf(actor,hazard),out c);
        public bool TryGet(string key,out CareCase c)=>_cases.TryGetValue(key,out c);
        public bool TryGetOverride(EntityId actor,out NpcScheduleOverride value)=>_overrides.TryGetValue(actor,out value);
        public bool HasActiveCase(EntityId actor)
        { foreach(var c in _cases.Values)if(c.Actor==actor&&(c.IsRunning||c.Status==CareStatus.NeedsRequest))return true;return false; }
        internal void Set(CareCase c)=>_cases[c.Key]=c;
        internal void Remove(string key)=>_cases.Remove(key);
        internal void Set(NpcScheduleOverride value)=>_overrides[value.Actor]=value;
        internal void RemoveOverride(EntityId actor)=>_overrides.Remove(actor);
    }
}
