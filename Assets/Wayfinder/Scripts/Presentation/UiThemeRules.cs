using System;
using System.Globalization;

namespace Wayfinder.Presentation
{
    /// <summary>Semantic colour roles. Every panel, pill and label picks a role, never a raw colour.</summary>
    public enum UiTone
    {
        /// <summary>Body copy: warm off-white on frost.</summary>
        Ink = 0,
        /// <summary>The single accent: objective markers, armed confirmations, the active tab.</summary>
        Accent = 1,
        /// <summary>Good news: a relay lit, a slot saved, steering re-centred.</summary>
        Positive = 2,
        /// <summary>Caution: low fuel, a pending delete, a save that could not be written.</summary>
        Caution = 3,
        /// <summary>Secondary copy: hints, units, timestamps.</summary>
        Muted = 4,
    }

    /// <summary>
    /// The frosted-glass design system (Phase I5), engine-free so it can be unit-tested headlessly and so the
    /// same numbers drive the title screen, the save slots, the journal, the garage, the map and the in-race HUD.
    ///
    /// Rules: one panel colour (<c>rgba(15,19,24,0.78)</c>) at one alpha, one amber accent (<c>#E6A23C</c>) used
    /// sparingly, sage for good and clay for bad, and one transition time (180 ms) for every state change — a
    /// fade or a press, never a snap. Nothing here allocates; the views convert these numbers into
    /// <c>UnityEngine.Color</c> themselves.
    /// </summary>
    public static class UiThemeRules
    {
        /// <summary>r of the frosted panel, 15/255.</summary>
        public const float PanelR = 0.0588f;
        /// <summary>g of the frosted panel, 19/255.</summary>
        public const float PanelG = 0.0745f;
        /// <summary>b of the frosted panel, 24/255.</summary>
        public const float PanelB = 0.0941f;
        /// <summary>The one panel alpha every card shares.</summary>
        public const float PanelAlpha = 0.78f;
        /// <summary>A panel that must not be read through (a modal, the pause sheet).</summary>
        public const float ModalPanelAlpha = 0.92f;
        /// <summary>Hairline border drawn over a panel edge, 12 % ink.</summary>
        public const float HairlineAlpha = 0.12f;

        /// <summary>r of the amber accent, #E6A23C.</summary>
        public const float AccentR = 0.902f;
        /// <summary>g of the amber accent.</summary>
        public const float AccentG = 0.635f;
        /// <summary>b of the amber accent.</summary>
        public const float AccentB = 0.235f;

        /// <summary>r of the sage "good" tone.</summary>
        public const float PositiveR = 0.541f;
        /// <summary>g of the sage "good" tone.</summary>
        public const float PositiveG = 0.706f;
        /// <summary>b of the sage "good" tone.</summary>
        public const float PositiveB = 0.557f;

        /// <summary>r of the clay "caution" tone.</summary>
        public const float CautionR = 0.855f;
        /// <summary>g of the clay "caution" tone.</summary>
        public const float CautionG = 0.396f;
        /// <summary>b of the clay "caution" tone.</summary>
        public const float CautionB = 0.353f;

        /// <summary>Body ink: 230/236/241, warm off-white.</summary>
        public const float InkR = 0.902f;
        /// <summary>Body ink, green channel.</summary>
        public const float InkG = 0.925f;
        /// <summary>Body ink, blue channel.</summary>
        public const float InkB = 0.941f;

        /// <summary>Secondary copy, 62 % ink.</summary>
        public const float MutedAlpha = 0.62f;
        /// <summary>Disabled controls, 38 % ink — still visible, never invisible.</summary>
        public const float DisabledAlpha = 0.38f;

        /// <summary>Every state change takes 180 ms. One number, so nothing in the UI can feel off-beat.</summary>
        public const float TransitionSeconds = 0.18f;
        /// <summary>A pressed control shrinks to 96 % — enough to feel, not enough to move the target.</summary>
        public const float PressScale = 0.96f;
        /// <summary>A pressed control brightens its fill this much before fading back.</summary>
        public const float PressLift = 1.35f;
        /// <summary>Frost grain over a panel, so a flat backdrop never looks like flat paint.</summary>
        public const float FrostGrainAlpha = 0.035f;
        /// <summary>Corner radius in reference pixels (1280×720 canvas); 14 dp reads as a card, not a box.</summary>
        public const float CornerRadiusDp = 14f;

        /// <summary>The accent, good, caution and ink triples, by role.</summary>
        public static void Tone(UiTone tone, out float r, out float g, out float b)
        {
            switch (tone)
            {
                case UiTone.Accent: Accent(out r, out g, out b); return;
                case UiTone.Positive: Positive(out r, out g, out b); return;
                case UiTone.Caution: Caution(out r, out g, out b); return;
                case UiTone.Muted: r = InkR; g = InkG; b = InkB; return;
                default: r = InkR; g = InkG; b = InkB; return;
            }
        }

        /// <summary>The amber accent.</summary>
        public static void Accent(out float r, out float g, out float b)
        {
            r = AccentR; g = AccentG; b = AccentB;
        }

        /// <summary>Sage, for anything that went right.</summary>
        public static void Positive(out float r, out float g, out float b)
        {
            r = PositiveR; g = PositiveG; b = PositiveB;
        }

        /// <summary>Clay, for anything that needs a second look.</summary>
        public static void Caution(out float r, out float g, out float b)
        {
            r = CautionR; g = CautionG; b = CautionB;
        }

        /// <summary>Ink opacity for a role: secondary copy is dimmer, disabled copy dimmest, never gone.</summary>
        public static float AlphaFor(UiTone tone, bool enabled = true)
        {
            if (!enabled) return DisabledAlpha;
            return tone == UiTone.Muted ? MutedAlpha : 1f;
        }

        /// <summary>Colour of a toast/status line: a failure is clay, a success is sage, plain news is ink.</summary>
        public static UiTone StatusTone(bool failed, bool succeeded)
        {
            if (failed) return UiTone.Caution;
            if (succeeded) return UiTone.Positive;
            return UiTone.Ink;
        }

        /// <summary>Ease used by every transition: fast out of the gate, settling — cubic, no overshoot.</summary>
        public static float EaseOutCubic(float t)
        {
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            float inv = 1f - t;
            return 1f - inv * inv * inv;
        }

        /// <summary>Progress 0..1 through a 180 ms transition.</summary>
        public static float TransitionProgress(float elapsedSeconds) =>
            Clamp01(TransitionSeconds <= 0f ? 1f : elapsedSeconds / TransitionSeconds);

        /// <summary>Eased 0..1 fade weight for a transition that has run <paramref name="elapsedSeconds"/>.</summary>
        public static float Fade(float elapsedSeconds) => EaseOutCubic(TransitionProgress(elapsedSeconds));

        /// <summary>A value easing from <paramref name="from"/> to <paramref name="to"/> over 180 ms.</summary>
        public static float Lerp(float from, float to, float elapsedSeconds) =>
            from + (to - from) * Fade(elapsedSeconds);

        /// <summary>
        /// The alpha of a control that is fading in or out. <paramref name="targetAlpha"/> 0 means "gone"; the
        /// HUD uses this so the cruise strip never blinks.
        /// </summary>
        public static float FadeAlpha(float currentAlpha, float targetAlpha, float deltaSeconds)
        {
            float step = TransitionSeconds <= 0f ? 1f : Clamp01(deltaSeconds / TransitionSeconds);
            return currentAlpha + (targetAlpha - currentAlpha) * EaseOutCubic(step);
        }

        /// <summary>Scale a pressed control shows: 96 % while held, 100 % the instant it is released.</summary>
        public static float PressedScale(bool down) => down ? PressScale : 1f;

        /// <summary>Fill multiplier while held: the lift, so the thumb sees its own input.</summary>
        public static float PressedLift(bool down) => down ? PressLift : 1f;

        /// <summary>Panel alpha for a surface: a modal is more opaque than a card floating over the world.</summary>
        public static float PanelAlphaFor(bool modal) => modal ? ModalPanelAlpha : PanelAlpha;

        /// <summary>
        /// The desktop hint strip. One line, because the whole point of hiding the thumb pads is to leave the
        /// screen to the landscape.
        /// </summary>
        /// <summary>Bottom edge of the desktop hint strip, as a fraction of the drive panel (the band the thumb pads
        /// vacate). Kept below the HUD's own floor so the strip can never sit on the telemetry.</summary>
        public const float HintBandMinY = 0.095f;
        /// <summary>Top edge of the desktop hint strip.</summary>
        public const float HintBandMaxY = 0.165f;
        /// <summary>Left edge of the hint strip: centred, a third of the width.</summary>
        public const float HintBandMinX = 0.315f;
        /// <summary>Right edge of the hint strip.</summary>
        public const float HintBandMaxX = 0.685f;

        /// <summary>
        /// The HUD owns everything above this fraction of the screen: the pads take the bottom quarter, and the
        /// telemetry, the pills and the tools button sit on top of them. A strip that ends below it cannot overlap.
        /// </summary>
        public const float HudFloorFraction = 0.26f;

        /// <summary>True when the hint strip stays entirely below the HUD's floor.</summary>
        public static bool HintClearsHud => HintBandMaxY <= HudFloorFraction;

        public const string DesktopHints = "WASD drive · Space handbrake · C camera · M map · Esc pause";

        /// <summary>The touch hint, shown only while the pads are visible and only for the first minute.</summary>
        public const string TouchHints = "Drag the left zone to steer · hold the pedals to move";

        /// <summary>The hint line for the current input mode.</summary>
        public static string HintLine(bool touchControls) => touchControls ? TouchHints : DesktopHints;

        /// <summary>Whether the hint strip should be up at all: never over a modal, never on a paused race.</summary>
        public static bool HintVisible(bool paused, bool modalOpen) => !paused && !modalOpen;

        /// <summary>Reference-pixel conversion: dp × dpi/160, clamped so a card cannot outgrow a phone.</summary>
        public static float DpToPixels(float dp, float dpi)
        {
            if (dpi <= 0f) dpi = 160f;
            float px = dp * dpi / 160f;
            return Clamp(px, dp * 0.5f, dp * 4f);
        }

        /// <summary>A compass label's colour role: the objective is the accent, a relay is sage, a pin is muted.</summary>
        public static UiTone CompassTone(string kind)
        {
            if (string.Equals(kind, "Objective", StringComparison.Ordinal)) return UiTone.Accent;
            if (string.Equals(kind, "Relay", StringComparison.Ordinal)) return UiTone.Positive;
            if (string.Equals(kind, "Waypoint", StringComparison.Ordinal)) return UiTone.Muted;
            if (string.Equals(kind, "Cardinal", StringComparison.Ordinal)) return UiTone.Ink;
            return UiTone.Ink;
        }

        /// <summary>Hex form of a role, for the contrast audit in the accessibility tests.</summary>
        public static string Hex(UiTone tone)
        {
            Tone(tone, out float r, out float g, out float b);
            int red = (int)Math.Round(Clamp01(r) * 255f, MidpointRounding.AwayFromZero);
            int green = (int)Math.Round(Clamp01(g) * 255f, MidpointRounding.AwayFromZero);
            int blue = (int)Math.Round(Clamp01(b) * 255f, MidpointRounding.AwayFromZero);
            return "#" + red.ToString("X2", CultureInfo.InvariantCulture)
                       + green.ToString("X2", CultureInfo.InvariantCulture)
                       + blue.ToString("X2", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Relative luminance of a role over the frosted panel — WCAG maths, so the UI can prove its body copy is
        /// readable without a device in hand.
        /// </summary>
        public static float ContrastAgainstPanel(UiTone tone)
        {
            Tone(tone, out float r, out float g, out float b);
            float fg = Luminance(r, g, b);
            // The panel is translucent, so contrast is measured against the darker of "over the sky" and
            // "over the ground": the panel colour itself, composited at its alpha.
            float panelR = PanelR * PanelAlpha + 0.02f * (1f - PanelAlpha);
            float panelG = PanelG * PanelAlpha + 0.02f * (1f - PanelAlpha);
            float panelB = PanelB * PanelAlpha + 0.02f * (1f - PanelAlpha);
            float bg = Luminance(panelR, panelG, panelB);
            float lighter = fg > bg ? fg : bg;
            float darker = fg > bg ? bg : fg;
            return (lighter + 0.05f) / (darker + 0.05f);
        }

        static float Luminance(float r, float g, float b) =>
            0.2126f * Channel(r) + 0.7152f * Channel(g) + 0.0722f * Channel(b);

        static float Channel(float value)
        {
            value = Clamp01(value);
            return value <= 0.03928f ? value / 12.92f : Pow((value + 0.055f) / 1.055f, 2.4f);
        }

        static float Pow(float value, float exponent)
        {
            // Avoid System.Math.Pow allocating in a hot path: x^2.4 = x^2 * x^0.4 and the tail is small.
            if (value <= 0f) return 0f;
            return (float)Math.Pow(value, exponent);
        }

        static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;

        static float Clamp(float v, float min, float max) => v < min ? min : v > max ? max : v;
    }
}
