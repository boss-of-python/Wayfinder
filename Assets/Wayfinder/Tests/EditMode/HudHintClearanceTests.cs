using NUnit.Framework;
using Wayfinder.Presentation;

namespace Wayfinder.Tests
{
    /// <summary>
    /// Phase I6: the desktop hint strip lives in the band the hidden thumb pads vacate, and it must not land on the
    /// HUD. Proved against the real <see cref="DynamicHudRules.Layout"/> for both screen shapes rather than against
    /// remembered fractions: the telemetry strip, the tools button, the context pills and the objective pill are all
    /// computed by the same rules the game uses, then compared with the strip in the same pixels.
    /// </summary>
    public class HudHintClearanceTests
    {
        static HudRect Safe(float width, float height) => new HudRect(0f, 0f, width, height);

        /// <summary>The hint strip in screen pixels, from the same fractions the driver uses.</summary>
        static HudRect Strip(float width, float height) => new HudRect(
            UiThemeRules.HintBandMinX * width, UiThemeRules.HintBandMinY * height,
            UiThemeRules.HintBandMaxX * width, UiThemeRules.HintBandMaxY * height);

        static readonly (string name, float width, float height, float dpi)[] Screens =
        {
            ("Moto G45 20:9", 2400f, 1080f, 2.5f),
            ("laptop 16:9", 1600f, 900f, 1.6f),
            ("tall 21:9", 2520f, 1080f, 2.6f),
        };

        [Test]
        public void TheStripStaysBelowTheHudFloorOfEveryScreen()
        {
            Assert.IsTrue(UiThemeRules.HintClearsHud);
            Assert.Less(UiThemeRules.HintBandMaxY, UiThemeRules.HudFloorFraction);
            Assert.Greater(UiThemeRules.HintBandMaxY, UiThemeRules.HintBandMinY);
            Assert.Less(UiThemeRules.HintBandMinX, UiThemeRules.HintBandMaxX);
        }

        [Test]
        public void TheStripNeverTouchesTheTelemetryTheToolsButtonOrThePills()
        {
            foreach (var (name, width, height, dpi) in Screens)
            {
                var safe = Safe(width, height);
                var strip = Strip(width, height);
                foreach (bool objectiveExpanded in new[] { false, true })
                {
                    foreach (bool drawerOpen in new[] { false, true })
                    {
                        var frame = DynamicHudRules.Layout(safe, objectiveExpanded, drawerOpen, dpi);
                        Assert.IsFalse(strip.Overlaps(frame.Telemetry), name + " telemetry");
                        Assert.IsFalse(strip.Overlaps(frame.ToolsButton), name + " tools");
                        Assert.IsFalse(strip.Overlaps(frame.Objective), name + " objective");
                        Assert.IsFalse(strip.Overlaps(frame.ClimateBadge), name + " climate badge");
                        Assert.IsFalse(strip.Overlaps(frame.SightingChip), name + " sighting chip");
                    }
                }
            }
        }

        [Test]
        public void TheStripSitsOutsideTheThumbZonesSoItCannotSwallowAThrottle()
        {
            // With the pads hidden there is nothing to touch here, but the strip must still never be where a pad
            // would be: the pedal band is the bottom 24 % of the screen, and the strip's top is well below that.
            var strip = Strip(2400f, 1080f);
            Assert.Less(strip.MaxY, 1080f * 0.24f);
            Assert.Greater(strip.MinY, 0f);
            Assert.Greater(strip.Width, 2400f * 0.3f, "wide enough to read in one line");
        }

        [Test]
        public void TheStripIsCentredAndSmallEnoughToLeaveTheRoadVisible()
        {
            foreach (var (name, width, height, _) in Screens)
            {
                var strip = Strip(width, height);
                Assert.AreEqual(width * 0.5f, strip.CenterX, 1f, name + " centred");
                Assert.Less(strip.Height, height * 0.10f, name + " a single line of chrome");
                Assert.Less(strip.Width * strip.Height / (width * height), 0.03f, name + " a quiet strip");
            }
        }
    }
}
