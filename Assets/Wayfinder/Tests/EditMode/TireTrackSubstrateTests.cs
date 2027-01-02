using NUnit.Framework;
using Wayfinder.Core;
using Wayfinder.World;

namespace Wayfinder.Tests
{
    /// <summary>
    /// The ground decides the print. Mud leaves a dark, deep track, sand a pale wide scuff, snow a long cold print,
    /// and hard ground leaves nothing at all — proved here so the trail can never look the same on every surface,
    /// and so adding a surface cannot silently start marking asphalt.
    /// </summary>
    public class TireTrackSubstrateTests
    {
        [Test]
        public void HardGroundNeverTakesAPrint()
        {
            Assert.AreEqual(TrackClass.None, TireTrackRules.ClassFor(SurfaceType.IntactAsphalt));
            Assert.AreEqual(TrackClass.None, TireTrackRules.ClassFor(SurfaceType.BrokenAsphalt));
            Assert.AreEqual(TrackClass.None, TireTrackRules.ClassFor(SurfaceType.Rock));
            Assert.AreEqual(TrackClass.None, TireTrackRules.ClassFor(SurfaceType.Ice));
            Assert.AreEqual(0f, TireTrackRules.OpacityFor(SurfaceType.Ice), 0.0001f);
            Assert.IsFalse(TireTrackRules.ShouldEmit(10f, SurfaceType.IntactAsphalt, 20f));
        }

        [Test]
        public void EverySoftSurfaceHasAClassAndAPrintablePalette()
        {
            var soft = new[]
            {
                SurfaceType.ShallowMud, SurfaceType.DeepMud, SurfaceType.Sand, SurfaceType.Gravel,
                SurfaceType.PackedSnow, SurfaceType.PackedDirt, SurfaceType.Grass,
            };
            foreach (var surface in soft)
            {
                Assert.AreNotEqual(TrackClass.None, TireTrackRules.ClassFor(surface), surface.ToString());
                Assert.Greater(TireTrackRules.OpacityFor(surface), 0f, surface.ToString());
                Assert.LessOrEqual(TireTrackRules.OpacityFor(surface), 1f, surface.ToString());
                Assert.Greater(TireTrackRules.WidthFor(surface), 0.2f, surface.ToString());
                Assert.Less(TireTrackRules.WidthFor(surface), 0.5f, surface.ToString());
                Assert.Greater(TireTrackRules.LengthFor(surface), 0.4f, surface.ToString());
                Assert.Less(TireTrackRules.LengthFor(surface), 0.8f, surface.ToString());
                TireTrackRules.TintFor(surface, out float r, out float g, out float b);
                Assert.Greater(r + g + b, 0.1f, "a print with no colour is invisible");
                Assert.LessOrEqual(r, 1f);
                Assert.LessOrEqual(g, 1f);
                Assert.LessOrEqual(b, 1f);
            }
        }

        [Test]
        public void DeepMudPrintsDarkestAndGrassBarelyMarks()
        {
            Assert.AreEqual(0.78f, TireTrackRules.OpacityFor(SurfaceType.DeepMud), 0.0001f);
            Assert.Greater(TireTrackRules.OpacityFor(SurfaceType.DeepMud),
                TireTrackRules.OpacityFor(SurfaceType.ShallowMud));
            Assert.Greater(TireTrackRules.OpacityFor(SurfaceType.ShallowMud),
                TireTrackRules.OpacityFor(SurfaceType.Grass));
            Assert.AreEqual(0.28f, TireTrackRules.OpacityFor(SurfaceType.Grass), 0.0001f);
            TireTrackRules.TintFor(SurfaceType.DeepMud, out float mr, out float mg, out float mb);
            TireTrackRules.TintFor(SurfaceType.PackedSnow, out float sr, out float sg, out float sb);
            Assert.Less(mr + mg + mb, sr + sg + sb, "a mud print is darker than a snow print");
            Assert.Greater(sb, sr, "snow reads cold: blue over red");
            Assert.Greater(mr, mb, "mud reads warm: red over blue");
        }

        [Test]
        public void SandTakesTheWidestPrintAndSnowNeedsOnlyACrawl()
        {
            Assert.AreEqual(0.42f, TireTrackRules.WidthFor(SurfaceType.Sand), 0.0001f);
            Assert.Greater(TireTrackRules.WidthFor(SurfaceType.Sand), TireTrackRules.WidthFor(SurfaceType.Gravel));
            Assert.Greater(TireTrackRules.LengthFor(SurfaceType.Sand), TireTrackRules.LengthFor(SurfaceType.Gravel));
            Assert.Less(TireTrackRules.MinimumSpeedFor(SurfaceType.PackedSnow),
                TireTrackRules.MinimumSpeedFor(SurfaceType.Gravel));
            // A wheel creeping at 0.3 m/s records in snow and mud but not on loose gravel.
            Assert.IsTrue(TireTrackRules.ShouldEmit(TireTrackRules.MinimumSpacingMeters, SurfaceType.PackedSnow, 0.3f));
            Assert.IsTrue(TireTrackRules.ShouldEmit(TireTrackRules.MinimumSpacingMeters, SurfaceType.DeepMud, 0.3f));
            Assert.IsFalse(TireTrackRules.ShouldEmit(TireTrackRules.MinimumSpacingMeters, SurfaceType.Gravel, 0.3f));
        }

        [Test]
        public void TheBufferStampsTheGroundsOwnClassWidthAndLength()
        {
            var buffer = new TireTrackBuffer();
            buffer.Resize(4);
            Assert.IsTrue(buffer.TryEmit(0f, 0f, 0f, 0f, SurfaceType.Sand, 6f, TireTrackRules.MinimumSpacingMeters));
            Assert.IsTrue(buffer.TryEmit(1f, 0f, 1f, 0f, SurfaceType.DeepMud, 6f, TireTrackRules.MinimumSpacingMeters));
            var marks = new TireMark[4];
            Assert.AreEqual(2, buffer.CopyTo(marks));
            Assert.AreEqual(TrackClass.Sand, marks[0].Class);
            Assert.AreEqual(TireTrackRules.WidthFor(SurfaceType.Sand), marks[0].Width, 0.0001f);
            Assert.AreEqual(TrackClass.Mud, marks[1].Class);
            Assert.AreEqual(TireTrackRules.WidthFor(SurfaceType.DeepMud), marks[1].Width, 0.0001f);
            Assert.Greater(System.Math.Abs(marks[0].Width - marks[1].Width), 0.0001f, "two surfaces, two prints");
        }

        [Test]
        public void EveryClassHasASampleSurfaceThatMapsBackToIt()
        {
            Assert.AreEqual(TireTrackRules.ClassCount, 5);
            for (int i = 1; i < TireTrackRules.ClassCount; i++)
            {
                var kind = (TrackClass)i;
                var sample = TireTrackRules.SampleSurface(kind);
                Assert.AreEqual(kind, TireTrackRules.ClassFor(sample), kind.ToString());
                Assert.Greater(TireTrackRules.OpacityFor(sample), 0f, kind.ToString());
            }
            Assert.AreEqual(SurfaceType.IntactAsphalt, TireTrackRules.SampleSurface(TrackClass.None),
                "the unused class samples hard ground, which prints nothing");
        }

        [Test]
        public void APrintLastsLongerInMudThanInSnowAndNotAtAllOnRock()
        {
            Assert.Greater(TireTrackRules.LifetimeSecondsFor(SurfaceType.DeepMud),
                TireTrackRules.LifetimeSecondsFor(SurfaceType.ShallowMud));
            Assert.Greater(TireTrackRules.LifetimeSecondsFor(SurfaceType.ShallowMud),
                TireTrackRules.LifetimeSecondsFor(SurfaceType.Sand));
            Assert.Greater(TireTrackRules.LifetimeSecondsFor(SurfaceType.Sand),
                TireTrackRules.LifetimeSecondsFor(SurfaceType.PackedSnow));
            Assert.Greater(TireTrackRules.LifetimeSecondsFor(SurfaceType.PackedSnow),
                TireTrackRules.LifetimeSecondsFor(SurfaceType.Grass));
            Assert.AreEqual(0f, TireTrackRules.LifetimeSecondsFor(SurfaceType.Rock), 0.0001f);
            Assert.IsFalse(TireTrackRules.IsVisible(0f, SurfaceType.IntactAsphalt), "hard ground has no print to age");
        }

        [Test]
        public void APrintHoldsItsWidthThenTapersToNothing()
        {
            float life = TireTrackRules.LifetimeSecondsFor(SurfaceType.DeepMud);
            Assert.AreEqual(1f, TireTrackRules.AgeScale(0f, SurfaceType.DeepMud), 0.0001f);
            Assert.AreEqual(1f, TireTrackRules.AgeScale(life * 0.5f, SurfaceType.DeepMud), 0.0001f,
                "half its life later it is still a full-width print");
            float late = TireTrackRules.AgeScale(life * 0.9f, SurfaceType.DeepMud);
            Assert.Greater(late, 0f);
            Assert.Less(late, 1f);
            Assert.AreEqual(0f, TireTrackRules.AgeScale(life, SurfaceType.DeepMud), 0.0001f);
            Assert.AreEqual(0f, TireTrackRules.AgeScale(life * 3f, SurfaceType.DeepMud), 0.0001f);
            Assert.AreEqual(0f, TireTrackRules.AgeScaleForLifetime(1f, 0f), 0.0001f, "no lifetime, no print");

            // The taper only ever narrows.
            float previous = 1.01f;
            for (int step = 0; step <= 20; step++)
            {
                float scale = TireTrackRules.AgeScale(life * step / 20f, SurfaceType.DeepMud);
                Assert.LessOrEqual(scale, previous + 0.0001f);
                previous = scale;
            }
        }

        [Test]
        public void TheBufferTapersAndDropsExpiredPrintsWhenTheClockMoves()
        {
            var buffer = new TireTrackBuffer();
            buffer.Resize(8);
            Assert.IsTrue(buffer.TryEmit(0f, 0f, 0f, 0f, SurfaceType.DeepMud, 6f, TireTrackRules.MinimumSpacingMeters, 0f));
            Assert.IsTrue(buffer.TryEmit(1f, 0f, 1f, 0f, SurfaceType.PackedSnow, 6f, TireTrackRules.MinimumSpacingMeters, 0f));

            var marks = new TireMark[8];
            Assert.AreEqual(2, buffer.CopyTo(marks, 0f), "both are fresh");
            float mudWidth = marks[0].Width;

            // Ten seconds later nothing has expired, and the widths are unchanged.
            Assert.AreEqual(2, buffer.CopyTo(marks, 10f));
            Assert.AreEqual(mudWidth, marks[0].Width, 0.0001f);

            // Past the snow's 45 s life the snow print is gone and the mud one is still at full width — its own clock
            // has not reached the taper yet.
            Assert.AreEqual(1, buffer.CopyTo(marks, 50f));
            Assert.AreEqual(TrackClass.Mud, marks[0].Class);
            Assert.AreEqual(mudWidth, marks[0].Width, 0.0001f);

            // Four fifths of the way through its life the mud print is tapering: a trail thins out, it does not cut.
            Assert.AreEqual(1, buffer.CopyTo(marks, 120f));
            Assert.Less(marks[0].Width, mudWidth);
            Assert.Greater(marks[0].Width, 0f);

            // Past the mud's life too, the trail is gone: nothing to draw, no draw call.
            Assert.AreEqual(0, buffer.CopyTo(marks, 400f));

            // Without a clock the old overload still returns everything at full width, so nothing else changed.
            Assert.AreEqual(2, buffer.CopyTo(marks));
        }
    }
}
