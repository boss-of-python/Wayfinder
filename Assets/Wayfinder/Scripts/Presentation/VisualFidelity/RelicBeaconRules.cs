using System;
using Wayfinder.Core;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Phase H3, part C: the decisions behind <see cref="RelicBeaconView"/>, kept engine-free so the tests can drive
    /// them without a renderer.
    ///
    /// A beacon is visible only when the feature is live *and* the ledger says the relic is still out there. It grows
    /// as the player approaches (a relic should read at 40 m, not at 4 m) and pulses on a slow sine so it is not
    /// mistaken for a lamp. Hiding is immediate and one-way: collecting a relic must never leave a glint behind,
    /// because that is exactly the bug KI-047 documented.
    /// </summary>
    public static class RelicBeaconRules
    {
        /// <summary>First visual level that plants beacons.</summary>
        public const int MinimumLevel = 5;
        /// <summary>Height of the glint above the relic's ground point, metres.</summary>
        public const float HeightMeters = 2.1f;
        /// <summary>Half-width of the glint at the far end of the approach, metres.</summary>
        public const float BaseSizeMeters = 0.55f;
        /// <summary>Distance at which the approach scaling has fully grown the glint.</summary>
        public const float NearDistanceMeters = 40f;
        /// <summary>Pulse rate, Hz.</summary>
        public const float GlintHz = 0.45f;

        /// <summary>Should the beacon for a relic be drawn this frame?</summary>
        public static bool IsVisible(bool featureActive, bool collected) => featureActive && !collected;

        /// <summary>0..1 pulse envelope at a given time, centred on 1 so the glint never disappears.</summary>
        public static float GlintPulse(float timeSeconds)
        {
            if (float.IsNaN(timeSeconds) || float.IsInfinity(timeSeconds)) return 1f;
            double phase = timeSeconds * GlintHz * Math.PI * 2.0;
            return 0.65f + 0.35f * (float)Math.Sin(phase);
        }

        /// <summary>
        /// Scale of the glint for a camera distance: bigger as the player closes in, bounded so a beacon at the same
        /// spot as the camera cannot fill the screen.
        /// </summary>
        public static float ScaleFor(float distanceMeters, float pulse01)
        {
            if (float.IsNaN(distanceMeters) || float.IsInfinity(distanceMeters)) distanceMeters = NearDistanceMeters;
            float near = MathUtil.Clamp01(1f - Math.Max(0f, distanceMeters) / NearDistanceMeters);
            float pulse = MathUtil.Clamp01(pulse01);
            return BaseSizeMeters * (1f + 0.5f * near) * (0.85f + 0.15f * pulse);
        }
    }
}
