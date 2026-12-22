using System;
using System.Collections.Generic;

namespace PastFuture.Domain.Spatial
{
    /// <summary>
    /// Logical district key (Handover 16-11 DistrictRefs, ADR-627). The format is provisional: the source fixes the nine
    /// districts' numbers and names (GDD 7.3) but no ID scheme. Never a Scene or Region name.
    /// </summary>
    public readonly struct DistrictId : IEquatable<DistrictId>
    {
        public DistrictId(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("District id must not be empty.", nameof(value));
            Value = value;
        }

        public string Value { get; }
        public bool IsValid => !string.IsNullOrEmpty(Value);
        public bool Equals(DistrictId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);
        public override bool Equals(object obj) => obj is DistrictId other && Equals(other);
        public override int GetHashCode() => Value == null ? 0 : StringComparer.Ordinal.GetHashCode(Value);
        public static bool operator ==(DistrictId left, DistrictId right) => left.Equals(right);
        public static bool operator !=(DistrictId left, DistrictId right) => !left.Equals(right);
        public override string ToString() => Value ?? "District.None";
    }

    /// <summary>Whether a district has places in this content yet (ADR-627). Unauthored districts are names only.</summary>
    public enum DistrictAuthoring { Unauthored = 1, Connected = 2 }

    /// <summary>One district of the city: the source number and names (GDD 7.3) and whether it has sites yet.</summary>
    public sealed class DistrictDefinition
    {
        public DistrictDefinition(DistrictId id, int number, string name, string englishName, DistrictAuthoring authoring)
        {
            if (!id.IsValid) throw new ArgumentException("District id must be valid.", nameof(id));
            if (number <= 0) throw new ArgumentOutOfRangeException(nameof(number));
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(englishName)) throw new ArgumentException("District names must not be empty.");
            if (authoring != DistrictAuthoring.Unauthored && authoring != DistrictAuthoring.Connected) throw new ArgumentOutOfRangeException(nameof(authoring));
            Id = id; Number = number; Name = name; EnglishName = englishName; Authoring = authoring;
        }

        public DistrictId Id { get; }
        public int Number { get; }
        public string Name { get; }
        public string EnglishName { get; }
        public DistrictAuthoring Authoring { get; }
        public override string ToString() => $"{Id} {Number:00} {EnglishName}";
    }

    /// <summary>
    /// A logical place inside a district with a box in world metres (Handover 16-11 LocationRef SiteId, ADR-627). The box is
    /// half-open on every axis: Min is inside, Max is outside, so two sites can share a face without overlapping.
    /// Independent of the presentation Region that streams it.
    /// </summary>
    public sealed class SiteDefinition
    {
        public SiteDefinition(string id, DistrictId district, WorldPosition min, WorldPosition max)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Site id must not be empty.", nameof(id));
            if (!district.IsValid) throw new ArgumentException("Site must belong to a district.", nameof(district));
            if (min.X >= max.X || min.Y >= max.Y || min.Z >= max.Z) throw new ArgumentException("Site box must have a positive size on every axis.");
            Id = id; District = district; Min = min; Max = max;
        }

        public string Id { get; }
        public DistrictId District { get; }
        public WorldPosition Min { get; }
        public WorldPosition Max { get; }

        public bool Contains(WorldPosition p) =>
            p.X >= Min.X && p.X < Max.X && p.Y >= Min.Y && p.Y < Max.Y && p.Z >= Min.Z && p.Z < Max.Z;

        internal bool Overlaps(SiteDefinition other) =>
            Min.X < other.Max.X && other.Min.X < Max.X && Min.Y < other.Max.Y && other.Min.Y < Max.Y && Min.Z < other.Max.Z && other.Min.Z < Max.Z;

        public override string ToString() => $"Site {Id} ({District})";
    }

    /// <summary>
    /// Where a position is (Handover 16-11 LocationRef, ADR-627 subset): world, district, site and the position. Space and
    /// anchor come later. Derived from the definition and a position; never stored, so it holds no state of its own.
    /// </summary>
    public readonly struct LocationRef : IEquatable<LocationRef>
    {
        internal LocationRef(string worldId, DistrictId district, string site, WorldPosition position)
        {
            WorldId = worldId; District = district; Site = site; Position = position;
        }

        public string WorldId { get; }
        public DistrictId District { get; }
        public string Site { get; }
        public WorldPosition Position { get; }

        public bool Equals(LocationRef other) =>
            string.Equals(WorldId, other.WorldId, StringComparison.Ordinal) && District == other.District
            && string.Equals(Site, other.Site, StringComparison.Ordinal) && Position.Equals(other.Position);

        public override bool Equals(object obj) => obj is LocationRef other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(WorldId, District, Site, Position);
        public override string ToString() => $"{WorldId}/{District}/{Site} {Position}";
    }

    /// <summary>
    /// The city's logical structure (Handover 16-11 WorldDefinition DistrictRefs and LocationGraph subset, ADR-627):
    /// districts and the sites authored so far. Roads, transit, facilities and population come in later M6 steps.
    /// Immutable; validated on construction.
    /// </summary>
    public sealed class CityDefinition
    {
        private readonly DistrictDefinition[] _districts;
        private readonly SiteDefinition[] _sites;
        private readonly SitePortal[] _portals;

        public CityDefinition(string worldId, IEnumerable<DistrictDefinition> districts, IEnumerable<SiteDefinition> sites,
            IEnumerable<SitePortal> portals = null)
        {
            if (string.IsNullOrWhiteSpace(worldId)) throw new ArgumentException("World id must not be empty.", nameof(worldId));
            var districtList = new List<DistrictDefinition>(districts ?? throw new ArgumentNullException(nameof(districts)));
            var siteList = new List<SiteDefinition>(sites ?? throw new ArgumentNullException(nameof(sites)));
            if (districtList.Count == 0) throw new ArgumentException("A city needs districts.", nameof(districts));

            var ids = new HashSet<DistrictId>();
            var numbers = new HashSet<int>();
            foreach (var district in districtList)
                if (district == null || !ids.Add(district.Id) || !numbers.Add(district.Number))
                    throw new ArgumentException("Districts must be distinct by id and number.", nameof(districts));

            var siteIds = new HashSet<string>(StringComparer.Ordinal);
            var withSites = new HashSet<DistrictId>();
            for (var i = 0; i < siteList.Count; i++)
            {
                var site = siteList[i];
                if (site == null || !siteIds.Add(site.Id)) throw new ArgumentException("Sites must be distinct.", nameof(sites));
                var owner = districtList.Find(d => d.Id == site.District);
                if (owner == null) throw new ArgumentException("A site names an unknown district.", nameof(sites));
                if (owner.Authoring != DistrictAuthoring.Connected) throw new ArgumentException("An unauthored district has no sites.", nameof(sites));
                for (var j = 0; j < i; j++)
                    if (site.Overlaps(siteList[j])) throw new ArgumentException("Sites must not overlap.", nameof(sites));
                withSites.Add(site.District);
            }

            foreach (var district in districtList)
                if (district.Authoring == DistrictAuthoring.Connected && !withSites.Contains(district.Id))
                    throw new ArgumentException("A connected district needs at least one site.", nameof(districts));

            districtList.Sort((a, b) => a.Number.CompareTo(b.Number));
            siteList.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            WorldId = worldId;
            _districts = districtList.ToArray();
            _sites = siteList.ToArray();

            // ADR-628: a portal joins two known sites and lies in one of them.
            var portalList = new List<SitePortal>(portals ?? Array.Empty<SitePortal>());
            var portalIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var portal in portalList)
            {
                if (portal == null || !portalIds.Add(portal.Id)) throw new ArgumentException("Portals must be distinct.", nameof(portals));
                if (FindSite(portal.SiteA) == null || FindSite(portal.SiteB) == null) throw new ArgumentException("A portal names an unknown site.", nameof(portals));
                if (!TryLocate(portal.Position, out var at) || !portal.Joins(at.Site))
                    throw new ArgumentException("A portal must lie in one of the sites it joins.", nameof(portals));
            }

            portalList.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            _portals = portalList.ToArray();
        }

        public string WorldId { get; }

        /// <summary>Districts in number order.</summary>
        public IReadOnlyList<DistrictDefinition> Districts => _districts;

        /// <summary>Sites in ordinal id order.</summary>
        public IReadOnlyList<SiteDefinition> Sites => _sites;

        /// <summary>Portals in ordinal id order (ADR-628).</summary>
        public IReadOnlyList<SitePortal> Portals => _portals;

        /// <summary>
        /// The shortest walking route between two positions through the portals (ADR-628); false when either position is
        /// outside every site or no chain of portals connects them.
        /// </summary>
        public bool TryFindWalkingRoute(WorldPosition from, WorldPosition to, out WalkingRoute route)
        {
            route = null;
            if (!TryLocate(from, out var start) || !TryLocate(to, out var end)) return false;
            route = LocationGraph.Find(_portals, start, end);
            return route != null;
        }

        public DistrictDefinition FindDistrict(DistrictId id) => Array.Find(_districts, d => d.Id == id);

        public SiteDefinition FindSite(string id) => Array.Find(_sites, s => string.Equals(s.Id, id, StringComparison.Ordinal));

        /// <summary>The site and district containing the position; false outside every authored site (never a guess).</summary>
        public bool TryLocate(WorldPosition position, out LocationRef location)
        {
            foreach (var site in _sites)
                if (site.Contains(position))
                {
                    location = new LocationRef(WorldId, site.District, site.Id, position);
                    return true;
                }

            location = default;
            return false;
        }
    }
}
