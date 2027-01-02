using NUnit.Framework;
using Wayfinder.Presentation;

namespace Wayfinder.Tests
{
    /// <summary>
    /// Phase I1: the dynamic minimalist HUD.
    ///
    /// Everything the mobile HUD does — when it fades, when it restores, which context pill is on screen, where
    /// every box sits, whether two boxes overlap, whether a touch target is really 48 dp and whether at least
    /// 82 % of the centre viewport stays clear at 20:9 — is decided by <see cref="DynamicHudRules"/>, so it can
    /// all be pinned here without a device. The visual result on a Moto G45 is a hardware matter; the contract
    /// is not.
    /// </summary>
    public class DynamicHudRulesTests
    {
        // The two 20:9 screens the phase names, plus a notched 19.5:9 phone and a desktop window.
        const float PhoneWide = 2400f, PhoneWideH = 1080f;
        const float PhoneSmallW = 1600f, PhoneSmallH = 720f;
        const float DesktopW = 1920f, DesktopH = 1080f;

        static HudRect Safe(float width, float height) => new HudRect(0f, 0f, width, height);

        static HudContext Context(float speedKph, bool winch = false, bool interact = false, bool tow = false,
            bool lowFuel = false, bool lowCondition = false, bool atRisk = false, bool drawerOpen = false,
            bool expanded = false, bool alert = false, bool tapped = false) =>
            new HudContext(speedKph, winch, interact, tow, lowFuel, lowCondition, atRisk, drawerOpen, expanded,
                alert, tapped, Safe(PhoneWide, PhoneWideH));

        // ---------------------------------------------------------------------------------- fade and restore

        [Test]
        public void CruisingFadesTheChromeToFiftyFivePercentAfterTheHoldTime()
        {
            var state = HudState.Full;
            var context = Context(40f);
            for (int i = 0; i < 30; i++) state = DynamicHudRules.Evaluate(context, state, 1f / 60f);
            Assert.AreEqual(DynamicHudRules.CruiseFadeAlpha, state.ChromeOpacity, 0.001f);
            Assert.IsTrue(state.Cruising);
            Assert.AreEqual(0.55f, DynamicHudRules.CruiseFadeAlpha, 0.0001f, "0.55 is the authored alpha");
        }

        [Test]
        public void TheFadeIsAEasingOfAboutOneHundredAndEightyMilliseconds()
        {
            // The 0..1 range is crossed in FadeSeconds, so a quarter-range step is 45 ms of easing.
            float quarter = DynamicHudRules.FadeSeconds * 0.25f;
            var state = DynamicHudRules.Evaluate(Context(40f), HudState.Full, quarter);
            Assert.AreEqual(0.75f, state.ChromeOpacity, 0.02f,
                "part way through the fade the HUD is still mostly visible");
            state = DynamicHudRules.Evaluate(Context(40f), state, quarter);
            Assert.AreEqual(0.55f, state.ChromeOpacity, 0.0011f, "the second step completes the fade");

            // A pill goes all the way from hidden to visible in the same 180 ms.
            var pill = DynamicHudRules.Evaluate(Context(0f, winch: true), HudState.Full, DynamicHudRules.FadeSeconds);
            Assert.AreEqual(1f, pill.WinchOpacity, 0.001f);
        }

        [Test]
        public void FifteenEntersAndTwelveLeavesSoFourteenCannotStrobe()
        {
            Assert.IsTrue(DynamicHudRules.IsCruising(15.1f, false));
            Assert.IsFalse(DynamicHudRules.IsCruising(14.9f, false), "the band below 15 does not start a fade");
            Assert.IsTrue(DynamicHudRules.IsCruising(14.9f, true), "…but a rig already faded stays faded");
            Assert.IsFalse(DynamicHudRules.IsCruising(11.9f, true), "under 12 the HUD is back");
            Assert.IsTrue(DynamicHudRules.IsCruising(12.5f, true), "between 12 and 15 it keeps what it had");
            Assert.IsFalse(DynamicHudRules.IsCruising(12.5f, false));
        }

        [Test]
        public void DroppingUnderTwelveKilometresRestoresInstantly()
        {
            var faded = HudState.Full;
            for (int i = 0; i < 30; i++) faded = DynamicHudRules.Evaluate(Context(40f), faded, 1f / 60f);
            Assert.AreEqual(DynamicHudRules.CruiseFadeAlpha, faded.ChromeOpacity, 0.001f);

            // One single frame at 11 km/h — not a fade-in, a restore.
            var restored = DynamicHudRules.Evaluate(Context(11f), faded, 1f / 60f);
            Assert.AreEqual(1f, restored.ChromeOpacity, 0.0001f);
            Assert.IsFalse(restored.Cruising);
        }

        [Test]
        public void ATapOrAnAlertOrTheDrawerOrTheObjectiveRestoresInstantlyAtSpeed()
        {
            var faded = HudState.Full;
            for (int i = 0; i < 30; i++) faded = DynamicHudRules.Evaluate(Context(60f), faded, 1f / 60f);

            foreach (var context in new[]
                     {
                         Context(60f, tapped: true), Context(60f, alert: true), Context(60f, atRisk: true),
                         Context(60f, drawerOpen: true), Context(60f, expanded: true),
                     })
            {
                var state = DynamicHudRules.Evaluate(context, faded, 1f / 60f);
                Assert.AreEqual(1f, state.ChromeOpacity, 0.0001f, context.ToString());
            }
        }

        [Test]
        public void TheHudNeverFlickersBetweenOneAndFullOpacity()
        {
            // A jittery speed signal must not produce a strobe: opacity only moves when the decision changes.
            var state = HudState.Full;
            float previous = state.ChromeOpacity;
            bool previousCruising = state.Cruising;
            var speeds = new[] { 4f, 13f, 14.4f, 15.6f, 14.2f, 16f, 11f, 12.1f, 18f, 13f, 3f, 30f, 30f, 14f };
            foreach (float speed in speeds)
            {
                state = DynamicHudRules.Evaluate(Context(speed), state, 1f / 60f);
                if (state.Cruising == previousCruising)
                    Assert.LessOrEqual(state.ChromeOpacity, previous + 0.0001f,
                        "a fade only ever fades further while the decision holds");
                previous = state.ChromeOpacity;
                previousCruising = state.Cruising;
            }
        }

        // ------------------------------------------------------------------------------- context pills (zero GC)

        [Test]
        public void ContextPillsAreFullyHiddenUntilTheyAreRelevant()
        {
            var quiet = DynamicHudRules.Evaluate(Context(0f), HudState.Full, 1f / 60f);
            Assert.AreEqual(0f, quiet.WinchOpacity);
            Assert.AreEqual(0f, quiet.InteractOpacity);
            Assert.AreEqual(0f, quiet.TowOpacity);
            Assert.AreEqual(0f, quiet.LowFuelOpacity);
            Assert.AreEqual(0f, quiet.LowConditionOpacity);
            Assert.IsFalse(quiet.AnyPillVisible);
        }

        [Test]
        public void ARelevantPillAnimatesInOverAboutOneHundredAndEightyMilliseconds()
        {
            var state = DynamicHudRules.Evaluate(Context(0f, winch: true), HudState.Full, 0.09f);
            Assert.Greater(state.WinchOpacity, 0f);
            Assert.Less(state.WinchOpacity, 1f);
            state = DynamicHudRules.Evaluate(Context(0f, winch: true), state, 0.09f);
            Assert.AreEqual(1f, state.WinchOpacity, 0.02f);
            Assert.IsTrue(state.AnyPillVisible);

            // And out again when the winch is no longer an option.
            state = DynamicHudRules.Evaluate(Context(0f), state, 0.09f);
            Assert.Greater(state.WinchOpacity, 0f);
            Assert.Less(state.WinchOpacity, 1f);
            state = DynamicHudRules.Evaluate(Context(0f), state, 0.10f);
            Assert.AreEqual(0f, state.WinchOpacity, 0.001f);
        }

        [Test]
        public void OpeningTheDrawerClearsTheActionPillsButKeepsTheWarnings()
        {
            var open = DynamicHudRules.Evaluate(
                Context(0f, winch: true, interact: true, tow: true, lowFuel: true, lowCondition: true,
                    drawerOpen: true), HudState.Full, 1f);
            Assert.AreEqual(0f, open.WinchOpacity, 0.001f, "the drawer already offers those actions");
            Assert.AreEqual(0f, open.InteractOpacity, 0.001f);
            Assert.AreEqual(0f, open.TowOpacity, 0.001f);
            Assert.AreEqual(1f, open.LowFuelOpacity, 0.001f, "a warning is not an action button");
            Assert.AreEqual(1f, open.LowConditionOpacity, 0.001f);
            Assert.AreEqual(1f, open.DrawerOpacity, 0.001f);
        }

        [Test]
        public void EvaluateAllocatesNothingAtAll()
        {
            var context = Context(30f, winch: true, lowFuel: true);
            var state = HudState.Full;
            // Warm up, then measure: the loop must not grow the managed heap.
            for (int i = 0; i < 100; i++) state = DynamicHudRules.Evaluate(context, state, 1f / 60f);
            long before = System.GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 2000; i++) state = DynamicHudRules.Evaluate(context, state, 1f / 60f);
            long after = System.GC.GetAllocatedBytesForCurrentThread();
            Assert.AreEqual(0L, after - before, "Evaluate must not allocate: it runs every frame");
            Assert.IsTrue(state.ChromeOpacity > 0f);
        }

        // ---------------------------------------------------------------------------------------------- layout

        [Test]
        public void NoTwoBoxesOverlapAtEitherTwentyNineScreen()
        {
            foreach (var screen in new[] { (PhoneWide, PhoneWideH), (PhoneSmallW, PhoneSmallH), (DesktopW, DesktopH) })
            {
                var frame = DynamicHudRules.Layout(Safe(screen.Item1, screen.Item2), false, false, 2.5f);
                Assert.IsTrue(frame.IsOverlapFree(), "collapsed at " + screen.Item1 + "x" + screen.Item2);
                Assert.IsTrue(frame.IsInsideSafeArea());
                Assert.IsTrue(frame.PillsClearTheStrip(), "the pill row at " + screen.Item1 + "x" + screen.Item2);
                frame = DynamicHudRules.Layout(Safe(screen.Item1, screen.Item2), true, true, 2.5f);
                Assert.IsTrue(frame.IsOverlapFree(), "expanded + drawer at " + screen.Item1 + "x" + screen.Item2);
                Assert.IsTrue(frame.IsInsideSafeArea());
                Assert.IsTrue(frame.PillsClearTheStrip());
            }
        }

        [Test]
        public void TheSightingChipHangsUnderTheClimateBadgeAndNeverTouchesThePill()
        {
            // BUG 4: the chip moved from under the objective to under the climate badge, because the top row is
            // now objective | compass | Pause | Map and the right column owns everything below it.
            foreach (var screen in new[] { (PhoneWide, PhoneWideH), (PhoneSmallW, PhoneSmallH) })
            {
                foreach (bool expanded in new[] { false, true })
                {
                    var frame = DynamicHudRules.Layout(Safe(screen.Item1, screen.Item2), expanded, false, 2.5f);
                    Assert.IsFalse(frame.Objective.Overlaps(frame.SightingChip));
                    Assert.LessOrEqual(frame.SightingChip.MaxY, frame.ClimateBadge.MinY + 0.001f,
                        "the chip hangs under the climate badge");
                    Assert.LessOrEqual(frame.ClimateBadge.MaxY, frame.Pause.MinY + 0.001f,
                        "and the badge hangs under Pause, so 19 C can never sit on it again");
                    Assert.Less(frame.Objective.Height, frame.Safe.Height * 0.35f,
                        "even expanded, the pill is a pill, not a panel");
                }
            }
        }

        [Test]
        public void EveryTouchTargetClearsFortyEightDensityIndependentPixels()
        {
            foreach (var screen in new[] { (PhoneWide, PhoneWideH), (PhoneSmallW, PhoneSmallH), (DesktopW, DesktopH) })
            {
                foreach (float dp in new[] { 1f, 1.5f, 2.5f, 3f })
                {
                    var frame = DynamicHudRules.Layout(Safe(screen.Item1, screen.Item2), false, false, dp);
                    float floor = 48f * dp;
                    Assert.IsTrue(DynamicHudRules.MeetsTouchTargetFloor(frame, dp),
                        screen.Item1 + "x" + screen.Item2 + " at " + dp + " px/dp");
                    Assert.GreaterOrEqual(frame.ToolsButton.Width + 0.001f, floor,
                        "the one button that must be tappable everywhere is at least 48 dp wide");
                    Assert.GreaterOrEqual(frame.Objective.Height + 0.001f, floor * 0.70f,
                        "the pill is a tap target too (it expands the contract)");
                }
            }
        }

        [Test]
        public void CruisingLeavesAtLeastEightyTwoPercentOfTheViewportClear()
        {
            var cruising = HudState.Full;
            for (int i = 0; i < 40; i++) cruising = DynamicHudRules.Evaluate(Context(25f), cruising, 1f / 60f);
            Assert.AreEqual(DynamicHudRules.CruiseFadeAlpha, cruising.ChromeOpacity, 0.001f);

            foreach (var screen in new[] { (PhoneWide, PhoneWideH), (PhoneSmallW, PhoneSmallH),
                                           (1600f, 720f), (2400f, 1080f) })
            {
                var frame = DynamicHudRules.Layout(Safe(screen.Item1, screen.Item2), false, false, 2.5f);
                float clear = frame.UnobstructedCentreFraction(cruising);
                Assert.GreaterOrEqual(clear, DynamicHudRules.MinimumUnobstructedViewport,
                    screen.Item1 + "x" + screen.Item2 + " leaves only " + clear.ToString("0.###") + " clear");
            }
            Assert.AreEqual(0.82f, DynamicHudRules.MinimumUnobstructedViewport, 0.0001f);
        }

        [Test]
        public void IrrelevantPillsObstructNothingAndExpandingTheObjectiveObstructsMore()
        {
            var frame = DynamicHudRules.Layout(Safe(PhoneWide, PhoneWideH), false, true, 2.5f);
            var idle = new HudState(1f, 1f, 0f, 0f, 0f, 0f, 0f, false);
            var noisy = new HudState(1f, 1f, 1f, 1f, 1f, 1f, 1f, false);
            Assert.Greater(frame.UnobstructedCentreFraction(idle), frame.UnobstructedCentreFraction(noisy),
                "five pills and an open drawer must cost more than the quiet HUD");

            var collapsed = DynamicHudRules.Layout(Safe(PhoneWide, PhoneWideH), false, false, 2.5f);
            var expanded = DynamicHudRules.Layout(Safe(PhoneWide, PhoneWideH), true, false, 2.5f);
            Assert.Greater(collapsed.UnobstructedCentreFraction(HudState.Full),
                expanded.UnobstructedCentreFraction(HudState.Full),
                "expanding the objective is the one thing that legitimately takes more view");
        }

        [Test]
        public void TheBottomBandPutsTelemetryBetweenTheThumbsAndEverythingElseAbove()
        {
            // BUG 4: the clean HUD puts the telemetry strip *between* the two thumb zones (left steering, right
            // pedals) instead of above them, which is the only arrangement where the speed is readable while both
            // thumbs are down. The pads are boxes in the same frame, so "between" is proved, not asserted.
            var frame = DynamicHudRules.Layout(Safe(PhoneWide, PhoneWideH), false, false, 2.5f);
            float thumbBand = PhoneWideH * HudLayoutRules.LeftStackBottomFraction;

            Assert.LessOrEqual(frame.SteerPad.MaxY + 0.001f, thumbBand + frame.Safe.Height * 0.06f,
                "the steering pad stays inside the bottom band");
            Assert.LessOrEqual(frame.PedalPad.MaxY + 0.001f, thumbBand + frame.Safe.Height * 0.06f);
            Assert.Greater(frame.Telemetry.MinX, frame.SteerPad.MaxX, "the strip starts right of the steering pad");
            Assert.Less(frame.Telemetry.MaxX, frame.PedalPad.MinX, "and ends left of the pedals");
            Assert.IsFalse(frame.Telemetry.Overlaps(frame.SteerPad));
            Assert.IsFalse(frame.Telemetry.Overlaps(frame.PedalPad));
            Assert.Greater(frame.Telemetry.CenterX, PhoneWide * 0.45f);
            Assert.Less(frame.Telemetry.CenterX, PhoneWide * 0.55f);
            Assert.GreaterOrEqual(frame.ToolsButton.MinY, frame.PedalPad.MaxY,
                "the tools button sits above the pedals, not on them");
            Assert.Greater(frame.ToolsButton.CenterX, PhoneWide * 0.75f, "the tools button is a thumb away");
        }

        [Test]
        public void TheLayoutKeepsItsBoxesOnScreenOnANotchedPhone()
        {
            // A 19.5:9 phone with a 110 px notch on the left and a 60 px gesture bar along the bottom.
            var insets = HudLayoutRules.Insets(new HudRect(110f, 60f, 2532f, 1110f), 2532f, 1170f);
            var layout = HudLayoutRules.Layout(2532f, 1170f, insets, 5);
            var frame = DynamicHudRules.Layout(layout.Safe, false, true, 2.75f);
            Assert.IsTrue(frame.IsInsideSafeArea());
            Assert.IsTrue(frame.IsOverlapFree());
            Assert.GreaterOrEqual(frame.UnobstructedCentreFraction(HudState.Full), 0.80f);
        }

        [Test]
        public void AnEmptySafeAreaProducesAnEmptyFrameRatherThanThrowing()
        {
            var frame = DynamicHudRules.Layout(new HudRect(0f, 0f, 0f, 0f), false, false, 1f);
            Assert.IsTrue(frame.Objective.IsEmpty);
            Assert.IsTrue(frame.Telemetry.IsEmpty);
            Assert.AreEqual(0f, frame.UnobstructedCentreFraction(HudState.Full));
            Assert.IsFalse(DynamicHudRules.MeetsTouchTargetFloor(frame, 1f));
        }

        // ---------------------------------------------------------------------------------------- micro-bars

        [Test]
        public void FuelAndConditionBarsAreColourCoded()
        {
            DynamicHudRules.BarTint(0.9f, out float r, out float g, out float b);
            Assert.Greater(g, r, "healthy is green");

            DynamicHudRules.BarTint(0.4f, out r, out g, out b);
            Assert.Greater(r + g, b * 3f, "half full is amber");

            DynamicHudRules.BarTint(0.2f, out r, out g, out b);
            Assert.Greater(r, g, "a quarter is warning-orange");

            DynamicHudRules.BarTint(0.05f, out r, out g, out b);
            Assert.Greater(r, g * 2f, "nearly empty is red");
            DynamicHudRules.BarTint(-1f, out r, out g, out b);
            Assert.Greater(r, g * 2f, "clamped below zero");
            DynamicHudRules.BarTint(2f, out r, out g, out b);
            Assert.Greater(g, r, "clamped above one");
        }

        [Test]
        public void TheLowThresholdMatchesTheWarningPill()
        {
            Assert.IsTrue(DynamicHudRules.IsLow(0.1f));
            Assert.IsTrue(DynamicHudRules.IsLow(0.24f));
            Assert.IsFalse(DynamicHudRules.IsLow(0.25f));
            Assert.IsFalse(DynamicHudRules.IsLow(0.8f));
        }

        // ---------------------------------------------------------------------------------------- density helper

        [Test]
        public void DensityConvertsAndSurvivesNonsense()
        {
            Assert.AreEqual(2.5f, DynamicHudRules.PixelsPerDp(400f), 0.0001f);
            Assert.AreEqual(1f, DynamicHudRules.PixelsPerDp(0f), "an unknown dpi falls back to one pixel per dp");
            Assert.AreEqual(120f, DynamicHudRules.TouchTargetPixels(2.5f), 0.0001f);
            Assert.AreEqual(48f, DynamicHudRules.TouchTargetPixels(0f), 0.0001f);
        }
    }
}
