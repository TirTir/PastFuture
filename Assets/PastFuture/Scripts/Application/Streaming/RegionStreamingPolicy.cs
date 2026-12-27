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
    /// <summary>
    /// A doorway between two regions that the presentation must guard until both are active (ADR-603 guard, generalised
    /// in ADR-628). Centre and size are in world metres.
    /// </summary>
    public sealed class RegionThreshold
    {
        public RegionThreshold(string regionA,string regionB,WorldPosition centre,WorldPosition size)
        {
            if(string.IsNullOrEmpty(regionA)||string.IsNullOrEmpty(regionB)||regionA==regionB)throw new ArgumentException("A threshold joins two regions.");
            if(size.X<=0||size.Y<=0||size.Z<=0)throw new ArgumentException("Threshold size must be positive.");
            RegionA=regionA;RegionB=regionB;Centre=centre;Size=size;
        }
        public string RegionA { get; }
        public string RegionB { get; }
        public WorldPosition Centre { get; }
        public WorldPosition Size { get; }
    }
    /// <summary>
    /// Presentation regions of the Main slice (ADR-603) and, since ADR-628, the test harbor of 05. A region box may hold
    /// more than one logical site; region ids are never site ids.
    /// </summary>
    public static class SliceRegions
    {
        public const string Room="Slice.StartRoom", Lane="Slice.ResidentialLane", Harbor="Slice.HarborTest", BusRoad="Slice.BusRoad", Central="Slice.CentralTest", WestRoad="Slice.WestRoad", Avenue="Slice.CentralAvenue",
            NorthAlley="Slice.NorthAlley", OldTownRoad="Slice.OldTownRoad", OldTown="Slice.OldTown", Coast="Slice.Coast",
            EstateRoad="Slice.EstateRoad", Medical="Slice.Medical", Estate="Slice.Estate",
            HarborEast="Slice.HarborEast", MountainRoad="Slice.MountainRoad", Mountain="Slice.Mountain", OutskirtsRoad="Slice.OutskirtsRoad", Outskirts="Slice.Outskirts", PersistentScene="PersistentGameplay";
        private static readonly RegionDefinition[] Regions=Create();
        /// <summary>
        /// The region whose box holds <paramref name="p"/> on the ground plane (Min inside, Max outside); outside every box,
        /// the nearest one, earlier regions first on a tie. The room keeps z = -2.2 and the lane keeps z = -36, as before.
        /// </summary>
        public static string At(WorldPosition p)
        {
            RegionDefinition nearest=null;var best=double.PositiveInfinity;
            foreach(var r in Regions)
            {
                if(p.X>=r.Min.X&&p.X<r.Max.X&&p.Z>=r.Min.Z&&p.Z<r.Max.Z)return r.Id;
                var d=r.Distance(p);if(d<best){best=d;nearest=r;}
            }
            return nearest.Id;
        }
        public static RegionDefinition[] Create()=>new[]
        {
            new RegionDefinition(Room,"StartRoom",new WorldPosition(-2.7f,-1,-2.2f),new WorldPosition(2.7f,4,2.2f)),
            new RegionDefinition(Lane,"ResidentialLane",new WorldPosition(-3,-1,-36),new WorldPosition(3,4,-2.2f)),
            new RegionDefinition(Harbor,"HarborTest",new WorldPosition(-14.2f,-1,-116),new WorldPosition(16.2f,4,-36)),
            // ADR-634: the harbor stop with the road, and the stop square of 01.
            new RegionDefinition(BusRoad,"BusRoad",new WorldPosition(-294,-1,-126),new WorldPosition(10,4,-116)),
            new RegionDefinition(Central,"CentralTest",new WorldPosition(-314,-1,-126),new WorldPosition(-294,4,-106)),
            // ADR-643: the residential road with its buildings, and the avenue of 01 with the company and the police station.
            new RegionDefinition(WestRoad,"WestRoad",new WorldPosition(-314,-1,-11),new WorldPosition(-3,4,3)),
            new RegionDefinition(Avenue,"CentralAvenue",new WorldPosition(-328,-1,-106),new WorldPosition(-280,4,-11)),
            // ADR-644: the alley north of the residential road; the road west of the stop square with the start of the coast road, the
            // old town, and the coast. Boxes may not overlap, so the old town and its road are two regions.
            new RegionDefinition(NorthAlley,"NorthAlley",new WorldPosition(-14,-1,3),new WorldPosition(-2,4,100)),
            new RegionDefinition(OldTownRoad,"OldTownRoad",new WorldPosition(-480,-1,-126),new WorldPosition(-314,4,-111)),
            new RegionDefinition(OldTown,"OldTown",new WorldPosition(-530,-1,-142),new WorldPosition(-480,4,-92)),
            new RegionDefinition(Coast,"Coast",new WorldPosition(-345,-1,-300),new WorldPosition(-275,4,-126)),
            // ADR-645: the road west of the residential road, the medical district north of it and the estate district at its end.
            new RegionDefinition(EstateRoad,"EstateRoad",new WorldPosition(-480,-1,-11),new WorldPosition(-314,4,3)),
            new RegionDefinition(Medical,"Medical",new WorldPosition(-346,-1,3),new WorldPosition(-303,4,70)),
            new RegionDefinition(Estate,"Estate",new WorldPosition(-530,-1,-92),new WorldPosition(-480,4,30)),
            // ADR-646: the street east of the harbor stop, the road north of the medical street with the mountains, and the road west of the old town with the outskirts.
            new RegionDefinition(HarborEast,"HarborEast",new WorldPosition(10,-1,-146),new WorldPosition(66,4,-116)),
            new RegionDefinition(MountainRoad,"MountainRoad",new WorldPosition(-330,-1,70),new WorldPosition(-314,4,200)),
            new RegionDefinition(Mountain,"Mountain",new WorldPosition(-350,-1,200),new WorldPosition(-260,4,300)),
            new RegionDefinition(OutskirtsRoad,"OutskirtsRoad",new WorldPosition(-670,-1,-135),new WorldPosition(-530,4,-121)),
            new RegionDefinition(Outskirts,"Outskirts",new WorldPosition(-740,-1,-150),new WorldPosition(-670,4,-105))
        };
        /// <summary>The room's south door (ADR-603) and the lane's south door (ADR-628), the square's south opening and the pavement into 01 (ADR-634), the lane's west opening and both ends of the avenue (ADR-643), the four of ADR-644, the four of ADR-645 and the five of ADR-646.</summary>
        public static RegionThreshold[] Thresholds()=>new[]
        {
            new RegionThreshold(Room,Lane,new WorldPosition(0.5f,1.05f,-2.1f),new WorldPosition(1,2.1f,0.15f)),
            new RegionThreshold(Lane,Harbor,new WorldPosition(0,1.05f,-36.2f),new WorldPosition(2,2.1f,0.15f)),
            new RegionThreshold(Harbor,BusRoad,new WorldPosition(0,1.05f,-116.1f),new WorldPosition(2,2.1f,0.15f)),
            new RegionThreshold(BusRoad,Central,new WorldPosition(-294,1.4f,-117.7f),new WorldPosition(0.15f,2.8f,3)),
            // ADR-643: the lane's west opening, and both ends of the avenue (20 m wide).
            new RegionThreshold(Lane,WestRoad,new WorldPosition(-3.1f,1.05f,-8),new WorldPosition(0.15f,2.1f,2)),
            new RegionThreshold(WestRoad,Avenue,new WorldPosition(-304,1.4f,-11),new WorldPosition(20,2.8f,0.15f)),
            new RegionThreshold(Avenue,Central,new WorldPosition(-304,1.4f,-106),new WorldPosition(20,2.8f,0.15f)),
            // ADR-644: the north alley, the stop square's west opening, the way into the old town and the coast road.
            new RegionThreshold(WestRoad,NorthAlley,new WorldPosition(-12,1.4f,3),new WorldPosition(4,2.8f,0.15f)),
            new RegionThreshold(Central,OldTownRoad,new WorldPosition(-314.1f,1.4f,-114),new WorldPosition(0.15f,2.8f,3)),
            new RegionThreshold(OldTownRoad,OldTown,new WorldPosition(-480,1.4f,-114),new WorldPosition(0.15f,2.8f,6)),
            new RegionThreshold(OldTownRoad,Coast,new WorldPosition(-331,1.4f,-126),new WorldPosition(6,2.8f,0.15f)),
            // ADR-645: both ends of the road, the medical street and the old town's north opening.
            new RegionThreshold(WestRoad,EstateRoad,new WorldPosition(-314.1f,1.4f,-8),new WorldPosition(0.15f,2.8f,6)),
            new RegionThreshold(EstateRoad,Medical,new WorldPosition(-322,1.4f,3),new WorldPosition(8,2.8f,0.15f)),
            new RegionThreshold(EstateRoad,Estate,new WorldPosition(-480,1.4f,-8),new WorldPosition(0.15f,2.8f,6)),
            new RegionThreshold(OldTown,Estate,new WorldPosition(-501,1.4f,-91.9f),new WorldPosition(3,2.8f,0.15f)),
            // ADR-646: the harbor stop's east opening, both ends of the mountain road and both ends of the outskirts road.
            new RegionThreshold(BusRoad,HarborEast,new WorldPosition(10.1f,1.4f,-117.7f),new WorldPosition(0.15f,2.8f,3)),
            new RegionThreshold(Medical,MountainRoad,new WorldPosition(-322,1.4f,70.1f),new WorldPosition(8,2.8f,0.15f)),
            new RegionThreshold(MountainRoad,Mountain,new WorldPosition(-322,1.4f,200),new WorldPosition(8,2.8f,0.15f)),
            new RegionThreshold(OldTown,OutskirtsRoad,new WorldPosition(-530,1.4f,-128),new WorldPosition(0.15f,2.8f,6)),
            new RegionThreshold(OutskirtsRoad,Outskirts,new WorldPosition(-670,1.4f,-128),new WorldPosition(0.15f,2.8f,6))
        };
    }
}
