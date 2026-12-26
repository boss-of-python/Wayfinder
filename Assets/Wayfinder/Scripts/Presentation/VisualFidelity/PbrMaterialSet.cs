using System;
using System.Collections.Generic;
using Wayfinder.Core;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// One PBR surface definition (prompt 3 / LEVEL 2). Mirrored exactly by
    /// <c>Assets/Wayfinder/Content/visual_materials.json</c>; the headless tests
    /// assert the two agree field-for-field, and
    /// <c>Tools/Validation/visual_fidelity_check.py</c> gates the JSON in CI.
    /// Values follow the sheet: real feature sizes (brick 21 cm, paving ~40 cm),
    /// linear albedo reflectance of most surfaces at or below 0.8 (asphalt
    /// 0.05–0.1, concrete ~0.3), and metalness snapped to 0 or 1 — never between.
    /// </summary>
    public sealed class PbrMaterialDefinition
    {
        public string Id { get; }
        public string DisplayName { get; }
        /// <summary>Real-world feature size in metres (brick length, paving slab, aggregate…).</summary>
        public float FeatureSizeMeters { get; }
        /// <summary>World size of one repeating tile — features must divide it evenly.</summary>
        public float TileWorldSizeMeters { get; }
        /// <summary>Linear reflectance (albedo), per channel at most 0.8.</summary>
        public LinearRgb BaseAlbedoLinear { get; }
        public float RoughnessDry { get; }
        /// <summary>Roughness when damp/wet (before the puddle 0.05 override).</summary>
        public float RoughnessWet { get; }
        /// <summary>Artist-supplied metalness, kept for provenance.</summary>
        public float MetalnessInput { get; }
        /// <summary>Snapped metalness actually used: exactly 0 or 1.</summary>
        public float Metalness { get; }
        /// <summary>Relief height range of the generating heightfield, in metres.</summary>
        public float ReliefMeters { get; }
        /// <summary>Edge wear: rust under metal edges / light scratches on paint.</summary>
        public float EdgeWearStrength { get; }
        /// <summary>Dirt darkening toward the bottom of a wall/body panel (0 = ground textures).</summary>
        public float DirtAtBottomStrength { get; }
        public bool IsHeroVehicleMaterial { get; }

        public PbrMaterialDefinition(string id, string displayName, float featureSizeMeters,
            float tileWorldSizeMeters, LinearRgb baseAlbedoLinear, float roughnessDry, float roughnessWet,
            float metalnessInput, float reliefMeters, float edgeWearStrength = 0f,
            float dirtAtBottomStrength = 0f, bool isHeroVehicleMaterial = false)
        {
            Id = id;
            DisplayName = displayName;
            FeatureSizeMeters = featureSizeMeters;
            TileWorldSizeMeters = tileWorldSizeMeters;
            BaseAlbedoLinear = baseAlbedoLinear;
            RoughnessDry = roughnessDry;
            RoughnessWet = roughnessWet;
            MetalnessInput = metalnessInput;
            Metalness = PbrSetGenerator.SnapMetalness(metalnessInput);
            ReliefMeters = reliefMeters;
            EdgeWearStrength = edgeWearStrength;
            DirtAtBottomStrength = dirtAtBottomStrength;
            IsHeroVehicleMaterial = isHeroVehicleMaterial;
        }

        /// <summary>How many whole features fit across a real door (2.04 m high × 0.92 m
        /// wide) — the sheet's "check them against the height of a door" test.</summary>
        public float FeaturesAcrossDoorHeight => PbrCatalog.DoorHeightMeters / Math.Max(0.0001f, FeatureSizeMeters);
        public float FeaturesAcrossDoorWidth => PbrCatalog.DoorWidthMeters / Math.Max(0.0001f, FeatureSizeMeters);
        /// <summary>Whole metres of texture per tile / features per tile (must stay integer-ish).</summary>
        public float FeaturesPerTile => TileWorldSizeMeters / Math.Max(0.0001f, FeatureSizeMeters);
    }

    /// <summary>The authored material catalog. Wayfinder surfaces replace the
    /// sheet's [brick, concrete, painted metal, asphalt, glass] list in place,
    /// with the HUD/garage/city materials kept alongside the terrain surfaces.</summary>
    public static class PbrCatalog
    {
        public const float DoorHeightMeters = 2.04f;
        public const float DoorWidthMeters = 0.92f;
        /// <summary>Prompt 3 albedo ceiling: "nothing above 0.8".</summary>
        public const float MaxAlbedoReflectance = 0.8f;

        public static readonly PbrMaterialDefinition[] All =
        {
            new PbrMaterialDefinition("brick_wall", "Brick (Meridian Ruins / garages)", 0.21f, 1.68f,
                new LinearRgb(0.28f, 0.09f, 0.055f), 0.92f, 0.55f, 0f, 0.008f),
            new PbrMaterialDefinition("concrete_paving", "Painted concrete / paving", 0.40f, 2.0f,
                new LinearRgb(0.30f, 0.30f, 0.29f), 0.88f, 0.45f, 0f, 0.004f),
            new PbrMaterialDefinition("asphalt_broken", "Broken asphalt (roads)", 0.40f, 2.0f,
                new LinearRgb(0.070f, 0.070f, 0.072f), 0.95f, 0.30f, 0f, 0.006f),
            new PbrMaterialDefinition("painted_metal", "Painted metal (structures)", 1.0f, 2.0f,
                new LinearRgb(0.10f, 0.16f, 0.17f), 0.45f, 0.30f, 1f, 0.002f, edgeWearStrength: 0.6f),
            new PbrMaterialDefinition("glass_dark", "Dark glass (ruins/garage windows)", 1.0f, 2.0f,
                new LinearRgb(0.030f, 0.045f, 0.055f), 0.08f, 0.08f, 0f, 0.0f),
            new PbrMaterialDefinition("dirt_trail", "Packed dirt trail", 0.30f, 1.8f,
                new LinearRgb(0.16f, 0.11f, 0.07f), 0.95f, 0.60f, 0f, 0.010f),
            new PbrMaterialDefinition("gravel", "Gravel", 0.06f, 1.2f,
                new LinearRgb(0.16f, 0.15f, 0.14f), 0.95f, 0.50f, 0f, 0.012f),
            new PbrMaterialDefinition("granite_rock", "Granite / basalt rock", 0.50f, 2.0f,
                new LinearRgb(0.22f, 0.21f, 0.20f), 0.90f, 0.45f, 0f, 0.020f),
            new PbrMaterialDefinition("mud_wetland", "Wetland mud", 0.30f, 1.8f,
                new LinearRgb(0.070f, 0.055f, 0.040f), 0.70f, 0.35f, 0f, 0.008f),
            new PbrMaterialDefinition("sand_dune", "Sand", 0.40f, 2.0f,
                new LinearRgb(0.32f, 0.26f, 0.18f), 0.95f, 0.70f, 0f, 0.005f),
            new PbrMaterialDefinition("snow_packed", "Packed snow", 0.40f, 2.0f,
                new LinearRgb(0.55f, 0.57f, 0.60f), 0.70f, 0.35f, 0f, 0.004f),
            new PbrMaterialDefinition("ice_surface", "Ice patches", 0.40f, 2.0f,
                new LinearRgb(0.14f, 0.18f, 0.20f), 0.18f, 0.12f, 0f, 0.001f),
            // Hero material (prompt 3: "[my car] gets the most detail").
            new PbrMaterialDefinition("vehicle_paint_hero", "Vehicle paint (hero)", 1.0f, 2.0f,
                new LinearRgb(0.050f, 0.140f, 0.130f), 0.38f, 0.25f, 0f, 0.001f,
                edgeWearStrength: 0.35f, dirtAtBottomStrength: 0.7f, isHeroVehicleMaterial: true),
        };

        public static PbrMaterialDefinition ById(string id)
        {
            for (int i = 0; i < All.Length; i++)
                if (string.Equals(All[i].Id, id, StringComparison.Ordinal)) return All[i];
            return null;
        }

        public static List<string> Validate()
        {
            var errors = new List<string>();
            var seen = new HashSet<string>();
            for (int i = 0; i < All.Length; i++)
            {
                var m = All[i];
                if (!seen.Add(m.Id)) errors.Add("duplicate material id " + m.Id);
                if (m.BaseAlbedoLinear.MaxChannel > MaxAlbedoReflectance + 0.0001f)
                    errors.Add(m.Id + ": albedo above 0.8 reflectance ceiling");
                if (m.BaseAlbedoLinear.R < 0f || m.BaseAlbedoLinear.G < 0f || m.BaseAlbedoLinear.B < 0f)
                    errors.Add(m.Id + ": negative albedo");
                if (m.Metalness != 0f && m.Metalness != 1f)
                    errors.Add(m.Id + ": metalness must snap to 0 or 1");
                if (m.FeatureSizeMeters <= 0f) errors.Add(m.Id + ": feature size must be positive");
                if (m.TileWorldSizeMeters < m.FeatureSizeMeters) errors.Add(m.Id + ": tile smaller than one feature");
                if (m.RoughnessDry < 0f || m.RoughnessDry > 1f || m.RoughnessWet < 0f || m.RoughnessWet > 1f)
                    errors.Add(m.Id + ": roughness outside [0,1]");
                // Whole features per tile (within float tolerance) so tiling cannot crawl.
                float perTile = m.FeaturesPerTile;
                if (Math.Abs(perTile - Math.Round(perTile)) > 0.02f)
                    errors.Add(m.Id + ": features per tile must be a whole number (" + perTile + ")");
            }

            var asphalt = ById("asphalt_broken");
            if (asphalt == null || asphalt.BaseAlbedoLinear.Mean < 0.05f || asphalt.BaseAlbedoLinear.Mean > 0.1f)
                errors.Add("asphalt_broken: mean reflectance must be 0.05..0.1 (prompt 3)");
            var concrete = ById("concrete_paving");
            if (concrete == null || concrete.BaseAlbedoLinear.Mean < 0.25f || concrete.BaseAlbedoLinear.Mean > 0.35f)
                errors.Add("concrete_paving: mean reflectance must be ~0.3 (prompt 3)");
            var brick = ById("brick_wall");
            if (brick == null || brick.FeaturesAcrossDoorWidth < 3f || brick.FeaturesAcrossDoorWidth > 6f)
                errors.Add("brick_wall: brick length must read correctly against a 0.92 m door (21 cm)");
            var paving = ById("concrete_paving");
            if (paving == null || paving.FeaturesAcrossDoorHeight < 4f || paving.FeaturesAcrossDoorHeight > 7f)
                errors.Add("concrete_paving: paving size must read correctly against a 2.04 m door (~40 cm)");
            return errors;
        }
    }

    /// <summary>Generated seamless PBR set. All maps share the generating
    /// heightfield, so cracks/joints line up in every map (prompt 3).</summary>
    public sealed class PbrMapSet
    {
        public int Width { get; }
        public int Height { get; }
        public float[] HeightMeters { get; }
        public float[] AlbedoR { get; }
        public float[] AlbedoG { get; }
        public float[] AlbedoB { get; }
        /// <summary>Tangent-space normals, unit length; Z is out of the surface.</summary>
        public float[] NormalX { get; }
        public float[] NormalY { get; }
        public float[] NormalZ { get; }
        public float[] Roughness { get; }
        public float[] AmbientOcclusion { get; }

        public PbrMapSet(int width, int height, float[] heightMeters)
        {
            Width = width;
            Height = height;
            HeightMeters = heightMeters;
            int n = width * height;
            AlbedoR = new float[n];
            AlbedoG = new float[n];
            AlbedoB = new float[n];
            NormalX = new float[n];
            NormalY = new float[n];
            NormalZ = new float[n];
            Roughness = new float[n];
            AmbientOcclusion = new float[n];
        }

        public int Index(int x, int y) => y * Width + x;
    }

    public static class PbrSetGenerator
    {
        /// <summary>Metalness is 0 or 1, not in between (prompt 3).</summary>
        public static float SnapMetalness(float value) => value >= 0.5f ? 1f : 0f;

        /// <summary>
        /// Derives colour / normal / roughness / AO maps from one heightfield.
        /// Row order: y = 0 is the bottom of the texture (v = 0), matching
        /// Unity Texture2D rows. Deterministic in (material, height, seed):
        /// geometry maps (normal, AO) ignore the seed; the seed only moves the
        /// large soft stains that hide repetition, so two tiles of the same
        /// material share structure but not dirt.
        /// </summary>
        public static PbrMapSet Generate(PbrMaterialDefinition material, float[] heightMeters,
            int width, int height, float texelWorldMeters, ulong seed)
        {
            if (material == null) throw new ArgumentNullException(nameof(material));
            if (heightMeters == null) throw new ArgumentNullException(nameof(heightMeters));
            if (width < 1 || height < 1) throw new ArgumentOutOfRangeException(nameof(width), "map must be non-empty");
            if (heightMeters.Length != width * height)
                throw new ArgumentException("heightfield size must equal width*height", nameof(heightMeters));
            if (texelWorldMeters <= 0f || float.IsNaN(texelWorldMeters))
                throw new ArgumentOutOfRangeException(nameof(texelWorldMeters), "texel size must be positive");

            var set = new PbrMapSet(width, height, (float[])heightMeters.Clone());
            var baseColor = material.BaseAlbedoLinear.ClampedTo(PbrCatalog.MaxAlbedoReflectance);
            var rust = new LinearRgb(0.25f, 0.10f, 0.04f);
            var scratch = new LinearRgb(0.42f, 0.44f, 0.45f);
            float edgeColorR = material.Metalness >= 0.5f ? rust.R : scratch.R;
            float edgeColorG = material.Metalness >= 0.5f ? rust.G : scratch.G;
            float edgeColorB = material.Metalness >= 0.5f ? rust.B : scratch.B;

            int stainBlock = Math.Max(1, Math.Max(width, height) / 8);
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int i = y * width + x;
                float h = heightMeters[i];

                // --- Normal from the height gradient (metres over metres) ---
                float hx1 = heightMeters[y * width + Math.Min(width - 1, x + 1)];
                float hx0 = heightMeters[y * width + Math.Max(0, x - 1)];
                float hy1 = heightMeters[Math.Min(height - 1, y + 1) * width + x];
                float hy0 = heightMeters[Math.Max(0, y - 1) * width + x];
                float gx = (hx1 - hx0) / (2f * texelWorldMeters);
                float gy = (hy1 - hy0) / (2f * texelWorldMeters);
                float invLen = 1f / (float)Math.Sqrt(gx * gx + gy * gy + 1.0);
                set.NormalX[i] = -gx * invLen;
                set.NormalY[i] = -gy * invLen;
                set.NormalZ[i] = invLen;
                float slope = (float)Math.Sqrt(gx * gx + gy * gy);

                // --- AO: how far below the local mean this texel sits (crevices) ---
                float mean = LocalMean(heightMeters, width, height, x, y, 2);
                float aoRange = Math.Max(0.0005f, material.ReliefMeters);
                float depth = MathUtil.Clamp01((mean - h) / aoRange);
                float ao = 1f - depth * 0.85f * (1f - MathUtil.Clamp01(slope * 0.1f) * 0.25f);
                set.AmbientOcclusion[i] = MathUtil.Clamp01(ao);

                // --- Large soft stains (hide repetition), dirt at the bottom ---
                float stain = Stain01(seed, x, y, stainBlock);
                float v = height <= 1 ? 1f : (float)y / (height - 1);
                float dirt = material.DirtAtBottomStrength * (1f - v) * (1f - v);
                float shade = (1f - stain * 0.30f) * (1f - dirt * 0.55f) * (1f - depth * 0.18f);

                // --- Edge wear: rust under metal edges / scratches on paint ---
                float edgeMask = MathUtil.Clamp01((slope - 0.6f) / 2.4f) * material.EdgeWearStrength;

                float r = baseColor.R * shade;
                float g = baseColor.G * shade;
                float b = baseColor.B * shade;
                r = r + (edgeColorR - r) * edgeMask * 0.6f;
                g = g + (edgeColorG - g) * edgeMask * 0.6f;
                b = b + (edgeColorB - b) * edgeMask * 0.6f;
                set.AlbedoR[i] = MathUtil.Clamp01(r);
                set.AlbedoG[i] = MathUtil.Clamp01(g);
                set.AlbedoB[i] = MathUtil.Clamp01(b);

                // --- Roughness: crevices and rust are rougher, worn edges smoother ---
                float rough = material.RoughnessDry + depth * 0.15f + stain * 0.05f + edgeMask * 0.35f;
                set.Roughness[i] = MathUtil.Clamp01(rough);
            }
            return set;
        }

        static float LocalMean(float[] h, int w, int height, int x, int y, int radius)
        {
            float sum = 0f;
            int count = 0;
            for (int dy = -radius; dy <= radius; dy++)
            for (int dx = -radius; dx <= radius; dx++)
            {
                int nx = Math.Max(0, Math.Min(w - 1, x + dx));
                int ny = Math.Max(0, Math.Min(height - 1, y + dy));
                sum += h[ny * w + nx];
                count++;
            }
            return sum / Math.Max(1, count);
        }

        /// <summary>Low-frequency value noise in [0,1] (bilinear over hashed cells).</summary>
        public static float Stain01(ulong seed, int x, int y, int blockTexels)
        {
            if (blockTexels < 1) blockTexels = 1;
            float fx = x / (float)blockTexels;
            float fy = y / (float)blockTexels;
            int ix = (int)Math.Floor(fx);
            int iy = (int)Math.Floor(fy);
            float tx = fx - ix;
            float ty = fy - iy;
            tx = tx * tx * (3f - 2f * tx);
            ty = ty * ty * (3f - 2f * ty);
            float c00 = StableRandom.Hash01(seed, ix, iy);
            float c10 = StableRandom.Hash01(seed, ix + 1, iy);
            float c01 = StableRandom.Hash01(seed, ix, iy + 1);
            float c11 = StableRandom.Hash01(seed, ix + 1, iy + 1);
            float top = c00 + (c10 - c00) * tx;
            float bottom = c01 + (c11 - c01) * tx;
            return top + (bottom - top) * ty;
        }

        /// <summary>World texel size for a texture of <paramref name="texturePixels"/>
        /// across one tile — keeps features at their real size on the mesh.</summary>
        public static float TexelWorldMeters(PbrMaterialDefinition material, int texturePixels)
        {
            if (texturePixels < 1) throw new ArgumentOutOfRangeException(nameof(texturePixels));
            return material.TileWorldSizeMeters / texturePixels;
        }
    }
}
