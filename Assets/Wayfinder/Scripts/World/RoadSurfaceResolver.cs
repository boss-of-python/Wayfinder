using System;
using Wayfinder.Core;

namespace Wayfinder.World
{
    /// <summary>
    /// Phase E4 (A3): the grip a streamed chunk's ground actually deserves.
    /// <para>
    /// Every 256 m chunk used to carry one <c>SurfaceLabel</c> picked from its biome, so an authored road,
    /// the shoulder beside it and the mud a kilometre off it all had the same <see cref="SurfaceType"/>. This
    /// resolves the answer per contact point instead: inside the authored corridor the rig is on the road
    /// surface for that biome, outside it the biome's off-road ground, and a hazard volume (deep mud, water)
    /// still wins because the caller only asks when no hazard label was hit.
    /// </para>
    /// Engine-free: the only inputs are a position, a biome and the distance to the road edge.
    /// </summary>
    public static class RoadSurfaceResolver
    {
        /// <summary>
        /// How far from an authored road edge still counts as road. The corridors are ~12 m wide, so half a
        /// road plus a little shoulder.
        /// </summary>
        public const float RoadHalfWidthMeters = 6f;

        /// <summary>Extra shoulder width that keeps the road surface but is not painted as road.</summary>
        public const float ShoulderWidthMeters = 3f;

        /// <summary>The authored road surface for a biome.</summary>
        public static SurfaceType RoadSurfaceFor(WorldBiome biome)
        {
            switch (biome)
            {
                case WorldBiome.City: return SurfaceType.IntactAsphalt;      // Meridian Ruins kept its tarmac
                case WorldBiome.Highlands: return SurfaceType.PackedSnow;    // Frostline roads are ploughed snow
                default: return SurfaceType.Gravel;                          // forest / canyon / wetlands tracks
            }
        }

        /// <summary>The ground off the road, which is what the chunk has always been labelled with.</summary>
        public static SurfaceType OffRoadSurfaceFor(WorldBiome biome)
        {
            switch (biome)
            {
                case WorldBiome.Wetlands: return SurfaceType.ShallowMud;
                case WorldBiome.Canyon: return SurfaceType.Sand;
                case WorldBiome.City: return SurfaceType.BrokenAsphalt;
                case WorldBiome.Highlands: return SurfaceType.Rock;   // off the ploughed road it is scree
                default: return SurfaceType.Grass;
            }
        }

        /// <summary>
        /// The surface at a point. <paramref name="distanceToRoadEdgeMeters"/> is the same quantity
        /// <c>WorldScatterSurface.DistanceToRoadEdgeMeters</c> reports; a non-finite distance (no route graph
        /// bound, or no road within the query limit) is honestly off-road rather than a guess.
        /// </summary>
        public static SurfaceType Resolve(float distanceToRoadEdgeMeters, WorldBiome biome)
        {
            float distance = distanceToRoadEdgeMeters;
            if (float.IsNaN(distance)) return OffRoadSurfaceFor(biome);
            return distance <= RoadHalfWidthMeters ? RoadSurfaceFor(biome) : OffRoadSurfaceFor(biome);
        }

        /// <summary>True when the point is on (or on the shoulder of) an authored road.</summary>
        public static bool IsOnRoad(float distanceToRoadEdgeMeters) =>
            !float.IsNaN(distanceToRoadEdgeMeters) &&
            distanceToRoadEdgeMeters <= RoadHalfWidthMeters + ShoulderWidthMeters;

        /// <summary>
        /// True when a surface is a hazard that must beat the road answer — the rig is in standing water or
        /// deep mud, which no tarmac underneath can make up for.
        /// </summary>
        public static bool IsHazardSurface(SurfaceType surface) =>
            surface == SurfaceType.DeepMud || surface == SurfaceType.ShallowMud || surface == SurfaceType.Ice;

        /// <summary>
        /// The single call the physics rig makes: a hazard label wins, otherwise the road/off-road answer for
        /// the biome at this point. <paramref name="hasHazardLabel"/> is whether the wheel hit a volume that
        /// already declared its own surface.
        /// </summary>
        public static SurfaceType ResolveForWheel(bool hasHazardLabel, SurfaceType hazardSurface,
            float distanceToRoadEdgeMeters, WorldBiome biome) =>
            hasHazardLabel && IsHazardSurface(hazardSurface)
                ? hazardSurface
                : Resolve(distanceToRoadEdgeMeters, biome);
    }
}
