using System;
using Wayfinder.Core;

namespace Wayfinder.World
{
    /// <summary>
    /// Phase I5, part A: wind that moves the foliage, and the warm rim a backlit canopy carries at golden hour.
    ///
    /// <para>
    /// The vertex sway itself is four lines of HLSL; what it needs is authored numbers and a contract. This class
    /// owns both: the packed wind vector the instanced shader reads (<c>_WayfinderWindVec</c>: xy = direction ×
    /// speed, z = gust phase), the height weighting that keeps a trunk's base anchored, the sway ceiling so a
    /// storm leans a pine without tearing it out of the ground, and the translucency weight that turns a sun behind
    /// the needles into a warm glow — and nothing at all when the sun is high, in front, or below the horizon.
    /// </para>
    /// <para>
    /// LEVEL 0–2 get exactly zero: <see cref="ActiveAtLevel"/> is the gate the driver multiplies by, so the
    /// baseline picture cannot move by a millimetre.
    /// </para>
    /// </summary>
    public static class FoliageWindRules
    {
        /// <summary>Lowest LEVEL whose foliage sways and glows.</summary>
        public const int MinimumLevel = 3;
        /// <summary>The ladder's authored reference breeze, metres per second.</summary>
        public const float ReferenceWindMps = 4f;
        /// <summary>Sway at the reference breeze, as a fraction of a metre per metre of height.</summary>
        public const float ReferenceSway = 0.030f;
        /// <summary>Hard ceiling on the sway, per metre of height (a storm leans, it does not uproot).</summary>
        public const float MaxSway = 0.085f;
        /// <summary>How much of the sway the gust envelope can add on top at full gust.</summary>
        public const float GustGain = 0.55f;
        /// <summary>Gust period band, seconds: a slow breathing envelope, never a metronome.</summary>
        public const float GustPeriodSeconds = 5.7f;
        /// <summary>Flutter frequency of a leaf cluster at the reference breeze, Hz.</summary>
        public const float FlutterHz = 1.35f;

        /// <summary>Sun elevation band (degrees) over which the backlit rim fades out.</summary>
        public const float BacklitSunStartDeg = 32f;
        /// <summary>Sun elevation (degrees) at which the rim is at full strength (low golden light).</summary>
        public const float BacklitSunPeakDeg = 4f;
        /// <summary>Peak warm rim added to a backlit canopy, as a fraction of its own albedo.</summary>
        public const float BacklitStrength = 0.34f;
        /// <summary>How much of the rim a fully overcast sky leaves (almost none — there is no sun to see through).</summary>
        public const float BacklitCloudAttenuation = 0.85f;

        /// <summary>True when this LEVEL gets wind sway and backlit foliage.</summary>
        public static bool ActiveAtLevel(int level) => level >= MinimumLevel;

        /// <summary>Sway amplitude per metre of height for a wind speed (0..<see cref="MaxSway"/>).</summary>
        public static float SwayPerMeter(float windSpeedMps)
        {
            float speed = MathUtil.Clamp(windSpeedMps, 0f, DynamicClimateRules.MaxWindSpeedMps);
            float linear = ReferenceSway * speed / ReferenceWindMps;
            // The curve flattens past the reference breeze instead of growing without bound.
            return MathUtil.Clamp(linear * (1f + 0.18f * speed / DynamicClimateRules.MaxWindSpeedMps),
                0f, MaxSway);
        }

        /// <summary>The gust envelope for a moment: 0..1, peaking on a slow period so the swells are not uniform.</summary>
        public static float GustEnvelope(float seconds)
        {
            double phase = seconds / GustPeriodSeconds * Math.PI * 2.0;
            float envelope = 0.5f + 0.5f * (float)Math.Sin(phase) * 0.7f +
                             0.3f * (float)Math.Sin(phase * 2.37 + 1.1);
            return MathUtil.Clamp01(envelope);
        }

        /// <summary>
        /// The packed wind vector the instanced shader reads: xy = direction × speed (m/s), z = gust phase in
        /// radians, w = sway per metre of height. One `Shader.SetGlobalVector` per climate change.
        /// </summary>
        public static void WindPacked(float windSpeedMps, float windDirectionRad, float seconds,
            out float x, out float y, out float z, out float w)
        {
            float speed = MathUtil.Clamp(windSpeedMps, 0f, DynamicClimateRules.MaxWindSpeedMps);
            x = (float)Math.Cos(windDirectionRad) * speed;
            y = (float)Math.Sin(windDirectionRad) * speed;
            z = seconds * FlutterHz + GustEnvelope(seconds) * GustGain;
            w = SwayPerMeter(speed);
        }

        /// <summary>
        /// How warm a backlit canopy glows: zero with the sun high, behind the camera or below the horizon, and full
        /// at low golden light on a clear evening. Overcast attenuates it, because there is no disc to see through.
        /// </summary>
        public static float BacklitWeight(float sunElevationDeg, float cloudCover01, float viewToSunDot)
        {
            if (sunElevationDeg <= -2f) return 0f;
            float elevation = MathUtil.Clamp01((BacklitSunStartDeg - sunElevationDeg) /
                                               (BacklitSunStartDeg - BacklitSunPeakDeg));
            float golden = elevation * elevation * (3f - 2f * elevation);
            // The glow only exists when the sun is behind the foliage relative to the camera.
            float facing = MathUtil.Clamp01((-viewToSunDot - 0.15f) / 0.65f);
            float clear = 1f - BacklitCloudAttenuation * MathUtil.Clamp01(cloudCover01);
            return BacklitStrength * golden * facing * clear;
        }

        /// <summary>
        /// Height weight for one vertex: 0 at and below the base, 1 at the crown. Trunks therefore stay planted
        /// while canopies move, which is the whole trick behind cheap believable wind.
        /// </summary>
        public static float HeightWeight(float localY, float objectHeightMeters)
        {
            if (objectHeightMeters <= 0.0001f) return localY > 0f ? 1f : 0f;
            float t = MathUtil.Clamp01(localY / objectHeightMeters);
            return t * t;
        }

        /// <summary>The lean a gust adds on top of the steady sway, as a fraction of the sway amplitude.</summary>
        public static float GustLean(float gustEnvelope01) => GustGain * MathUtil.Clamp01(gustEnvelope01);
    }
}
