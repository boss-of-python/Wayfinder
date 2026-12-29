using System;
using System.Collections.Generic;
using Wayfinder.Core;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Prompt 10 / LEVEL 9 split-toning, engine-free half: teal shadows, neutral
    /// midtones, amber highlights — the classic wet-track / ruins film look.
    ///
    /// URP has no <c>SplitToning</c> component (that is HDRP); its equivalent is
    /// <c>ShadowsMidtonesHighlights</c>, whose three vectors tint the three
    /// luminance bands independently. This struct carries those vectors as
    /// engine-free floats so the level contract is testable headlessly
    /// (see KI-054); <see cref="VisualFidelityDriver"/> converts them.
    ///
    /// A value of 1 in a channel is neutral. Below L9 the grade is disabled
    /// entirely, which is what keeps LEVEL 8 and lower pixel-stable.
    /// </summary>
    public readonly struct SplitToneGrade
    {
        /// <summary>Luminance band overrides URP applies to each tint vector.</summary>
        public const float ShadowsStart = 0.00f;
        public const float ShadowsEnd = 0.45f;
        public const float HighlightsStart = 0.55f;
        public const float HighlightsEnd = 1.00f;

        /// <summary>Neutral tint (no colour shift).</summary>
        public const float Neutral = 1f;
        /// <summary>Tint channels above 1 brighten a band, so the clamp is not 1
        /// (the profile's amber highlight is 1.08 on red by design).</summary>
        public const float MaximumTint = 2f;

        public readonly bool Enabled;
        public readonly float ShadowR;
        public readonly float ShadowG;
        public readonly float ShadowB;
        public readonly float MidtoneR;
        public readonly float MidtoneG;
        public readonly float MidtoneB;
        public readonly float HighlightR;
        public readonly float HighlightG;
        public readonly float HighlightB;

        public SplitToneGrade(bool enabled, float shadowR, float shadowG, float shadowB,
            float midtoneR, float midtoneG, float midtoneB,
            float highlightR, float highlightG, float highlightB)
        {
            Enabled = enabled;
            ShadowR = shadowR; ShadowG = shadowG; ShadowB = shadowB;
            MidtoneR = midtoneR; MidtoneG = midtoneG; MidtoneB = midtoneB;
            HighlightR = highlightR; HighlightG = highlightG; HighlightB = highlightB;
        }

        /// <summary>
        /// LEVEL 9 only: the profile's <c>GradeShadowTint</c> drives the shadow
        /// band, midtones stay neutral (skin/paint must not go green) and
        /// <c>GradeHighlightTint</c> warms the top end. Every other level is off.
        /// </summary>
        public static SplitToneGrade FromProfile(VisualFidelityProfile profile)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            if (profile.Level < 9 || !profile.Has(VisualFeature.FilmGrade)) return default;

            LinearRgb shadow = profile.GradeShadowTint;
            LinearRgb highlight = profile.GradeHighlightTint;
            return new SplitToneGrade(true,
                MathUtil.Clamp(shadow.R, 0f, MaximumTint),
                MathUtil.Clamp(shadow.G, 0f, MaximumTint),
                MathUtil.Clamp(shadow.B, 0f, MaximumTint),
                Neutral, Neutral, Neutral,
                MathUtil.Clamp(highlight.R, 0f, MaximumTint),
                MathUtil.Clamp(highlight.G, 0f, MaximumTint),
                MathUtil.Clamp(highlight.B, 0f, MaximumTint));
        }

        /// <summary>True when the shadows read cooler than the highlights (teal/amber split).</summary>
        public bool ShadowsAreCool =>
            (ShadowB - ShadowR) > 0f && (HighlightR - HighlightB) > 0f;

        public List<string> Validate()
        {
            var errors = new List<string>();
            if (!Enabled) return errors;
            if (MidtoneR != Neutral || MidtoneG != Neutral || MidtoneB != Neutral)
                errors.Add("midtones must stay neutral");
            if (ShadowR <= 0f || ShadowG <= 0f || ShadowB <= 0f)
                errors.Add("shadow tint must not black out a channel");
            if (HighlightR <= 0f || HighlightG <= 0f || HighlightB <= 0f)
                errors.Add("highlight tint must not black out a channel");
            if (!ShadowsAreCool) errors.Add("split-tone must be teal shadows against amber highlights");
            return errors;
        }

        public override string ToString() =>
            Enabled
                ? string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "split-tone sh({0:0.##},{1:0.##},{2:0.##}) hi({3:0.##},{4:0.##},{5:0.##})",
                    ShadowR, ShadowG, ShadowB, HighlightR, HighlightG, HighlightB)
                : "split-tone off";
    }
}
