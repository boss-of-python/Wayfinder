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
        /// <summary>A high-contrast page is nearly opaque: the world behind it may never bleed into the text.</summary>
        public const float HighContrastPanelAlpha = 0.96f;
        /// <summary>The high-contrast hairline is more than twice as strong, so a card edge is unmistakable.</summary>
        public const float HighContrastHairlineAlpha = 0.28f;
        /// <summary>High-contrast body ink is pure white.</summary>
        public const float HighContrastInkR = 1f;
        /// <summary>High-contrast body ink, green channel.</summary>
        public const float HighContrastInkG = 1f;
        /// <summary>High-contrast body ink, blue channel.</summary>
        public const float HighContrastInkB = 1f;
        /// <summary>High-contrast accent: a brighter amber (#FFC04D) that survives a bright screen outdoors.</summary>
        public const float HighContrastAccentR = 1f;
        /// <summary>High-contrast accent, green channel.</summary>
        public const float HighContrastAccentG = 0.753f;
        /// <summary>High-contrast accent, blue channel.</summary>
        public const float HighContrastAccentB = 0.302f;
        /// <summary>High-contrast sage, lifted so "good news" is still legible at a glance.</summary>
        public const float HighContrastPositiveR = 0.65f;
        /// <summary>High-contrast sage, green channel.</summary>
        public const float HighContrastPositiveG = 0.88f;
        /// <summary>High-contrast sage, blue channel.</summary>
        public const float HighContrastPositiveB = 0.68f;
        /// <summary>High-contrast caution, lifted from clay toward a clear warning orange.</summary>
        public const float HighContrastCautionR = 1f;
        /// <summary>High-contrast caution, green channel.</summary>
        public const float HighContrastCautionG = 0.55f;
        /// <summary>High-contrast caution, blue channel.</summary>
        public const float HighContrastCautionB = 0.42f;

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
        public static void Tone(UiTone tone, out float r, out float g, out float b) =>
            Tone(tone, highContrast: false, out r, out g, out b);

        /// <summary>
        /// The same roles for a high-contrast page: pure white ink, a brighter amber and lifted sage/clay, so the one
        /// accessibility switch the player can flip in Settings (§3.5) reaches the frosted UI and not just the HUD.
        /// </summary>
        public static void Tone(UiTone tone, bool highContrast, out float r, out float g, out float b)
        {
            if (highContrast)
            {
                switch (tone)
                {
                    case UiTone.Accent:
                        r = HighContrastAccentR; g = HighContrastAccentG; b = HighContrastAccentB; return;
                    case UiTone.Positive:
                        r = HighContrastPositiveR; g = HighContrastPositiveG; b = HighContrastPositiveB; return;
                    case UiTone.Caution:
                        r = HighContrastCautionR; g = HighContrastCautionG; b = HighContrastCautionB; return;
                    default:
                        r = HighContrastInkR; g = HighContrastInkG; b = HighContrastInkB; return;
                }
            }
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
        public static float PanelAlphaFor(bool modal, bool highContrast = false) =>
            highContrast ? HighContrastPanelAlpha : (modal ? ModalPanelAlpha : PanelAlpha);

        /// <summary>Hairline alpha for a page: stronger in high contrast so the card edges stay visible.</summary>
        public static float HairlineAlphaFor(bool highContrast) =>
            highContrast ? HighContrastHairlineAlpha : HairlineAlpha;

        /// <summary>
        /// The desktop hint strip. One line, because the whole point of hiding the thumb pads is to leave the
        /// screen to the landscape.
        /// </summary>
        /// <summary>
        /// Button fills. A button is a dark frosted slab in every state — never white. ColorTint multiplies the fill,
        /// so the block below *is* the button's colour and the image a style writes must stay white or the two
        /// multiply into a blinding panel (which is exactly what shipped to the phone: white × white).
        /// </summary>
        public const float ButtonNormalR = 0.0588f;
        /// <summary>Button fill, green channel (15/22/30 at 82 %).</summary>
        public const float ButtonNormalG = 0.0863f;
        /// <summary>Button fill, blue channel.</summary>
        public const float ButtonNormalB = 0.1176f;
        /// <summary>Button fill alpha: frosted enough to read the world, solid enough to read the label.</summary>
        public const float ButtonNormalA = 0.82f;
        /// <summary>Hover/press-on fill: the same slate, lifted toward the amber accent.</summary>
        public const float ButtonHighlightR = 0.169f;
        /// <summary>Highlight, green channel.</summary>
        public const float ButtonHighlightG = 0.169f;
        /// <summary>Highlight, blue channel.</summary>
        public const float ButtonHighlightB = 0.176f;
        /// <summary>Highlight alpha.</summary>
        public const float ButtonHighlightA = 0.92f;
        /// <summary>A held button: darkened amber, so a press is unmistakable.</summary>
        public const float ButtonPressedR = 0.451f;
        /// <summary>Pressed, green channel.</summary>
        public const float ButtonPressedG = 0.337f;
        /// <summary>Pressed, blue channel.</summary>
        public const float ButtonPressedB = 0.145f;
        /// <summary>Pressed alpha.</summary>
        public const float ButtonPressedA = 0.95f;
        /// <summary>A disabled button is dark and translucent, not invisible.</summary>
        public const float ButtonDisabledA = 0.42f;
        /// <summary>Button label ink, #F4F6F8: crisp off-white on every fill above.</summary>
        public const float ButtonLabelR = 0.957f;
        /// <summary>Button label ink, green channel.</summary>
        public const float ButtonLabelG = 0.965f;
        /// <summary>Button label ink, blue channel.</summary>
        public const float ButtonLabelB = 0.973f;
        /// <summary>A fill above this luminance is "light" and may not carry light text.</summary>
        public const float LightFillLuminance = 0.45f;
        /// <summary>Text above this luminance is "light" and may not sit on a light fill.</summary>
        public const float LightTextLuminance = 0.55f;

        /// <summary>The four button states, so a test can audit every fill the UI can draw.</summary>
        public enum ButtonState
        {
            /// <summary>Idle.</summary>
            Normal = 0,
            /// <summary>Hovered or keyboard-selected.</summary>
            Highlighted = 1,
            /// <summary>Held.</summary>
            Pressed = 2,
            /// <summary>Not interactable.</summary>
            Disabled = 3,
        }

        /// <summary>The fill a button draws in one state. Never white, in any state, in either palette.</summary>
        public static void ButtonTint(ButtonState state, out float r, out float g, out float b, out float a)
        {
            switch (state)
            {
                case ButtonState.Highlighted:
                    r = ButtonHighlightR; g = ButtonHighlightG; b = ButtonHighlightB; a = ButtonHighlightA; return;
                case ButtonState.Pressed:
                    r = ButtonPressedR; g = ButtonPressedG; b = ButtonPressedB; a = ButtonPressedA; return;
                case ButtonState.Disabled:
                    r = ButtonNormalR; g = ButtonNormalG; b = ButtonNormalB; a = ButtonDisabledA; return;
                default:
                    r = ButtonNormalR; g = ButtonNormalG; b = ButtonNormalB; a = ButtonNormalA; return;
            }
        }

        /// <summary>
        /// True when a fill/ink pair can be read. The failure this rule exists for is a light fill under light text:
        /// the shipped Android build drew every button as white-on-white because the fill and the tint were both
        /// white, and this predicate is what stops it coming back.
        /// </summary>
        public static bool PairsLegibly(float fillR, float fillG, float fillB, float inkR, float inkG, float inkB)
        {
            bool lightFill = RelativeLuminance(fillR, fillG, fillB) > LightFillLuminance;
            bool lightInk = RelativeLuminance(inkR, inkG, inkB) > LightTextLuminance;
            return !(lightFill && lightInk);
        }

        /// <summary>WCAG relative luminance of an RGB triple, for the contrast audits in the tests.</summary>
        public static float RelativeLuminance(float r, float g, float b) => Luminance(r, g, b);

        /// <summary>WCAG contrast ratio between two RGB triples.</summary>
        public static float ContrastRatio(float ar, float ag, float ab, float br, float bg, float bb)
        {
            float a = Luminance(ar, ag, ab);
            float b = Luminance(br, bg, bb);
            float lighter = a > b ? a : b;
            float darker = a > b ? b : a;
            return (lighter + 0.05f) / (darker + 0.05f);
        }

        /// <summary>Contrast between a button's fill in a state and its label ink.</summary>
        public static float ButtonLabelContrast(ButtonState state)
        {
            ButtonTint(state, out float r, out float g, out float b, out _);
            return ContrastRatio(r, g, b, ButtonLabelR, ButtonLabelG, ButtonLabelB);
        }

        /// <summary>
        /// Bottom edge of the desktop hint strip, as a fraction of the drive panel.
        ///
        /// The strip used to live in the bottom band the hidden thumb pads vacated, but the clean HUD now owns that
        /// band on every platform: the telemetry strip, "HOLD INTERACT" and the context pills sit at the bottom
        /// centre, and the pads themselves are drawn on a phone. The strip therefore moved *above* the whole bottom
        /// cluster — one line at 42-48 % of the height, clear of the pills row in every screen shape the tests
        /// cover, and still low enough to read without looking away from the road.
        /// </summary>
        public const float HintBandMinY = 0.42f;
        /// <summary>Top edge of the desktop hint strip.</summary>
        public const float HintBandMaxY = 0.48f;
        /// <summary>Left edge of the hint strip: centred, a third of the width.</summary>
        public const float HintBandMinX = 0.315f;
        /// <summary>Right edge of the hint strip.</summary>
        public const float HintBandMaxX = 0.685f;

        /// <summary>
        /// The HUD owns everything above this fraction of the screen: the pads take the bottom quarter, and the
        /// telemetry, the pills and the tools button sit on top of them. A strip that ends below it cannot overlap.
        /// </summary>
        public const float HudFloorFraction = 0.26f;

        /// <summary>True when the hint strip sits entirely above the thumb band and its context pills.</summary>
        public static bool HintClearsHud => HintBandMinY >= HudFloorFraction;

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
        public static string Hex(UiTone tone) => Hex(tone, highContrast: false);

        /// <summary>Hex form of a role in either palette.</summary>
        public static string Hex(UiTone tone, bool highContrast)
        {
            Tone(tone, highContrast, out float r, out float g, out float b);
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
        public static float ContrastAgainstPanel(UiTone tone) => ContrastAgainstPanel(tone, highContrast: false);

        /// <summary>The same measurement for either palette.</summary>
        public static float ContrastAgainstPanel(UiTone tone, bool highContrast) =>
            ContrastAgainstBackdrop(tone, highContrast, ShadeBackdropLuminance);

        /// <summary>Luminance of a dark backdrop (shade, forest floor) a frosted card may float over.</summary>
        public const float ShadeBackdropLuminance = 0.02f;
        /// <summary>Luminance of a mid backdrop (overcast sky, wet rock).</summary>
        public const float MidBackdropLuminance = 0.60f;
        /// <summary>Luminance of a bright backdrop (snow, noon sky) — the case a translucent panel must survive.</summary>
        public const float BrightBackdropLuminance = 0.90f;

        /// <summary>
        /// WCAG contrast of a role against the panel **composited over a backdrop of the given luminance**. This is
        /// why the panel has an alpha at all: the same card over shade and over snow are different backgrounds, and
        /// the honest number is the worse of the two.
        /// </summary>
        public static float ContrastAgainstBackdrop(UiTone tone, bool highContrast, float backdropLuminance)
        {
            Tone(tone, highContrast, out float r, out float g, out float b);
            float fg = Luminance(r, g, b);
            float alpha = PanelAlphaFor(modal: false, highContrast);
            backdropLuminance = Clamp01(backdropLuminance);
            float panelR = PanelR * alpha + backdropLuminance * (1f - alpha);
            float panelG = PanelG * alpha + backdropLuminance * (1f - alpha);
            float panelB = PanelB * alpha + backdropLuminance * (1f - alpha);
            float bg = Luminance(panelR, panelG, panelB);
            float lighter = fg > bg ? fg : bg;
            float darker = fg > bg ? bg : fg;
            return (lighter + 0.05f) / (darker + 0.05f);
        }

        /// <summary>
        /// The worst contrast a role can meet across the authored backdrop ladder (shade, mid, snow). A page is only
        /// readable if it is readable on the brightest thing it can float over.
        /// </summary>
        public static float WorstContrast(UiTone tone, bool highContrast)
        {
            float worst = float.MaxValue;
            float shade = ContrastAgainstBackdrop(tone, highContrast, ShadeBackdropLuminance);
            float mid = ContrastAgainstBackdrop(tone, highContrast, MidBackdropLuminance);
            float bright = ContrastAgainstBackdrop(tone, highContrast, BrightBackdropLuminance);
            if (shade < worst) worst = shade;
            if (mid < worst) worst = mid;
            if (bright < worst) worst = bright;
            return worst;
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
