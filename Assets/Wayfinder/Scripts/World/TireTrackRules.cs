using System;
using Wayfinder.Core;

namespace Wayfinder.World
{
    /// <summary>
    /// Whether a wheel leaves a mark, and how big the ring buffer that holds those marks may be (§F3).
    /// Engine-free so the answer is testable without a scene: only deformable ground holds a track, a mark is
    /// laid every <see cref="MinimumSpacingMeters"/> of wheel travel, and a stationary rig never scribbles.
    /// </summary>
    /// <summary>
    /// Which material a print belongs to. The ground decides it, and the view draws one instanced batch per class,
    /// so a mud track and a snow track can be two different colours in the same frame without per-instance colour.
    /// </summary>
    public enum TrackClass
    {
        /// <summary>Hard ground: no print at all.</summary>
        None = 0,
        /// <summary>Wet, dark, deep: the print a rig leaves in a rut.</summary>
        Mud = 1,
        /// <summary>Loose, pale, wide: sand takes the widest print of any surface.</summary>
        Sand = 2,
        /// <summary>Cold, bright, sharp-edged: snow holds an almost white print.</summary>
        Snow = 3,
        /// <summary>Dirt, gravel and matted grass: a soft brown scuff.</summary>
        Soil = 4,
    }

    public static class TireTrackRules
    {
        /// <summary>Wheel travel between two marks. Denser than this and the trail reads as a solid ribbon.</summary>
        public const float MinimumSpacingMeters = 0.75f;
        /// <summary>Marks are lifted this far off the terrain so they cannot z-fight it.</summary>
        public const float SurfaceOffsetMeters = 0.02f;
        /// <summary>Tread width.</summary>
        public const float WidthMeters = 0.34f;
        /// <summary>Length of the segment a single mark covers.</summary>
        public const float LengthMeters = 0.55f;
        /// <summary>Below this the rig is effectively parked; a track would look like a smudge.</summary>
        public const float MinimumSpeedMs = 0.35f;

        public const int CapacityHigh = 256;
        public const int CapacityBalanced = 128;
        public const int CapacityNone = 0;

        /// <summary>
        /// Ground that remembers a tyre: anything soft, loose or granular. Asphalt, rock and ice are hard
        /// surfaces — they must stay unmarked, which is the whole point of only doing this on deformable ground.
        /// </summary>
        public static bool IsDeformable(SurfaceType surface)
        {
            switch (surface)
            {
                case SurfaceType.ShallowMud:
                case SurfaceType.DeepMud:
                case SurfaceType.Sand:
                case SurfaceType.Gravel:
                case SurfaceType.PackedSnow:
                case SurfaceType.PackedDirt:
                case SurfaceType.Grass:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Deep mud records a print at walking pace; gravel needs a little more speed to bite.</summary>
        public const float MinimumSpeedMudMs = 0.30f;
        /// <summary>Loose gravel and dry dirt only take a print once the wheel is really rolling.</summary>
        public const float MinimumSpeedSoilMs = 0.50f;
        /// <summary>Snow records a print at a crawl — that is the point of a snow track.</summary>
        public const float MinimumSpeedSnowMs = 0.25f;

        /// <summary>How many print classes exist (0 = none, then mud, sand, snow, soil). One material each.</summary>
        public const int ClassCount = 5;

        /// <summary>
        /// A surface that stands for a class. A view uses it to ask the rules for a class's tint and opacity without
        /// holding a physics raycast, and the tests use it to prove the palette is ordered sensibly.
        /// </summary>
        public static SurfaceType SampleSurface(TrackClass kind)
        {
            switch (kind)
            {
                case TrackClass.Mud: return SurfaceType.DeepMud;
                case TrackClass.Sand: return SurfaceType.Sand;
                case TrackClass.Snow: return SurfaceType.PackedSnow;
                case TrackClass.Soil: return SurfaceType.Gravel;
                default: return SurfaceType.IntactAsphalt;
            }
        }

        /// <summary>The lifetime a print from this ground carries, in seconds (0 for hard ground).</summary>
        public static float LifetimeFor(SurfaceType surface) => LifetimeSecondsFor(surface);

        /// <summary>The material class a print from this ground belongs to.</summary>
        public static TrackClass ClassFor(SurfaceType surface)
        {
            switch (surface)
            {
                case SurfaceType.ShallowMud:
                case SurfaceType.DeepMud:
                    return TrackClass.Mud;
                case SurfaceType.Sand:
                    return TrackClass.Sand;
                case SurfaceType.PackedSnow:
                    return TrackClass.Snow;
                case SurfaceType.Gravel:
                case SurfaceType.PackedDirt:
                case SurfaceType.Grass:
                    return TrackClass.Soil;
                default:
                    return TrackClass.None;
            }
        }

        /// <summary>
        /// How much of the ground shows through the print, 0..1. Deep mud is a dark trench; loose sand only scuffs
        /// the surface; matted grass barely marks at all.
        /// </summary>
        public static float OpacityFor(SurfaceType surface)
        {
            switch (surface)
            {
                case SurfaceType.DeepMud: return 0.78f;
                case SurfaceType.ShallowMud: return 0.62f;
                case SurfaceType.Sand: return 0.42f;
                case SurfaceType.PackedSnow: return 0.50f;
                case SurfaceType.PackedDirt: return 0.55f;
                case SurfaceType.Gravel: return 0.34f;
                case SurfaceType.Grass: return 0.28f;
                default: return 0f;
            }
        }

        /// <summary>The print's own colour, per class: wet mud is near-black brown, snow is cold white.</summary>
        public static void TintFor(SurfaceType surface, out float red, out float green, out float blue)
        {
            switch (ClassFor(surface))
            {
                case TrackClass.Mud: red = 0.19f; green = 0.15f; blue = 0.11f; return;
                case TrackClass.Sand: red = 0.52f; green = 0.46f; blue = 0.35f; return;
                case TrackClass.Snow: red = 0.74f; green = 0.78f; blue = 0.82f; return;
                case TrackClass.Soil: red = 0.25f; green = 0.21f; blue = 0.16f; return;
                default: red = 0f; green = 0f; blue = 0f; return;
            }
        }

        /// <summary>Tread width per surface: sand spreads widest, matted grass narrowest.</summary>
        public static float WidthFor(SurfaceType surface)
        {
            switch (surface)
            {
                case SurfaceType.Sand: return 0.42f;
                case SurfaceType.PackedSnow: return 0.38f;
                case SurfaceType.ShallowMud:
                case SurfaceType.DeepMud: return 0.36f;
                case SurfaceType.Gravel:
                case SurfaceType.PackedDirt: return 0.32f;
                case SurfaceType.Grass: return 0.30f;
                default: return WidthMeters;
            }
        }

        /// <summary>How long a single print is, per surface — a wider print also covers more ground.</summary>
        public static float LengthFor(SurfaceType surface)
        {
            switch (surface)
            {
                case SurfaceType.Sand: return 0.60f;
                case SurfaceType.PackedSnow: return 0.58f;
                default: return LengthMeters;
            }
        }

        /// <summary>The speed a surface needs before it takes a print at all.</summary>
        public static float MinimumSpeedFor(SurfaceType surface)
        {
            switch (surface)
            {
                case SurfaceType.PackedSnow: return MinimumSpeedSnowMs;
                case SurfaceType.ShallowMud:
                case SurfaceType.DeepMud: return MinimumSpeedMudMs;
                case SurfaceType.Gravel:
                case SurfaceType.PackedDirt: return MinimumSpeedSoilMs;
                default: return MinimumSpeedMs;
            }
        }

        /// <summary>The last third of a print's life is spent narrowing to nothing, so a trail fades instead of ending.</summary>
        public const float TaperFraction = 0.35f;

        /// <summary>
        /// How long a print lasts, in seconds: a wet rut keeps its shape, loose sand and snow fill themselves in,
        /// and hard ground of course has no print to keep.
        /// </summary>
        public static float LifetimeSecondsFor(SurfaceType surface)
        {
            switch (surface)
            {
                case SurfaceType.DeepMud: return 150f;
                case SurfaceType.ShallowMud: return 110f;
                case SurfaceType.PackedDirt: return 90f;
                case SurfaceType.Gravel: return 70f;
                case SurfaceType.Sand: return 55f;
                case SurfaceType.PackedSnow: return 45f;
                case SurfaceType.Grass: return 35f;
                default: return 0f;
            }
        }

        /// <summary>
        /// Width multiplier for a print of a given age: 1 while it is fresh, then a taper over the last
        /// <see cref="TaperFraction"/> of its life, and 0 once it is gone. Geometry-only, so a fading trail costs no
        /// extra draw call and needs no per-instance colour.
        /// </summary>
        public static float AgeScaleForLifetime(float ageSeconds, float lifetimeSeconds)
        {
            if (lifetimeSeconds <= 0f) return 0f;
            if (ageSeconds <= 0f) return 1f;
            if (ageSeconds >= lifetimeSeconds) return 0f;
            float remaining = 1f - ageSeconds / lifetimeSeconds;
            if (remaining >= TaperFraction) return 1f;
            float scale = remaining / TaperFraction;
            return scale <= 0f ? 0f : (scale >= 1f ? 1f : scale);
        }

        /// <summary>Width multiplier for a print laid on <paramref name="surface"/> and aged by <paramref name="ageSeconds"/>.</summary>
        public static float AgeScale(float ageSeconds, SurfaceType surface) =>
            AgeScaleForLifetime(ageSeconds, LifetimeSecondsFor(surface));

        /// <summary>True when a print of this age is still worth drawing (below 2 % it is invisible anyway).</summary>
        public static bool IsVisible(float ageSeconds, SurfaceType surface) => AgeScale(ageSeconds, surface) > 0.02f;

        /// <summary>True when this wheel has rolled far enough, fast enough, on ground that holds a mark.</summary>
        public static bool ShouldEmit(float travelledMeters, SurfaceType surface, float speedMetersPerSecond) =>
            travelledMeters >= MinimumSpacingMeters &&
            speedMetersPerSecond >= MinimumSpeedFor(surface) &&
            IsDeformable(surface);

        /// <summary>
        /// Ring-buffer capacity for a quality tier. Battery-low and anything unrecognised-but-cheap draw
        /// nothing at all rather than a shorter trail that still costs a draw call.
        /// </summary>
        public static int CapacityFor(string qualityTier)
        {
            if (string.IsNullOrEmpty(qualityTier)) return CapacityBalanced;
            var tier = qualityTier.Replace("_", string.Empty).Replace("-", string.Empty).Trim();
            if (tier.Equals("High", StringComparison.OrdinalIgnoreCase)) return CapacityHigh;
            if (tier.Equals("Balanced", StringComparison.OrdinalIgnoreCase)) return CapacityBalanced;
            if (tier.StartsWith("Battery", StringComparison.OrdinalIgnoreCase)) return CapacityNone;
            if (tier.StartsWith("Level0", StringComparison.OrdinalIgnoreCase)) return CapacityNone;
            return CapacityBalanced;
        }
    }
}
