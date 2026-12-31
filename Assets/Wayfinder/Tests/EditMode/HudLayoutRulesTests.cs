using NUnit.Framework;
using Wayfinder.Presentation;

namespace Wayfinder.Tests
{
    /// <summary>
    /// KI-037 Part B: the HUD has to fit a 20:9 phone with a notch, not just the 16:9 desktop window it was
    /// authored against. <see cref="HudLayoutRules"/> is the pure arithmetic behind that: safe-area insets,
    /// seven boxes, and the promise that no two of them ever share area and none of them leaves the safe
    /// area. These tests make that promise at the three shapes that matter — 16:9 1280 × 720, 20:9
    /// 1600 × 720, and 19.5:9 2532 × 1170 with a notch and a gesture bar — for every status line count the
    /// HUD can actually reach.
    /// </summary>
    public class HudLayoutRulesTests
    {
        const float Wide = 1280f;
        const float Tall = 720f;

        static HudLayoutFrame Frame(float width, float height, HudInsets insets, int lines) =>
            HudLayoutRules.Layout(width, height, insets, lines);

        static HudRect SafeArea(float width, float height, HudInsets insets) =>
            new HudRect(insets.Left, insets.Bottom, width - insets.Right, height - insets.Top);

        static void AssertNoOverlapAt(float width, float height, HudInsets insets, string label)
        {
            var safe = SafeArea(width, height, insets);
            var resolved = HudLayoutRules.Insets(safe, width, height);
            for (int lines = HudLayoutRules.MinimumStatusLines; lines <= HudLayoutRules.MaximumStatusLines; lines++)
            {
                var frame = Frame(width, height, resolved, lines);
                Assert.IsTrue(frame.IsOverlapFree(),
                    label + " at " + lines + " status lines: " + Describe(frame));
                Assert.AreEqual(lines, frame.StatusLines);
            }
        }

        static string Describe(HudLayoutFrame frame) =>
            "objective " + frame.Objective + ", status " + frame.Status + ", risk " + frame.Risk +
            ", toast " + frame.Toast + ", prompt " + frame.Prompt + ", left " + frame.LeftControls +
            ", right " + frame.RightControls;

        // ------------------------------------------------------------------ the three shapes

        [Test]
        public void ASixteenByNineWindowHasNoOverlappingHudBoxes()
        {
            AssertNoOverlapAt(Wide, Tall, new HudInsets(0f, 0f, 0f, 0f), "16:9 1280 × 720");
        }

        [Test]
        public void ATwentyByNinePhoneHasNoOverlappingHudBoxes()
        {
            AssertNoOverlapAt(1600f, 720f, new HudInsets(0f, 0f, 0f, 0f), "20:9 1600 × 720");
        }

        [Test]
        public void ANineteenAndAHalfByNinePhoneWithANotchHasNoOverlappingHudBoxes()
        {
            // 88 px punch-hole on the right, 60 px gesture bar along the bottom.
            var insets = HudLayoutRules.Insets(SafeArea(2532f, 1170f, new HudInsets(0f, 60f, 88f, 0f)), 2532f, 1170f);
            Assert.AreEqual(88f, insets.Right, 0.01f);
            Assert.AreEqual(60f, insets.Bottom, 0.01f);
            AssertNoOverlapAt(2532f, 1170f, insets, "19.5:9 2532 × 1170 with notch");
        }

        [Test]
        public void TheThreeTargetShapesAllKeepTheWholeHudInsideTheSafeArea()
        {
            var shapes = new[]
            {
                (1280f, 720f, new HudInsets(0f, 0f, 0f, 0f)),
                (1600f, 720f, new HudInsets(0f, 0f, 0f, 0f)),
                (2532f, 1170f, new HudInsets(0f, 60f, 88f, 0f)),
            };
            foreach (var (width, height, insets) in shapes)
            {
                var frame = Frame(width, height, insets, HudLayoutRules.MaximumStatusLines);
                foreach (var box in frame.All())
                {
                    Assert.IsTrue(box.IsInside(frame.Safe), "a HUD box escaped the safe area: " + box);
                }
            }
        }

        // ------------------------------------------------------------------ insets

        [Test]
        public void InsetsAreMeasuredFromEveryEdge()
        {
            var insets = HudLayoutRules.Insets(new HudRect(30f, 45f, 640f, 350f), 1280f, 720f);
            Assert.AreEqual(30f, insets.Left, 0.01f);
            Assert.AreEqual(45f, insets.Bottom, 0.01f);
            Assert.AreEqual(640f, insets.Right, 0.01f);
            Assert.AreEqual(370f, insets.Top, 0.01f);
        }

        [Test]
        public void AnEmptyOrImpossibleSafeAreaFallsBackToNoInsets()
        {
            var empty = HudLayoutRules.Insets(new HudRect(0f, 0f, 0f, 0f), 1280f, 720f);
            Assert.IsTrue(empty.IsZero,
                "a safe area with nothing left to lay out in falls back to the whole screen");

            var none = HudLayoutRules.Insets(new HudRect(0f, 0f, 0f, 0f), 0f, 0f);
            Assert.IsTrue(none.IsZero, "a zero-sized screen has no insets to apply");
        }

        [Test]
        public void NegativeAndNaNInsetsAreIgnoredRatherThanMovingTheHudOffScreen()
        {
            var insets = HudLayoutRules.Insets(new HudRect(-10f, -20f, 1300f, 740f), 1280f, 720f);
            Assert.IsTrue(insets.IsZero, insets.ToString());

            var nan = HudLayoutRules.Insets(new HudRect(float.NaN, float.NaN, float.NaN, float.NaN), 1280f, 720f);
            Assert.AreEqual(0f, nan.Left);
            Assert.AreEqual(0f, nan.Top);
        }

        [Test]
        public void AZeroSizedScreenProducesAnEmptyFrameInsteadOfThrowing()
        {
            var frame = HudLayoutRules.Layout(0f, 0f, new HudInsets(0f, 0f, 0f, 0f));
            Assert.AreEqual(0, frame.StatusLines);
            Assert.IsTrue(frame.Objective.IsEmpty);
        }

        // ------------------------------------------------------------------ behaviour

        [Test]
        public void TheStatusBlockGrowsDownwardAndStaysAboveTheControlStacks()
        {
            var small = Frame(Wide, Tall, new HudInsets(0f, 0f, 0f, 0f), HudLayoutRules.MinimumStatusLines);
            var large = Frame(Wide, Tall, new HudInsets(0f, 0f, 0f, 0f), HudLayoutRules.MaximumStatusLines);
            Assert.Greater(large.Status.Height, small.Status.Height, "two more lines must be visible");
            Assert.Less(large.Status.MinY, small.Status.MinY, "the block grows downward from a fixed top");
            Assert.GreaterOrEqual(large.Status.MinY, large.LeftControls.MaxY,
                "the status text must never be drawn over the journal/winch stack");
        }

        [Test]
        public void TheStatusLineCountIsDrivenByWhatTheHudActuallyShows()
        {
            Assert.AreEqual(HudLayoutRules.MinimumStatusLines,
                HudLayoutRules.StatusLinesFor(false, false));
            Assert.AreEqual(HudLayoutRules.MinimumStatusLines + 1,
                HudLayoutRules.StatusLinesFor(true, false), "the tutorial line costs a line");
            Assert.AreEqual(HudLayoutRules.MinimumStatusLines + 1,
                HudLayoutRules.StatusLinesFor(false, true), "so does the streaming badge");
            Assert.AreEqual(HudLayoutRules.MinimumStatusLines + 2,
                HudLayoutRules.StatusLinesFor(true, true),
                "fuel/cargo/salvage/save, the tutorial line and the streaming badge");
            Assert.LessOrEqual(HudLayoutRules.StatusLinesFor(true, true), HudLayoutRules.MaximumStatusLines);
        }

        [Test]
        public void AStatusLineCountOutsideTheRangeIsClamped()
        {
            Assert.AreEqual(HudLayoutRules.MinimumStatusLines,
                Frame(Wide, Tall, new HudInsets(0f, 0f, 0f, 0f), -5).StatusLines);
            Assert.AreEqual(HudLayoutRules.MaximumStatusLines,
                Frame(Wide, Tall, new HudInsets(0f, 0f, 0f, 0f), 500).StatusLines);
        }

        [Test]
        public void AnchorsAreRatiosSoTheCanvasScalerIsTheOnlyThingThatScalesText()
        {
            var frame = Frame(2532f, 1170f, new HudInsets(0f, 60f, 88f, 0f), 6);
            HudLayoutRules.ToAnchors(frame, frame.Status, out float minX, out float minY, out float maxX, out float maxY);
            Assert.Greater(minX, 0f);
            Assert.Less(maxX, 1f);
            Assert.Less(minY, maxY);
            Assert.LessOrEqual(maxX, 1f);
            Assert.LessOrEqual(maxY, 1f);

            // The same box at 720p and at 1170p is the same *fraction* of the safe area: that is what keeps the
            // font at its authored point size instead of scaling it twice.
            var wide = Frame(1280f, 720f, new HudInsets(0f, 0f, 0f, 0f), 6);
            HudLayoutRules.ToAnchors(wide, wide.Objective, out float wx0, out float wy0, out float wx1, out _);
            HudLayoutRules.ToAnchors(frame, frame.Objective, out float tx0, out float ty0, out float tx1, out _);
            Assert.AreEqual(wx0, tx0, 0.02f);
            Assert.AreEqual(wy0, ty0, 0.02f);
            Assert.AreEqual(wx1, tx1, 0.02f);
        }

        [Test]
        public void TheRightControlStackKeepsClearOfTheNotch()
        {
            var insets = new HudInsets(0f, 60f, 88f, 0f);
            var frame = Frame(2532f, 1170f, insets, 6);
            Assert.LessOrEqual(frame.RightControls.MaxX, frame.Safe.MaxX + 0.01f,
                "the pause/rescue stack must stay inside the safe area, i.e. right of the punch-hole");
            Assert.Greater(frame.RightControls.MinX, frame.Status.MaxX,
                "the control stack and the text column are side by side, never on top of each other");
        }

        [Test]
        public void APortraitOrSquareScreenStillProducesAnOverlapFreeHud()
        {
            AssertNoOverlapAt(1024f, 768f, new HudInsets(0f, 0f, 0f, 0f), "4:3 1024 × 768");
            AssertNoOverlapAt(720f, 1280f, new HudInsets(0f, 48f, 0f, 0f), "portrait 720 × 1280");
        }
    }
}
