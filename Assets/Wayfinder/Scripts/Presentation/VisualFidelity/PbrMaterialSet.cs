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
            // Vulcanised rubber: matte and non-metallic. Greybox tyres and wheels resolve here (see GreyboxPbrRules).
            new PbrMaterialDefinition("rubber_tyre", "Vulcanised rubber (tyres)", 0.05f, 1.0f,
                new LinearRgb(0.034f, 0.034f, 0.036f), 0.80f, 0.60f, 0f, 0.002f),
            new PbrMaterialDefinition("ice_surface", "Ice patches", 0.40f, 2.0f,
                new LinearRgb(0.14f, 0.18f, 0.20f), 0.18f, 0.12f, 0f, 0.001f),
            // Hero material (prompt 3: "[my car] gets the most detail").
            new PbrMaterialDefinition("vehicle_paint_hero", "Vehicle paint (hero)", 1.0f, 2.0f,
                new LinearRgb(0.050f, 0.140f, 0.130f), 0.38f, 0.25f, 0f, 0.001f,
                edgeWearStrength: 0.35f, dirtAtBottomStrength: 0.7f, isHeroVehicleMaterial: true),
        };

        /// <summary>
        /// Surfaces the ground (terrain chunks, trails, roads, mud, sand, snow, ice).
        /// These are the only materials <c>PbrMaterialBuilder</c> gives the Wayfinder
        /// ground shader to; walls, props, glass and vehicle paint stay on URP Lit so a
        /// ground-shader problem can never touch them. The rule itself lives in
        /// <see cref="Wayfinder.Core.PbrGroundShaderRules"/> so headless tests can pin it.
        /// </summary>
        public static string[] GroundSurfaceIds => Wayfinder.Core.PbrGroundShaderRules.GroundSurfaceIds;

        public static bool IsGroundSurface(string id) => Wayfinder.Core.PbrGroundShaderRules.IsGroundSurface(id);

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
        /// <summary>Per-texel metalness, always exactly 0 or 1 (prompt 3: metalness is
        /// binary, never a blend). The hero vehicle writes 1 only on exposed
        /// scratches/edge wear, so bare metal shows through the paint.</summary>
        public float[] Metalness { get; }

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
            Metalness = new float[n];
        }

        public int Index(int x, int y) => y * Width + x;
    }

    public static class PbrSetGenerator
    {
        /// <summary>Metalness is 0 or 1, not in between (prompt 3).</summary>
        public static float SnapMetalness(float value) => value >= 0.5f ? 1f : 0f;

        /// <summary>
        /// Hero-vehicle panel layout (prompt 3: "[my car] gets the most detail").
        /// Positions are fractions of the 2 m tile: hood/fender shut lines, the
        /// door cut, the tailgate seam and the wheel-arch crease. A 256-texel
        /// 2 m tile is 7.8 mm per texel, so a real 4 mm shut line is drawn at
        /// the closest the mobile texel budget allows.
        /// </summary>
        public static readonly float[] HeroVerticalSeams = { 0.055f, 0.205f, 0.465f, 0.715f, 0.945f };

        /// <summary>Horizontal shut lines: door top, belt line, rocker panel, arch crease.</summary>
        public static readonly float[] HeroHorizontalSeams = { 0.115f, 0.445f, 0.635f, 0.865f };

        /// <summary>Half widths (in tile fractions) of a shut line's groove and of its
        /// visual darkening — the groove is one texel, the line reads a little wider.</summary>
        public const float HeroSeamGrooveWidth = 0.0015f;
        public const float HeroSeamLineWidth = 0.010f;

        /// <summary>
        /// True when (u, v) sits on a hero panel shut line. Reports which panel
        /// the texel belongs to, so panels can vary subtly in tone.
        /// </summary>
        public static bool HeroPanelSeam(float u, float v, float halfWidth, out int panelU, out int panelV)
        {
            panelU = NearestPanelIndex(HeroVerticalSeams, u);
            panelV = NearestPanelIndex(HeroHorizontalSeams, v);
            return DistanceToSeam(HeroVerticalSeams, u) <= halfWidth ||
                   DistanceToSeam(HeroHorizontalSeams, v) <= halfWidth;
        }

        /// <summary>Periodic panel index: the last panel wraps around the tile
        /// edge, so u≈0 and u≈1 belong to the SAME panel and their tone matches
        /// (otherwise the tile would show a colour seam where it repeats).</summary>
        static int NearestPanelIndex(float[] seams, float value)
        {
            int index = 0;
            for (int i = 0; i < seams.Length; i++)
                if (value >= seams[i]) index = i + 1;
            return index == 0 ? seams.Length : index;
        }

        /// <summary>Periodic distance (tile fractions) to the closest seam line.</summary>
        static float DistanceToSeam(float[] seams, float value)
        {
            float best = 1f;
            for (int i = 0; i < seams.Length; i++)
            {
                float delta = Math.Abs(value - seams[i]);
                delta = Math.Min(delta, 1f - delta); // wrap: the tile repeats
                if (delta < best) best = delta;
            }
            return best;
        }

        /// <summary>Builds a deterministic periodic heightfield for a catalog surface.</summary>
        public static float[] BuildHeightfield(PbrMaterialDefinition def, int pixels, ulong seed)
        {
            if (def == null) throw new ArgumentNullException(nameof(def));
            if (pixels < 4) throw new ArgumentOutOfRangeException(nameof(pixels));

            var height = new float[pixels * pixels];
            float relief = Math.Max(0.0005f, def.ReliefMeters);
            int featureCount = Math.Max(1, (int)Math.Round(def.TileWorldSizeMeters / def.FeatureSizeMeters));
            int noiseCells = Math.Max(4, pixels / 4);
            int courses = Math.Max(2, (int)Math.Round(def.TileWorldSizeMeters / 0.075f));
            if ((courses & 1) != 0) courses++;

            for (int y = 0; y < pixels; y++)
            for (int x = 0; x < pixels; x++)
            {
                // Texel centres, not texel corners: a feature band narrower than one texel (the 0.025 panel groove
                // at 64 px) would otherwise land on the first column of a tile and miss the last one, leaving a
                // visible line at the wrap. Centre sampling keeps every band symmetric about the tile border.
                float u = (x + 0.5f) / pixels;
                float v = (y + 0.5f) / pixels;
                float noise = PeriodicNoise01(seed, u, v, noiseCells, noiseCells);
                float value;
                switch (def.Id)
                {
                    case "brick_wall":
                    {
                        float coursePhase = v * courses;
                        int course = (int)Math.Floor(coursePhase);
                        float coursePosition = Fraction(coursePhase);
                        float brickPhase = u * featureCount + ((course & 1) == 0 ? 0f : 0.5f);
                        float brickPosition = Fraction(brickPhase);
                        bool mortar = coursePosition < 0.06f || coursePosition > 0.94f ||
                            brickPosition < 0.055f || brickPosition > 0.945f;
                        value = mortar ? 0f : relief;
                        break;
                    }
                    case "concrete_paving":
                    case "asphalt_broken":
                    case "sand_dune":
                    case "snow_packed":
                    case "ice_surface":
                    {
                        float fx = u * featureCount;
                        float fy = v * featureCount;
                        float dx = Math.Min(Fraction(fx), 1f - Fraction(fx));
                        float dy = Math.Min(Fraction(fy), 1f - Fraction(fy));
                        bool joint = dx < 0.035f || dy < 0.035f;
                        float ripple = def.Id == "sand_dune"
                            ? 0.5f + 0.5f * (float)Math.Sin(u * Math.PI * 2.0 * 36.0)
                            : noise;
                        value = joint ? relief * 0.25f : relief * (0.45f + 0.55f * ripple);
                        break;
                    }
                    case "vehicle_paint_hero":
                    {
                        // Real panel shut lines, not a uniform 1 m grid: each
                        // panel also gets a shallow crown so the normals catch a
                        // highlight and the bodywork reads as pressed steel.
                        if (HeroPanelSeam(u, v, HeroSeamGrooveWidth, out _, out _))
                        {
                            value = 0f;
                            break;
                        }
                        float crown = 1f - MathUtil.Clamp01(
                            Math.Min(DistanceToSeam(HeroVerticalSeams, u), DistanceToSeam(HeroHorizontalSeams, v)) * 9f);
                        value = relief * (0.35f + 0.65f * crown);
                        break;
                    }
                    case "painted_metal":
                    case "glass_dark":
                    {
                        float fx = u * featureCount;
                        float fy = v * featureCount;
                        float dx = Math.Min(Fraction(fx), 1f - Fraction(fx));
                        float dy = Math.Min(Fraction(fy), 1f - Fraction(fy));
                        value = dx < 0.025f || dy < 0.025f ? 0f : relief * 0.6f;
                        break;
                    }
                    case "gravel":
                        value = noise * relief;
                        break;
                    default:
                        float coarse = PeriodicNoise01(seed, u, v, 8, 8);
                        float fine = PeriodicNoise01(seed ^ 0x1234UL, u, v, 24, 24);
                        value = relief * (0.3f + 0.5f * coarse + 0.4f * fine);
                        break;
                }
                height[y * pixels + x] = value;
            }

            if (def.Id == "ice_surface") Blur(height, pixels, pixels, 2);
            else if (def.Id == "brick_wall" || def.Id == "concrete_paving" || def.Id == "asphalt_broken" ||
                     def.Id == "sand_dune" || def.Id == "snow_packed")
                Blur(height, pixels, pixels, 1);
            return height;
        }

        /// <summary>
        /// LEVEL 2 map size for walls, props and vehicle paint (unchanged since Phase G2).
        /// </summary>
        public const int WallTexturePixels = 256;

        /// <summary>
        /// LEVEL 2 map size for the eight ground surfaces (Phase M5 Batch 2, Fallback C2).
        /// <para>
        /// Step 5 of the batch looked for a verified CC0 1.0 seamless 1024px ground set and found none on
        /// any reachable mirror (the Kenney road-texture pack is a 64px marking overlay, not eight albedo
        /// maps), so <c>Resources/Textures/Ground/</c> stays README-only and the procedural maps carry
        /// LEVEL 2+: the ground ids get twice the texels and three extra tileable detail octaves, while
        /// everything above LEVEL 1 is still built from one heightfield. LEVEL 0 and 1 bind no maps at
        /// all (<see cref="GroundTextureRules.ShouldBindRealTextures"/>), so the parity capture is untouched.
        /// </para>
        /// </summary>
        public const int GroundTexturePixels = 512;

        /// <summary>Map size the builder uses for this material at LEVEL 2+.</summary>
        public static int TexturePixelsFor(PbrMaterialDefinition def) =>
            def != null && PbrGroundShaderRules.IsGroundSurface(def.Id) ? GroundTexturePixels : WallTexturePixels;

        /// <summary>
        /// Phase H4: the map size this build should bake at <paramref name="level"/>. Ground surfaces follow the
        /// platform split (512 px on a phone, 1024 px on a desktop, 2048 px at LEVEL 8+ where the film grade can
        /// carry it); wall surfaces are the cheap non-hero field and stay at
        /// <see cref="WallTexturePixels"/> on both. LEVEL 0 and 1 resolve to the shipped 512 px set, so a bake
        /// started from the baseline level is byte-identical on both platforms.
        /// </summary>
        public static int TexturePixelsFor(PbrMaterialDefinition def, int level) =>
            TexturePixelsFor(def, PlatformRealismProfile.Current, level);

        /// <summary>
        /// The same sizing for an explicit platform. The editor bake uses this: a bake is decided by the
        /// *build target* (`EditorUserBuildSettings.activeBuildTarget`), never by which platform the editor
        /// process happens to be running on — the Linux CI editor must still bake the 512 px phone set for an
        /// Android artifact.
        /// </summary>
        public static int TexturePixelsFor(PbrMaterialDefinition def, BuildPlatformProfile platform, int level) =>
            def != null && PbrGroundShaderRules.IsGroundSurface(def.Id)
                ? PlatformRealismBudget.For(platform).AppliedTo(level).GroundTexturePixels
                : WallTexturePixels;

        /// <summary>
        /// How strongly a surface shows its grain, 0 (sheet ice) to 1 (loose gravel). Wet surfaces are
        /// smoothed by the water film, which is why mud and ice sit at the bottom.
        /// </summary>
        public static float GroundGrain(string materialId)
        {
            switch (materialId)
            {
                case "gravel": return 1f;
                case "granite_rock": return 0.8f;
                case "dirt_trail": return 0.65f;
                case "asphalt_broken": return 0.55f;
                case "sand_dune": return 0.4f;
                case "snow_packed": return 0.3f;
                case "mud_wetland": return 0.2f;
                case "ice_surface": return 0.12f;
                default: return 0f;
            }
        }

        /// <summary>Three tileable detail octaves added on top of the base heightfield.</summary>
        static readonly int[] GroundDetailCells = { 16, 48, 96 };
        static readonly float[] GroundDetailWeights = { 0.45f, 0.35f, 0.2f };

        /// <summary>
        /// Ground heightfield for LEVEL 2+: the base field plus three periodic octaves, so gravel crunches
        /// and asphalt has aggregate instead of a single soft swell. Every octave is
        /// <see cref="PeriodicNoise01"/> with an integer cell count, so the result tiles exactly: the
        /// teleport at u=1 is the same value as u=0, which is what keeps a 4 m tile seamless in world space.
        /// </summary>
        public static float[] BuildGroundHeightfield(PbrMaterialDefinition def, int pixels, ulong seed)
        {
            var height = BuildHeightfield(def, pixels, seed);
            float grain = GroundGrain(def.Id);
            if (grain <= 0f) return height;
            float relief = Math.Max(0.0005f, def.ReliefMeters) * grain;
            for (int y = 0; y < pixels; y++)
            for (int x = 0; x < pixels; x++)
            {
                float u = x / (float)pixels;
                float v = y / (float)pixels;
                float detail = 0f;
                for (int octave = 0; octave < GroundDetailCells.Length; octave++)
                {
                    int cells = Math.Max(2, Math.Min(GroundDetailCells[octave], pixels / 2));
                    float n = PeriodicNoise01(seed ^ (0x9E37UL * (ulong)(octave + 1)), u, v, cells, cells);
                    detail += GroundDetailWeights[octave] * (n - 0.5f);
                }
                int i = y * pixels + x;
                height[i] = Math.Max(0f, height[i] + relief * detail);
            }
            return height;
        }

        /// <summary>The heightfield the LEVEL 2 builder should use for this material.</summary>
        public static float[] BuildDetailedHeightfield(PbrMaterialDefinition def, int pixels, ulong seed) =>
            def != null && PbrGroundShaderRules.IsGroundSurface(def.Id)
                ? BuildGroundHeightfield(def, pixels, seed)
                : BuildHeightfield(def, pixels, seed);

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

            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int i = y * width + x;
                float h = heightMeters[i];

                // --- Normal from the height gradient (metres over metres) ---
                float hx1 = heightMeters[y * width + Wrap(x + 1, width)];
                float hx0 = heightMeters[y * width + Wrap(x - 1, width)];
                float hy1 = heightMeters[Wrap(y + 1, height) * width + x];
                float hy0 = heightMeters[Wrap(y - 1, height) * width + x];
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
                float stain = PeriodicNoise01(seed, x / (float)width, y / (float)height, 8, 8);
                float v = height <= 1 ? 0f : (float)y / height;
                float edgeDistance = Math.Min(v, 1f - v);
                float dirtFalloff = (float)Math.Exp(-(edgeDistance * edgeDistance) / (0.12f * 0.12f));
                float dirt = material.DirtAtBottomStrength * dirtFalloff;
                float shade = (1f - stain * 0.30f) * (1f - dirt * 0.55f) * (1f - depth * 0.18f);

                // --- Edge wear: rust under metal edges / scratches on paint ---
                float edgeMask = MathUtil.Clamp01((slope - 0.6f) / 2.4f) * material.EdgeWearStrength;

                float metalness = material.Metalness;
                float panelDarken = 0f;
                // Two views of the same wear: a continuous mask for colour and
                // roughness (so the tile edges stay seamless) and the binary
                // 0/1 metalness the sheet requires.
                float scratchMask = 0f;
                float bareMetal = 0f;
                if (material.IsHeroVehicleMaterial)
                {
                    float u01 = (float)x / width;
                    float v01 = (float)y / height;
                    bool seam = HeroPanelSeam(u01, v01, HeroSeamLineWidth, out int panelU, out int panelV);
                    // Each panel carries its own tone: pressed panels never match
                    // exactly after paint, and this is what kills the "one flat
                    // colour" look on a plain body side.
                    float panelTone = 1f + (StableRandom.Hash01(seed ^ 0x50414E4CUL, panelU, panelV) - 0.5f) * 0.09f;
                    shade *= panelTone;
                    panelDarken = seam ? 0.72f : 0f;

                    // Scratches: exposed bare metal along shut lines and where the
                    // surface slope says an edge is worn. Seeded streaks, never a
                    // uniform wash.
                    // Low-frequency streaks keep the wear readable at 7.8 mm per
                    // texel and, crucially, keep the tile edge gradient smooth.
                    float streak = PeriodicNoise01(seed ^ 0x53435241UL, u01 * 2f, v01, 6, 6);
                    float nearSeam = 1f - MathUtil.Clamp01(
                        Math.Min(DistanceToSeam(HeroVerticalSeams, u01),
                                 DistanceToSeam(HeroHorizontalSeams, v01)) / 0.05f);
                    float candidate = MathUtil.Clamp01(edgeMask * 1.6f + nearSeam * streak * 0.9f);
                    scratchMask = MathUtil.Clamp01((candidate - 0.2f) / 0.8f);
                    bareMetal = candidate > 0.55f ? 1f : 0f; // binary: scratched or painted
                    // A shut line is a gap (grime and shadow), never bare metal:
                    // the wear that gathers beside it does not brighten the groove.
                    if (seam)
                    {
                        bareMetal = 0f;
                        scratchMask *= 0.3f;
                    }
                    metalness = bareMetal;
                }

                float r = baseColor.R * shade;
                float g = baseColor.G * shade;
                float b = baseColor.B * shade;
                r = r + (edgeColorR - r) * edgeMask * 0.6f;
                g = g + (edgeColorG - g) * edgeMask * 0.6f;
                b = b + (edgeColorB - b) * edgeMask * 0.6f;
                if (panelDarken > 0f)
                {
                    r *= (1f - panelDarken);
                    g *= (1f - panelDarken);
                    b *= (1f - panelDarken);
                }
                if (scratchMask > 0f)
                {
                    // Bare metal under the paint: bright, slightly blue steel,
                    // blended continuously so no tile edge shows a step.
                    float wear = scratchMask * 0.45f;
                    r = r + (0.42f - r) * wear;
                    g = g + (0.44f - g) * wear;
                    b = b + (0.46f - b) * wear;
                }
                set.AlbedoR[i] = MathUtil.Clamp01(r);
                set.AlbedoG[i] = MathUtil.Clamp01(g);
                set.AlbedoB[i] = MathUtil.Clamp01(b);
                set.Metalness[i] = metalness >= 0.5f ? 1f : 0f;

                // --- Roughness: crevices and rust are rougher, worn edges smoother ---
                float rough = material.RoughnessDry + depth * 0.15f + stain * 0.05f + edgeMask * 0.35f;
                if (panelDarken > 0f) rough += 0.12f;   // shut lines hold grime
                rough -= 0.20f * scratchMask;           // bare metal polishes up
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
                int nx = Wrap(x + dx, w);
                int ny = Wrap(y + dy, height);
                sum += h[ny * w + nx];
                count++;
            }
            return sum / Math.Max(1, count);
        }

        public static float PeriodicNoise01(ulong seed, float u, float v, int cellsX, int cellsY)
        {
            if (cellsX < 1 || cellsY < 1) throw new ArgumentOutOfRangeException(nameof(cellsX));
            u -= (float)Math.Floor(u);
            v -= (float)Math.Floor(v);
            float fx = u * cellsX;
            float fy = v * cellsY;
            int ix = (int)Math.Floor(fx);
            int iy = (int)Math.Floor(fy);
            float tx = SmoothStep(fx - ix);
            float ty = SmoothStep(fy - iy);
            int x0 = Wrap(ix, cellsX);
            int x1 = Wrap(ix + 1, cellsX);
            int y0 = Wrap(iy, cellsY);
            int y1 = Wrap(iy + 1, cellsY);
            float top = Lerp(StableRandom.Hash01(seed, x0, y0), StableRandom.Hash01(seed, x1, y0), tx);
            float bottom = Lerp(StableRandom.Hash01(seed, x0, y1), StableRandom.Hash01(seed, x1, y1), tx);
            return Lerp(top, bottom, ty);
        }

        static void Blur(float[] height, int width, int rows, int passes)
        {
            var copy = new float[height.Length];
            for (int pass = 0; pass < passes; pass++)
            {
                Array.Copy(height, copy, height.Length);
                for (int y = 0; y < rows; y++)
                for (int x = 0; x < width; x++)
                {
                    float sum = 0f;
                    for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                        sum += copy[Wrap(y + dy, rows) * width + Wrap(x + dx, width)];
                    height[y * width + x] = sum / 9f;
                }
            }
        }

        static int Wrap(int value, int size) => (value % size + size) % size;
        static float Fraction(float value) => value - (float)Math.Floor(value);
        static float SmoothStep(float value) => value * value * (3f - 2f * value);
        static float Lerp(float a, float b, float t) => a + (b - a) * t;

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
