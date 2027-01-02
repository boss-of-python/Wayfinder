using System;
using System.Collections.Generic;
using Wayfinder.Core;

namespace Wayfinder.World
{
    /// <summary>Which layer of the forest an instance belongs to. Ecology first, prop second.</summary>
    public enum ForestLayer
    {
        /// <summary>Tall canopy trees: the grove's structure.</summary>
        Canopy = 0,
        /// <summary>Mid-layer saplings: the grove's edge, taller than a shrub, thinner than a tree.</summary>
        Sapling = 1,
        /// <summary>Low shrubs and bushes tucked around the trunks.</summary>
        Shrub = 2,
        /// <summary>Grass and fern tufts at the roots and along the road shoulders.</summary>
        Ground = 3,
        /// <summary>Fallen mossy logs lying along the slope.</summary>
        FallenLog = 4,
        /// <summary>Weathered boulders breaking the treeline.</summary>
        Boulder = 5,
    }

    /// <summary>
    /// One placed piece of undergrowth or canopy. Fully determined by its seed, so a rebuild of the same chunk
    /// produces the same forest — which is what keeps the world from shuffling when the player turns around.
    /// </summary>
    public readonly struct ForestInstance
    {
        public readonly ForestLayer Layer;
        public readonly float X;
        public readonly float Y;
        public readonly float Z;
        public readonly float YawDegrees;
        public readonly float Scale;
        /// <summary>How far the base is pushed below the sampled ground height (0.15–0.30 m on a slope).</summary>
        public readonly float SinkMeters;
        /// <summary>±8 % deterministic earth-tone tint, applied per instance by the instanced shader.</summary>
        public readonly float TintR;
        public readonly float TintG;
        public readonly float TintB;
        /// <summary>The grove this instance belongs to (canopy clusters share one), for art debugging.</summary>
        public readonly int GroveIndex;

        public ForestInstance(ForestLayer layer, float x, float y, float z, float yawDegrees, float scale,
            float sinkMeters, float tintR, float tintG, float tintB, int groveIndex)
        {
            Layer = layer;
            X = x;
            Y = y;
            Z = z;
            YawDegrees = yawDegrees;
            Scale = scale;
            SinkMeters = sinkMeters;
            TintR = tintR;
            TintG = tintG;
            TintB = tintB;
            GroveIndex = groveIndex;
        }
    }

    /// <summary>A cleared route (road, trail, creek crossing) the groves must stay 8 m away from.</summary>
    public readonly struct GroveClearRoute
    {
        public readonly float StartX;
        public readonly float StartZ;
        public readonly float EndX;
        public readonly float EndZ;
        public readonly float ClearanceMeters;

        public GroveClearRoute(float startX, float startZ, float endX, float endZ, float clearanceMeters)
        {
            StartX = startX;
            StartZ = startZ;
            EndX = endX;
            EndZ = endZ;
            ClearanceMeters = clearanceMeters;
        }
    }

    /// <summary>A reserved gameplay pad (camp, POI, spawn socket) that no grove may grow over.</summary>
    public readonly struct GroveKeepout
    {
        public readonly float X;
        public readonly float Z;
        public readonly float RadiusMeters;

        public GroveKeepout(float x, float z, float radiusMeters)
        {
            X = x;
            Z = z;
            RadiusMeters = radiusMeters;
        }
    }

    /// <summary>
    /// Phase I2, part A: how dense the forest is, how far out it is dressed, and the two rules that stop a
    /// denser forest from becoming a worse one — an 8 m driving corridor and a base sunk into the slope.
    ///
    /// <para>
    /// The numbers are authored: <b>3.5×</b> the baseline planting on a Moto G45 inside <b>65 m</b>, and
    /// <b>6×</b> on an i5 laptop inside <b>110 m</b>, both from LEVEL 3. Everything beyond the near radius falls
    /// back to the authored 1× layer, because a tree 90 m away on a phone is eight pixels of silhouette and
    /// still costs a whole instance. Nothing here adds a collider: the extra undergrowth is instanced geometry,
    /// so a denser forest cannot change how the rig drives through it.
    /// </para>
    /// </summary>
    public static class ForestDensityRules
    {
        /// <summary>Lowest LEVEL that gets the dense, layered forest.</summary>
        public const int MinimumLevel = 3;

        /// <summary>Density multiplier inside the near radius on a phone.</summary>
        public const float MobileNearDensityMultiplier = 3.5f;
        /// <summary>Density multiplier inside the near radius on a desktop.</summary>
        public const float DesktopNearDensityMultiplier = 6f;
        /// <summary>Metres from the camera that the phone's dense band reaches.</summary>
        // BUG 5: the phone's playtest showed a sparse, empty-looking forest. The dense band reached 65 m on
        // mobile and 110 m on desktop; a treeline 65 m out is a smudge past the bonnet, so it now reaches 90 m on
        // a phone (thinned by MobileNearDensityMultiplier, not by distance) and 120 m on desktop — the 15..120 m
        // band the device report asked for, with the same 8 m road clearance the canopy already respects.
        public const float MobileNearRadiusMeters = 90f;
        /// <summary>Metres from the camera that the desktop's dense band reaches.</summary>
        public const float DesktopNearRadiusMeters = 120f;
        /// <summary>Hard clearance from the centreline of a road or route: the driving corridor stays clear.</summary>
        public const float RoadClearanceMeters = 8f;
        /// <summary>Shallowest sink of a trunk or boulder base into the terrain (metres).</summary>
        public const float MinSinkMeters = 0.15f;
        /// <summary>Deepest sink on the steepest slope the density rules will plant on (metres).</summary>
        public const float MaxSinkMeters = 0.30f;
        /// <summary>Steepest slope a canopy tree may be planted on, degrees.</summary>
        public const float MaxCanopySlopeDegrees = 30f;
        /// <summary>Deterministic per-instance tint variation, as a fraction (±8 %).</summary>
        public const float TintVariation = 0.08f;
        /// <summary>Instances one grove holds at 1×, before the platform multiplier.</summary>
        public const int BaseGroveSize = 5;
        /// <summary>Grove radius band, metres: dense in the middle, thinning to the edge.</summary>
        public const float MinGroveRadiusMeters = 6f;
        public const float MaxGroveRadiusMeters = 17f;
        /// <summary>Anything closer than this to a grove centre is a shrub, not a tree (roots need space).</summary>
        public const float ShrubRingFraction = 0.55f;

        /// <summary>Density multiplier at a LEVEL on a platform, with the LEVEL gate applied.</summary>
        /// <summary>How much of the authored grove a wetland carries: wet ground grows fast, but thinly.</summary>
        public const float WetlandsDensityScale = 0.85f;
        /// <summary>A highland pass is rock and scree with trees in the gullies — thinner, and more boulders.</summary>
        public const float HighlandsDensityScale = 0.72f;
        /// <summary>A city keeps street trees; it is not a wood.</summary>
        public const float CityDensityScale = 0.35f;
        /// <summary>Highlands carry this many times the authored boulders (a scree field, not a lawn).</summary>
        public const float HighlandsBoulderBias = 1.6f;
        /// <summary>Wetlands carry fewer boulders: silt and reeds, not rock.</summary>
        public const float WetlandsBoulderBias = 0.6f;

        /// <summary>
        /// Phase I5 biome density audit: the same grove plan, told what region it is planting. A forest is the
        /// authored count; every other biome is a fraction of it, so turning a corner into the highlands thins the
        /// canopy instead of looking like the forest was copy-pasted onto a mountain.
        /// </summary>
        public static float BiomeDensityScale(WorldBiome biome)
        {
            if (biome == WorldBiome.Highlands) return HighlandsDensityScale;
            if (biome == WorldBiome.Wetlands) return WetlandsDensityScale;
            if (biome == WorldBiome.City) return CityDensityScale;
            return 1f;
        }

        /// <summary>The boulder multiplier for a biome (rock in the hills, silt in the marsh).</summary>
        public static float BiomeBoulderBias(WorldBiome biome)
        {
            if (biome == WorldBiome.Highlands) return HighlandsBoulderBias;
            if (biome == WorldBiome.Wetlands) return WetlandsBoulderBias;
            return 1f;
        }

        public static float DensityMultiplier(int level, bool desktop)
        {
            if (level < MinimumLevel) return 1f;
            return desktop ? DesktopNearDensityMultiplier : MobileNearDensityMultiplier;
        }

        /// <summary>The radius the dense band reaches at a LEVEL, in metres.</summary>
        public static float NearRadiusMeters(int level, bool desktop)
        {
            if (level < MinimumLevel) return 0f;
            return desktop ? DesktopNearRadiusMeters : MobileNearRadiusMeters;
        }

        /// <summary>Density multiplier for a point at <paramref name="distanceMeters"/> from the camera.</summary>
        public static float DensityAt(int level, bool desktop, float distanceMeters)
        {
            if (level < MinimumLevel) return 1f;
            if (distanceMeters <= NearRadiusMeters(level, desktop)) return DensityMultiplier(level, desktop);
            // Smooth hand-off at the boundary rather than a visible ring: half a band out, then the baseline.
            float radius = NearRadiusMeters(level, desktop);
            if (distanceMeters >= radius * 1.5f) return 1f;
            float t = (distanceMeters - radius) / (radius * 0.5f);
            return DensityMultiplier(level, desktop) + (1f - DensityMultiplier(level, desktop)) * t;
        }

        /// <summary>How many instances of an authored layer the platform and LEVEL ask for.</summary>
        public static int CountFor(int authoredCount, int level, bool desktop)
        {
            if (authoredCount <= 0) return 0;
            float scaled = authoredCount * DensityMultiplier(level, desktop);
            return Math.Max(authoredCount, (int)Math.Round(scaled));
        }

        /// <summary>
        /// How far a base is sunk into the terrain: shallow on flat ground, the full 0.30 m on a slope, so a
        /// rock on a hillside never shows the gap under one side of it.
        /// </summary>
        public static float SinkFor(float slopeDegrees)
        {
            float t = MathUtil.Clamp01(slopeDegrees / MaxCanopySlopeDegrees);
            return MinSinkMeters + (MaxSinkMeters - MinSinkMeters) * t;
        }

        /// <summary>True when a canopy tree may stand here (slope, road corridor and reserved pads all agree).</summary>
        public static bool CanPlantCanopy(float slopeDegrees, float distanceToRoadEdgeMeters, bool reserved) =>
            slopeDegrees <= MaxCanopySlopeDegrees && distanceToRoadEdgeMeters >= RoadClearanceMeters && !reserved;

        /// <summary>
        /// A deterministic ±8 % tint around an authored earth tone. The same (seed, index) always returns the
        /// same colour, so a grove of five pines is five slightly different greens, not five clones.
        /// </summary>
        public static void TintFor(ulong seed, int index, float baseR, float baseG, float baseB,
            out float red, out float green, out float blue)
        {
            var random = new StableRandom(StableHash.CandidateSeed(seed ^ 0x7A11B7UL, index));
            // One shared luminance jitter plus a small hue lean, so the grove shifts as a group. The two are
            // composed into a single factor and clamped to the authored band: the contract is ±8 %, so a
            // bright lean must not push one channel 13 % out of it.
            float luminance = 1f + random.Range(-TintVariation, TintVariation);
            float warm = random.Range(-TintVariation * 0.6f, TintVariation * 0.6f);
            float warmFactor = MathUtil.Clamp(luminance * (1f + warm), 1f - TintVariation, 1f + TintVariation);
            float coolFactor = MathUtil.Clamp(luminance * (1f - warm), 1f - TintVariation, 1f + TintVariation);
            float leanFactor = MathUtil.Clamp(luminance, 1f - TintVariation, 1f + TintVariation);
            red = MathUtil.Clamp01(baseR * warmFactor);
            green = MathUtil.Clamp01(baseG * leanFactor);
            blue = MathUtil.Clamp01(baseB * coolFactor);
        }

        /// <summary>The authored earth tone for a layer (a forest is brown and green, never grey).</summary>
        public static void BaseToneFor(ForestLayer layer, out float red, out float green, out float blue)
        {
            switch (layer)
            {
                case ForestLayer.Canopy: red = 0.24f; green = 0.33f; blue = 0.19f; return;
                case ForestLayer.Sapling: red = 0.30f; green = 0.40f; blue = 0.22f; return;
                case ForestLayer.Shrub: red = 0.35f; green = 0.44f; blue = 0.26f; return;
                case ForestLayer.Ground: red = 0.42f; green = 0.47f; blue = 0.28f; return;
                case ForestLayer.FallenLog: red = 0.38f; green = 0.31f; blue = 0.22f; return;
                default: red = 0.44f; green = 0.43f; blue = 0.40f; return;   // boulder
            }
        }

        /// <summary>Instance height of a layer, metres — used for draw budgets and shadow reach.</summary>
        public static float HeightFor(ForestLayer layer)
        {
            switch (layer)
            {
                case ForestLayer.Canopy: return 11f;
                case ForestLayer.Sapling: return 4.5f;
                case ForestLayer.Shrub: return 1.6f;
                case ForestLayer.Ground: return 0.55f;
                case ForestLayer.FallenLog: return 0.45f;
                default: return 1.1f;
            }
        }
    }

    /// <summary>
    /// Phase I2, part A: the grove planner. Trees are never scattered as random dots — they are planted in
    /// organic groves, with saplings at the edge of each grove and shrubs, ferns, fallen logs and boulders
    /// tucked around the roots, exactly the way a real stand of timber colonises a slope.
    ///
    /// <para>
    /// Engine-free and deterministic: every instance comes from a seeded stream keyed by its own index, and the
    /// whole plan is a plain list, so the tests can assert the corridor, the sink and the clustering without an
    /// engine — and the view can turn the same list into instanced batches.
    /// </para>
    /// </summary>
    public static class ForestGrovePlanner
    {
        /// <summary>Attempts per wanted instance before the layer gives up (slopes, roads, reserved pads).</summary>
        const int AttemptsPerInstance = 24;

        /// <summary>
        /// Plans the groves inside one area. <paramref name="sampleSlopeDegrees"/> may be null (flat ground),
        /// and <paramref name="sampleHeightY"/> may be null for analytic tests.
        /// </summary>
        public static List<ForestInstance> Plan(float minX, float minZ, float maxX, float maxZ, ulong seed,
            int level, bool desktop, IReadOnlyList<GroveClearRoute> clearRoutes = null,
            IReadOnlyList<GroveKeepout> keepouts = null,
            Func<float, float, float> sampleHeightY = null,
            Func<float, float, float> sampleSlopeDegrees = null,
            int groveCount = 12,
            WorldBiome biome = WorldBiome.Forest)
        {
            var plan = new List<ForestInstance>(Math.Max(1, groveCount) * 16);
            if (maxX - minX < 24f || maxZ - minZ < 24f || groveCount <= 0) return plan;

            // Phase I5: the biome thins the authored grove, and in the hills it trades trees for boulders.
            float density = ForestDensityRules.DensityMultiplier(level, desktop)
                            * ForestDensityRules.BiomeDensityScale(biome);
            float boulderBias = ForestDensityRules.BiomeBoulderBias(biome);
            float margin = 12f;
            ulong groveSeed = seed ^ 0x47524F56UL;   // "GROV"

            for (int grove = 0; grove < groveCount; grove++)
            {
                var groveRandom = new StableRandom(StableHash.CandidateSeed(groveSeed, grove));
                float centreX = groveRandom.Range(minX + margin, maxX - margin);
                float centreZ = groveRandom.Range(minZ + margin, maxZ - margin);
                float radius = groveRandom.Range(ForestDensityRules.MinGroveRadiusMeters,
                    ForestDensityRules.MaxGroveRadiusMeters);

                // A grove is a cluster, not a blob: canopy in the middle, a thinning ring of saplings, and
                // ground cover at the roots. The count scales with the platform's density band.
                int canopy = Math.Max(2, (int)Math.Round(ForestDensityRules.BaseGroveSize * density * 0.45f));
                int saplings = Math.Max(1, (int)Math.Round(ForestDensityRules.BaseGroveSize * density * 0.30f));
                int shrubs = Math.Max(1, (int)Math.Round(ForestDensityRules.BaseGroveSize * density * 0.55f));
                int ground = Math.Max(2, (int)Math.Round(ForestDensityRules.BaseGroveSize * density * 0.90f));
                int logs = 1 + (int)Math.Round(density * 0.5f);
                int boulders = Math.Max(1, (int)Math.Round(density * 0.35f * boulderBias));

                AddLayer(ForestLayer.Canopy, canopy, 0f, radius * ForestDensityRules.ShrubRingFraction);
                AddLayer(ForestLayer.Sapling, saplings, radius * ForestDensityRules.ShrubRingFraction, radius);
                AddLayer(ForestLayer.Shrub, shrubs, 0f, radius);
                AddLayer(ForestLayer.Ground, ground, 0f, radius * 1.15f);
                AddLayer(ForestLayer.FallenLog, logs, 0f, radius * 0.9f);
                AddLayer(ForestLayer.Boulder, boulders, radius * 0.4f, radius * 1.1f);

                void AddLayer(ForestLayer layer, int count, float innerRadius, float outerRadius)
                {
                    for (int index = 0; index < count; index++)
                    {
                        for (int attempt = 0; attempt < AttemptsPerInstance; attempt++)
                        {
                            int stream = index * AttemptsPerInstance + attempt;
                            var random = new StableRandom(StableHash.CandidateSeed(
                                groveSeed ^ ((ulong)(layer + 1) * 0x9E3779B97F4A7C15UL), grove * 512 + stream));
                            float angle = random.Range(0f, (float)(Math.PI * 2.0));
                            // sqrt keeps the points evenly spread over the disc instead of clumping at the middle.
                            float distance = (float)Math.Sqrt(random.Range(0f, 1f)) * outerRadius;
                            distance = Math.Max(distance, innerRadius);
                            float x = centreX + (float)Math.Cos(angle) * distance;
                            float z = centreZ + (float)Math.Sin(angle) * distance;
                            if (x <= minX || z <= minZ || x >= maxX || z >= maxZ) continue;
                            if (Blocked(x, z, clearRoutes, keepouts)) continue;

                            float slope = sampleSlopeDegrees != null ? sampleSlopeDegrees(x, z) : 0f;
                            if (layer == ForestLayer.Canopy || layer == ForestLayer.Sapling)
                            {
                                if (!ForestDensityRules.CanPlantCanopy(slope, ForestDensityRules.RoadClearanceMeters, false))
                                    continue;
                            }
                            else if (slope > ForestDensityRules.MaxCanopySlopeDegrees + 12f)
                            {
                                continue;   // ground cover holds a steeper slope, a log does not need to
                            }

                            float y = sampleHeightY != null ? sampleHeightY(x, z) : 0f;
                            float sink = ForestDensityRules.SinkFor(slope);
                            // Scale: canopy varies most, ground cover least — a lawn of identical tufts is
                            // the tell that something is instanced.
                            float minScale = layer == ForestLayer.Canopy ? 0.78f : (layer == ForestLayer.Ground ? 0.6f : 0.7f);
                            float maxScale = layer == ForestLayer.Canopy ? 1.30f : (layer == ForestLayer.Ground ? 1.25f : 1.15f);
                            float scale = random.Range(minScale, maxScale);

                            ForestDensityRules.BaseToneFor(layer, out float baseR, out float baseG, out float baseB);
                            ForestDensityRules.TintFor(seed, grove * 4096 + (int)layer * 512 + stream,
                                baseR, baseG, baseB, out float red, out float green, out float blue);

                            plan.Add(new ForestInstance(layer, x, y, z, random.Range(0f, 360f), scale, sink,
                                red, green, blue, grove));
                            break;
                        }
                    }
                }
            }
            return plan;
        }

        /// <summary>Counts the instances of one layer in a plan (cheap, allocation-free).</summary>
        public static int CountOf(List<ForestInstance> plan, ForestLayer layer)
        {
            if (plan == null) return 0;
            int count = 0;
            for (int i = 0; i < plan.Count; i++)
                if (plan[i].Layer == layer) count++;
            return count;
        }

        /// <summary>The 8 m driving corridor plus every reserved pad, checked for one candidate point.</summary>
        static bool Blocked(float x, float z, IReadOnlyList<GroveClearRoute> routes,
            IReadOnlyList<GroveKeepout> keepouts)
        {
            if (routes != null)
            {
                for (int i = 0; i < routes.Count; i++)
                {
                    var route = routes[i];
                    float clearance = Math.Max(ForestDensityRules.RoadClearanceMeters, route.ClearanceMeters);
                    float dx = route.EndX - route.StartX;
                    float dz = route.EndZ - route.StartZ;
                    float lengthSquared = dx * dx + dz * dz;
                    float t = lengthSquared <= 0.0001f
                        ? 0f
                        : MathUtil.Clamp01(((x - route.StartX) * dx + (z - route.StartZ) * dz) / lengthSquared);
                    float px = route.StartX + t * dx;
                    float pz = route.StartZ + t * dz;
                    float ex = x - px, ez = z - pz;
                    if (ex * ex + ez * ez < clearance * clearance) return true;
                }
            }

            if (keepouts != null)
            {
                for (int i = 0; i < keepouts.Count; i++)
                {
                    var keepout = keepouts[i];
                    float dx = x - keepout.X, dz = z - keepout.Z;
                    if (dx * dx + dz * dz < keepout.RadiusMeters * keepout.RadiusMeters) return true;
                }
            }
            return false;
        }
    }
}
