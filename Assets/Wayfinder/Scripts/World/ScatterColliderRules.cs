using System;

namespace Wayfinder.World
{
    /// <summary>
    /// Which streamed props are solid enough to stop a rig (issue A2 in the realism backlog).
    /// <para>
    /// Every scattered prop used to be spawned with no collider at all, so the car drove through pines,
    /// boulders, sheds and canopy posts alike. This rule answers "does this prop get a collider" from its
    /// verified catalog entry alone — category plus height from the AABB — and caps how many a single chunk
    /// may carry, because a box collider per candidate would put hundreds of colliders in one 256 m chunk
    /// and nobody has profiled that on a Moto G45 yet.
    /// </para>
    /// Engine-free, so the decision is testable without Unity.
    /// </summary>
    public static class ScatterColliderRules
    {
        /// <summary>
        /// Budget per chunk. Chosen so the worst case (a forest chunk of tall pines) adds at most this many
        /// static box colliders; it is a guess that needs a device profile before it is called safe.
        /// </summary>
        public const int MaxSolidCollidersPerChunk = 48;

        /// <summary>Trees shorter than this are saplings and can be driven over, as before.</summary>
        public const float MinimumTreeHeightMeters = 3f;

        /// <summary>Rocks shorter than this are stones a tyre should flatten over, not walls.</summary>
        public const float MinimumRockHeightMeters = 1.2f;

        /// <summary>Structures are always solid, whatever their height.</summary>
        public static bool IsSolidCategory(string category)
        {
            switch ((category ?? string.Empty).ToLowerInvariant())
            {
                case "building":
                case "landmark":
                case "camp":
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Solid enough to collide with, ignoring the per-chunk budget.</summary>
        public static bool IsSolid(string category, float heightMeters)
        {
            if (IsSolidCategory(category)) return true;
            switch ((category ?? string.Empty).ToLowerInvariant())
            {
                case "tree": return heightMeters >= MinimumTreeHeightMeters;
                case "rock": return heightMeters >= MinimumRockHeightMeters;
                default: return false;   // props, reeds, scrub, signposts, vehicles: never world colliders
            }
        }

        /// <summary>Verified AABB height of a catalog entry (0 when the bounds are missing).</summary>
        public static float HeightMeters(StreamingAssetDefinition def)
        {
            if (def == null) return 0f;
            float height = def.BoundsMax.y - def.BoundsMin.y;
            return height > 0f && !float.IsNaN(height) && !float.IsInfinity(height) ? height : 0f;
        }

        public static bool IsSolid(StreamingAssetDefinition def) =>
            def != null && IsSolid(def.Category, HeightMeters(def));

        /// <summary>
        /// The per-prop answer the streamer uses: solid <em>and</em> within this chunk's remaining budget.
        /// The caller owns the counter, because only it knows how many it has already added.
        /// </summary>
        public static bool ShouldAttachCollider(StreamingAssetDefinition def, int collidersAlreadyInChunk) =>
            IsSolid(def) && collidersAlreadyInChunk < MaxSolidCollidersPerChunk;
    }
}
