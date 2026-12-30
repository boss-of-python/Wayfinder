using System;

namespace Wayfinder.World
{
    /// <summary>
    /// The authored road corridors, made available to the terrain function itself (Phase E2).
    /// <para>
    /// Phase E2 adds biome relief on top of the continental macro height so the mainland stops
    /// looking like one smooth blanket. Relief must not move the ground under an authored road: the
    /// waypoint heights, grades and clearances in <c>Content/routes.json</c> were authored against the
    /// pre-relief surface, and Q07/the relay routes are contractual. So relief fades to zero inside
    /// <see cref="FullReliefMeters"/> of a road edge and reaches full strength beyond
    /// <see cref="GradedEdgeMeters"/>: the road surface is bit-identical to what it was, while the
    /// ground either side grows ridges, mesas and hollows.
    /// </para>
    /// <para>
    /// This is deliberately explicit binding rather than hidden global magic: whatever loads the
    /// authored <see cref="MainlandRouteGraph"/> calls <see cref="Bind"/> before any terrain is baked,
    /// so heights are deterministic for a given binding. With nothing bound the relief is ungraded,
    /// which is what unit tests that only care about relief shape use.
    /// </para>
    /// Engine-free (Wayfinder.World only depends on Wayfinder.Core).
    /// </summary>
    public static class TerrainCorridors
    {
        /// <summary>Inside this distance of a road edge the relief is exactly zero (metres).</summary>
        public const float FullReliefMeters = 20f;

        /// <summary>Beyond this distance from a road edge the relief is at full strength (metres).</summary>
        public const float GradedEdgeMeters = 95f;

        static MainlandRouteGraph _routes;

        /// <summary>True once an authored route network has been bound as the terrain corridor source.</summary>
        public static bool IsBound => _routes != null;

        /// <summary>Number of edges in the bound network (0 when unbound) — a cheap "is this the real world" probe.</summary>
        public static int BoundEdgeCount => _routes?.Polylines?.Count ?? 0;

        /// <summary>Binds the authored route network. Call before baking terrain; later calls replace it.</summary>
        public static void Bind(MainlandRouteGraph routes) => _routes = routes;

        /// <summary>Drops the binding, returning the heightfield to ungraded relief.</summary>
        public static void Reset() => _routes = null;

        /// <summary>Distance to the nearest authored road edge in metres, or +∞ when unbound.</summary>
        public static float DistanceToRoadEdgeMeters(float x, float z) =>
            _routes == null ? float.PositiveInfinity : _routes.DistanceToRoadEdgeMetersWide(x, z);

        /// <summary>
        /// Relief multiplier in [0, 1]: 0 on and immediately beside an authored road, ramping to 1
        /// by <see cref="GradedEdgeMeters"/>. Returns 1 when unbound (nothing to protect).
        /// </summary>
        public static float ReliefFade(float x, float z)
        {
            if (_routes == null) return 1f;
            float d = _routes.DistanceToRoadEdgeMetersWide(x, z);
            if (d <= FullReliefMeters) return 0f;
            if (d >= GradedEdgeMeters) return 1f;
            float t = (d - FullReliefMeters) / (GradedEdgeMeters - FullReliefMeters);
            return t * t * (3f - 2f * t);
        }
    }
}
