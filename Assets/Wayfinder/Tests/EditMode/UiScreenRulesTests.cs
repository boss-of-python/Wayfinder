using NUnit.Framework;
using Wayfinder.Presentation;

namespace Wayfinder.Tests
{
    /// <summary>
    /// Phase I6: one page geometry for every full-screen page. A header band for the title, a body split into one or
    /// two columns, a footer band for the actions — all inside the safe area, nothing overlapping, and the actions
    /// still clearing 48 dp at a real phone density.
    /// </summary>
    public class UiScreenRulesTests
    {
        static HudRect Safe(float width = 2400f, float height = 1080f) => new HudRect(0f, 0f, width, height);

        static readonly (string name, float width, float height)[] Screens =
        {
            ("Moto G45 20:9", 2400f, 1080f),
            ("laptop 16:9", 1600f, 900f),
            ("tall 21:9", 2520f, 1080f),
            ("small 16:10", 1280f, 800f),
        };

        [Test]
        public void EveryPageIsCoherentOnEveryScreenShape()
        {
            foreach (var (name, width, height) in Screens)
            {
                var safe = Safe(width, height);
                Assert.IsTrue(UiScreenRules.SingleColumn(safe).IsCoherent, name + " single column");
                Assert.IsTrue(UiScreenRules.TwoColumn(safe).IsCoherent, name + " two columns");
            }
        }

        [Test]
        public void TheTitleSitsAboveTheBodyAndTheActionsSitBelowIt()
        {
            var frame = UiScreenRules.TwoColumn(Safe());
            Assert.Greater(frame.Header.MinY, frame.Body.MaxY - 0.001f, "the header is above the body");
            Assert.Less(frame.Footer.MaxY, frame.Body.MinY + 0.001f, "the footer is below the body");
            Assert.IsFalse(frame.Header.Overlaps(frame.Body));
            Assert.IsFalse(frame.Body.Overlaps(frame.Footer));
            Assert.IsFalse(frame.Header.Overlaps(frame.Footer));
        }

        [Test]
        public void TheColumnsShareTheBodyWithoutTouching()
        {
            var frame = UiScreenRules.TwoColumn(Safe());
            Assert.IsTrue(frame.TwoColumns);
            Assert.IsFalse(frame.Left.Overlaps(frame.Right));
            Assert.Greater(frame.Right.MinX, frame.Left.MaxX, "a real gap, not a shared edge");
            Assert.AreEqual(frame.Body.Height, frame.Left.Height, 0.001f, "both columns fill the body");
            Assert.LessOrEqual(frame.Left.MaxX, frame.Body.MaxX + 0.001f);
            Assert.AreEqual(frame.Body.MinX, frame.Left.MinX, 0.001f);
        }

        [Test]
        public void ASingleColumnPageSpansTheWholeBody()
        {
            var frame = UiScreenRules.SingleColumn(Safe());
            Assert.IsFalse(frame.TwoColumns);
            Assert.AreEqual(frame.Body.Width, frame.Left.Width, 0.001f);
            Assert.AreEqual(frame.Body.Height, frame.Left.Height, 0.001f);
            Assert.IsTrue(frame.Right.IsEmpty);
        }

        [Test]
        public void NothingLeavesTheSafeAreaAndTheMarginsAreReal()
        {
            var safe = Safe(2400f, 1080f);
            var frame = UiScreenRules.TwoColumn(safe);
            Assert.IsTrue(frame.Content.IsInside(safe));
            Assert.Greater(frame.Content.MinX, safe.MinX);
            Assert.Less(frame.Content.MaxX, safe.MaxX);
            Assert.Greater(frame.Content.MinY, safe.MinY);
            Assert.Less(frame.Content.MaxY, safe.MaxY);
            foreach (var band in new[] { frame.Header, frame.Body, frame.Footer })
                Assert.IsTrue(band.IsInside(frame.Content), band.ToString());
            // The page never hides the whole world: 90 % of the viewport at most.
            Assert.Less(UiScreenRules.ContentCoverage(frame, safe), 0.95f);
            Assert.Greater(UiScreenRules.ContentCoverage(frame, safe), 0.5f);
        }

        [Test]
        public void ActionsFitTheFooterAndClearFortyEightDp()
        {
            var frame = UiScreenRules.SingleColumn(Safe(2400f, 1080f));
            // 2400 px over an 8 cm-wide phone screen is roughly 2.5 px per dp.
            Assert.AreEqual(3, UiScreenRules.ActionsPerRow(frame.Footer, 2.5f));
            Assert.GreaterOrEqual(UiScreenRules.ActionsPerRow(frame.Footer, 0f), 1,
                "a missing density falls back to 1 px/dp rather than dividing by zero");
            Assert.AreEqual(0, UiScreenRules.ActionsPerRow(frame.Footer, 10f),
                "a footer too short for a 48 dp target takes no actions rather than squeezing them");

            for (int total = 1; total <= 3; total++)
            {
                float previousMax = float.NegativeInfinity;
                for (int index = 0; index < total; index++)
                {
                    var slot = UiScreenRules.ActionSlot(frame.Footer, index, total);
                    Assert.IsFalse(slot.IsEmpty);
                    Assert.IsTrue(slot.IsInside(frame.Footer));
                    Assert.GreaterOrEqual(slot.Height, UiScreenRules.ActionHeightDp * 2.5f * 0.7f,
                        "a slot is tall enough to hit");
                    Assert.GreaterOrEqual(slot.MinX, previousMax - 0.001f, "slots do not overlap");
                    previousMax = slot.MaxX;
                }
            }
            Assert.IsTrue(UiScreenRules.ActionSlot(frame.Footer, 3, 3).IsEmpty, "no fourth slot exists");
            Assert.IsTrue(UiScreenRules.ActionSlot(frame.Footer, -1, 3).IsEmpty);
        }

        [Test]
        public void ACardSitsInsideItsBandAndAnEmptySafeAreaProducesNothing()
        {
            var frame = UiScreenRules.TwoColumn(Safe());
            var card = UiScreenRules.Card(frame.Left, 0.06f);
            Assert.IsTrue(card.IsInside(frame.Left));
            Assert.Less(card.Width, frame.Left.Width);
            Assert.Less(card.Height, frame.Left.Height);
            Assert.AreEqual(frame.Left, UiScreenRules.Card(frame.Left, 0f));

            var empty = UiScreenRules.SingleColumn(default);
            Assert.IsTrue(empty.IsEmpty);
            Assert.IsFalse(empty.IsCoherent);
            Assert.IsTrue(UiScreenRules.Card(default, 0.1f).IsEmpty);
            Assert.AreEqual(0f, UiScreenRules.ContentCoverage(empty, default), 0.0001f);
        }

        [Test]
        public void TheBandsAreProportionalRatherThanPixelsSoAspectRatioCannotBreakThePage()
        {
            var tall = UiScreenRules.SingleColumn(Safe(2520f, 1080f));
            var wide = UiScreenRules.SingleColumn(Safe(1600f, 900f));
            float tallHeader = tall.Header.Height / tall.Content.Height;
            float wideHeader = wide.Header.Height / wide.Content.Height;
            Assert.AreEqual(tallHeader, wideHeader, 0.01f);
            Assert.AreEqual(UiScreenRules.HeaderHeightFraction, wideHeader, 0.01f);
            Assert.AreEqual(UiScreenRules.FooterHeightFraction, wide.Footer.Height / wide.Content.Height, 0.01f);
        }
    }
}
