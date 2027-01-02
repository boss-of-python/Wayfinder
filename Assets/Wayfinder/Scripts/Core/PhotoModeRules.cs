using System;

namespace Wayfinder.Core
{
    /// <summary>
    /// Photo Mode's lighting preview (Phase F4.4). Engine-free, and deliberately paranoid: the preview is a
    /// <b>display</b> value only. The simulation clock is never advanced or restored by photo mode, so a photo
    /// cannot skip tides, fuel burn or clock rules — the burst of daylight is a look, not time travel.
    /// </summary>
    public static class PhotoModeRules
    {
        /// <summary>
        /// Preview presets across one day cycle, as fractions of <see cref="SimulationTime.DayLengthSeconds"/>.
        /// Six, because BUG 2 asked for a photographer's cycle rather than a four-step one: dawn, day, **noon**,
        /// **golden hour**, dusk and night. The ambient curve is still a display value only — the clock never moves.
        /// </summary>
        public static readonly float[] PreviewFractions = { 0.10f, 0.32f, 0.50f, 0.76f, 0.86f, 0.94f };

        /// <summary>Ambient intensity multiplier for a previewed time of day: dark at night, full at noon.</summary>
        public static float AmbientMultiplierFor(float dayFraction)
        {
            float t = dayFraction - (float)Math.Floor(dayFraction);
            // Two smooth halves: dawn-to-noon brightens, dusk-to-midnight darkens.
            float brightness = t < 0.5f ? 0.55f + t * 0.9f : 1f - (t - 0.5f) * 0.75f;
            return brightness < 0.25f ? 0.25f : brightness > 1.1f ? 1.1f : brightness;
        }

        /// <summary>Cycles a preset index, wrapping both ways.</summary>
        public static int NextPreset(int index)
        {
            int n = PreviewFractions.Length;
            int next = (index + 1) % n;
            return next < 0 ? next + n : next;
        }

        /// <summary>Fraction of the day the preset stands for.</summary>
        public static float FractionOf(int preset) =>
            PreviewFractions[Math.Clamp(preset, 0, PreviewFractions.Length - 1)];

        /// <summary>True when the preview is showing something other than the real clock.</summary>
        public static bool IsPreviewing(float previewFraction, float realDayFraction) =>
            Math.Abs(previewFraction - realDayFraction) > 0.0001f;
    }
}
