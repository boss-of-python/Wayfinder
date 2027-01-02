using System;
using Wayfinder.Core;

namespace Wayfinder.World
{
    /// <summary>Which authored material family a renderer belongs to. Decided by name, engine-free.</summary>
    public enum VehicleSurfaceClass
    {
        /// <summary>Body paint: metallic clear-coat over a colour coat.</summary>
        BodyPaint = 0,
        /// <summary>Tyres, mud flaps and rubber trim: matte vulcanised black.</summary>
        Rubber = 1,
        /// <summary>Cab glass: tinted, very smooth, almost a mirror.</summary>
        Glass = 2,
        /// <summary>Bumpers, roof rack, exhaust and other brushed or anodised metal.</summary>
        Metal = 3,
        /// <summary>Anything that should not be touched (decals, lights, the winch cable).</summary>
        Untouched = 4,
    }

    /// <summary>What a binder should write for one renderer this frame.</summary>
    public readonly struct VehicleSurfaceSample
    {
        public readonly VehicleSurfaceClass Class;
        public readonly float Metallic;
        public readonly float Smoothness;
        /// <summary>0 = the authored material, 1 = fully weather-dulled. Used for the albedo darkening too.</summary>
        public readonly float Dull01;
        /// <summary>0 = dry, 1 = rain-soaked.</summary>
        public readonly float Wet01;

        public VehicleSurfaceSample(VehicleSurfaceClass surfaceClass, float metallic, float smoothness,
            float dull01, float wet01)
        {
            Class = surfaceClass;
            Metallic = metallic;
            Smoothness = smoothness;
            Dull01 = dull01;
            Wet01 = wet01;
        }

        public VehicleSurfaceSample WithSmoothness(float smoothness) =>
            new VehicleSurfaceSample(Class, Metallic, smoothness, Dull01, Wet01);
    }

    /// <summary>
    /// Phase I2, part B: what an expedition truck is actually made of, as numbers.
    ///
    /// <para>
    /// Four families, each with an authored band: metallic clear-coat paint (metallic 0.35–0.55, smoothness
    /// 0.68–0.82) that dulls toward matte 0.18 as mud and dust accumulate and regains its gloss when rain
    /// rinses it; vulcanised rubber (metallic 0, smoothness 0.12–0.20) that goes darker and slightly glossier
    /// when wet; tinted cab glass at 0.92; and brushed anodised steel at metallic 0.75, smoothness 0.45. The
    /// rules are pure functions of (class, dirt, wetness), so the binder never decides anything and the tests
    /// can prove the bands without a renderer.
    /// </para>
    /// <para>
    /// LEVEL 0–2 see none of it: <see cref="BindAtLevel"/> is the gate, and the binder restores every captured
    /// value below it, which is how the parity contract survives a material pass.
    /// </para>
    /// </summary>
    public static class VehicleMaterialRules
    {
        /// <summary>Lowest LEVEL whose vehicles carry the authored material families.</summary>
        public const int MinimumLevel = 3;

        // Authored bands (§I2).
        public const float PaintMetallicMin = 0.35f;
        public const float PaintMetallicMax = 0.55f;
        public const float PaintSmoothnessMin = 0.68f;
        public const float PaintSmoothnessMax = 0.82f;
        /// <summary>Where paint ends up under a full coating of mud: matte, never chalk-white.</summary>
        public const float PaintSmoothnessMuddy = 0.18f;
        public const float RubberSmoothnessMin = 0.12f;
        public const float RubberSmoothnessMax = 0.20f;
        public const float GlassSmoothness = 0.92f;
        public const float MetalMetallic = 0.75f;
        public const float MetalSmoothness = 0.45f;

        /// <summary>Metallic the paint loses at full dirt (mud is a dielectric: it kills the flake).</summary>
        public const float PaintMetallicMuddy = 0.22f;
        /// <summary>How much a wet tyre gains in gloss (water films the rubber).</summary>
        public const float RubberWetGain = 0.04f;
        /// <summary>How much darker a wet surface's albedo goes.</summary>
        public const float WetDarkening = 0.22f;
        /// <summary>How much darker a muddy surface's albedo goes.</summary>
        public const float DirtDarkening = 0.35f;

        /// <summary>
        /// Whitelist-first classification: only a name that clearly means rubber, glass, metal or an untouched
        /// part is treated as one; everything else is body paint. A rig whose meshes are called "body" and
        /// "body.001" therefore gets paint on both, which is the common case.
        /// </summary>
        public static VehicleSurfaceClass Classify(string rendererName)
        {
            string name = (rendererName ?? string.Empty).ToLowerInvariant();
            if (name.Length == 0) return VehicleSurfaceClass.BodyPaint;

            if (Contains(name, "tyre") || Contains(name, "tire") || Contains(name, "rubber") ||
                Contains(name, "mudflap") || Contains(name, "flap") || Contains(name, "wheel_cover"))
                return VehicleSurfaceClass.Rubber;

            if (Contains(name, "glass") || Contains(name, "window") || Contains(name, "windshield") ||
                Contains(name, "windscreen") || Contains(name, "cab_rear"))
                return VehicleSurfaceClass.Glass;

            if (Contains(name, "bumper") || Contains(name, "rack") || Contains(name, "exhaust") ||
                Contains(name, "steel") || Contains(name, "chrome") || Contains(name, "anod") ||
                Contains(name, "snorkel") || Contains(name, "bullbar") || Contains(name, "rollcage"))
                return VehicleSurfaceClass.Metal;

            if (Contains(name, "lamp") || Contains(name, "light") || Contains(name, "decal") ||
                Contains(name, "cable") || Contains(name, "winch_rope") || Contains(name, "badge") ||
                Contains(name, "mirror_face"))
                return VehicleSurfaceClass.Untouched;

            return VehicleSurfaceClass.BodyPaint;
        }

        static bool Contains(string haystack, string needle) => haystack.IndexOf(needle, StringComparison.Ordinal) >= 0;

        /// <summary>True when this LEVEL gets the authored families at all (LEVEL 0–2 do not).</summary>
        public static bool BindAtLevel(int level) => level >= MinimumLevel;

        /// <summary>0..1 dirt, from the weathering state (which is itself engine-free).</summary>
        public static float Dirt01(in VehicleWeathering weathering) =>
            MathUtil.Clamp01(weathering.DirtLevel / VehicleWeatheringRules.MaxDirt);

        /// <summary>
        /// The authored look of one surface class at a dirt and a wetness level. Pure: same inputs, same
        /// numbers, every time.
        /// </summary>
        public static VehicleSurfaceSample Sample(VehicleSurfaceClass surfaceClass, float dirt01, float wet01)
        {
            float dirt = MathUtil.Clamp01(dirt01);
            float wet = MathUtil.Clamp01(wet01);

            // Mud first, water second: a muddy truck that has just driven through a ford is both, and the
            // puddle does not wash the mud off by itself (VehicleWeatheringRules owns that).
            switch (surfaceClass)
            {
                case VehicleSurfaceClass.Rubber:
                    return new VehicleSurfaceSample(surfaceClass, 0f,
                        MathUtil.Clamp(RubberSmoothnessMin + (RubberSmoothnessMax - RubberSmoothnessMin) * 0.5f
                                       + RubberWetGain * wet
                                       - 0.03f * dirt, RubberSmoothnessMin, RubberSmoothnessMax),
                        dirt, wet);

                case VehicleSurfaceClass.Glass:
                    return new VehicleSurfaceSample(surfaceClass, 0.10f,
                        MathUtil.Clamp(GlassSmoothness + 0.04f * wet - 0.22f * dirt, 0.30f, 0.98f), dirt, wet);

                case VehicleSurfaceClass.Metal:
                    return new VehicleSurfaceSample(surfaceClass, MetalMetallic,
                        MathUtil.Clamp(MetalSmoothness + 0.10f * wet - 0.20f * dirt, 0.18f, 0.60f), dirt, wet);

                case VehicleSurfaceClass.Untouched:
                    return new VehicleSurfaceSample(surfaceClass, -1f, -1f, 0f, wet);

                default:
                    // Paint: clean gloss at 0.75 in the middle of the authored band, matte 0.18 under mud,
                    // and the metallic flake dies with the coating.
                    float clean = PaintSmoothnessMin + (PaintSmoothnessMax - PaintSmoothnessMin) * 0.5f;
                    float smoothness = clean + (PaintSmoothnessMuddy - clean) * dirt;
                    float metallic = PaintMetallicMin + (PaintMetallicMax - PaintMetallicMin) * 0.4f;
                    metallic += (PaintMetallicMuddy - metallic) * dirt;
                    return new VehicleSurfaceSample(surfaceClass, MathUtil.Clamp01(metallic),
                        MathUtil.Clamp(smoothness, PaintSmoothnessMuddy, PaintSmoothnessMax), dirt, wet);
            }
        }

        /// <summary>
        /// Wetness for the binder: rain soaks the rig in seconds, a ford soaks it at once, and it dries over
        /// about half a minute in the sun. Dirt is <see cref="VehicleWeatheringRules"/>'s job.
        /// </summary>
        public static float WetnessStep(float wetness01, float precipitation01, float waterDepthMeters,
            float deltaSeconds)
        {
            float wet = MathUtil.Clamp01(wetness01);
            if (deltaSeconds <= 0f) return wet;
            if (waterDepthMeters >= VehicleWeatheringRules.WashingDepthMeters) return 1f;
            float target = MathUtil.Clamp01(precipitation01);
            if (target > wet)
            {
                // Rain wets fast: soaked in about six seconds of real rain.
                wet += (target - wet) * MathUtil.Clamp01(deltaSeconds / 6f) * 2.0f;
            }
            else
            {
                // And dries slowly: about thirty seconds from soaked to dry.
                wet -= deltaSeconds / 30f * (0.35f + 0.65f * (1f - target));
            }
            return MathUtil.Clamp01(wet);
        }

        /// <summary>The albedo multiplier for a surface: wet and muddy both darken it.</summary>
        public static float AlbedoMultiplier(in VehicleSurfaceSample sample) =>
            MathUtil.Clamp01(1f - WetDarkening * sample.Wet01 - DirtDarkening * sample.Dull01 * 0.8f);

        /// <summary>One-line description for logs and the fidelity HUD.</summary>
        public static string Describe(VehicleSurfaceClass surfaceClass, in VehicleSurfaceSample sample)
        {
            if (surfaceClass == VehicleSurfaceClass.Untouched) return surfaceClass + " (authored)";
            return surfaceClass + " metallic " + sample.Metallic.ToString("0.00") +
                   " smoothness " + sample.Smoothness.ToString("0.00") +
                   " (dirt " + sample.Dull01.ToString("0.00") + ", wet " + sample.Wet01.ToString("0.00") + ")";
        }
    }
}
