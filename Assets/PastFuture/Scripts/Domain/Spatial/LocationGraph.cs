using System;
using System.Collections.Generic;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Spatial
{
    /// <summary>
    /// A walkable opening between two sites (Handover 16-11 LocationGraph / Entrance link subset, ADR-628). The position must
    /// lie in one of the two sites; on a shared face the half-open boxes put it in exactly one.
    /// </summary>
    public sealed class SitePortal
    {
        public SitePortal(string id, string siteA, string siteB, WorldPosition position)
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(siteA) || string.IsNullOrWhiteSpace(siteB))
                throw new ArgumentException("Portal and site ids must not be empty.");
            if (string.Equals(siteA, siteB, StringComparison.Ordinal)) throw new ArgumentException("A portal joins two different sites.");
            Id = id; SiteA = siteA; SiteB = siteB; Position = position;
        }

        public string Id { get; }
        public string SiteA { get; }
        public string SiteB { get; }
        public WorldPosition Position { get; }
        public bool Joins(string site) => string.Equals(SiteA, site, StringComparison.Ordinal) || string.Equals(SiteB, site, StringComparison.Ordinal);
        public override string ToString() => $"Portal {Id} ({SiteA}↔{SiteB})";
    }

    /// <summary>
    /// The shortest walking route between two located positions (ADR-628): the portals passed in order and the planar
    /// length in metres. Straight lines inside a site are walkable because sites are boxes; walls inside a site are not
    /// modelled. Not a navigation path for presentation.
    /// </summary>
    public sealed class WalkingRoute
    {
        internal WalkingRoute(double metres, IReadOnlyList<string> portals, IReadOnlyList<string> sites, IReadOnlyList<WorldPosition> waypoints)
        {
            Metres = metres; Portals = portals; Sites = sites; Waypoints = waypoints;
        }

        public double Metres { get; }
        public IReadOnlyList<string> Portals { get; }
        public IReadOnlyList<string> Sites { get; }

        /// <summary>The positions of <see cref="Portals"/> in order: the corners between the start and the end (ADR-630).</summary>
        public IReadOnlyList<WorldPosition> Waypoints { get; }

        /// <summary>
        /// Game time spent walking the route at <paramref name="metresPerSecond"/> real speed under a clock running
        /// <paramref name="clockScale"/> game seconds per real second. Both come from the caller: Domain does not know the
        /// adapter's movement settings or the session's clock scale.
        /// </summary>
        public GameDuration EstimateGameDuration(double metresPerSecond, double clockScale)
        {
            if (!(metresPerSecond > 0) || double.IsInfinity(metresPerSecond)) throw new ArgumentOutOfRangeException(nameof(metresPerSecond));
            if (!(clockScale > 0) || double.IsInfinity(clockScale)) throw new ArgumentOutOfRangeException(nameof(clockScale));
            return new GameDuration(checked((long)Math.Round(Metres / metresPerSecond * clockScale * GameTime.MillisecondsPerSecond)));
        }

        /// <summary>Real seconds spent walking the route at <paramref name="metresPerSecond"/>.</summary>
        public double RealSeconds(double metresPerSecond)
        {
            if (!(metresPerSecond > 0) || double.IsInfinity(metresPerSecond)) throw new ArgumentOutOfRangeException(nameof(metresPerSecond));
            return Metres / metresPerSecond;
        }
    }

    internal static class LocationGraph
    {
        internal static double Planar(WorldPosition a, WorldPosition b)
        {
            var dx = (double)a.X - b.X;
            var dz = (double)a.Z - b.Z;
            return Math.Sqrt((dx * dx) + (dz * dz));
        }

        /// <summary>
        /// Dijkstra over crossings. A node is "portal i crossed into site s"; from there the walker may reach the end if s is
        /// the destination site, or cross any other portal of s. Every crossing therefore changes site.
        /// </summary>
        internal static WalkingRoute Find(IReadOnlyList<SitePortal> portals, LocationRef from, LocationRef to)
        {
            if (string.Equals(from.Site, to.Site, StringComparison.Ordinal))
                return new WalkingRoute(Planar(from.Position, to.Position), Array.Empty<string>(), new[] { from.Site }, Array.Empty<WorldPosition>());

            var n = portals.Count;
            var count = (2 * n) + 1;
            var end = 2 * n;
            var distance = new double[count];
            var previous = new int[count];
            var done = new bool[count];
            for (var i = 0; i < count; i++) { distance[i] = double.PositiveInfinity; previous[i] = -1; }

            for (var i = 0; i < n; i++)
                if (portals[i].Joins(from.Site))
                    distance[Node(i, Other(portals[i], from.Site), portals)] = Planar(from.Position, portals[i].Position);

            while (true)
            {
                var current = -1;
                for (var i = 0; i < count; i++)
                    if (!done[i] && !double.IsPositiveInfinity(distance[i]) && (current < 0 || distance[i] < distance[current])) current = i;
                if (current < 0) return null;
                if (current == end) break;
                done[current] = true;
                var portal = portals[current / 2];
                var site = current % 2 == 0 ? portal.SiteA : portal.SiteB;
                if (string.Equals(site, to.Site, StringComparison.Ordinal))
                    Relax(end, distance[current] + Planar(portal.Position, to.Position), current, distance, previous);
                for (var j = 0; j < n; j++)
                    if (j != current / 2 && portals[j].Joins(site))
                        Relax(Node(j, Other(portals[j], site), portals), distance[current] + Planar(portal.Position, portals[j].Position), current, distance, previous);
            }

            var path = new List<int>();
            for (var at = previous[end]; at >= 0; at = previous[at]) path.Insert(0, at);
            var ids = new List<string>();
            var sites = new List<string> { from.Site };
            var waypoints = new List<WorldPosition>();
            foreach (var node in path)
            {
                var portal = portals[node / 2];
                ids.Add(portal.Id);
                waypoints.Add(portal.Position);
                sites.Add(node % 2 == 0 ? portal.SiteA : portal.SiteB);
            }

            return new WalkingRoute(distance[end], ids.AsReadOnly(), sites.AsReadOnly(), waypoints.AsReadOnly());
        }

        private static int Node(int portal, string site, IReadOnlyList<SitePortal> portals) =>
            (2 * portal) + (string.Equals(portals[portal].SiteA, site, StringComparison.Ordinal) ? 0 : 1);

        private static string Other(SitePortal portal, string site) =>
            string.Equals(portal.SiteA, site, StringComparison.Ordinal) ? portal.SiteB : portal.SiteA;

        private static void Relax(int node, double value, int from, double[] distance, int[] previous)
        {
            if (value < distance[node]) { distance[node] = value; previous[node] = from; }
        }
    }
}
