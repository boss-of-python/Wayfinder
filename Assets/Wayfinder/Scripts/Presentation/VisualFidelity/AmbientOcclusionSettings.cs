using System;
using System.Collections.Generic;
using Wayfinder.Core;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Prompt 5 / LEVEL 4 ambient occlusion, engine-free half: which AO to run at
    /// which tier, and the contact-shadow falloff under a vehicle.
    ///
    /// The ladder's invariant is that AO may only darken <em>indirect</em> light
    /// (sky/ambient). The driver therefore pushes URP's SSAO feature with
    /// <c>directLightingStrength = 0</c>; this struct carries the numbers and the
    /// tier decision so they can be asserted without a renderer.
    /// </summary>
    public readonly struct AmbientOcclusionSettings
    {
        /// <summary>Samples for the high-tier pass (desktop / high-end mobile).</summary>
        public const int HighSampleCount = 12;
        /// <summary>Samples for the balanced mobile pass.</summary>
        public const int BalancedSampleCount = 8;

        public readonly bool Enabled;
        /// <summary>Macro radius in metres: corners and under-vehicle occlusion (~1 m).</summary>
        public readonly float LargeRadiusMeters;
        /// <summary>Micro radius in metres: small gaps and panel seams (~15 cm).</summary>
        public readonly float SmallRadiusMeters;
        /// <summary>0..1 darkening strength of the ambient term.</summary>
        public readonly float Intensity;
        public readonly int SampleCount;
        /// <summary>True when both radii are used; balanced mobile spends its budget on the macro pass only.</summary>
        public readonly bool DualScale;
        /// <summary>Contact-shadow size under the hero vehicle (metres).</summary>
        public readonly float ContactShadowRadiusMeters;

        public AmbientOcclusionSettings(bool enabled, float largeRadiusMeters, float smallRadiusMeters,
            float intensity, int sampleCount, bool dualScale, float contactShadowRadiusMeters)
        {
            if (largeRadiusMeters < 0f) throw new ArgumentOutOfRangeException(nameof(largeRadiusMeters));
            if (smallRadiusMeters < 0f) throw new ArgumentOutOfRangeException(nameof(smallRadiusMeters));
            if (sampleCount < 0) throw new ArgumentOutOfRangeException(nameof(sampleCount));
            Enabled = enabled;
            LargeRadiusMeters = enabled ? largeRadiusMeters : 0f;
            SmallRadiusMeters = enabled && dualScale ? smallRadiusMeters : 0f;
            Intensity = enabled ? MathUtil.Clamp01(intensity) : 0f;
            SampleCount = enabled ? sampleCount : 0;
            DualScale = enabled && dualScale;
            ContactShadowRadiusMeters = enabled ? Math.Max(0f, contactShadowRadiusMeters) : 0f;
        }

        /// <summary>
        /// Resolves the pass for a LEVEL + tier. LEVEL 4 already implies the tier is
        /// High (Balanced caps at 7 but spends its AO budget on one radius; BatteryLow
        /// never reaches LEVEL 4 because <see cref="VisualFidelityTierRules"/> caps it at 3).
        /// </summary>
        public static AmbientOcclusionSettings FromProfile(VisualFidelityProfile profile, VisualFidelityTier tier)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            bool on = profile.AmbientOcclusionStrength > 0f;
            if (!on) return default;

            bool dualScale = tier == VisualFidelityTier.High;
            int samples = tier == VisualFidelityTier.High ? HighSampleCount
                : tier == VisualFidelityTier.Balanced ? BalancedSampleCount : 0;
            if (samples == 0) return default;

            return new AmbientOcclusionSettings(true,
                profile.AmbientOcclusionRadiusLargeMeters,
                profile.AmbientOcclusionRadiusSmallMeters,
                profile.AmbientOcclusionStrength,
                samples, dualScale, profile.ContactShadowRadiusMeters);
        }

        /// <summary>
        /// Opacity of the soft contact shadow under a chassis. It fades as the body
        /// lifts off the ground (suspension extension, cresting a rise) so the shadow
        /// never looks painted onto the terrain, and is scale-invariant in height.
        /// </summary>
        public float ContactShadowOpacity(float groundGapMeters, float wheelLiftMeters, float referenceGapMeters = 0.35f)
        {
            if (!Enabled || ContactShadowRadiusMeters <= 0f) return 0f;
            float gap = Math.Max(0f, groundGapMeters);
            // 1 when hugging the ground, 0 at ~3x the reference gap.
            float gapFalloff = 1f - MathUtil.Clamp01((gap - referenceGapMeters) / (referenceGapMeters * 2f));
            // A lifted wheel means the body is articulating: soften but never vanish
            // (the vehicle still sits on something).
            float liftFactor = 1f - MathUtil.Clamp01(wheelLiftMeters / Math.Max(0.05f, referenceGapMeters * 2f)) * 0.5f;
            return MathUtil.Clamp01(Math.Min(1f, gapFalloff) * liftFactor) * Intensity;
        }

        public List<string> Validate()
        {
            var errors = new List<string>();
            if (!Enabled) return errors;
            if (Intensity <= 0f || Intensity > 1f) errors.Add("AO intensity must be inside (0,1]");
            if (LargeRadiusMeters <= 0f) errors.Add("AO macro radius must be positive");
            if (DualScale && (SmallRadiusMeters <= 0f || SmallRadiusMeters >= LargeRadiusMeters))
                errors.Add("AO micro radius must be positive and smaller than the macro radius");
            if (!DualScale && SmallRadiusMeters != 0f) errors.Add("single-scale AO must not carry a micro radius");
            if (SampleCount <= 0) errors.Add("AO needs at least one sample");
            if (ContactShadowRadiusMeters <= 0f) errors.Add("AO implies a contact shadow");
            if (ContactShadowOpacity(10f, 0f) > 0.001f) errors.Add("contact shadow must vanish when airborne");
            return errors;
        }

        /// <summary>Approximate AO-only debug grade for captures (KI-055): SSAO on,
        /// sun and emissives suppressed, saturation removed. Not the raw AO buffer.</summary>
        public static void ApplyDebugGradeGlobals(out float sunScale, out float saturation, out float bloom)
        {
            sunScale = 0.35f;
            saturation = -100f;
            bloom = 0f;
        }
    }
}
