using System;
using System.Collections.Generic;
using PastFuture.Domain.Spatial;

namespace PastFuture.Application.Streaming
{
    public sealed class RegionDefinition
    {
        public RegionDefinition(string id,string scene,WorldPosition min,WorldPosition max)
        {
            if(string.IsNullOrEmpty(id)||string.IsNullOrEmpty(scene)||min.X>=max.X||min.Z>=max.Z)throw new ArgumentException("Invalid region.");
            Id=id; Scene=scene; Min=min; Max=max;
        }
        public string Id { get; }
        public string Scene { get; }
        public WorldPosition Min { get; }
        public WorldPosition Max { get; }
        public double Distance(WorldPosition p)
        {var x=Math.Max(Math.Max(Min.X-p.X,0),p.X-Max.X);var z=Math.Max(Math.Max(Min.Z-p.Z,0),p.Z-Max.Z);return Math.Sqrt(x*x+z*z);}
    }
    public enum RegionStatus { Unloaded, Requested, Loading, LoadedInactive, Binding, Active, Unbinding, Unloading, Faulted }
    public sealed class RegionRequest
    {
        internal RegionRequest(RegionDefinition region,bool load,long sequence){Region=region;Load=load;Sequence=sequence;}
        public RegionDefinition Region { get; }
        public bool Load { get; }
        public long Sequence { get; }
    }
    public sealed class RegionResidency
    {
        internal RegionResidency(RegionDefinition definition)=>Definition=definition;
        public RegionDefinition Definition { get; }
        public RegionStatus Status { get; internal set; }
        public string Error { get; internal set; }
        public bool Desired { get; internal set; }
        internal double ActiveSince;
    }
    /// <summary>Presentation residency only. A request is a capability of this policy instance, never world state.</summary>
    public sealed class RegionStreamingPolicy
    {
        private readonly List<RegionResidency> _regions=new List<RegionResidency>();
        private RegionRequest _inflight; private long _sequence; private bool _disposed;
        private string _critical; private double _now;
        public const double PreloadDistance=8, UnloadDistance=16, MinimumResidence=2;
        public RegionStreamingPolicy(IEnumerable<RegionDefinition> definitions)
        {
            var ids=new HashSet<string>(StringComparer.Ordinal);var scenes=new HashSet<string>(StringComparer.Ordinal);
            foreach(var d in definitions??throw new ArgumentNullException(nameof(definitions)))
            {if(d==null||!ids.Add(d.Id)||!scenes.Add(d.Scene))throw new ArgumentException("Duplicate or null region.");_regions.Add(new RegionResidency(d));}
            if(_regions.Count==0)throw new ArgumentException("Regions required.");
        }
        public IReadOnlyList<RegionResidency> Regions=>_regions.AsReadOnly();
        public RegionRequest InFlight=>_inflight;
        public RegionResidency Get(string id)=>_regions.Find(r=>r.Definition.Id==id)??throw new ArgumentException("Unknown region.");
        public void Update(WorldPosition position,string critical,ISet<string> pins,double realTime)
        {
            if(_disposed)throw new ObjectDisposedException(nameof(RegionStreamingPolicy));
            if(double.IsNaN(realTime)||double.IsInfinity(realTime)||realTime<_now)throw new ArgumentOutOfRangeException(nameof(realTime));
            Get(critical);_critical=critical;_now=realTime;
            foreach(var r in _regions)
            {
                var active=r.Status==RegionStatus.Active;
                r.Desired=r.Definition.Id==critical||(pins?.Contains(r.Definition.Id)??false)
                    ||r.Definition.Distance(position)<= (active?UnloadDistance:PreloadDistance)
                    ||(active&&realTime-r.ActiveSince<MinimumResidence);
            }
        }
        public RegionRequest Next()
        {
            if(_disposed||_inflight!=null)return null;
            var region=_regions.Find(r=>r.Definition.Id==_critical&&r.Desired&&r.Status==RegionStatus.Unloaded)
                ??_regions.Find(r=>r.Desired&&r.Status==RegionStatus.Unloaded)
                ??_regions.Find(r=>!r.Desired&&r.Status==RegionStatus.Active);
            if(region==null)return null;
            var load=region.Status==RegionStatus.Unloaded;
            region.Status=load?RegionStatus.Requested:RegionStatus.Unbinding;
            return _inflight=new RegionRequest(region.Definition,load,checked(++_sequence));
        }
        public bool Begin(RegionRequest request)
        {
            if(!Current(request)||Get(request.Region.Id).Status!=(request.Load?RegionStatus.Requested:RegionStatus.Unbinding))return false;
            Get(request.Region.Id).Status=request.Load?RegionStatus.Loading:RegionStatus.Unloading;return true;
        }
        public bool Loaded(RegionRequest request)
        {if(!Current(request)||!request.Load||Get(request.Region.Id).Status!=RegionStatus.Loading)return false;Get(request.Region.Id).Status=RegionStatus.LoadedInactive;return true;}
        public bool Binding(RegionRequest request)
        {if(!Current(request)||Get(request.Region.Id).Status!=RegionStatus.LoadedInactive)return false;Get(request.Region.Id).Status=RegionStatus.Binding;return true;}
        public bool Complete(RegionRequest request)
        {
            if(!Current(request))return false;
            var r=Get(request.Region.Id);
            if(request.Load&&r.Status!=RegionStatus.Binding)return false;
            if(!request.Load&&r.Status!=RegionStatus.Unloading)return false;
            r.Status=request.Load?RegionStatus.Active:RegionStatus.Unloaded;r.Error=null;r.ActiveSince=_now;_inflight=null;return true;
        }
        public bool Fail(RegionRequest request,string error)
        {if(!Current(request))return false;var r=Get(request.Region.Id);r.Status=RegionStatus.Faulted;r.Error=error??"Region load failed.";_inflight=null;return true;}
        public void Retry(string id)
        {var r=Get(id);if(_disposed||r.Status!=RegionStatus.Faulted)return;r.Status=RegionStatus.Unloaded;r.Error=null;}
        private bool Current(RegionRequest request)=>!_disposed&&request!=null&&ReferenceEquals(_inflight,request);
        public void Dispose(){_disposed=true;_inflight=null;}
    }
    public static class SliceRegions
    {
        public const string Room="Slice.StartRoom", Lane="Slice.ResidentialLane", PersistentScene="PersistentGameplay";
        public static string At(WorldPosition p)=>p.Z < -2.2f?Lane:Room;
        public static RegionDefinition[] Create()=>new[]
        {
            new RegionDefinition(Room,"StartRoom",new WorldPosition(-2.7f,-1,-2.2f),new WorldPosition(2.7f,4,2.2f)),
            new RegionDefinition(Lane,"ResidentialLane",new WorldPosition(-3,-1,-36),new WorldPosition(3,4,-2.2f))
        };
    }
}
