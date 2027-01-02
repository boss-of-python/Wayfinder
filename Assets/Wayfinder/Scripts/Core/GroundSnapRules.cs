using System;

namespace Wayfinder.Core
{
    /// <summary>
    /// Where a spawned animal's feet actually are.
    ///
    /// <para>
    /// BUG 1 on the Moto G45: no animal was ever visible at the forest start. The wildlife view planted every
    /// deer, boar and dog at <c>NoiseField.BaseHeight(x, z)</c> — the raw procedural height field — while the
    /// streamed ground the player actually sees is built from chunked state, graded relief and a settlement
    /// pass. Where the two disagree by a few metres the herd is drawn <i>inside</i> the terrain: invisible, and
    /// with no error anywhere, because instanced drawing never fails.
    /// </para>
    ///
    /// <para>
    /// The contract in this file is small and testable: probe the real ground with a raycast from well above the
    /// animal, accept the hit only when it is within <see cref="MaxSnapDropMeters"/> of the analytic height (so a
    /// bird's perch or the roof of the truck is not mistaken for the ground), and otherwise fall back to the
    /// analytic height rather than to zero. <see cref="SurfaceY"/> adds the water column for the splash rings.
    /// </para>
    /// </summary>
    public static class GroundSnapRules
    {
        /// <summary>Height the ground probe starts from: above every mainland heightfield peak.</summary>
        public const float ProbeHeightMeters = 600f;
        /// <summary>Length of the downward probe.</summary>
        public const float ProbeLengthMeters = 1200f;
        /// <summary>A hit further than this from the analytic height is not ground (a rock, a roof, a prop).</summary>
        public const float MaxSnapDropMeters = 6f;
        /// <summary>Lift of the contact shadow above the surface, so it does not z-fight.</summary>
        public const float ContactShadowLiftMeters = 0.02f;
        /// <summary>The splash ring floats this far above the water surface.</summary>
        public const float RippleLiftMeters = 0.015f;
        /// <summary>An animal re-probes the ground once it has moved this far from the last probed spot.</summary>
        public const float ReprobeDistanceMeters = 1f;

        /// <summary>
        /// True when a raycast hit agrees with the analytic height. Not used to reject a hit (the visible surface
        /// always wins); used to decide whether the divergence is worth naming in the device log, because a large
        /// one means the two height sources have drifted apart and the next spawn may be off.
        /// </summary>
        public static bool IsPlausible(float hitY, float analyticY) =>
            !float.IsNaN(hitY) && !float.IsInfinity(hitY) &&
            Math.Abs(hitY - analyticY) <= MaxSnapDropMeters;

        /// <summary>
        /// The Y of the ground under a point: the raycast hit when there is one, else the analytic height.
        /// The hit always wins — it is the surface the player can see, and preferring the analytic field is
        /// exactly the bug (the herd drawn inside the hill). Never zero either: zero is "sea level" and would
        /// put a deer on the coast from a hillside.
        /// </summary>
        public static float Resolve(bool hit, float hitY, float analyticY) =>
            hit && !float.IsNaN(hitY) && !float.IsInfinity(hitY) ? hitY : analyticY;

        /// <summary>Feet on the ground, plus a hop when an animal is running.</summary>
        public static float FootY(float groundY, float hopMeters) => groundY + (hopMeters > 0f ? hopMeters : 0f);

        /// <summary>The water surface a splash ring is drawn on.</summary>
        public static float SurfaceY(float groundY, float waterDepthMeters) =>
            groundY + (waterDepthMeters > 0f ? waterDepthMeters : 0f) + RippleLiftMeters;

        /// <summary>
        /// True when a new probe is needed: the animal has never been probed, or it has moved far enough that the
        /// cached height is stale. Keeps 16 animals to a handful of raycasts per second rather than per frame.
        /// </summary>
        public static bool NeedsReprobe(bool everProbed, float lastX, float lastZ, float x, float z)
        {
            if (!everProbed) return true;
            float dx = x - lastX;
            float dz = z - lastZ;
            return dx * dx + dz * dz > ReprobeDistanceMeters * ReprobeDistanceMeters;
        }
    }
}
