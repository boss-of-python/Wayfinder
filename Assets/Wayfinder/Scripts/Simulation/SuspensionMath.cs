using System;

namespace Wayfinder.Simulation
{
    /// <summary>
    /// Wheel travel maths shared by the physics rig, the suspension audio and the HUD (issue A5 in the
    /// realism backlog).
    /// <para>
    /// The old formula measured extension from the <em>wheel object's</em> origin and ignored
    /// <c>wheel.center.y</c>. Clearance upgrades move that centre, so the anti-roll force and the suspension
    /// audio drifted as soon as the research tier changed: the same bump read as less travel on a lifted rig.
    /// Extension is now a pure function of the ground hit and the wheel's real centre.
    /// </para>
    /// Engine-free (no UnityEngine), so the numbers are pinned by the headless suite.
    /// </summary>
    public static class SuspensionMath
    {
        /// <summary>
        /// How far the wheel is extended below its resting centre, in metres. Negative when the wheel is
        /// pushed above its centre (fully compressed past the bump stop).
        /// </summary>
        public static float ExtensionMeters(float hitLocalY, float wheelCenterLocalY, float radiusMeters)
        {
            float radius = radiusMeters > 0f ? radiusMeters : 0f;
            return -(hitLocalY - wheelCenterLocalY) - radius;
        }

        /// <summary>
        /// Compression in metres: how much of the travel the wheel has used up. Zero when the wheel hangs
        /// free or the hit is inside the bump stop.
        /// </summary>
        public static float CompressionMeters(float extensionMeters, float travelMeters)
        {
            float travel = travelMeters > 0.001f ? travelMeters : 0.001f;
            float clamped = extensionMeters < 0f ? 0f : extensionMeters > travel ? travel : extensionMeters;
            return travel - clamped;
        }

        /// <summary>Compression as 0–1 of travel, which is what the audio and the HUD want.</summary>
        public static float Compression01(float hitLocalY, float wheelCenterLocalY, float radiusMeters, float travelMeters)
        {
            float travel = travelMeters > 0.001f ? travelMeters : 0.001f;
            float compression = CompressionMeters(ExtensionMeters(hitLocalY, wheelCenterLocalY, radiusMeters), travel);
            float normalised = compression / travel;
            return normalised < 0f ? 0f : normalised > 1f ? 1f : normalised;
        }
    }
}
