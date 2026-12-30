using System;

namespace Wayfinder.Simulation
{
    /// <summary>
    /// Camera weight and speed feel (Phase F1, §3.4). Engine-free so the curve can be asserted
    /// without a Camera: <see cref="ChaseCameraBehaviour"/> asks for a FOV delta, a look-ahead
    /// scale and a bob offset, and does the Unity part.
    ///
    /// Every value here collapses to zero when the player asked for reduced camera motion or is
    /// in photo mode — the accessibility promise (§3.5) is that these are extra polish, never a
    /// new source of motion somebody has to live with.
    /// </summary>
    public static class CameraFeelRules
    {
        /// <summary>Extra field of view at <see cref="FovBoostSpeedKph"/> (§F1: +0°..+6°).</summary>
        public const float FovBoostDegrees = 6f;
        /// <summary>Speed at which the FOV boost is fully applied.</summary>
        public const float FovBoostSpeedKph = 70f;
        /// <summary>Look-ahead gain at speed: 25% beyond the authored look-ahead.</summary>
        public const float LookAheadBoost = 0.25f;
        /// <summary>Hard ceiling on the landing bob, in metres — a nudge, not a shake.</summary>
        public const float MaxBobMeters = 0.06f;
        /// <summary>Bob decay time constant, seconds.</summary>
        public const float BobDecaySeconds = 0.22f;
        /// <summary>Vertical speed change (m/s) that produces a full-strength bob.</summary>
        public const float ImpactSpeedForFullBob = 4f;
        /// <summary>Speed below which no feel effects apply at all.</summary>
        public const float FeelStartSpeedKph = 5f;

        static bool Suppressed(bool reducedMotion, bool photoMode) => reducedMotion || photoMode;

        /// <summary>0..1: how far into the speed band the rig is.</summary>
        public static float Speed01(float speedKph)
        {
            if (speedKph <= 0f || float.IsNaN(speedKph)) return 0f;
            return Clamp01(speedKph / FovBoostSpeedKph);
        }

        /// <summary>Degrees added on top of the authored FOV. Exactly 0 when motion is reduced/photo.</summary>
        public static float FovDeltaDegrees(float speedKph, bool reducedMotion, bool photoMode)
        {
            if (Suppressed(reducedMotion, photoMode)) return 0f;
            float t = Speed01(Math.Abs(speedKph));
            // Ease-in so the view is untouched at a crawl and only widens as the rig actually moves.
            return FovBoostDegrees * t * t;
        }

        /// <summary>Multiplier on the authored look-ahead distance (1 = unchanged).</summary>
        public static float LookAheadScale(float speedKph, bool reducedMotion, bool photoMode)
        {
            if (Suppressed(reducedMotion, photoMode)) return 1f;
            return 1f + LookAheadBoost * Speed01(Math.Abs(speedKph));
        }

        /// <summary>Turn look-ahead in degrees of yaw lead; 0 when suppressed or below the feel band.</summary>
        public static float TurnLeadDegrees(float yawRateDegPerSecond, float speedKph, bool reducedMotion, bool photoMode)
        {
            if (Suppressed(reducedMotion, photoMode)) return 0f;
            if (Math.Abs(speedKph) < FeelStartSpeedKph) return 0f;
            float lead = yawRateDegPerSecond * 0.05f * Speed01(Math.Abs(speedKph));
            return Clamp(lead, -6f, 6f);
        }

        /// <summary>Impact energy (0..1) from a vertical speed change, saturating at <see cref="ImpactSpeedForFullBob"/>.</summary>
        public static float ImpactStrength(float verticalSpeedChangeMs) =>
            Clamp01(Math.Abs(verticalSpeedChangeMs) / ImpactSpeedForFullBob);

        /// <summary>
        /// The damped bob that follows a landing. Call once per frame with the time since the impact;
        /// the result is a vertical offset in metres, never larger than <see cref="MaxBobMeters"/>.
        /// </summary>
        public static float BobOffsetMeters(
            float impactStrength01, float secondsSinceImpact, bool reducedMotion, bool photoMode)
        {
            if (Suppressed(reducedMotion, photoMode) || impactStrength01 <= 0f || secondsSinceImpact < 0f) return 0f;
            float amplitude = MaxBobMeters * Clamp01(impactStrength01);
            float decay = (float)Math.Exp(-secondsSinceImpact / BobDecaySeconds);
            // One damped compression-rebound cycle at ~4 Hz.
            float phase = 2f * (float)Math.PI * 4f * secondsSinceImpact;
            return -amplitude * decay * (float)Math.Cos(phase);
        }

        static float Clamp01(float value) => value < 0f ? 0f : value > 1f ? 1f : value;

        static float Clamp(float value, float min, float max) =>
            value < min ? min : value > max ? max : value;
    }
}
