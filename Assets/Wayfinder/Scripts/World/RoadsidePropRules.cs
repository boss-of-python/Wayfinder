using System;
using System.Collections.Generic;
using Wayfinder.Core;

namespace Wayfinder.World
{
    /// <summary>What a roadside detail is. Three kinds, each a primitive the instanced view already owns.</summary>
    public enum RoadsidePropKind
    {
        /// <summary>A leaning wooden trail marker post, weathered grey-green.</summary>
        TrailPost = 0,
        /// <summary>A stacked stone cairn where the road crosses a shoulder or a pass.</summary>
        Cairn = 1,
        /// <summary>A fallen, mossy length of deadwood half off the verge.</summary>
        Deadwood = 2,
    }

    /// <summary>One roadside detail, fully determined by its seed.</summary>
    public readonly struct RoadsideProp
    {
        public readonly RoadsidePropKind Kind;
        public readonly float X;
        public readonly float Z;
        public readonly float YawDegrees;
        public readonly float Scale;
        /// <summary>How far the base is pushed into the ground so nothing hovers on a slope.</summary>
        public readonly float SinkMeters;
        public readonly float TintR;
        public readonly float TintG;
        public readonly float TintB;
        /// <summary>Which authored route this prop belongs to, for debugging.</summary>
        public readonly int RouteIndex;

        public RoadsideProp(RoadsidePropKind kind, float x, float z, float yawDegrees, float scale,
            float sinkMeters, float tintR, float tintG, float tintB, int routeIndex)
        {
            Kind = kind;
            X = x;
            Z = z;
            YawDegrees = yawDegrees;
            Scale = scale;
            SinkMeters = sinkMeters;
            TintR = tintR;
            TintG = tintG;
            TintB = tintB;
            RouteIndex = routeIndex;
        }
    }

    /// <summary>
    /// Phase I5, part B: the road tells you where you are.
    ///
    /// <para>
    /// The forest is dense and the corridor is clear, which leaves an empty verge — the least convincing part of any
    /// driving world. This planner dresses that verge with the three things a real trail actually has: marker posts
    /// at the turns, stone cairns where the ground turns to rock, and mossy deadwood half pushed off the track. It is
    /// deterministic, engine-free and — the point of the whole design — <b>adds no colliders</b>: every prop is
    /// instanced geometry, so a verge full of timber cannot change how the rig drives over it.
    /// </para>
    /// <para>
    /// The authored constants mirror <see cref="ForestDensityRules"/> deliberately: the 8 m corridor is the same
    /// corridor, and the 0.15–0.30 m sink is the same sink. LEVEL 0–2 field no props at all.
    /// </para>
    /// </summary>
    public static class RoadsidePropRules
    {
        /// <summary>Lowest LEVEL whose verge is dressed.</summary>
        public const int MinimumLevel = 3;

        /// <summary>Metres between props along a route on a phone (a prop every 34 m is already a lot of walking).</summary>
        public const float MobileSpacingMeters = 34f;
        /// <summary>Metres between props along a route on a desktop.</summary>
        public const float DesktopSpacingMeters = 22f;

        /// <summary>Closest a prop may sit to a route centreline: the 8 m driving corridor, plus a metre of verge.</summary>
        public const float MinimumOffsetMeters = 9f;
        /// <summary>Furthest out a prop may sit before it is just another piece of forest.</summary>
        public const float MaximumOffsetMeters = 15f;

        /// <summary>Shallowest sink (metres), matching the trees.</summary>
        public const float MinSinkMeters = 0.15f;
        /// <summary>Deepest sink (metres).</summary>
        public const float MaxSinkMeters = 0.30f;
        /// <summary>Deterministic ±8 % earth-tone variation, matching the groves.</summary>
        public const float TintVariation = 0.08f;

        static readonly float[] PostTint = { 0.40f, 0.36f, 0.29f };
        static readonly float[] CairnTint = { 0.46f, 0.45f, 0.42f };
        static readonly float[] DeadwoodTint = { 0.35f, 0.31f, 0.24f };

        /// <summary>True when this LEVEL gets roadside dressing.</summary>
        public static bool ActiveAtLevel(int level) => level >= MinimumLevel;

        /// <summary>Metres between props for the platform.</summary>
        public static float SpacingMeters(bool desktop) => desktop ? DesktopSpacingMeters : MobileSpacingMeters;

        /// <summary>
        /// The kind of prop a route of this biome should carry at a given step. Forest trails are marked and full of
        /// deadwood, highland passes and canyon washes are cairn country, and the wetlands are all driftwood.
        /// </summary>
        public static RoadsidePropKind KindFor(WorldBiome biome, ulong seed, int index)
        {
            var random = new StableRandom(StableHash.CandidateSeed(seed ^ 0x52505344UL, index));
            var pick = random.NextFloat();
            switch (biome)
            {
                case WorldBiome.Highlands:
                    return pick < 0.62f ? RoadsidePropKind.Cairn : RoadsidePropKind.TrailPost;
                case WorldBiome.Canyon:
                    return pick < 0.55f ? RoadsidePropKind.Cairn : RoadsidePropKind.Deadwood;
                case WorldBiome.Wetlands:
                    return pick < 0.55f ? RoadsidePropKind.Deadwood : RoadsidePropKind.TrailPost;
                case WorldBiome.City:
                    return RoadsidePropKind.TrailPost;
                default:
                    return pick < 0.45f ? RoadsidePropKind.TrailPost
                        : pick < 0.75f ? RoadsidePropKind.Deadwood
                        : RoadsidePropKind.Cairn;
            }
        }

        /// <summary>
        /// Plans the props for one set of routes. <paramref name="sampleSlopeDegrees"/> may be null (flat ground) and
        /// drives the sink depth; <paramref name="keepouts"/> keeps pads and anchors clear exactly like the groves.
        /// </summary>
        public static List<RoadsideProp> Plan(IReadOnlyList<GroveClearRoute> routes,
            IReadOnlyList<GroveKeepout> keepouts, WorldBiome biome, bool desktop, ulong seed, int level)
        {
            var plan = new List<RoadsideProp>(64);
            if (routes == null || routes.Count == 0) return plan;
            if (!ActiveAtLevel(level)) return plan;

            float spacing = SpacingMeters(desktop);
            for (int routeIndex = 0; routeIndex < routes.Count; routeIndex++)
            {
                var route = routes[routeIndex];
                float dx = route.EndX - route.StartX;
                float dz = route.EndZ - route.StartZ;
                float length = (float)Math.Sqrt(dx * dx + dz * dz);
                if (length < spacing * 0.75f) continue;
                float dirX = dx / length;
                float dirZ = dz / length;
                // The normal in the XZ plane: props sit on both shoulders, alternating.
                float normalX = -dirZ;
                float normalZ = dirX;

                int steps = (int)Math.Floor(length / spacing);
                for (int step = 0; step < steps; step++)
                {
                    var random = new StableRandom(StableHash.CandidateSeed(
                        seed ^ 0x52505200UL, routeIndex * 512 + step));
                    float along = (step + 0.5f) * spacing + random.Range(-spacing * 0.18f, spacing * 0.18f);
                    float side = (step & 1) == 0 ? 1f : -1f;
                    float offset = random.Range(MinimumOffsetMeters, MaximumOffsetMeters);
                    float x = route.StartX + dirX * along + normalX * offset * side;
                    float z = route.StartZ + dirZ * along + normalZ * offset * side;

                    if (Blocked(x, z, keepouts)) continue;

                    var kind = KindFor(biome, seed, routeIndex * 512 + step);
                    float scale = kind == RoadsidePropKind.Deadwood
                        ? random.Range(0.85f, 1.35f)
                        : random.Range(0.8f, 1.2f);
                    float sink = MathUtil.Clamp(MinSinkMeters + (MaxSinkMeters - MinSinkMeters) * random.Range(0f, 1f),
                        MinSinkMeters, MaxSinkMeters);
                    ToneFor(kind, out float baseR, out float baseG, out float baseB);
                    float luminance = 1f + random.Range(-TintVariation, TintVariation);
                    float warm = random.Range(-TintVariation * 0.6f, TintVariation * 0.6f);
                    plan.Add(new RoadsideProp(kind, x, z, random.Range(0f, 360f), scale, sink,
                        MathUtil.Clamp01(baseR * MathUtil.Clamp(luminance * (1f + warm), 1f - TintVariation,
                            1f + TintVariation)),
                        MathUtil.Clamp01(baseG * MathUtil.Clamp(luminance, 1f - TintVariation, 1f + TintVariation)),
                        MathUtil.Clamp01(baseB * MathUtil.Clamp(luminance * (1f - warm), 1f - TintVariation,
                            1f + TintVariation)),
                        routeIndex));
                }
            }
            return plan;
        }

        /// <summary>The authored base tone of a prop kind.</summary>
        public static void ToneFor(RoadsidePropKind kind, out float red, out float green, out float blue)
        {
            float[] tone = kind == RoadsidePropKind.Cairn ? CairnTint
                : kind == RoadsidePropKind.Deadwood ? DeadwoodTint : PostTint;
            red = tone[0];
            green = tone[1];
            blue = tone[2];
        }

        /// <summary>How many instances of one kind a plan holds (cheap, allocation-free).</summary>
        public static int CountOf(List<RoadsideProp> plan, RoadsidePropKind kind)
        {
            if (plan == null) return 0;
            int count = 0;
            for (int i = 0; i < plan.Count; i++)
                if (plan[i].Kind == kind) count++;
            return count;
        }

        /// <summary>True when a reserved pad covers this point.</summary>
        static bool Blocked(float x, float z, IReadOnlyList<GroveKeepout> keepouts)
        {
            if (keepouts == null) return false;
            for (int i = 0; i < keepouts.Count; i++)
            {
                var keepout = keepouts[i];
                float dx = x - keepout.X, dz = z - keepout.Z;
                if (dx * dx + dz * dz < keepout.RadiusMeters * keepout.RadiusMeters) return true;
            }
            return false;
        }
    }
}
