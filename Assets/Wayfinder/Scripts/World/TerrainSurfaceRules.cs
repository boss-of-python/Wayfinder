using System;
using Wayfinder.Core;

namespace Wayfinder.World
{
    /// <summary>
    /// Phase I5, part A: what the ground does at LEVEL 3+ so it stops reading as tiled geometry.
    ///
    /// <para>
    /// Everything here is a number the ground <c>.shader</c> and the ground materials need, kept engine-free so it
    /// can be asserted without a GPU: the world-space scale and strength of the macro noise that breaks up a 1K
    /// tile, the slope band where exposed rock takes over from grass and soil, the albedo/smoothness curves wet
    /// ground follows (porous soil darkens more than stone), and the slow, wind-carried cloud-shadow modulation the
    /// climate feeds into the terrain.
    /// </para>
    /// <para>
    /// LEVEL 0–2 never see any of it: every strength answers exactly zero below <see cref="MinimumLevel"/>, which is
    /// the same contract the shader keeps by multiplying each term by a global that the driver leaves at 0.
    /// </para>
    /// </summary>
    public static class TerrainSurfaceRules
    {
        /// <summary>Lowest LEVEL whose ground gets macro variation, slope blending and cloud shadows.</summary>
        public const int MinimumLevel = 3;

        /// <summary>World-space wavelength of the low-frequency macro variation, metres.</summary>
        public const float MacroScaleMeters = 37f;
        /// <summary>Second, incommensurate octave that hides the repetition of the first.</summary>
        public const float MacroDetailScaleMeters = 11.3f;
        /// <summary>How far the macro noise may pull a tile's albedo (fraction, each way).</summary>
        public const float MacroContrast = 0.18f;
        /// <summary>How far it may lean the hue warm (dry, sun-bleached) or cool (damp, shaded).</summary>
        public const float MacroHueShift = 0.06f;

        /// <summary>Surface normal Y at which rock starts to show on a slope.</summary>
        public const float SlopeRockStart = 0.72f;
        /// <summary>Surface normal Y at which the slope is rock and nothing else.</summary>
        public const float SlopeRockFull = 0.55f;
        /// <summary>How much darker/wetter rock reads than soil at the same wetness.</summary>
        public const float RockWetDarkening = 0.72f;
        /// <summary>How much darker porous soil reads when soaked (physically: capillary fill).</summary>
        public const float SoilWetDarkening = 0.42f;
        /// <summary>How much smoother standing water makes the ground at full wetness.</summary>
        public const float WetSmoothnessLift = 0.55f;

        /// <summary>Peak darkening of a passing cloud shadow at full cloud cover (fraction).</summary>
        public const float CloudShadowContrast = 0.26f;
        /// <summary>Metres per second a cloud shadow drifts at 1 m/s of wind (larger clouds move faster than gusts).</summary>
        public const float CloudShadowDriftScale = 1.35f;
        /// <summary>World-space size of one cloud-shadow cell, metres.</summary>
        public const float CloudShadowCellMeters = 46f;

        /// <summary>True when this LEVEL gets the authored ground detail at all.</summary>
        public static bool ActiveAtLevel(int level) => level >= MinimumLevel;

        /// <summary>
        /// Rock weight for a surface normal: 0 on flat grass, 1 on a steep face. A smoothstep between
        /// <see cref="SlopeRockFull"/> and <see cref="SlopeRockStart"/>, so the boundary is a soft band rather than
        /// the razor edge the old single-threshold cut produced on ridge lines.
        /// </summary>
        public static float RockWeight(float normalY)
        {
            float t = MathUtil.Clamp01((SlopeRockStart - normalY) / (SlopeRockStart - SlopeRockFull));
            return t * t * (3f - 2f * t);
        }

        /// <summary>The complementary grass/soil weight (they always sum to one).</summary>
        public static float SoilWeight(float normalY) => 1f - RockWeight(normalY);

        /// <summary>
        /// The two-octave macro variation in -1..1 for a world position. Deterministic and cheap: the shader uses
        /// the same construction, so a test can assert that neighbours differ and that no tile period is repeated.
        /// </summary>
        public static float MacroVariation(float worldX, float worldZ, ulong seed = 1UL)
        {
            float a = ValueNoise(worldX / MacroScaleMeters, worldZ / MacroScaleMeters, seed);
            float b = ValueNoise(worldX / MacroDetailScaleMeters + 17.3f, worldZ / MacroDetailScaleMeters - 9.1f,
                seed ^ 0x9E3779B9UL);
            return MathUtil.Clamp(a * 0.68f + b * 0.32f, -1f, 1f);
        }

        /// <summary>The albedo multiplier the macro variation applies (1 ± <see cref="MacroContrast"/>).</summary>
        public static float MacroAlbedoMultiplier(float worldX, float worldZ, ulong seed = 1UL) =>
            1f + MacroContrast * MacroVariation(worldX, worldZ, seed);

        /// <summary>
        /// Albedo multiplier for wet ground. Porous soil holds water in its pores and goes much darker than stone
        /// does; the shader mixes the two ends by slope, and this is the arithmetic it mixes.
        /// </summary>
        public static float WetAlbedoMultiplier(float wetness01, float rockWeight)
        {
            float wet = MathUtil.Clamp01(wetness01);
            float rock = MathUtil.Clamp01(rockWeight);
            float soilDarkening = 1f - SoilWetDarkening * wet;
            float rockDarkening = 1f - RockWetDarkening * 0.35f * wet;
            return MathUtil.Clamp01(soilDarkening * (1f - rock) + rockDarkening * rock);
        }

        /// <summary>
        /// Smoothness lift for wet ground: water films the surface, so it reflects the sky long before the albedo
        /// visibly changes. Capped so a soaked hillside is not a mirror.
        /// </summary>
        public static float WetSmoothness(float baseSmoothness01, float wetness01) =>
            MathUtil.Clamp01(MathUtil.Clamp01(baseSmoothness01) + WetSmoothnessLift * MathUtil.Clamp01(wetness01));

        /// <summary>
        /// Strength of the drifting cloud-shadow modulation: nothing under a clear sky, strongest under a solid
        /// deck. Wind only changes how fast the patches move, never how dark they are.
        /// </summary>
        public static float CloudShadowStrength(float cloudCover01, float precipitation01)
        {
            float cover = MathUtil.Clamp01(cloudCover01);
            float shower = MathUtil.Clamp01(precipitation01);
            // Below ~30 % cover the shadows are still broken up by gaps between the clouds.
            float solid = MathUtil.Clamp01((cover - 0.30f) / 0.55f);
            return CloudShadowContrast * solid * (1f - 0.25f * shower);
        }

        /// <summary>
        /// The world-space offset of the cloud-shadow field after <paramref name="seconds"/> of wind. Clouds drift
        /// a little faster than the air at ground level, which is what makes the patches feel high up.
        /// </summary>
        public static void CloudShadowOffset(float seconds, float windSpeedMps, float windDirectionRad,
            out float offsetX, out float offsetZ)
        {
            float distance = seconds * MathUtil.Clamp(windSpeedMps, 0f, 40f) * CloudShadowDriftScale;
            offsetX = (float)Math.Cos(windDirectionRad) * distance / CloudShadowCellMeters;
            offsetZ = (float)Math.Sin(windDirectionRad) * distance / CloudShadowCellMeters;
        }

        /// <summary>
        /// One octave of bilinear value noise on a hashed lattice. The shader's `WayfinderMacroNoise` is the same
        /// function in HLSL (integer lattice, smoothstep interpolation), so the tests describe what the GPU does.
        /// </summary>
        public static float ValueNoise(float x, float z, ulong seed)
        {
            float fx = (float)Math.Floor(x);
            float fz = (float)Math.Floor(z);
            float tx = x - fx;
            float tz = z - fz;
            float sx = tx * tx * (3f - 2f * tx);
            float sz = tz * tz * (3f - 2f * tz);
            float n00 = Lattice(fx, fz, seed);
            float n10 = Lattice(fx + 1f, fz, seed);
            float n01 = Lattice(fx, fz + 1f, seed);
            float n11 = Lattice(fx + 1f, fz + 1f, seed);
            float a = n00 + (n10 - n00) * sx;
            float b = n01 + (n11 - n01) * sx;
            return (a + (b - a) * sz) * 2f - 1f;
        }

        /// <summary>A hashed lattice corner in 0..1, stable across platforms (integer hash, no float hashing).</summary>
        static float Lattice(float x, float z, ulong seed)
        {
            long ix = (long)x;
            long iz = (long)z;
            ulong h = seed;
            h ^= (ulong)ix * 0x9E3779B97F4A7C15UL;
            h ^= (ulong)iz * 0xC2B2AE3D27D4EB4FUL;
            h ^= h >> 30;
            h *= 0xBF58476D1CE4E5B9UL;
            h ^= h >> 27;
            h *= 0x94D049BB133111EBUL;
            h ^= h >> 31;
            return (h & 0xFFFFFFUL) / 16777215f;
        }
    }
}
