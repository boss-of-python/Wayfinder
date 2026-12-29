using System;
using System.Collections.Generic;
using Wayfinder.Core;
using Wayfinder.World;

namespace Wayfinder.Presentation
{
    /// <summary>Biome-matched precipitation (prompt 9: "light rain, or dust, snow, leaves").</summary>
    public enum WeatherMode
    {
        None = 0,
        Rain = 1,
        Dust = 2,
        Snow = 3,
    }

    /// <summary>
    /// Prompt 9 / LEVEL 8 weather + speed, engine-free half: which precipitation a
    /// biome gets, how fast it falls, how much the vehicle's motion shears it, and
    /// how much spray a wheel throws up on a given surface.
    ///
    /// The driver feeds these numbers to the GPU streak shader
    /// (<c>Assets/Wayfinder/Shaders/WeatherStreaks.shader</c>), which wraps each
    /// particle inside a camera-centred box in the vertex shader — no per-frame CPU
    /// matrix loop, and drift accumulates incrementally so a steering input cannot
    /// teleport the field (the ISS-008 bug class).
    /// </summary>
    public static class WeatherRules
    {
        /// <summary>Half-extent of the camera-centred precipitation box (metres).</summary>
        public const float BoxHalfExtentMeters = 22f;

        /// <summary>Particle budget per tier (one instanced draw either way).</summary>
        public const int HighStreakCount = 3000;
        public const int BalancedStreakCount = 1400;
        public const int BatteryLowStreakCount = 0;

        public static WeatherMode ModeFor(WorldBiome biome)
        {
            switch (biome)
            {
                case WorldBiome.Canyon: return WeatherMode.Dust;
                case WorldBiome.Highlands: return WeatherMode.Snow;
                case WorldBiome.Wetlands:
                case WorldBiome.City:
                case WorldBiome.Forest:
                default:
                    return WeatherMode.Rain;
            }
        }

        public static int StreakCountFor(VisualFidelityTier tier)
        {
            switch (tier)
            {
                case VisualFidelityTier.High: return HighStreakCount;
                case VisualFidelityTier.Balanced: return BalancedStreakCount;
                default: return BatteryLowStreakCount;
            }
        }

        /// <summary>Fall speed in m/s for a mode (snow drifts, dust hangs, rain falls).</summary>
        public static float FallSpeed(WeatherMode mode)
        {
            switch (mode)
            {
                case WeatherMode.Rain: return 11f;
                case WeatherMode.Snow: return 1.6f;
                case WeatherMode.Dust: return 0.7f;
                default: return 0f;
            }
        }

        /// <summary>Horizontal drift speed in m/s (wind), independent of the vehicle.</summary>
        public static float WindSpeed(WeatherMode mode, float windPhase)
        {
            float gust = 0.5f + 0.5f * (float)Math.Sin(windPhase);
            switch (mode)
            {
                case WeatherMode.Rain: return 1.6f + gust * 1.4f;
                case WeatherMode.Snow: return 0.6f + gust * 0.8f;
                case WeatherMode.Dust: return 2.4f + gust * 2.2f;
                default: return 0f;
            }
        }

        /// <summary>
        /// How strongly the vehicle's own velocity drags the precipitation with it,
        /// 0..1. This is what makes rain lean backwards at speed without ever
        /// depending on total elapsed time (the ISS-008 teleport bug).
        /// </summary>
        public static float SpeedShear(WeatherMode mode, float speedKph)
        {
            float ramp = MathUtil.Clamp01(Math.Abs(speedKph) / 70f);
            switch (mode)
            {
                case WeatherMode.Rain: return ramp * 0.55f;
                case WeatherMode.Snow: return ramp * 0.85f;
                case WeatherMode.Dust: return ramp * 0.4f;
                default: return 0f;
            }
        }

        /// <summary>Particle size in metres for a mode (rain streaks are long and thin).</summary>
        public static float StreakLength(WeatherMode mode)
        {
            switch (mode)
            {
                case WeatherMode.Rain: return 0.55f;
                case WeatherMode.Snow: return 0.06f;
                case WeatherMode.Dust: return 0.03f;
                default: return 0f;
            }
        }

        /// <summary>Brightening near a lamp: particles catch light inside its range.</summary>
        public static float LampBrightness(float distanceMeters, float rangeMeters)
        {
            if (rangeMeters <= 0f) return 0f;
            return MathUtil.Clamp01(1f - Math.Abs(distanceMeters) / rangeMeters);
        }

        public static List<string> Validate()
        {
            var errors = new List<string>();
            if (ModeFor(WorldBiome.Forest) != WeatherMode.Rain) errors.Add("forest is a rain biome");
            if (ModeFor(WorldBiome.Canyon) != WeatherMode.Dust) errors.Add("canyon is a dust biome");
            if (ModeFor(WorldBiome.Highlands) != WeatherMode.Snow) errors.Add("highlands is a snow biome");
            if (StreakCountFor(VisualFidelityTier.Balanced) > StreakCountFor(VisualFidelityTier.High))
                errors.Add("balanced tier must not out-spend high");
            if (FallSpeed(WeatherMode.Snow) >= FallSpeed(WeatherMode.Rain)) errors.Add("snow must fall slower than rain");
            foreach (WeatherMode mode in Enum.GetValues(typeof(WeatherMode)))
            {
                float shear = SpeedShear(mode, 200f);
                if (shear < 0f || shear > 1f) errors.Add(mode + " shear outside [0,1]");
            }
            return errors;
        }
    }

    /// <summary>
    /// Prompt 9 / LEVEL 8 wheel spray: how much material a spinning wheel throws up
    /// on a surface at a speed. Pure numbers so the pooled spray emitters can be
    /// asserted without a particle system.
    /// </summary>
    public static class WheelSprayRules
    {
        /// <summary>Below this speed a wheel throws nothing worth drawing.</summary>
        public const float MinimumSpeedKph = 8f;
        /// <summary>Speed at which spray reaches full strength.</summary>
        public const float FullSpeedKph = 55f;
        public const int HighPoolPerWheel = 48;
        public const int BalancedPoolPerWheel = 24;

        /// <summary>0..1 spray strength for a surface; asphalt throws almost nothing.</summary>
        public static float SurfaceFactor(SurfaceType surface, float wetness)
        {
            float wet = MathUtil.Clamp01(wetness);
            switch (surface)
            {
                case SurfaceType.DeepMud: return 1f;
                case SurfaceType.ShallowMud: return 0.8f;
                case SurfaceType.Grass: return 0.55f * (0.4f + wet * 0.6f);
                case SurfaceType.PackedDirt: return 0.5f * (0.4f + wet * 0.6f);
                case SurfaceType.Gravel: return 0.42f;
                case SurfaceType.Sand: return 0.35f;
                case SurfaceType.PackedSnow: return 0.85f;
                case SurfaceType.Ice: return 0.25f;
                case SurfaceType.BrokenAsphalt: return 0.22f * (0.3f + wet * 0.7f);
                case SurfaceType.Rock: return 0.12f;
                case SurfaceType.IntactAsphalt: return 0.10f * wet;
                default: return 0.2f;
            }
        }

        /// <summary>Emission strength in [0,1] from speed and surface.</summary>
        public static float Strength(float speedKph, SurfaceType surface, float wetness)
        {
            float abs = Math.Abs(speedKph);
            if (abs <= MinimumSpeedKph) return 0f;
            float speedRamp = MathUtil.Clamp01((abs - MinimumSpeedKph) / (FullSpeedKph - MinimumSpeedKph));
            return MathUtil.Clamp01(speedRamp * SurfaceFactor(surface, wetness));
        }

        /// <summary>Particles spawned per second per wheel.</summary>
        public static float EmissionPerSecond(float speedKph, SurfaceType surface, float wetness, int poolSize)
        {
            if (poolSize <= 0) return 0f;
            return Strength(speedKph, surface, wetness) * poolSize * 1.4f;
        }

        /// <summary>Lifetime in seconds: a fine mist lingers, mud clods drop quickly.</summary>
        public static float LifetimeSeconds(SurfaceType surface)
        {
            switch (surface)
            {
                case SurfaceType.DeepMud:
                case SurfaceType.ShallowMud:
                    return 0.55f;
                case SurfaceType.PackedSnow:
                    return 0.9f;
                default:
                    return 0.7f;
            }
        }

        /// <summary>Initial upward/backward launch speed in m/s.</summary>
        public static float LaunchSpeed(float speedKph, SurfaceType surface)
        {
            float abs = Math.Abs(speedKph);
            float baseSpeed = 1.5f + MathUtil.Clamp01(abs / 80f) * 3.5f;
            return baseSpeed * (SurfaceFactor(surface, 0.7f) * 0.6f + 0.4f);
        }

        public static int PoolSizeFor(VisualFidelityTier tier)
        {
            switch (tier)
            {
                case VisualFidelityTier.High: return HighPoolPerWheel;
                case VisualFidelityTier.Balanced: return BalancedPoolPerWheel;
                default: return 0;
            }
        }
    }
}
