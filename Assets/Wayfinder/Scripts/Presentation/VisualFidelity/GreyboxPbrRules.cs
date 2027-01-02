using System;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// ISS-015: every greybox surface the scene builder used to paint with a flat colour now resolves to a catalogued
    /// PBR material. This is the pure colour-to-material mapping, extracted from the editor script so the headless
    /// runner can prove every input lands on a real catalogue entry (no flat fallback, no unknown id).
    /// </summary>
    public static class GreyboxPbrRules
    {
        /// <summary>
        /// Chooses the PBR catalogue id for a greybox colour (linear-ish 0..1 channels). Greens and browns read as
        /// trail dirt or mud, blues as painted metal or paving, warm yellows as sand, and neutral greys split by
        /// brightness into asphalt, granite, paving and packed snow.
        /// </summary>
        public static string IdForGreybox(float r, float g, float b)
        {
            r = Clamp01(r); g = Clamp01(g); b = Clamp01(b);
            float luma = .299f * r + .587f * g + .114f * b;
            float chroma = Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b));
            // Warm yellow sand is tested before the brownish rule, which would otherwise claim it: sand has a green
            // channel close to red (g >= 0.8r). Cargo browns have g well below that, so they still read as dirt.
            if (r > .55f && g > .45f && b < .38f && g >= r * .8f) return "sand_dune";
            // Near-black, near-neutral greys are vulcanised rubber: matte and non-metallic. The earlier bluish rule
            // read these (tyres are faintly blue-grey) as painted metal, which has metalness 1.
            if (chroma < .05f && luma < .15f) return "rubber_tyre";
            bool greenish = g > r * 1.08f && g > b * 1.08f;
            bool brownish = r > g * 1.12f && g >= b * .95f;
            bool bluish = b > r * 1.12f && b > g * 1.04f;
            if (greenish || brownish) return luma < .22f ? "mud_wetland" : "dirt_trail";
            if (bluish) return luma < .30f ? "painted_metal" : "concrete_paving";
            if (luma < .18f) return "asphalt_broken";
            if (luma < .45f) return "granite_rock";
            if (luma < .70f) return "concrete_paving";
            return "snow_packed";
        }

        static float Clamp01(float v) => float.IsNaN(v) ? 0f : (v < 0f ? 0f : (v > 1f ? 1f : v));
    }
}
