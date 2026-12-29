using System;
using System.Collections.Generic;
using Wayfinder.Core;

namespace Wayfinder.Presentation
{
    public enum ForestSceneryKind
    {
        Pine,
        Boulder,
        /// <summary>Near-layer ground dressing: fallen logs, stumps and small rocks.</summary>
        GroundLog,
        /// <summary>Far-layer treeline silhouette that frames the slice from outside.</summary>
        TreelineSilhouette
    }

    public readonly struct ForestSceneryKeepout
    {
        public readonly float X;
        public readonly float Z;
        public readonly float RadiusMeters;

        public ForestSceneryKeepout(float x, float z, float radiusMeters)
        {
            if (radiusMeters < 0f) throw new ArgumentOutOfRangeException(nameof(radiusMeters));
            X = x;
            Z = z;
            RadiusMeters = radiusMeters;
        }
    }

    public readonly struct ForestSceneryRoute
    {
        public readonly float StartX;
        public readonly float StartZ;
        public readonly float EndX;
        public readonly float EndZ;
        public readonly float ClearanceMeters;

        public ForestSceneryRoute(float startX, float startZ, float endX, float endZ, float clearanceMeters)
        {
            if (clearanceMeters < 0f) throw new ArgumentOutOfRangeException(nameof(clearanceMeters));
            StartX = startX;
            StartZ = startZ;
            EndX = endX;
            EndZ = endZ;
            ClearanceMeters = clearanceMeters;
        }
    }

    public readonly struct ForestSceneryPlacement
    {
        public readonly ForestSceneryKind Kind;
        public readonly float X;
        public readonly float Y;
        public readonly float Z;
        public readonly float YawDegrees;
        public readonly float Scale;

        public ForestSceneryPlacement(ForestSceneryKind kind, float x, float y, float z, float yawDegrees, float scale)
        {
            Kind = kind;
            X = x;
            Y = y;
            Z = z;
            YawDegrees = yawDegrees;
            Scale = scale;
        }
    }

    /// <summary>Seeded, non-interactive dressing for the playable forest slice.</summary>
    public static class ForestSceneryPlanner
    {
        public const float BoundaryMarginMeters = 20f;
        public const float MinimumPineSpacingMeters = 22f;
        public const float MinimumBoulderSpacingMeters = 12f;
        public const float MinimumPineBoulderSpacingMeters = 14f;
        /// <summary>Ground dressing may sit closer together than trees (logs, stumps, stones).</summary>
        public const float MinimumGroundDetailSpacingMeters = 7f;
        /// <summary>Treeline silhouettes sit this far inside the authored bound so they frame the pines.</summary>
        public const float TreelineInsetMeters = 8f;
        /// <summary>Treeline ring spacing (one every few metres of perimeter).</summary>
        public const float MinimumTreelineSpacingMeters = 13f;
        const int AttemptsPerPlacement = 48;

        /// <summary>
        /// Seeds the slice's non-interactive dressing. Everything is cleared of
        /// the gameplay routes/keepouts exactly as before (prompt 2), and the
        /// optional layers default to zero so existing callers and their
        /// placement order stay bit-identical.
        /// </summary>
        /// <param name="sampleHeightY">Optional terrain height query: when supplied,
        /// every instance sits flush on the ground instead of at y = 0
        /// (ISS-014). Null keeps the flat-ground behaviour used by the tests.</param>
        /// <param name="groundDetailCount">Fallen logs/stumps/small rocks in the near layer.</param>
        /// <param name="treelineCount">Far treeline silhouettes around the boundary ring.</param>
        public static List<ForestSceneryPlacement> Plan(
            float minX,
            float minZ,
            float maxX,
            float maxZ,
            ulong seed,
            int pineCount,
            int boulderCount,
            IReadOnlyList<ForestSceneryRoute> clearRoutes,
            IReadOnlyList<ForestSceneryKeepout> keepouts,
            Func<float, float, float> sampleHeightY = null,
            int groundDetailCount = 0,
            int treelineCount = 0)
        {
            if (maxX - minX <= BoundaryMarginMeters * 2f)
                throw new ArgumentOutOfRangeException(nameof(maxX), "Scenery area is too narrow.");
            if (maxZ - minZ <= BoundaryMarginMeters * 2f)
                throw new ArgumentOutOfRangeException(nameof(maxZ), "Scenery area is too short.");
            if (pineCount < 0) throw new ArgumentOutOfRangeException(nameof(pineCount));
            if (boulderCount < 0) throw new ArgumentOutOfRangeException(nameof(boulderCount));
            if (groundDetailCount < 0) throw new ArgumentOutOfRangeException(nameof(groundDetailCount));
            if (treelineCount < 0) throw new ArgumentOutOfRangeException(nameof(treelineCount));

            var placements = new List<ForestSceneryPlacement>(pineCount + boulderCount + groundDetailCount + treelineCount);
            AddKind(ForestSceneryKind.Pine, pineCount, 0x70696E65ul);
            AddKind(ForestSceneryKind.Boulder, boulderCount, 0x726F636Bul);
            AddKind(ForestSceneryKind.GroundLog, groundDetailCount, 0x6C6F6773ul);
            AddTreeline(treelineCount);
            return placements;

            void AddTreeline(int count)
            {
                if (count <= 0) return;
                float inset = Math.Min(TreelineInsetMeters, (maxX - minX) * 0.25f);
                float ringMinX = minX + inset, ringMaxX = maxX - inset;
                float ringMinZ = minZ + inset, ringMaxZ = maxZ - inset;
                ulong ringSeed = seed ^ 0x73696C68ul;
                int placed = 0;
                for (int index = 0; index < count && placed < count; index++)
                {
                    for (int attempt = 0; attempt < AttemptsPerPlacement; attempt++)
                    {
                        var random = new StableRandom(StableHash.CandidateSeed(ringSeed, index * AttemptsPerPlacement + attempt));
                        // Walk the perimeter so the silhouettes ring the slice
                        // instead of clustering in one corner.
                        float t = random.Range(0f, 1f);
                        float perimeter = 2f * ((ringMaxX - ringMinX) + (ringMaxZ - ringMinZ));
                        float walk = t * perimeter;
                        float x, z;
                        float width = ringMaxX - ringMinX;
                        float depth = ringMaxZ - ringMinZ;
                        if (walk < width) { x = ringMinX + walk; z = ringMinZ; }
                        else if (walk < width + depth) { x = ringMaxX; z = ringMinZ + (walk - width); }
                        else if (walk < 2f * width + depth) { x = ringMaxX - (walk - width - depth); z = ringMaxZ; }
                        else { x = ringMinX; z = ringMaxZ - (walk - 2f * width - depth); }
                        x += random.Range(-5f, 5f);
                        z += random.Range(-5f, 5f);

                        if (IsBlocked(x, z, ForestSceneryKind.TreelineSilhouette, clearRoutes, keepouts,
                                placements, MinimumTreelineSpacingMeters))
                            continue;

                        float y = sampleHeightY != null ? sampleHeightY(x, z) : 0f;
                        placements.Add(new ForestSceneryPlacement(ForestSceneryKind.TreelineSilhouette,
                            x, y, z, random.Range(0f, 360f), random.Range(1.5f, 2.3f)));
                        placed++;
                        break;
                    }
                }
            }

            void AddKind(ForestSceneryKind kind, int count, ulong layerSeed)
            {
                float minSpacing = kind == ForestSceneryKind.Pine
                    ? MinimumPineSpacingMeters
                    : (kind == ForestSceneryKind.GroundLog
                        ? MinimumGroundDetailSpacingMeters
                        : MinimumBoulderSpacingMeters);
                float minScale = kind == ForestSceneryKind.Pine ? 0.8f : (kind == ForestSceneryKind.GroundLog ? 0.45f : 0.75f);
                float maxScale = kind == ForestSceneryKind.Pine ? 1.35f : (kind == ForestSceneryKind.GroundLog ? 1.05f : 1.4f);
                ulong kindSeed = seed ^ layerSeed;

                for (int index = 0; index < count; index++)
                {
                    for (int attempt = 0; attempt < AttemptsPerPlacement; attempt++)
                    {
                        ulong candidateSeed = StableHash.CandidateSeed(kindSeed, index * AttemptsPerPlacement + attempt);
                        var random = new StableRandom(candidateSeed);
                        float x = random.Range(minX + BoundaryMarginMeters, maxX - BoundaryMarginMeters);
                        float z = random.Range(minZ + BoundaryMarginMeters, maxZ - BoundaryMarginMeters);
                        if (IsBlocked(x, z, kind, clearRoutes, keepouts, placements, minSpacing))
                            continue;

                        float y = sampleHeightY != null ? sampleHeightY(x, z) : 0f;
                        placements.Add(new ForestSceneryPlacement(kind, x, y, z,
                            random.Range(0f, 360f), random.Range(minScale, maxScale)));
                        break;
                    }
                }
            }
        }

        static bool IsBlocked(
            float x,
            float z,
            ForestSceneryKind kind,
            IReadOnlyList<ForestSceneryRoute> clearRoutes,
            IReadOnlyList<ForestSceneryKeepout> keepouts,
            List<ForestSceneryPlacement> placements,
            float minSpacing)
        {
            if (clearRoutes != null)
                for (int i = 0; i < clearRoutes.Count; i++)
                {
                    var route = clearRoutes[i];
                    float clearance = route.ClearanceMeters;
                    if (DistanceToSegmentSquared(x, z, route.StartX, route.StartZ, route.EndX, route.EndZ) <
                        clearance * clearance)
                        return true;
                }

            if (keepouts != null)
                for (int i = 0; i < keepouts.Count; i++)
                {
                    var keepout = keepouts[i];
                    float dx = x - keepout.X, dz = z - keepout.Z;
                    if (dx * dx + dz * dz < keepout.RadiusMeters * keepout.RadiusMeters)
                        return true;
                }

            for (int i = 0; i < placements.Count; i++)
            {
                var existing = placements[i];
                float dx = x - existing.X, dz = z - existing.Z;
                float pairSpacing = minSpacing;
                if (kind == ForestSceneryKind.Pine && existing.Kind == ForestSceneryKind.Pine)
                    pairSpacing = MinimumPineSpacingMeters;
                else if (kind == ForestSceneryKind.GroundLog && existing.Kind == ForestSceneryKind.GroundLog)
                    pairSpacing = MinimumGroundDetailSpacingMeters;
                else if (kind == ForestSceneryKind.TreelineSilhouette &&
                         existing.Kind == ForestSceneryKind.TreelineSilhouette)
                    pairSpacing = MinimumTreelineSpacingMeters;
                else if (kind != existing.Kind)
                    pairSpacing = MinimumPineBoulderSpacingMeters;
                if (dx * dx + dz * dz < pairSpacing * pairSpacing)
                    return true;
            }
            return false;
        }

        static float DistanceToSegmentSquared(float x, float z, float ax, float az, float bx, float bz)
        {
            float dx = bx - ax, dz = bz - az;
            float lengthSquared = dx * dx + dz * dz;
            if (lengthSquared <= 0.0001f)
            {
                float px = x - ax, pz = z - az;
                return px * px + pz * pz;
            }

            float t = ((x - ax) * dx + (z - az) * dz) / lengthSquared;
            t = Math.Max(0f, Math.Min(1f, t));
            float qx = ax + t * dx, qz = az + t * dz;
            float ex = x - qx, ez = z - qz;
            return ex * ex + ez * ez;
        }
    }
}
