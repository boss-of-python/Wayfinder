using System;
using Wayfinder.Core;
using Wayfinder.World;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// How wet the ground is right now: <see cref="Fill"/> is standing-water depth normalized 0..1,
    /// <see cref="Ripple"/> is rain-ripple strength 0..1. Both only ever move by
    /// <see cref="PuddleWetnessRules.Step"/>, so they cannot pop.
    /// </summary>
    public struct PuddleState
    {
        public float Fill;
        public float Ripple;
        /// <summary>True while the weather is actively putting water down; the ripple target keys off it.</summary>
        public bool Raining;

        public override string ToString() =>
            "puddles fill=" + Fill.ToString("0.00") + " ripple=" + Ripple.ToString("0.00") +
            (Raining ? " raining" : " drying");
    }

    /// <summary>
    /// Phase H1, part B: puddles that verify their own physics, engine-free.
    /// <para>
    /// The old path had one <c>_WayfinderWetness</c> float that the driver set from the weather enum, so the
    /// ground went from bone dry to mirror-finish in a single frame and every surface tilted the same way.
    /// Here three things are separated and each is testable on its own:
    /// </para>
    /// <list type="number">
    /// <item>the <b>fill</b> integral — it rises much faster than it dries, which is the hysteresis that makes
    /// a shower feel like it lingers;</item>
    /// <item>the <b>ripple</b> envelope — only rain and storms ripple, and ripples stop before the ground has
    /// finished drying;</item>
    /// <item>the <b>slope gate</b> — water only pools where the surface normal points up, so cliffs and roofs
    /// never turn into mirrors.</item>
    /// </list>
    /// <para>Everything is exactly zero below LEVEL 6: the driver writes 0 into the puddle globals and the
    /// ground shader's wet terms are neutral, so LEVEL 0 stays pixel-identical.</para>
    /// </summary>
    public static class PuddleWetnessRules
    {
        /// <summary>First visual level that pools water at all (LEVEL 5 is damp, not pooled).</summary>
        public const int MinimumLevel = 6;

        /// <summary>Seconds to soak from dry to full under steady rain at <see cref="FillRatePerSecond"/>.</summary>
        public const float FillRatePerSecond = 0.55f;
        /// <summary>Storms put water down faster than rain — a downpour sheets in about a second.</summary>
        public const float StormFillRatePerSecond = 1.10f;
        /// <summary>Dry-out rate. Deliberately ~10× slower than fill: this is the hysteresis.</summary>
        public const float DryRatePerSecond = 0.055f;
        /// <summary>Ripple envelope attack/release, in envelope units per second.</summary>
        public const float RippleRisePerSecond = 2.40f;
        public const float RippleFallPerSecond = 1.10f;
        /// <summary>No ripples below this fill: rain hitting dry dust does not shimmer.</summary>
        public const float RippleMinimumFill = 0.25f;
        /// <summary>Albedo multiplier when completely soaked (the shader reads this as <c>_WayfinderWetDarken</c>).</summary>
        public const float SoakedDarken = 0.72f;
        /// <summary>Smoothness floor/ceiling the ground shader blends towards.</summary>
        public const float DampSmoothness = 0.35f;
        public const float PuddleSmoothness = 0.92f;
        /// <summary>A surface whose normal is more tilted than this never holds standing water.</summary>
        public const float PuddleSlopeNormalY = 0.92f;
        /// <summary>Upper slope edge of the gate; between the two the mask smoothsteps from 0 to full.</summary>
        public const float PuddleSlopeFadeNormalY = 0.98f;
        /// <summary>Largest step the integrator accepts, so one long frame cannot teleport the fill.</summary>
        public const float MaxStepSeconds = 0.25f;

        /// <summary>Wetlands are wet before it rains; the canyon floor is dust.</summary>
        public static float BaselineFillFor(WorldBiome biome)
        {
            switch (biome)
            {
                case WorldBiome.Wetlands: return 0.35f;
                case WorldBiome.City: return 0.20f;
                case WorldBiome.Forest: return 0.12f;
                case WorldBiome.Highlands: return 0.10f;
                case WorldBiome.Canyon: return 0.02f;
                default: return 0.08f;
            }
        }

        /// <summary>Where the fill is heading: the wetter of the weather and the biome, never above 1.</summary>
        public static float TargetFillFor(WeatherState weather, WorldBiome biome)
        {
            float weatherTarget;
            switch (weather)
            {
                case WeatherState.Rain: weatherTarget = 1.00f; break;
                case WeatherState.Storm: weatherTarget = 1.00f; break;
                case WeatherState.Snow: weatherTarget = 0.55f; break;   // meltwater, not a downpour
                case WeatherState.Fog: weatherTarget = 0.45f; break;
                case WeatherState.Overcast: weatherTarget = 0.30f; break;
                case WeatherState.Wind: weatherTarget = 0.20f; break;
                default: weatherTarget = 0.00f; break;
            }
            float baseline = BaselineFillFor(biome);
            return Math.Min(1f, Math.Max(weatherTarget, baseline));
        }

        public static bool IsRaining(WeatherState weather) =>
            weather == WeatherState.Rain || weather == WeatherState.Storm;

        static float FillRateFor(WeatherState weather) =>
            weather == WeatherState.Storm ? StormFillRatePerSecond : FillRatePerSecond;

        /// <summary>A ground state with the biome's baseline already soaked in and no ripples.</summary>
        public static PuddleState Initial(WorldBiome biome) => new PuddleState
        {
            Fill = BaselineFillFor(biome),
            Ripple = 0f,
            Raining = false
        };

        /// <summary>
        /// Advances both integrators by <paramref name="deltaSeconds"/> and returns the new state. The input
        /// state is never mutated, so a caller can snapshot it for a capture and step a copy.
        /// </summary>
        public static PuddleState Step(PuddleState state, WeatherState weather, WorldBiome biome, float deltaSeconds)
        {
            float dt = Clamp(deltaSeconds, 0f, MaxStepSeconds);
            bool raining = IsRaining(weather);

            float fill = Clamp(state.Fill, 0f, 1f);
            float target = TargetFillFor(weather, biome);
            if (fill < target) fill = Math.Min(target, fill + FillRateFor(weather) * dt);
            else if (fill > target) fill = Math.Max(target, fill - DryRatePerSecond * dt);

            float rippleTarget = raining ? 1f : 0f;
            float ripple = Clamp(state.Ripple, 0f, 1f);
            if (ripple < rippleTarget) ripple = Math.Min(rippleTarget, ripple + RippleRisePerSecond * dt);
            else if (ripple > rippleTarget) ripple = Math.Max(rippleTarget, ripple - RippleFallPerSecond * dt);
            // Ripples are gated by standing water: a drizzle on dry dust shows nothing.
            ripple *= FillGate(fill);

            return new PuddleState { Fill = fill, Ripple = ripple, Raining = raining };
        }

        /// <summary>0 below the fill where water would stand, ramping in over the first 20 %.</summary>
        public static float FillGate(float fill) => Clamp((Clamp(fill, 0f, 1f) - RippleMinimumFill) / 0.20f, 0f, 1f);

        /// <summary>
        /// The slope gate the ground shader uses per pixel: walls (normal.y below
        /// <see cref="PuddleSlopeNormalY"/>) hold no water, near-flat ground holds <paramref name="fill"/>.
        /// </summary>
        public static float PuddleMask(float normalY, float fill)
        {
            float slope = Clamp((normalY - PuddleSlopeNormalY) / (PuddleSlopeFadeNormalY - PuddleSlopeNormalY), 0f, 1f);
            return slope * slope * (3f - 2f * slope) * Clamp(fill, 0f, 1f);   // smoothstep, then depth
        }

        /// <summary>Smoothness the ground shader should blend towards: damp darkens first, puddles turn mirror-like.</summary>
        public static float SmoothnessFor(float fill)
        {
            float f = Clamp(fill, 0f, 1f);
            return DampSmoothness + (PuddleSmoothness - DampSmoothness) * (f * f);
        }

        /// <summary>Albedo multiplier: 1.0 bone dry, <see cref="SoakedDarken"/> under standing water.</summary>
        public static float WetDarkenFor(float fill) => 1f + (SoakedDarken - 1f) * Clamp(fill, 0f, 1f);

        /// <summary>What the driver publishes as <c>_WayfinderRippleStrength</c>: ripples × standing-water gate.</summary>
        public static float RippleStrengthFor(PuddleState state) => Clamp(state.Ripple, 0f, 1f) * FillGate(state.Fill);

        public static float Clamp(float value, float lo, float hi) =>
            value < lo ? lo : (value > hi ? hi : (float.IsNaN(value) ? lo : value));
    }
}
