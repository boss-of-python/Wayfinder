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

        /// <summary>
        /// The hint strip in screen pixels — the box the layout actually places it in, not a remembered fraction.
        /// BUG 4 happened because this strip was the one HUD element placed by hand.
        /// </summary>
        static HudRect Strip(float width, float height, float dpi = 2.5f, bool drawerOpen = false) =>
            DynamicHudRules.Layout(Safe(width, height), false, drawerOpen, dpi).HintStrip;

        static readonly (string name, float width, float height, float dpi)[] Screens =
        {
            ("Moto G45 20:9", 2400f, 1080f, 2.5f),
            ("laptop 16:9", 1600f, 900f, 1.6f),
            ("tall 21:9", 2520f, 1080f, 2.6f),
        };

        [Test]
        public void TheStripSitsAboveTheThumbBandOnEveryScreen()
        {
            // BUG 4 moved the strip: the clean HUD kept the bottom centre (telemetry, HOLD INTERACT, pills), so a
            // strip drawn there would be the thing it was written to avoid. It now lives above the whole bottom
            // cluster, in the lower half of the screen, one line tall.
            Assert.IsTrue(UiThemeRules.HintClearsHud);
            Assert.GreaterOrEqual(UiThemeRules.HintBandMinY, UiThemeRules.HudFloorFraction);
            foreach (var (name, width, height, dpi) in Screens)
            {
                var strip = Strip(width, height, dpi);
                Assert.Greater(strip.MinY, height * UiThemeRules.HudFloorFraction, name + " above the thumb band");
                Assert.Less(strip.MaxY, height * 0.80f, name + " still a glance, not a look");
                Assert.Less(strip.Height, height * 0.10f, name + " one line");
                Assert.Less(strip.MinX, strip.MaxX);
            }
        }

        [Test]
        public void TheStripNeverTouchesTheTelemetryTheToolsButtonOrThePills()
        {
            foreach (var (name, width, height, dpi) in Screens)
            {
                var safe = Safe(width, height);
                foreach (bool objectiveExpanded in new[] { false, true })
                {
                    foreach (bool drawerOpen in new[] { false, true })
                    {
                        var frame = DynamicHudRules.Layout(safe, objectiveExpanded, drawerOpen, dpi);
                        var strip = frame.HintStrip;
                        if (objectiveExpanded || drawerOpen)
                        {
                            // BUG 4: the strip yields to the drawer and to an expanded objective rather than
                            // fighting them for the band; nothing is drawn, so nothing can overlap.
                            Assert.IsTrue(strip.IsEmpty, name + " the strip must yield while a menu is open");
                            continue;
                        }
                        Assert.IsFalse(strip.IsEmpty, name + " the strip must have a box");
                        Assert.IsFalse(strip.Overlaps(frame.Telemetry), name + " telemetry");
                        Assert.IsFalse(strip.Overlaps(frame.ToolsButton), name + " tools");
                        Assert.IsFalse(strip.Overlaps(frame.Objective), name + " objective");
                        Assert.IsFalse(strip.Overlaps(frame.ClimateBadge), name + " climate badge");
                        Assert.IsFalse(strip.Overlaps(frame.SightingChip), name + " sighting chip");
                        // BUG 4: the strip must also clear the new bottom cluster and the left edge strip.
                        Assert.IsFalse(strip.Overlaps(frame.SteerPad), name + " steer pad");
                        Assert.IsFalse(strip.Overlaps(frame.PedalPad), name + " pedal pad");
                        Assert.IsFalse(strip.Overlaps(frame.LeftStrip), name + " left strip");
                        foreach (var pill in frame.Pills())
                            Assert.IsFalse(strip.Overlaps(pill), name + " context pill");
                        Assert.IsFalse(strip.Overlaps(frame.InteractButton), name + " interact");
                    }
                }
            }
        }

        [Test]
        public void TheStripSitsOutsideTheThumbZonesSoItCannotSwallowAThrottle()
        {
            // With the pads hidden there is nothing to touch here, but the strip must still never be where a pad
            // would be: the thumb band is the bottom 26 % of the screen and the strip starts above it.
            var strip = Strip(2400f, 1080f, 2.5f);
            Assert.Greater(strip.MinY, 1080f * 0.26f);
            Assert.Greater(strip.Width, 2400f * 0.3f, "wide enough to read in one line");
            var frame = DynamicHudRules.Layout(Safe(2400f, 1080f), false, true, 2.5f);
            Assert.IsFalse(strip.Overlaps(frame.SteerPad) || strip.Overlaps(frame.PedalPad));
        }

        [Test]
        public void TheStripIsCentredAndSmallEnoughToLeaveTheRoadVisible()
        {
            foreach (var (name, width, height, dpi) in Screens)
            {
                var strip = Strip(width, height, dpi);
                Assert.AreEqual(width * 0.5f, strip.CenterX, 1f, name + " centred");
                Assert.Less(strip.Height, height * 0.10f, name + " a single line of chrome");
                Assert.Less(strip.Width * strip.Height / (width * height), 0.03f, name + " a quiet strip");
            }
        }
    }
}
