using System;

namespace Wayfinder.Core
{
    /// <summary>
    /// Accessibility rules that can be decided without an engine (ISS-033, §19): the
    /// 48 dp touch-target floor, the UI-scale clamp, WCAG contrast, and the mapping from
    /// a control to its localized label/hint keys.
    ///
    /// The Unity half lives in <c>AccessibleControl</c> (Presentation): it applies these
    /// numbers to real rects, names the control and records its label. Unity has no
    /// built-in TalkBack/VoiceOver bridge — that needs a native Android/iOS plugin — so
    /// the labels are prepared here and the platform bridge is its own known issue (KI-064)
    /// rather than pretended.
    /// </summary>
    public static class AccessibilityRules
    {
        /// <summary>Material Design / Unity mobile minimum: 48 dp × 48 dp (§19).</summary>
        public const float MinTouchTargetDp = 48f;
        /// <summary>WCAG 2.1 AA for normal text.</summary>
        public const float MinContrastRatio = 4.5f;
        /// <summary>WCAG 2.1 AA for large text and UI boundaries.</summary>
        public const float MinLargeTextContrastRatio = 3f;
        /// <summary>§3.5 UI scale range.</summary>
        public const float MinUiScale = 1f;
        public const float MaxUiScale = 1.5f;

        public static float EnforceTouchTarget(float dp) => Math.Max(dp, MinTouchTargetDp);

        public static bool MeetsTouchTarget(float widthDp, float heightDp) =>
            widthDp + 0.001f >= MinTouchTargetDp && heightDp + 0.001f >= MinTouchTargetDp;

        public static float ClampUiScale(float scale) =>
            Math.Min(MaxUiScale, Math.Max(MinUiScale, float.IsNaN(scale) ? MinUiScale : scale));

        /// <summary>sRGB channel (0..1) to linear light, the transfer function WCAG uses.</summary>
        public static float ToLinear(float srgb)
        {
            float c = Math.Min(1f, Math.Max(0f, srgb));
            return c <= 0.04045f ? c / 12.92f : (float)Math.Pow((c + 0.055f) / 1.055f, 2.4);
        }

        /// <summary>Relative luminance of an sRGB colour, 0 = black, 1 = white.</summary>
        public static float RelativeLuminance(float r, float g, float b) =>
            0.2126f * ToLinear(r) + 0.7152f * ToLinear(g) + 0.0722f * ToLinear(b);

        /// <summary>WCAG contrast ratio between two sRGB colours, 1..21.</summary>
        public static float ContrastRatio(float r1, float g1, float b1, float r2, float g2, float b2)
        {
            float a = RelativeLuminance(r1, g1, b1);
            float b = RelativeLuminance(r2, g2, b2);
            float lighter = Math.Max(a, b), darker = Math.Min(a, b);
            return (lighter + 0.05f) / (darker + 0.05f);
        }

        public static bool MeetsContrast(float r1, float g1, float b1, float r2, float g2, float b2,
            bool largeText = false) =>
            ContrastRatio(r1, g1, b1, r2, g2, b2) >= (largeText ? MinLargeTextContrastRatio : MinContrastRatio);

        /// <summary>Extra contrast the high-contrast setting asks for (never a reduction).</summary>
        public static float ContrastBoost(bool highContrast) => highContrast ? 1.25f : 1f;
    }

    /// <summary>
    /// Every interactive control that needs a screen-reader label, with the localization
    /// keys for its label and (optionally) its hint. Tests assert the keys exist, so a new
    /// button without a label fails instead of shipping unlabelled.
    /// </summary>
    public static class AccessibleControls
    {
        public readonly struct Entry
        {
            public readonly string ControlId;
            public readonly string LabelKey;
            public readonly string HintKey;
            public Entry(string controlId, string labelKey, string hintKey = "")
            {
                ControlId = controlId;
                LabelKey = labelKey;
                HintKey = hintKey ?? string.Empty;
            }
        }

        public static readonly Entry[] All =
        {
            new Entry("map.route", "a11y.map.route"),
            new Entry("map.clear_route", "a11y.map.clear_route"),
            new Entry("map.center", "a11y.map.center"),
            new Entry("map.close", "a11y.map.close"),
            new Entry("map.surface", "map.hint.idle", "a11y.map.gesture"),
            new Entry("hud.speed", "a11y.hud.speed"),
            new Entry("hud.fuel", "a11y.hud.fuel"),
            new Entry("hud.condition", "a11y.hud.condition"),
            new Entry("hud.interact", "a11y.hud.interact"),
            new Entry("hud.journal", "a11y.hud.journal", "a11y.hud.journal.hint"),
            new Entry("journal.close", "a11y.journal.close"),
            new Entry("hud.radio", "a11y.hud.radio"),
            new Entry("hud.trial", "a11y.hud.trial"),
            new Entry("title.new_game", "a11y.title.new_game"),
            new Entry("title.continue", "a11y.title.continue"),
            new Entry("settings.contrast", "a11y.settings.contrast"),
            new Entry("settings.subtitles", "a11y.settings.subtitles"),
            new Entry("hud.event", "a11y.hud.event", "a11y.hud.event.hint"),
            new Entry("settings.audio", "a11y.settings.audio", "a11y.settings.audio.hint"),
            new Entry("settings.language", "a11y.settings.language", "a11y.settings.language.hint"),
            new Entry("hud.drivetrain.awd", "a11y.hud.awd", "a11y.hud.drivetrain.hint"),
            new Entry("hud.drivetrain.low", "a11y.hud.low", "a11y.hud.drivetrain.hint"),
            new Entry("hud.drivetrain.diff", "a11y.hud.diff", "a11y.hud.drivetrain.hint"),
            new Entry("hud.cruise", "a11y.hud.cruise", "a11y.hud.cruise.hint"),
            new Entry("settings.steering", "a11y.settings.steering", "a11y.settings.steering.hint"),
            new Entry("settings.haptics", "a11y.settings.haptics", "a11y.settings.haptics.hint"),
            new Entry("settings.drivetrain.auto", "a11y.settings.drivetrain.auto", "a11y.settings.drivetrain.auto.hint"),
            // Phase F4
            new Entry("photo.enter", "a11y.photo.enter", "a11y.photo.enter.hint"),
            new Entry("photo.exit", "a11y.photo.exit"),
            new Entry("photo.time", "a11y.photo.time", "a11y.photo.time.hint"),
            new Entry("photo.orbit", "a11y.photo.orbit"),
            new Entry("photo.zoom", "a11y.photo.zoom"),
            new Entry("title.hardcore", "a11y.title.hardcore", "a11y.title.hardcore.hint"),
        };

        public static Entry Find(string controlId)
        {
            for (int i = 0; i < All.Length; i++)
                if (string.Equals(All[i].ControlId, controlId, StringComparison.Ordinal)) return All[i];
            return default;
        }

        public static bool Has(string controlId) => !string.IsNullOrEmpty(Find(controlId).LabelKey);

        /// <summary>The spoken label: localized text, or the key when the table is missing it.</summary>
        public static string LabelFor(string controlId) => Loc.Get(Find(controlId).LabelKey);

        /// <summary>The spoken hint, or empty when the control has none.</summary>
        public static string HintFor(string controlId)
        {
            var entry = Find(controlId);
            return string.IsNullOrEmpty(entry.HintKey) ? string.Empty : Loc.Get(entry.HintKey);
        }

        /// <summary>Every localization key the catalog needs (used by the coverage tests).</summary>
        public static System.Collections.Generic.List<string> RequiredKeys()
        {
            var keys = new System.Collections.Generic.List<string>();
            for (int i = 0; i < All.Length; i++)
            {
                keys.Add(All[i].LabelKey);
                if (!string.IsNullOrEmpty(All[i].HintKey)) keys.Add(All[i].HintKey);
            }
            return keys;
        }
    }
}
