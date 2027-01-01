using System;
using Wayfinder.Core;
using Wayfinder.World;

namespace Wayfinder.Presentation
{
    /// <summary>One biome's water body: body colour, absorption and how wide the shoreline foam reads.</summary>
    public readonly struct WaterPalette
    {
        /// <summary>Colour at the surface edge (shallow).</summary>
        public readonly LinearRgb Shallow;
        /// <summary>Colour in deep water.</summary>
        public readonly LinearRgb Deep;
        /// <summary>How strongly the water absorbs its own tint (0 = clean, 1 = opaque mud).</summary>
        public readonly float Absorption;
        /// <summary>Shoreline foam band width, metres.</summary>
        public readonly float FoamWidthMeters;

        public WaterPalette(LinearRgb shallow, LinearRgb deep, float absorption, float foamWidthMeters)
        {
            Shallow = shallow;
            Deep = deep;
            Absorption = MathUtil.Clamp01(absorption);
            FoamWidthMeters = Math.Max(0.05f, foamWidthMeters);
        }

        public override string ToString() =>
            "water shallow=" + Shallow + " deep=" + Deep + " absorption=" + Absorption.ToString("0.00") +
            " foam=" + FoamWidthMeters.ToString("0.00") + "m";
    }

    /// <summary>Where the wake is, how strong it is and how far its ring has grown.</summary>
    public readonly struct WaterWakeState
    {
        public readonly float X;
        public readonly float Z;
        public readonly float Strength;
        /// <summary>Ring radius in metres; grows with the time since the rig entered the water.</summary>
        public readonly float RadiusMeters;
        /// <summary>Seconds the rig has been in the water; the shader animates the ring off this.</summary>
        public readonly float AgeSeconds;

        public WaterWakeState(float x, float z, float strength, float radiusMeters, float ageSeconds)
        {
            X = x;
            Z = z;
            Strength = MathUtil.Clamp01(strength);
            RadiusMeters = Math.Max(0f, radiusMeters);
            AgeSeconds = Math.Max(0f, ageSeconds);
        }

        public bool Active => Strength > 0.001f;

        public override string ToString() =>
            "wake (" + X.ToString("0.0") + ", " + Z.ToString("0.0") + ") strength=" + Strength.ToString("0.00") +
            " r=" + RadiusMeters.ToString("0.0") + "m age=" + AgeSeconds.ToString("0.0") + "s";
    }

    /// <summary>
    /// Phase H3, part A: the numbers behind <c>Wayfinder/Water</c>, engine-free (LEVEL 5+).
    ///
    /// Before this the fords, creeks and canals were flat unlit slabs: no wave, no reflection, no trace that the
    /// player had driven through them. Three decisions live here so they can be asserted:
    /// <list type="bullet">
    /// <item>the <b>biome palette</b> — highland streams are clear teal, the wetlands basin is murky olive, the
    /// canyon wash is muddy and the city canals are dark slate;</item>
    /// <item>the <b>wake</b> — strength is how fast the rig is going *and* how deep it is in, so a dry axle
    /// crossing a puddle leaves nothing, and the ring expands at a fixed rate from the entry point; and</item>
    /// <item>the <b>shoreline foam</b> — a biome-specific band that only shows where the water is shallow.</item>
    /// </list>
    /// </summary>
    public static class WaterSurfaceRules
    {
        /// <summary>First visual level that replaces the flat water.</summary>
        public const int MinimumLevel = 5;

        /// <summary>Below this speed a rig in water pushes nothing worth drawing.</summary>
        public const float WakeMinimumSpeedKph = 6f;
        /// <summary>Speed at which the wake reaches full strength.</summary>
        public const float WakeFullSpeedKph = 34f;
        /// <summary>Submersion at which the wake reaches full strength (an axle-deep ford).</summary>
        public const float WakeFullSubmersionMeters = 0.35f;
        /// <summary>How fast the ring expands, metres per second.</summary>
        public const float WakeRingGrowthMetersPerSecond = 3.4f;
        /// <summary>Longest a wake is allowed to keep growing before it is irrelevant.</summary>
        public const float WakeMaximumAgeSeconds = 6f;

        static readonly WaterPalette Highlands =
            new WaterPalette(new LinearRgb(0.30f, 0.66f, 0.66f), new LinearRgb(0.06f, 0.30f, 0.38f), 0.25f, 0.30f);
        static readonly WaterPalette Wetlands =
            new WaterPalette(new LinearRgb(0.34f, 0.36f, 0.20f), new LinearRgb(0.14f, 0.16f, 0.08f), 0.72f, 0.55f);
        static readonly WaterPalette Canyon =
            new WaterPalette(new LinearRgb(0.46f, 0.36f, 0.20f), new LinearRgb(0.22f, 0.16f, 0.08f), 0.80f, 0.40f);
        static readonly WaterPalette City =
            new WaterPalette(new LinearRgb(0.22f, 0.28f, 0.30f), new LinearRgb(0.07f, 0.10f, 0.12f), 0.60f, 0.45f);
        static readonly WaterPalette Forest =
            new WaterPalette(new LinearRgb(0.26f, 0.44f, 0.36f), new LinearRgb(0.07f, 0.20f, 0.18f), 0.45f, 0.35f);

        /// <summary>The palette for a biome. The highlands run clear, the wetlands run murky — that is the point.</summary>
        public static WaterPalette For(WorldBiome biome)
        {
            switch (biome)
            {
                case WorldBiome.Highlands: return Highlands;
                case WorldBiome.Wetlands: return Wetlands;
                case WorldBiome.Canyon: return Canyon;
                case WorldBiome.City: return City;
                default: return Forest;
            }
        }

        /// <summary>
        /// Wake strength from speed and submersion: the product of "is it moving?" and "is it actually in the
        /// water?", so neither a fast rig on a bridge nor a parked rig in a ford makes a wake.
        /// </summary>
        public static float WakeStrength(float speedKph, float submersionMeters)
        {
            if (!(speedKph > 0f) || float.IsNaN(speedKph)) return 0f;
            if (!(submersionMeters > 0.02f) || float.IsNaN(submersionMeters)) return 0f;
            float speed01 = MathUtil.Clamp01((speedKph - WakeMinimumSpeedKph) / (WakeFullSpeedKph - WakeMinimumSpeedKph));
            float depth01 = MathUtil.Clamp01(submersionMeters / WakeFullSubmersionMeters);
            return MathUtil.Clamp01(speed01 * depth01);
        }

        /// <summary>The whole wake, including the ring radius implied by its age.</summary>
        public static WaterWakeState Wake(float speedKph, float submersionMeters, float x, float z, float ageSeconds)
        {
            float strength = WakeStrength(speedKph, submersionMeters);
            float age = MathUtil.Clamp(ageSeconds, 0f, WakeMaximumAgeSeconds);
            return new WaterWakeState(x, z, strength, 1.2f + age * WakeRingGrowthMetersPerSecond, age);
        }

        /// <summary>How wide the shoreline foam band is for a biome, in metres.</summary>
        public static float ShoreFoamWidthMeters(WorldBiome biome) => For(biome).FoamWidthMeters;

        /// <summary>
        /// Foam only exists where the water is shallow: returns 0..1 for a given depth, falling to zero at
        /// <paramref name="bandMeters"/> × 3.
        /// </summary>
        public static float ShoreFoam(float depthMeters, float bandMeters)
        {
            if (!(depthMeters > 0f) || float.IsNaN(depthMeters)) return 1f;
            float band = Math.Max(0.05f, bandMeters) * 3f;
            return 1f - MathUtil.Clamp01(depthMeters / band);
        }

        /// <summary>How much of the body colour the water absorbs, for the shader's tint mix.</summary>
        public static float AbsorptionFor(WorldBiome biome) => For(biome).Absorption;
    }
}
