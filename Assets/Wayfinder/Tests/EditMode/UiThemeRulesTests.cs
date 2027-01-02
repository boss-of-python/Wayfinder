using NUnit.Framework;
using Wayfinder.Presentation;

namespace Wayfinder.Tests
{
    /// <summary>
    /// Phase I5: the frosted-glass design system. One panel colour, one accent, one 180 ms beat — proved here so
    /// the title, the slots, the HUD, the map, the garage, the journal and the settings cannot drift apart.
    /// </summary>
    public class UiThemeRulesTests
    {
        [Test]
        public void ThePanelIsFifteenNineteenTwentyFourAtSeventyEightPercent()
        {
            Assert.AreEqual(15, (int)System.Math.Round(UiThemeRules.PanelR * 255f));
            Assert.AreEqual(19, (int)System.Math.Round(UiThemeRules.PanelG * 255f));
            Assert.AreEqual(24, (int)System.Math.Round(UiThemeRules.PanelB * 255f));
            Assert.AreEqual(0.78f, UiThemeRules.PanelAlpha, 0.0001f);
            Assert.Greater(UiThemeRules.ModalPanelAlpha, UiThemeRules.PanelAlpha, "a modal is read through less");
            Assert.LessOrEqual(UiThemeRules.ModalPanelAlpha, 1f);
        }

        [Test]
        public void TheAccentIsAmberE6A23C()
        {
            Assert.AreEqual("#E6A23C", UiThemeRules.Hex(UiTone.Accent));
            UiThemeRules.Tone(UiTone.Accent, out float r, out float g, out float b);
            Assert.AreEqual(UiThemeRules.AccentR, r, 0.0001f);
            Assert.AreEqual(UiThemeRules.AccentG, g, 0.0001f);
            Assert.AreEqual(UiThemeRules.AccentB, b, 0.0001f);
            // Amber is the one warm colour in the system: red dominates, blue is the smallest channel.
            Assert.Greater(r, g);
            Assert.Greater(g, b);
        }

        [Test]
        public void PositivesAreSageAndCautionsAreClayNotRed()
        {
            UiThemeRules.Positive(out float pr, out float pg, out float pb);
            UiThemeRules.Caution(out float cr, out float cg, out float cb);
            Assert.Greater(pg, pr, "sage reads cool");
            Assert.Greater(cr, cb, "clay reads warm");
            Assert.Less(cg, 0.5f, "the caution tone is never a shout");
            Assert.AreEqual(UiTone.Positive, UiThemeRules.StatusTone(false, true));
            Assert.AreEqual(UiTone.Caution, UiThemeRules.StatusTone(true, false));
            Assert.AreEqual(UiTone.Ink, UiThemeRules.StatusTone(false, false));
        }

        [Test]
        public void EveryRoleStaysReadableOverTheFrost()
        {
            // WCAG: 4.5:1 for body copy, 3:1 for large text and glyphs.
            Assert.GreaterOrEqual(UiThemeRules.ContrastAgainstPanel(UiTone.Ink), 4.5f);
            Assert.GreaterOrEqual(UiThemeRules.ContrastAgainstPanel(UiTone.Accent), 4.5f);
            Assert.GreaterOrEqual(UiThemeRules.ContrastAgainstPanel(UiTone.Positive), 4.5f);
            Assert.GreaterOrEqual(UiThemeRules.ContrastAgainstPanel(UiTone.Caution), 3f);
        }

        [Test]
        public void SecondaryCopyIsDimmerButNeverInvisible()
        {
            Assert.AreEqual(0.62f, UiThemeRules.AlphaFor(UiTone.Muted), 0.0001f);
            Assert.AreEqual(1f, UiThemeRules.AlphaFor(UiTone.Ink), 0.0001f);
            Assert.AreEqual(UiThemeRules.DisabledAlpha, UiThemeRules.AlphaFor(UiTone.Ink, enabled: false), 0.0001f);
            Assert.Greater(UiThemeRules.DisabledAlpha, 0.3f, "a disabled control still has to be findable");
            Assert.Less(UiThemeRules.DisabledAlpha, 0.5f);
        }

        [Test]
        public void EveryTransitionTakesOneHundredAndEightyMilliseconds()
        {
            Assert.AreEqual(0.18f, UiThemeRules.TransitionSeconds, 0.0001f);
            Assert.AreEqual(0f, UiThemeRules.TransitionProgress(0f), 0.0001f);
            Assert.AreEqual(0.5f, UiThemeRules.TransitionProgress(0.09f), 0.0001f);
            Assert.AreEqual(1f, UiThemeRules.TransitionProgress(0.18f), 0.0001f);
            Assert.AreEqual(1f, UiThemeRules.TransitionProgress(4f), "a long frame must not overshoot");
            Assert.AreEqual(0f, UiThemeRules.Fade(0f), 0.0001f);
            Assert.AreEqual(1f, UiThemeRules.Fade(0.18f), 0.0001f);

            // Eased, not linear: most of the change lands in the first half of the beat.
            Assert.Greater(UiThemeRules.Fade(0.09f), 0.5f);
            float previous = -1f;
            for (int step = 0; step <= 18; step++)
            {
                float value = UiThemeRules.Fade(step / 100f);
                Assert.GreaterOrEqual(value, previous, "the fade never reverses");
                previous = value;
            }
        }

        [Test]
        public void LerpReachesItsTargetExactlyOnTheFinalFrame()
        {
            Assert.AreEqual(0.2f, UiThemeRules.Lerp(0.2f, 0.9f, 0f), 0.0001f);
            Assert.AreEqual(0.9f, UiThemeRules.Lerp(0.2f, 0.9f, UiThemeRules.TransitionSeconds), 0.0001f);
            float mid = UiThemeRules.Lerp(0.2f, 0.9f, 0.05f);
            Assert.Greater(mid, 0.2f);
            Assert.Less(mid, 0.9f);
        }

        [Test]
        public void AlphaFadesTrackATargetWithoutBlinking()
        {
            float alpha = 0f;
            for (int frame = 0; frame < 12; frame++)
                alpha = UiThemeRules.FadeAlpha(alpha, 1f, 1f / 60f);
            Assert.Greater(alpha, 0.9f, "eleven frames is the 180 ms beat, so the panel is nearly home");
            for (int frame = 0; frame < 12; frame++)
                alpha = UiThemeRules.FadeAlpha(alpha, 1f, 1f / 60f);
            Assert.AreEqual(1f, alpha, 0.001f, "an exponential ease settles, it does not leave a 4 % ghost");
            float back = UiThemeRules.FadeAlpha(1f, 0f, 1f / 60f);
            Assert.Less(back, 1f);
            Assert.Greater(back, 0f, "the first frame of a fade-out is not a cut");
            Assert.AreEqual(0f, UiThemeRules.FadeAlpha(0f, 0f, 1f), 0.0001f);
        }

        [Test]
        public void APressedControlShrinksAndLiftsThenSnapsBack()
        {
            Assert.AreEqual(UiThemeRules.PressScale, UiThemeRules.PressedScale(true), 0.0001f);
            Assert.AreEqual(1f, UiThemeRules.PressedScale(false), 0.0001f);
            Assert.Less(UiThemeRules.PressScale, 1f);
            Assert.Greater(UiThemeRules.PressScale, 0.9f, "the touch target barely moves, so a thumb stays on it");
            Assert.Greater(UiThemeRules.PressedLift(true), 1f);
            Assert.AreEqual(1f, UiThemeRules.PressedLift(false), 0.0001f);
        }

        [Test]
        public void DesktopHidesThePadsAndSaysWhichKeysDriveTheRig()
        {
            Assert.IsTrue(UiThemeRules.DesktopHints.Contains("WASD"));
            Assert.IsTrue(UiThemeRules.DesktopHints.Contains("handbrake"));
            Assert.IsTrue(UiThemeRules.TouchHints.Contains("steer"));
            Assert.AreEqual(UiThemeRules.DesktopHints, UiThemeRules.HintLine(false));
            Assert.AreEqual(UiThemeRules.TouchHints, UiThemeRules.HintLine(true));
            Assert.IsTrue(UiThemeRules.HintVisible(false, false));
            Assert.IsFalse(UiThemeRules.HintVisible(true, false), "a paused race shows no hint strip");
            Assert.IsFalse(UiThemeRules.HintVisible(false, true), "a modal owns the screen");
        }

        [Test]
        public void TouchTargetsArePixelsNotGuesses()
        {
            Assert.AreEqual(48f, UiThemeRules.DpToPixels(48f, 160f), 0.0001f);
            Assert.AreEqual(96f, UiThemeRules.DpToPixels(48f, 320f), 0.0001f);
            Assert.AreEqual(48f, UiThemeRules.DpToPixels(48f, 0f), 0.0001f, "a missing dpi falls back to 160");
            Assert.LessOrEqual(UiThemeRules.DpToPixels(48f, 4000f), 48f * 4f, "a wild dpi cannot inflate a target");
        }

        [Test]
        public void TheCompassSpeaksTheSamePalette()
        {
            Assert.AreEqual(UiTone.Accent, UiThemeRules.CompassTone("Objective"));
            Assert.AreEqual(UiTone.Positive, UiThemeRules.CompassTone("Relay"));
            Assert.AreEqual(UiTone.Muted, UiThemeRules.CompassTone("Waypoint"));
            Assert.AreEqual(UiTone.Ink, UiThemeRules.CompassTone("Cardinal"));
            Assert.AreEqual(UiTone.Ink, UiThemeRules.CompassTone("SomethingNew"));
        }

        [Test]
        public void FrostGrainAndCornersAreSharedConstants()
        {
            Assert.Greater(UiThemeRules.FrostGrainAlpha, 0f);
            Assert.Less(UiThemeRules.FrostGrainAlpha, 0.1f);
            Assert.GreaterOrEqual(UiThemeRules.CornerRadiusDp, 8f);
            Assert.LessOrEqual(UiThemeRules.CornerRadiusDp, 24f);
        }
    }
}
