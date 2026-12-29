using System;
using System.Collections.Generic;
using Wayfinder.World;

namespace Wayfinder.Campaign
{
    /// <summary>One point of a drawn route, in world XZ (metres).</summary>
    public readonly struct RoutePoint
    {
        public readonly float X;
        public readonly float Z;

        public RoutePoint(float x, float z)
        {
            X = x;
            Z = z;
        }
    }

    /// <summary>
    /// Result of planning a route (ISS-026 / KI-030). Either a real road route drawn
    /// solid, or the straight-line off-road estimate drawn dashed — never both, so the
    /// map can never imply a road the vehicle cannot drive.
    /// </summary>
    public sealed class RouteEstimate
    {
        /// <summary>True when a legal authored route exists and beats the off-road line.</summary>
        public bool HasRoad;
        /// <summary>Distance the vehicle would actually drive (road when available).</summary>
        public float Meters;
        /// <summary>Authored-route length including both access legs (metres).</summary>
        public float RoadMeters;
        /// <summary>Straight-line distance between the two points (metres).</summary>
        public float StraightMeters;
        /// <summary>Straight line plus the off-road detour allowance (metres).</summary>
        public float OffRoadMeters;
        /// <summary>Node ids the route runs through, empty for an off-road estimate.</summary>
        public string FromNodeId = string.Empty;
        public string ToNodeId = string.Empty;
        /// <summary>Polyline to draw: start → road nodes → destination. Always ≥ 2 points.</summary>
        public readonly List<RoutePoint> Points = new List<RoutePoint>();
        /// <summary>Human-readable reason when the road was rejected (empty when used).</summary>
        public string Note = string.Empty;

        public bool HasPolyline => Points.Count >= 2;

        /// <summary>Authored edges the route runs over, in travel order (empty off-road).</summary>
        public readonly List<string> EdgeIds = new List<string>();
        /// <summary>True when every edge of this road route has already been driven (§13.4).</summary>
        public bool RoadKnown;

        public void SetPoints(IEnumerable<RoutePoint> points)
        {
            Points.Clear();
            if (points == null) return;
            foreach (var p in points) Points.Add(p);
        }
    }

    /// <summary>
    /// §13.4 map pathing, engine-free: decides whether a journey should follow the
    /// authored mainland road network or be shown as a straight dashed estimate, and
    /// produces the polyline the map draws.
    ///
    /// Rules, in order:
    ///   1. no graph, or an endpoint more than <see cref="MaxSnapMeters"/> from any
    ///      node → off-road estimate (the network is not nearby, so a "road route"
    ///      would be a lie);
    ///   2. no legal path for the band / tide / infrastructure set → off-road;
    ///   3. a road that is more than <see cref="MaxRoadDetourRatio"/> times the
    ///      off-road distance → off-road, because driving three sides of a square is
    ///      not the useful route;
    ///   4. access legs that are more than <see cref="MaxAccessShare"/> of the whole
    ///      route → off-road, because the road is not serving the trip;
    ///   5. a trip shorter than <see cref="MinRoadTripMeters"/> → off-road, because a
    ///      short hop across open ground is not a route;
    ///   6. otherwise the road wins: access leg + authored route + access leg.
    /// </summary>
    public static class RoutePlanner
    {
        /// <summary>How far from a node an endpoint may be and still use the network.</summary>
        public const float MaxSnapMeters = 400f;
        /// <summary>Off-road straight-line detour allowance (matches the text estimate).</summary>
        public const float OffRoadDetourFactor = 1.3f;
        /// <summary>A road longer than this multiple of the off-road estimate is not worth showing.</summary>
        public const float MaxRoadDetourRatio = 2.2f;
        /// <summary>
        /// Access legs may not be more than this share of the route: if half the journey is
        /// off-road, the road is not serving the trip (a 200 m hop that snaps to a road
        /// 400 m away is not a "route by road").
        /// </summary>
        public const float MaxAccessShare = 0.5f;
        /// <summary>
        /// Trips shorter than this are not routed to the network at all: a sub-600 m hop is
        /// a straight drive across open ground, and pinning it to a road that leaves and
        /// rejoins would make the map look more certain than the terrain is.
        /// </summary>
        public const float MinRoadTripMeters = 600f;

        public static RouteEstimate Plan(
            MainlandRouteGraph graph,
            float fromX, float fromZ,
            float toX, float toZ,
            CapabilityBand maxBand = CapabilityBand.Technical,
            WetlandWaterState waterState = WetlandWaterState.LowWater,
            ISet<string> unlockedInfrastructure = null,
            float wadingCeilingMeters = 0.55f,
            RouteKnowledge knowledge = null)
        {
            float straight = Distance(fromX, fromZ, toX, toZ);
            var estimate = new RouteEstimate
            {
                StraightMeters = straight,
                OffRoadMeters = straight * OffRoadDetourFactor,
                Meters = straight * OffRoadDetourFactor,
                HasRoad = false,
            };
            estimate.SetPoints(Line(fromX, fromZ, toX, toZ));

            if (graph == null || graph.Nodes.Count == 0)
            {
                estimate.Note = "no road network";
                return estimate;
            }

            if (straight < MinRoadTripMeters)
            {
                estimate.Note = "too short a trip to need a road";
                return estimate;
            }

            if (!TryNearestNode(graph, fromX, fromZ, out string fromId, out float fromSnap) ||
                !TryNearestNode(graph, toX, toZ, out string toId, out float toSnap))
            {
                estimate.Note = "no route node within snap range";
                return estimate;
            }
            if (fromSnap > MaxSnapMeters || toSnap > MaxSnapMeters)
            {
                estimate.Note = "endpoint beyond the road network";
                return estimate;
            }

            var nodes = graph.ShortestPathNodes(fromId, toId, maxBand, waterState, unlockedInfrastructure, wadingCeilingMeters);
            if (nodes.Count < 2)
            {
                estimate.Note = "no legal route for this capability band / tide";
                return estimate;
            }

            // Access leg + authored edges + access leg. The distance is accumulated
            // along the drawn polyline (the authored waypoints, not node-to-node
            // chords) so the number and the picture cannot disagree.
            float road = 0f;
            var points = new List<RoutePoint>();
            float lastX = fromX, lastZ = fromZ;
            Append(ref road, points, ref lastX, ref lastZ, fromX, fromZ);
            var edgeIds = new List<string>();
            for (int i = 1; i < nodes.Count; i++)
            {
                var edge = graph.EdgeGeometry(nodes[i - 1], nodes[i], out string edgeId, maxBand, waterState,
                    unlockedInfrastructure, wadingCeilingMeters);
                if (edge == null || edge.Count == 0) continue;
                edgeIds.Add(edgeId);
                for (int w = 0; w < edge.Count; w++)
                    Append(ref road, points, ref lastX, ref lastZ, edge[w].x, edge[w].z);
            }
            Append(ref road, points, ref lastX, ref lastZ, toX, toZ);

            if (road > estimate.OffRoadMeters * MaxRoadDetourRatio || road <= 0f)
            {
                estimate.Note = "authored route detours too far";
                return estimate;
            }
            if (fromSnap + toSnap > road * MaxAccessShare)
            {
                estimate.Note = "road is too far from the ends to serve this trip";
                return estimate;
            }

            estimate.HasRoad = true;
            estimate.RoadMeters = road;
            estimate.Meters = road;
            estimate.FromNodeId = fromId;
            estimate.ToNodeId = toId;
            estimate.Note = string.Empty;
            estimate.EdgeIds.AddRange(edgeIds);
            estimate.RoadKnown = knowledge != null && knowledge.KnowsAll(edgeIds);
            estimate.SetPoints(points);
            return estimate;
        }

        /// <summary>Nearest authored node to a point; false when the graph has none.</summary>
        public static bool TryNearestNode(MainlandRouteGraph graph, float x, float z, out string id, out float meters)
        {
            id = string.Empty;
            meters = float.PositiveInfinity;
            if (graph == null) return false;
            var nodes = graph.Nodes;
            for (int i = 0; i < nodes.Count; i++)
            {
                float d = Distance(x, z, nodes[i].x, nodes[i].z);
                if (d >= meters) continue;
                meters = d;
                id = nodes[i].id;
            }
            return !string.IsNullOrEmpty(id);
        }

        /// <summary>Adds a point to the drawn route unless it repeats the previous one.</summary>
        static void Append(ref float road, List<RoutePoint> points, ref float lastX, ref float lastZ, float x, float z)
        {
            float d = Distance(lastX, lastZ, x, z);
            if (points.Count > 0 && d < 0.01f) return;
            road += d;
            points.Add(new RoutePoint(x, z));
            lastX = x;
            lastZ = z;
        }

        static IEnumerable<RoutePoint> Line(float ax, float az, float bx, float bz)
        {
            yield return new RoutePoint(ax, az);
            yield return new RoutePoint(bx, bz);
        }

        public static float Distance(float ax, float az, float bx, float bz)
        {
            float dx = bx - ax, dz = bz - az;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }
    }
}
