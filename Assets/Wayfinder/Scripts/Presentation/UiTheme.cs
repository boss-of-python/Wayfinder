using UnityEngine;
using UnityEngine.UI;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// The Unity face of the frosted-glass design system (Phase I5). Every number comes from
    /// <see cref="UiThemeRules"/>, so the palette and the 180 ms beat are unit-tested headlessly and the title,
    /// slots, HUD, map, garage, journal and settings all draw the same card.
    ///
    /// A "frosted" surface here is a translucent panel at <c>rgba(15,19,24,0.78)</c> with a hairline top edge: the
    /// scene behind stays legible as a soft shape, which is what reads as glass on a phone held at arm's length.
    /// No blur pass is created at runtime — that would cost a pass per panel on the Moto G45 — so the frost is
    /// implied by the panel alpha plus a grain overlay.
    /// </summary>
    public static class UiTheme
    {
        /// <summary>
        /// The player's high-contrast switch (§3.5). Set once from the save by <c>ApplySettingsToUi</c>; every panel,
        /// label and compass mark built afterwards picks it up, which is why a page rebuild is all it takes to apply it.
        /// </summary>
        public static bool HighContrast { get; set; }

        /// <summary>A role colour at full strength.</summary>
        public static Color Of(UiTone tone)
        {
            UiThemeRules.Tone(tone, HighContrast, out float r, out float g, out float b);
            return new Color(r, g, b, 1f);
        }

        /// <summary>A role colour, dimmed for secondary or disabled copy.</summary>
        public static Color Of(UiTone tone, bool enabled)
        {
            UiThemeRules.Tone(tone, HighContrast, out float r, out float g, out float b);
            return new Color(r, g, b, UiThemeRules.AlphaFor(tone, enabled));
        }

        /// <summary>The panel fill: one colour, one alpha, everywhere — near-opaque under high contrast.</summary>
        public static Color Panel(bool modal = false) =>
            new Color(UiThemeRules.PanelR, UiThemeRules.PanelG, UiThemeRules.PanelB,
                UiThemeRules.PanelAlphaFor(modal, HighContrast));

        /// <summary>The hairline that catches the light along a panel's top edge.</summary>
        public static Color Hairline
        {
            get
            {
                UiThemeRules.Tone(UiTone.Ink, HighContrast, out float r, out float g, out float b);
                return new Color(r, g, b, UiThemeRules.HairlineAlphaFor(HighContrast));
            }
        }

        /// <summary>A frosted card filling <paramref name="rect"/>, with its hairline. Returns the panel image.</summary>
        public static Image Frost(RectTransform rect, bool modal = false)
        {
            if (rect == null) return null;
            var image = rect.GetComponent<Image>();
            if (image == null) image = rect.gameObject.AddComponent<Image>();
            image.color = Panel(modal);
            image.raycastTarget = false;
            return image;
        }

        /// <summary>
        /// Restyles a button to the system: frosted fill, amber accent on hover/press, and a 180 ms colour tint
        /// so a tap is felt before the scene reacts.
        /// </summary>
        public static void StyleButton(Button button, UiTone accent = UiTone.Accent)
        {
            if (button == null) return;
            var image = button.targetGraphic as Image;
            if (image == null)
            {
                image = button.GetComponent<Image>();
                button.targetGraphic = image;
            }
            if (image != null) image.color = Color.white;
            button.transition = Selectable.Transition.ColorTint;
            var tint = Of(accent);
            var block = button.colors;
            block.normalColor = Color.white;
            block.highlightedColor = new Color(
                Mathf.Lerp(1f, tint.r, 0.45f), Mathf.Lerp(1f, tint.g, 0.45f), Mathf.Lerp(1f, tint.b, 0.45f), 1f);
            block.pressedColor = new Color(
                Mathf.Lerp(1f, tint.r, 0.75f) * UiThemeRules.PressedLift(true),
                Mathf.Lerp(1f, tint.g, 0.75f) * UiThemeRules.PressedLift(true),
                Mathf.Lerp(1f, tint.b, 0.75f) * UiThemeRules.PressedLift(true), 1f);
            block.selectedColor = block.highlightedColor;
            block.disabledColor = new Color(1f, 1f, 1f, UiThemeRules.DisabledAlpha);
            block.colorMultiplier = 1f;
            block.fadeDuration = UiThemeRules.TransitionSeconds;
            button.colors = block;
        }

        /// <summary>Body/label styling: role colour, opacity by role, no raycast so labels never eat taps.</summary>
        public static void StyleText(Text text, UiTone tone = UiTone.Ink, bool enabled = true)
        {
            if (text == null) return;
            text.color = Of(tone, enabled);
            text.raycastTarget = false;
        }

        /// <summary>Amber for the one thing the player is being asked to do, always at most one per screen.</summary>
        public static void Accent(Text text) => StyleText(text, UiTone.Accent);

        /// <summary>A status line's colour: clay on failure, sage on success, ink for plain news.</summary>
        public static void Status(Text text, bool failed, bool succeeded) =>
            StyleText(text, UiThemeRules.StatusTone(failed, succeeded));
    }
}
