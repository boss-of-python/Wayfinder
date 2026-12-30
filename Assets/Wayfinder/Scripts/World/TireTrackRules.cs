using System;
using Wayfinder.Core;

namespace Wayfinder.World
{
    /// <summary>
    /// Whether a wheel leaves a mark, and how big the ring buffer that holds those marks may be (§F3).
    /// Engine-free so the answer is testable without a scene: only deformable ground holds a track, a mark is
    /// laid every <see cref="MinimumSpacingMeters"/> of wheel travel, and a stationary rig never scribbles.
    /// </summary>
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

        /// <summary>True when this wheel has rolled far enough, fast enough, on ground that holds a mark.</summary>
        public static bool ShouldEmit(float travelledMeters, SurfaceType surface, float speedMetersPerSecond) =>
            travelledMeters >= MinimumSpacingMeters &&
            speedMetersPerSecond >= MinimumSpeedMs &&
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
