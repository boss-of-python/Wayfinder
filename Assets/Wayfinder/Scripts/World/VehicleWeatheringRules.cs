using System;
using Wayfinder.Core;

namespace Wayfinder.World
{
    /// <summary>How dirty the rig currently is, and which way its dirt is tinted.</summary>
    public struct VehicleWeathering
    {
        public float DirtLevel;
        public float Red;
        public float Green;
        public float Blue;

        public bool IsClean => DirtLevel <= 0.0001f;
    }

    /// <summary>
    /// Mud, dust and frost accumulate on the truck (§F3). Engine-free: the surface and the biome decide the
    /// rate and the colour, water washes it off in seconds, and a garage takes it all away at once.
    ///
    /// The cap is deliberately below 1.0 — a completely repainted truck loses the paint job the player paid for,
    /// so 85 % is as dirty as it ever gets.
    /// </summary>
    public static class VehicleWeatheringRules
    {
        public const float MaxDirt = 0.85f;
        /// <summary>Seconds of the dirtiest surface to reach <see cref="MaxDirt"/>.</summary>
        public const float SecondsToFullDirt = 240f;
        /// <summary>Seconds of clean water to reach zero.</summary>
        public const float WashSeconds = 6f;
        public const float WashingDepthMeters = 0.25f;
        /// <summary>A ford at walking pace scrubs; a stationary rig in a puddle just sits there.</summary>
        public const float MinimumWashSpeedMs = 0.5f;
        /// <summary>How fast the tint slides toward a new biome's colour per second.</summary>
        public const float TintBlendPerSecond = 0.35f;

        /// <summary>Dirt gained per second on this surface, relative to the worst one (deep mud = 1.0).</summary>
        public static float DirtRateFor(SurfaceType surface)
        {
            switch (surface)
            {
                case SurfaceType.DeepMud: return 1.0f;
                case SurfaceType.ShallowMud: return 0.65f;
                case SurfaceType.Sand: return 0.55f;
                case SurfaceType.PackedSnow: return 0.35f;
                case SurfaceType.Gravel: return 0.30f;
                case SurfaceType.PackedDirt: return 0.25f;
                case SurfaceType.Grass: return 0.18f;
                case SurfaceType.BrokenAsphalt: return 0.15f;
                default: return 0f;   // intact tarmac, rock and ice neither dirty nor clean
            }
        }

        /// <summary>The biome's own colour: forest loam, canyon dust, city soot, wetland silt, highland frost.</summary>
        public static void TintFor(WorldBiome biome, out float red, out float green, out float blue)
        {
            switch (biome)
            {
                case WorldBiome.Canyon: red = 0.62f; green = 0.42f; blue = 0.28f; return;
                case WorldBiome.City: red = 0.34f; green = 0.33f; blue = 0.32f; return;
                case WorldBiome.Wetlands: red = 0.30f; green = 0.27f; blue = 0.20f; return;
                case WorldBiome.Highlands: red = 0.72f; green = 0.76f; blue = 0.80f; return;
                default: red = 0.38f; green = 0.28f; blue = 0.18f; return;   // forest
            }
        }

        /// <summary>
        /// One tick of accumulation or washing. Water needs depth <b>and</b> movement, so parking in a puddle
        /// does not silently clean the truck; the garage is immediate.
        /// </summary>
        public static void Step(ref VehicleWeathering state, WorldBiome biome, SurfaceType surface,
            float speedMetersPerSecond, float waterDepthMeters, bool inGarage, float deltaSeconds)
        {
            if (deltaSeconds <= 0f) return;
            if (inGarage)
            {
                state.DirtLevel = 0f;
                return;
            }

            bool washing = waterDepthMeters >= WashingDepthMeters && speedMetersPerSecond >= MinimumWashSpeedMs;
            if (washing)
            {
                state.DirtLevel = Math.Max(0f, state.DirtLevel - deltaSeconds / WashSeconds);
                return;
            }

            float rate = DirtRateFor(surface);
            if (rate <= 0f) return;

            state.DirtLevel = Math.Min(MaxDirt, state.DirtLevel + rate * deltaSeconds / SecondsToFullDirt);

            TintFor(biome, out float red, out float green, out float blue);
            float blend = Math.Min(1f, TintBlendPerSecond * deltaSeconds);
            state.Red = state.Red + (red - state.Red) * blend;
            state.Green = state.Green + (green - state.Green) * blend;
            state.Blue = state.Blue + (blue - state.Blue) * blend;
        }

        /// <summary>How far the base colour is pushed toward the dirt tint (0 = pristine paint).</summary>
        public static float TintStrengthFor(VehicleWeathering state) =>
            Math.Clamp(state.DirtLevel / MaxDirt, 0f, 1f) * 0.75f;

        /// <summary>Smoothness lost to the coating: mud is not glossy.</summary>
        public static float RoughnessFor(VehicleWeathering state) =>
            Math.Clamp(state.DirtLevel / MaxDirt, 0f, 1f) * 0.15f;
    }
}
