using System;
using System.Collections.Generic;
using Wayfinder.Core;
using Wayfinder.World;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// The trees that frame the first thirty seconds of the game.
    ///
    /// <para>
    /// BUG 6 on the Moto G45: the expedition started in a bare clearing — grass, sky, and two magenta pines on the
    /// horizon. The vertical slice did build 420 pines, but its spawn keep-out was a 42 m no-planting disc around
    /// the garage (the same disc the fleet showcase uses), so the camera began inside the only treeless hole in the
    /// forest, and the pines that were visible were drawn with a shader the phone could not compile.
    /// </para>
    ///
    /// <para>
    /// This planner is the honest fix for the first half: a deterministic ring of trees between
    /// <see cref="InnerRadiusMeters"/> and <see cref="OuterRadiusMeters"/> from the spawn point, never closer than
    /// <see cref="RoadClearanceMeters"/> to a route centreline (the road must still be drivable and readable), never
    /// inside a keep-out pad, and spread with a golden-angle spiral so it reads as a forest and not as a hedge. It is
    /// engine-free: the caller supplies the road-distance and ground-height queries, and the headless tests assert
    /// the ring, the clearance and the determinism.
    /// </para>
    /// </summary>
    public static class SpawnForestRules
    {
        /// <summary>No tree is planted closer to the spawn than this: the rig needs a place to stand.</summary>
        public const float InnerRadiusMeters = 12f;
        /// <summary>Trees are planted out to here; past it the ordinary grove plan takes over.</summary>
        public const float OuterRadiusMeters = 90f;
        /// <summary>The road corridor the spawn grove must leave clear.</summary>
        public const float RoadClearanceMeters = 8f;
        /// <summary>The spawn keep-out the rest of the scenery may use: the clearing the rig parks in.</summary>
        public const float ClearRadiusMeters = 12f;
        /// <summary>Trees a phone gets in the spawn ring.</summary>
        public const int MobileTrees = 48;
        /// <summary>Trees a desktop gets.</summary>
        public const int DesktopTrees = 96;
        /// <summary>Never plant fewer than this, whatever the level: a bare spawn is a bug, not a setting.</summary>
        public const int MinimumTrees = 40;
        /// <summary>Two spawn-ring trees are never closer than this to each other.</summary>
        public const float MinimumSpacingMeters = 6f;
        /// <summary>Attempts per tree before the slot is abandoned.</summary>
        public const int AttemptsPerTree = 24;
        /// <summary>Pines per boulder in the spawn ring.</summary>
        public const int PinesPerBoulder = 8;
        /// <summary>The pine scale range in the spawn ring: real conifers, a little varied.</summary>
        public const float MinScale = 0.85f;
        public const float MaxScale = 1.45f;

        /// <summary>How many trees the spawn ring carries at a fidelity level on a platform.</summary>
        public static int TreeCountFor(int level, bool mobile)
        {
            if (level < 1) return 0;
            int authored = mobile ? MobileTrees : DesktopTrees;
            if (level < 3) authored = Math.Max(MinimumTrees, authored * 2 / 3);
            return Math.Max(MinimumTrees, authored);
        }

        /// <summary>
        /// Plans the spawn ring. <paramref name="roadDistance"/> may be null (no route data: no clearance test);
        /// <paramref name="groundY"/> may be null (flat ground at y = 0). Same inputs, same trees.
        /// </summary>
        public static List<ForestSceneryPlacement> Plan(
            float centreX,
            float centreZ,
            ulong seed,
            int treeCount,
            Func<float, float, float> roadDistance,
            Func<float, float, float> groundY,
            IReadOnlyList<ForestSceneryKeepout> keepouts = null)
        {
            var placements = new List<ForestSceneryPlacement>(treeCount + treeCount / PinesPerBoulder);
            if (treeCount <= 0) return placements;

            var taken = new List<Spot>(treeCount);
            // The golden angle spreads successive samples evenly around the ring whatever the count is, which is
            // what keeps a 48-tree phone ring from clumping the way a random 48 would.
            const float goldenAngle = 2.39996323f;
            for (int i = 0; i < treeCount; i++)
            {
                ulong treeSeed = seed ^ (0x9E3779B97F4A7C15ul * (ulong)(i + 1));
                var random = new StableRandom(treeSeed);
                bool placed = false;
                for (int attempt = 0; attempt < AttemptsPerTree && !placed; attempt++)
                {
                    float angle = i * goldenAngle + random.NextFloat() * 0.6f;
                    // The radius walks outward with the index and jitters a little, so the ring has depth.
                    float t = treeCount <= 1 ? 0f : (float)i / (treeCount - 1);
                    float radius = InnerRadiusMeters + (OuterRadiusMeters - InnerRadiusMeters) *
                                   (0.15f + 0.85f * t) + random.NextFloat() * 12f;
                    if (radius > OuterRadiusMeters) radius = OuterRadiusMeters;
                    float x = centreX + (float)Math.Cos(angle) * radius;
                    float z = centreZ + (float)Math.Sin(angle) * radius;
                    if (x < 0f || z < 0f || x >= WorldConstants.WorldSizeMeters || z >= WorldConstants.WorldSizeMeters)
                        continue;
                    if (roadDistance != null && roadDistance(x, z) < RoadClearanceMeters) continue;
                    if (InsideKeepout(keepouts, x, z)) continue;
                    if (TooClose(taken, x, z, MinimumSpacingMeters)) continue;

                    taken.Add(new Spot(x, z));
                    float y = groundY != null ? groundY(x, z) : 0f;
                    float scale = MinScale + (MaxScale - MinScale) * random.NextFloat();
                    placements.Add(new ForestSceneryPlacement(ForestSceneryKind.Pine, x, y, z,
                        random.NextFloat() * 360f, scale));
                    placed = true;
                }
            }

            // A handful of boulders in the same ring: a forest floor is not only trunks.
            int boulders = treeCount / PinesPerBoulder;
            for (int i = 0; i < boulders; i++)
            {
                var random = new StableRandom(seed ^ 0xB0B0B0B0ul ^ (ulong)(i + 1) * 7919ul);
                for (int attempt = 0; attempt < AttemptsPerTree; attempt++)
                {
                    float angle = (i + 0.5f) * goldenAngle + random.NextFloat() * 1.2f;
                    float radius = InnerRadiusMeters + random.NextFloat() * (OuterRadiusMeters - InnerRadiusMeters);
                    float x = centreX + (float)Math.Cos(angle) * radius;
                    float z = centreZ + (float)Math.Sin(angle) * radius;
                    if (x < 0f || z < 0f || x >= WorldConstants.WorldSizeMeters || z >= WorldConstants.WorldSizeMeters)
                        continue;
                    if (roadDistance != null && roadDistance(x, z) < RoadClearanceMeters) continue;
                    if (InsideKeepout(keepouts, x, z)) continue;
                    if (TooClose(taken, x, z, MinimumSpacingMeters)) continue;
                    taken.Add(new Spot(x, z));
                    float y = groundY != null ? groundY(x, z) : 0f;
                    placements.Add(new ForestSceneryPlacement(ForestSceneryKind.Boulder, x, y, z,
                        random.NextFloat() * 360f, 0.6f + random.NextFloat() * 0.9f));
                    break;
                }
            }
            return placements;
        }

        /// <summary>A planted spot, kept so spacing can be enforced without an engine type.</summary>
        readonly struct Spot
        {
            public Spot(float x, float z)
            {
                X = x;
                Z = z;
            }

            public float X { get; }
            public float Z { get; }
        }

        /// <summary>True when a point lies inside any keep-out pad.</summary>
        public static bool InsideKeepout(IReadOnlyList<ForestSceneryKeepout> keepouts, float x, float z)
        {
            if (keepouts == null) return false;
            for (int i = 0; i < keepouts.Count; i++)
            {
                var pad = keepouts[i];
                float dx = x - pad.X;
                float dz = z - pad.Z;
                if (dx * dx + dz * dz < pad.RadiusMeters * pad.RadiusMeters) return true;
            }
            return false;
        }

        static bool TooClose(List<Spot> taken, float x, float z, float minimum)
        {
            float limit = minimum * minimum;
            for (int i = 0; i < taken.Count; i++)
            {
                float dx = taken[i].X - x;
                float dz = taken[i].Z - z;
                if (dx * dx + dz * dz < limit) return true;
            }
            return false;
        }

        /// <summary>How many tree placements sit inside the spawn ring — the number the guard test asserts.</summary>
        public static int TreesInRing(IReadOnlyList<ForestSceneryPlacement> placements, float centreX, float centreZ,
            float inner = InnerRadiusMeters, float outer = OuterRadiusMeters)
        {
            if (placements == null) return 0;
            int count = 0;
            for (int i = 0; i < placements.Count; i++)
            {
                var p = placements[i];
                if (p.Kind != ForestSceneryKind.Pine) continue;
                float dx = p.X - centreX;
                float dz = p.Z - centreZ;
                float distance = (float)Math.Sqrt(dx * dx + dz * dz);
                if (distance >= inner && distance <= outer) count++;
            }
            return count;
        }
    }
}
