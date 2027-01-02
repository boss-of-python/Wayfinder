using NUnit.Framework;
using Wayfinder.Presentation;

namespace Wayfinder.Tests
{
    /// <summary>
    /// Phase I6: the high-contrast switch in Settings (§3.5) now reaches the whole UI, not just the compass and the
    /// toast. A high-contrast page is nearly opaque, its ink is pure white, its amber is brighter, and every role is
    /// measurably easier to read than in the default palette — proved with WCAG maths rather than by eye.
    /// </summary>
    public class HighContrastThemeTests
    {
        [Test]
        public void AHighContrastPageIsNearlyOpaqueAndItsEdgesAreStronger()
        {
            Assert.AreEqual(0.78f, UiThemeRules.PanelAlphaFor(modal: false, highContrast: false), 0.0001f);
            Assert.AreEqual(0.96f, UiThemeRules.PanelAlphaFor(modal: false, highContrast: true), 0.0001f);
            Assert.Greater(UiThemeRules.PanelAlphaFor(modal: false, highContrast: true),
                UiThemeRules.PanelAlphaFor(modal: true, highContrast: false),
                "even a modal is less opaque than a high-contrast card");
            Assert.LessOrEqual(UiThemeRules.PanelAlphaFor(modal: true, highContrast: true), 1f);
            Assert.Greater(UiThemeRules.HairlineAlphaFor(true), UiThemeRules.HairlineAlphaFor(false));
            Assert.LessOrEqual(UiThemeRules.HairlineAlphaFor(true), 0.5f, "an edge, not a border");
        }

        [Test]
        public void HighContrastInkIsPureWhiteAndItsAccentIsBrighter()
        {
            Assert.AreEqual("#FFFFFF", UiThemeRules.Hex(UiTone.Ink, highContrast: true));
            Assert.AreEqual("#E6A23C", UiThemeRules.Hex(UiTone.Accent, highContrast: false));
            Assert.AreEqual("#FFC04D", UiThemeRules.Hex(UiTone.Accent, highContrast: true));

            UiThemeRules.Tone(UiTone.Accent, highContrast: true, out float hr, out float hg, out float hb);
            UiThemeRules.Tone(UiTone.Accent, highContrast: false, out float nr, out float ng, out float nb);
            Assert.Greater(hr + hg + hb, nr + ng + nb, "the high-contrast accent is the lighter one");
        }

        [Test]
        public void HighContrastWinsWorstCaseAcrossTheBackdropLadder()
        {
            // A translucent card over snow is the case that breaks a palette, so the honest measurement is the worst
            // of shade, mid and bright — never the flattering one over a dark valley.
            foreach (var tone in new[] { UiTone.Ink, UiTone.Accent, UiTone.Positive, UiTone.Caution })
            {
                float normal = UiThemeRules.WorstContrast(tone, highContrast: false);
                float high = UiThemeRules.WorstContrast(tone, highContrast: true);
                Assert.Greater(high, normal, tone + " must beat the default palette in its worst case");
                Assert.GreaterOrEqual(high, 4.5f, tone + " clears AA body text over the brightest backdrop");
            }
            Assert.GreaterOrEqual(UiThemeRules.WorstContrast(UiTone.Ink, true), 14f,
                "white on a near-opaque card is the strongest pair the system offers");
        }

        [Test]
        public void TheDefaultPaletteIsWhyTheSwitchExists()
        {
            // Documented, not celebrated: a clay status line over snow falls below the 3:1 large-text floor, which is
            // exactly the failure the high-contrast page fixes.
            Assert.Less(UiThemeRules.WorstContrast(UiTone.Caution, highContrast: false), 3f);
            Assert.GreaterOrEqual(UiThemeRules.WorstContrast(UiTone.Caution, highContrast: true), 4.5f);
            Assert.Less(UiThemeRules.WorstContrast(UiTone.Ink, false), UiThemeRules.WorstContrast(UiTone.Ink, true));
            Assert.Greater(UiThemeRules.ContrastAgainstBackdrop(UiTone.Ink, true, 0.9f),
                UiThemeRules.ContrastAgainstBackdrop(UiTone.Ink, false, 0.9f),
                "over snow, opacity is what saves the text");
        }

        [Test]
        public void TheRolesStayDistinctSoColourStillMeansSomething()
        {
            var seen = new System.Collections.Generic.HashSet<string>();
            foreach (var tone in new[] { UiTone.Ink, UiTone.Accent, UiTone.Positive, UiTone.Caution })
                seen.Add(UiThemeRules.Hex(tone, highContrast: true));
            Assert.AreEqual(4, seen.Count, "four roles, four colours — high contrast must not collapse the palette");

            UiThemeRules.Tone(UiTone.Positive, true, out float pr, out float pg, out float pb);
            UiThemeRules.Tone(UiTone.Caution, true, out float cr, out float cg, out float cb);
            Assert.Greater(pg, pr, "sage still reads cool");
            Assert.Greater(cr, cb, "caution still reads warm");
            Assert.Greater(cr, pg - 0.02f, "and the two are not the same colour");
        }

        [Test]
        public void SecondaryCopyStaysDimButFindableInHighContrast()
        {
            Assert.AreEqual(0.62f, UiThemeRules.AlphaFor(UiTone.Muted), 0.0001f);
            Assert.AreEqual(UiThemeRules.DisabledAlpha, UiThemeRules.AlphaFor(UiTone.Ink, enabled: false), 0.0001f);
            // Muted ink in high contrast is white at 62 %, which is still far above the default palette's muted tone.
            Assert.AreEqual(UiThemeRules.HighContrastInkB, 1f, 0.0001f);
        }
    }
}
