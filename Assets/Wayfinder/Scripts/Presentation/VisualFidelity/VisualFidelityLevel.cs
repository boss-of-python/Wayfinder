using System;
using Wayfinder.Core;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// The cumulative visual-upgrade ladder adapted from the owner's
    /// "10 Prompts for a Realistic Game" sheet (three.js edition) to Wayfinder's
    /// Unity 6 / URP mobile renderer. See <c>Docs/VISUAL_FIDELITY_LEVELS.md</c>.
    ///
    /// LEVEL is one number, 0..9, switchable live with keys 0-9
    /// (<see cref="VisualFidelityDriver"/>). Features are CUMULATIVE: level N
    /// keeps every feature of level N-1 and adds exactly one. LEVEL 0 is
    /// contractually today's look — no HDR buffer switch, no post-processing,
    /// no fog/lighting/scatter change — so a LEVEL 0 capture must match the
    /// pre-ladder game pixel-for-pixel at the same frozen moment.
    /// </summary>
    public static class VisualFidelity
    {
        public const int MinLevel = 0;
        public const int MaxLevel = 9;

        /// <summary>Seed for every visual generator. Fixed so the same moment always
        /// gives the same picture (prompt 1). Scenery that persists game state uses
        /// <see cref="Wayfinder.World.WorldConstants.CanonicalWorldSeed"/> instead.</summary>
        public const int CanonicalVisualSeed = 20261226;

        static readonly string[] Names =
        {
            "LEVEL 0 — Baseline (today's look)",
            "LEVEL 1 — Procedural instancing",
            "LEVEL 2 — PBR materials",
            "LEVEL 3 — One sun + sky light",
            "LEVEL 4 — Ground-truth ambient occlusion",
            "LEVEL 5 — Planar reflections (wet ground)",
            "LEVEL 6 — Emissive lights + bloom",
            "LEVEL 7 — Volumetric light in mist",
            "LEVEL 8 — Weather, motion blur, camera weight",
            "LEVEL 9 — Film grade (ACES, final pass)",
        };

        public static int ClampLevel(int level) => level < MinLevel ? MinLevel : (level > MaxLevel ? MaxLevel : level);

        public static string Name(int level) => Names[ClampLevel(level)];

        /// <summary>True for a single ASCII digit '0'..'9' (keyboard row / numpad mapping
        /// lives in the Unity driver; this is the testable core).</summary>
        public static bool TryParseDigitKey(char key, out int level)
        {
            if (key >= '0' && key <= '9')
            {
                level = key - '0';
                return true;
            }
            level = MinLevel;
            return false;
        }

        public static int ParseLevel(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return MinLevel;
            int parsed;
            return int.TryParse(text.Trim(), out parsed) ? ClampLevel(parsed) : MinLevel;
        }

        /// <summary>Features switched on at <paramref name="level"/> (cumulative).</summary>
        public static VisualFeature FeaturesForLevel(int level)
        {
            level = ClampLevel(level);
            var f = VisualFeature.None;
            if (level >= 1) f |= VisualFeature.ProceduralInstancing;
            if (level >= 2) f |= VisualFeature.PbrMaterials;
            if (level >= 3) f |= VisualFeature.DirectionalSkyLighting;
            if (level >= 4) f |= VisualFeature.GroundTruthAmbientOcclusion;
            if (level >= 5) f |= VisualFeature.PlanarReflections;
            if (level >= 6) f |= VisualFeature.EmissiveAndBloom;
            if (level >= 7) f |= VisualFeature.VolumetricLight;
            if (level >= 8) f |= VisualFeature.WeatherAndMotion;
            if (level >= 9) f |= VisualFeature.FilmGrade;
            return f;
        }

        /// <summary>Lowest level that introduces <paramref name="feature"/>
        /// (<see cref="MaxLevel"/> + 1 for <see cref="VisualFeature.None"/>).</summary>
        public static int LevelForFeature(VisualFeature feature)
        {
            if (feature == VisualFeature.None) return MaxLevel + 1;
            if ((feature & VisualFeature.ProceduralInstancing) != 0) return 1;
            if ((feature & VisualFeature.PbrMaterials) != 0) return 2;
            if ((feature & VisualFeature.DirectionalSkyLighting) != 0) return 3;
            if ((feature & VisualFeature.GroundTruthAmbientOcclusion) != 0) return 4;
            if ((feature & VisualFeature.PlanarReflections) != 0) return 5;
            if ((feature & VisualFeature.EmissiveAndBloom) != 0) return 6;
            if ((feature & VisualFeature.VolumetricLight) != 0) return 7;
            if ((feature & VisualFeature.WeatherAndMotion) != 0) return 8;
            if ((feature & VisualFeature.FilmGrade) != 0) return 9;
            return MaxLevel + 1;
        }
    }

    [Flags]
    public enum VisualFeature
    {
        None = 0,
        ProceduralInstancing = 1 << 0,
        PbrMaterials = 1 << 1,
        DirectionalSkyLighting = 1 << 2,
        GroundTruthAmbientOcclusion = 1 << 3,
        PlanarReflections = 1 << 4,
        EmissiveAndBloom = 1 << 5,
        VolumetricLight = 1 << 6,
        WeatherAndMotion = 1 << 7,
        FilmGrade = 1 << 8,
    }

    /// <summary>
    /// Mobile quality tiers (mirrors <c>quality_tiers.json</c> / Platform
    /// <c>QualityTier</c> by name). The three.js sheet prices every effect for a
    /// desktop GPU; Wayfinder must ship on phones, so each tier caps the ladder
    /// and scales the expensive passes. Caps are starting budgets — none of
    /// them is a device measurement (KI-050).
    /// </summary>
    public enum VisualFidelityTier
    {
        BatteryLow = 0,
        Balanced = 1,
        High = 2,
    }

    public static class VisualFidelityTierRules
    {
        /// <summary>Highest LEVEL reachable on this tier. BatteryLow stops before the
        /// second-render and ray-march passes; Balanced stops before weather/motion
        /// blur and the film grade; High (editor/desktop reference) reaches 9.</summary>
        public static int MaxLevelForTier(VisualFidelityTier tier)
        {
            switch (tier)
            {
                case VisualFidelityTier.BatteryLow: return 3;
                case VisualFidelityTier.Balanced: return 7;
                default: return VisualFidelity.MaxLevel;
            }
        }

        public static int EffectiveLevel(int requestedLevel, VisualFidelityTier tier)
        {
            int capped = Math.Min(VisualFidelity.ClampLevel(requestedLevel), MaxLevelForTier(tier));
            return Math.Max(VisualFidelity.MinLevel, capped);
        }

        public static VisualFidelityTier ParseTier(string name)
        {
            if (string.Equals(name, "BatteryLow", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, "Low", StringComparison.OrdinalIgnoreCase))
                return VisualFidelityTier.BatteryLow;
            if (string.Equals(name, "High", StringComparison.OrdinalIgnoreCase))
                return VisualFidelityTier.High;
            return VisualFidelityTier.Balanced;
        }

        /// <summary>Linear-RGB helper used by profiles/materials (no UnityEngine.Color
        /// in the engine-free core, so headless tests can assert on it).</summary>
        public static void Clamp01Rgb(ref float r, ref float g, ref float b)
        {
            r = MathUtil.Clamp01(r);
            g = MathUtil.Clamp01(g);
            b = MathUtil.Clamp01(b);
        }
    }

    /// <summary>Small linear-space RGB triple (reflectance / light colour).</summary>
    public readonly struct LinearRgb
    {
        public readonly float R;
        public readonly float G;
        public readonly float B;

        public LinearRgb(float r, float g, float b)
        {
            R = r;
            G = g;
            B = b;
        }

        public float Mean => (R + G + B) / 3f;

        public float MaxChannel => Math.Max(R, Math.Max(G, B));

        public bool IsFinite =>
            !float.IsNaN(R) && !float.IsInfinity(R) &&
            !float.IsNaN(G) && !float.IsInfinity(G) &&
            !float.IsNaN(B) && !float.IsInfinity(B);

        /// <summary>Per-channel clamp to [0, cap]. PBR albedo uses cap 0.8 (prompt 3:
        /// "nothing above 0.8"); light colours may exceed 1 and must not use this.</summary>
        public LinearRgb ClampedTo(float cap)
        {
            float c = Math.Max(0f, cap);
            return new LinearRgb(
                MathUtil.Clamp(R, 0f, c),
                MathUtil.Clamp(G, 0f, c),
                MathUtil.Clamp(B, 0f, c));
        }

        public LinearRgb Scaled(float factor) => new LinearRgb(R * factor, G * factor, B * factor);

        public override string ToString() => string.Format(
            System.Globalization.CultureInfo.InvariantCulture, "({0:0.###},{1:0.###},{2:0.###})", R, G, B);
    }
}
