using System;
using System.Collections.Generic;
using NUnit.Framework;
using Wayfinder.World;

namespace Wayfinder.Tests
{
    /// <summary>
    /// Phase I2, part A: the lush forest. The authored numbers (3.5×/6× inside 65 m/110 m from LEVEL 3, an 8 m
    /// driving corridor, bases sunk 0.15–0.30 m, ±8 % tint), the smooth hand-off at the near radius, and the
    /// planner itself: deterministic, clustered into groves, clear of every road and reserved pad, and never a
    /// single new collider.
    /// </summary>
    public class ForestDensityRulesTests
    {
        const ulong Seed = 481516UL;

        static List<ForestInstance> Plan(ulong seed = Seed, int level = 5, bool desktop = true,
            int groveCount = 6, IReadOnlyList<GroveClearRoute> routes = null,
            IReadOnlyList<GroveKeepout> keepouts = null, Func<float, float, float> slope = null) =>
            ForestGrovePlanner.Plan(-150f, -150f, 150f, 150f, seed, level, desktop, routes, keepouts,
                sampleHeightY: null, sampleSlopeDegrees: slope, groveCount: groveCount);

        // ------------------------------------------------------------------------------------------ the numbers

        [Test]
        public void TheAuthoredDensityIsThreePointFiveOnAMobileAndSixOnADesktop()
        {
            Assert.AreEqual(3.5f, ForestDensityRules.DensityMultiplier(3, false), 0.0001f);
            Assert.AreEqual(6f, ForestDensityRules.DensityMultiplier(3, true), 0.0001f);
            // BUG 5: 90 m on mobile and 120 m on desktop, so the dense band is visible past the bonnet.
            Assert.AreEqual(90f, ForestDensityRules.NearRadiusMeters(3, false), 0.0001f);
            Assert.AreEqual(120f, ForestDensityRules.NearRadiusMeters(3, true), 0.0001f);
            Assert.AreEqual(8f, ForestDensityRules.RoadClearanceMeters, 0.0001f);
            Assert.AreEqual(3, ForestDensityRules.MinimumLevel);
        }

        [Test]
        public void LevelsZeroToTwoKeepTheAuthoredForestExactly()
        {
            for (int level = 0; level < ForestDensityRules.MinimumLevel; level++)
            {
                Assert.AreEqual(1f, ForestDensityRules.DensityMultiplier(level, false), "LEVEL " + level);
                Assert.AreEqual(1f, ForestDensityRules.DensityMultiplier(level, true), "LEVEL " + level);
                Assert.AreEqual(0f, ForestDensityRules.NearRadiusMeters(level, true), "LEVEL " + level);
                Assert.AreEqual(1f, ForestDensityRules.DensityAt(level, true, 10f), "LEVEL " + level,
                    "the near band does not exist below LEVEL 3");
                Assert.AreEqual(40, ForestDensityRules.CountFor(40, level, true),
                    "an authored count must be returned unchanged");
            }
        }

        [Test]
        public void TheDenseBandHandsOffSmoothlyInsteadOfShowingARing()
        {
            const float radius = ForestDensityRules.MobileNearRadiusMeters;
            Assert.AreEqual(3.5f, ForestDensityRules.DensityAt(5, false, radius), 0.0001f);
            Assert.AreEqual(3.5f, ForestDensityRules.DensityAt(5, false, radius * 0.5f), 0.0001f);
            Assert.AreEqual(1f, ForestDensityRules.DensityAt(5, false, radius * 1.5f), 0.0001f);
            Assert.AreEqual(1f, ForestDensityRules.DensityAt(5, false, 9000f), 0.0001f);

            float previous = 4f;
            for (float distance = radius; distance <= radius * 1.5f; distance += 1f)
            {
                float density = ForestDensityRules.DensityAt(5, false, distance);
                Assert.LessOrEqual(density, previous + 0.0001f, "density must only fall with distance");
                Assert.GreaterOrEqual(density, 1f);
                previous = density;
            }
            // Halfway through the hand-off the band is halfway between the two, not a step.
            float middle = ForestDensityRules.DensityAt(5, false, radius * 1.25f);
            Assert.AreEqual(2.25f, middle, 0.05f);
        }

        [Test]
        public void CountForScalesTheAuthoredLayerAndNeverShrinksIt()
        {
            Assert.AreEqual(35, ForestDensityRules.CountFor(10, 5, false));
            Assert.AreEqual(60, ForestDensityRules.CountFor(10, 5, true));
            Assert.AreEqual(0, ForestDensityRules.CountFor(0, 9, true));
            Assert.AreEqual(0, ForestDensityRules.CountFor(-4, 9, true));
        }

        // ------------------------------------------------------------------------------------ sink + clearance

        [Test]
        public void BasesSinkBetweenFifteenAndThirtyCentimetres()
        {
            Assert.AreEqual(0.15f, ForestDensityRules.SinkFor(0f), 0.0001f);
            Assert.AreEqual(0.15f, ForestDensityRules.SinkFor(-20f), 0.0001f, "a negative slope is still flat ground");
            Assert.AreEqual(0.30f, ForestDensityRules.SinkFor(ForestDensityRules.MaxCanopySlopeDegrees), 0.0001f);
            Assert.AreEqual(0.30f, ForestDensityRules.SinkFor(80f), 0.0001f, "past the gate, clamp at the deepest");

            float previous = 0f;
            for (float slope = 0f; slope <= 40f; slope += 1f)
            {
                float sink = ForestDensityRules.SinkFor(slope);
                Assert.GreaterOrEqual(sink, ForestDensityRules.MinSinkMeters);
                Assert.LessOrEqual(sink, ForestDensityRules.MaxSinkMeters);
                Assert.GreaterOrEqual(sink, previous - 0.0001f, "sink grows with slope");
                previous = sink;
            }
        }

        [Test]
        public void CanopyNeedsGentleGroundAndEightMetersOfCorridor()
        {
            Assert.IsTrue(ForestDensityRules.CanPlantCanopy(0f, 8f, false));
            Assert.IsTrue(ForestDensityRules.CanPlantCanopy(30f, 12f, false));
            Assert.IsFalse(ForestDensityRules.CanPlantCanopy(31f, 12f, false), "too steep for a canopy tree");
            Assert.IsFalse(ForestDensityRules.CanPlantCanopy(5f, 7.9f, false), "inside the driving corridor");
            Assert.IsFalse(ForestDensityRules.CanPlantCanopy(5f, 40f, true), "a reserved pad is reserved");
        }

        // ------------------------------------------------------------------------------------------ grove planner

        [Test]
        public void TheSameSeedPlansTheSameForest()
        {
            var a = Plan();
            var b = Plan();
            Assert.AreEqual(a.Count, b.Count);
            Assert.Greater(a.Count, 0, "a 300 m square with six groves must produce instances");
            for (int i = 0; i < a.Count; i++)
            {
                Assert.AreEqual(a[i].Layer, b[i].Layer);
                Assert.AreEqual(a[i].X, b[i].X, 0.0001f);
                Assert.AreEqual(a[i].Z, b[i].Z, 0.0001f);
                Assert.AreEqual(a[i].Scale, b[i].Scale, 0.0001f);
                Assert.AreEqual(a[i].SinkMeters, b[i].SinkMeters, 0.0001f);
                Assert.AreEqual(a[i].TintR, b[i].TintR, 0.0001f);
            }

            var different = Plan(seed: Seed + 1);
            bool moved = different.Count != a.Count;
            for (int i = 0; i < Math.Min(a.Count, different.Count) && !moved; i++)
                moved = Math.Abs(a[i].X - different[i].X) > 0.01f || Math.Abs(a[i].Z - different[i].Z) > 0.01f;
            Assert.IsTrue(moved, "a different seed must plan a different forest");
        }

        [Test]
        public void GrovesHoldEveryLayerAndDenserPlatformsPlantMore()
        {
            var mobile = Plan(level: 5, desktop: false, groveCount: 4);
            var desktop = Plan(level: 5, desktop: true, groveCount: 4);
            Assert.Greater(mobile.Count, 0);

            foreach (ForestLayer layer in Enum.GetValues(typeof(ForestLayer)))
                Assert.Greater(ForestGrovePlanner.CountOf(desktop, layer), 0, layer + " must be planted");

            Assert.Greater(desktop.Count, mobile.Count, "the desktop band is six times, not three and a half");
            Assert.Greater(ForestGrovePlanner.CountOf(desktop, ForestLayer.Canopy),
                ForestGrovePlanner.CountOf(mobile, ForestLayer.Canopy));
            Assert.Greater(ForestGrovePlanner.CountOf(desktop, ForestLayer.Ground),
                ForestGrovePlanner.CountOf(mobile, ForestLayer.Shrub),
                "the ground layer is the thickest part of the forest");
        }

        [Test]
        public void ClusteringIsRealCanopyStaysAwayFromTheRoadAndEveryBaseIsSunk()
        {
            var routes = new List<GroveClearRoute> { new GroveClearRoute(-150f, 0f, 150f, 0f, 0f) };
            var keepouts = new List<GroveKeepout> { new GroveKeepout(80f, 80f, 25f) };
            var plan = Plan(level: 5, desktop: true, groveCount: 8, routes: routes, keepouts: keepouts,
                slope: (x, z) => 18f);
            Assert.Greater(plan.Count, 0);

            var groves = new HashSet<int>();
            foreach (var instance in plan)
            {
                groves.Add(instance.GroveIndex);
                Assert.Greater(Math.Abs(instance.Z), ForestDensityRules.RoadClearanceMeters - 0.001f,
                    "nothing grows inside the 8 m driving corridor");
                float dx = instance.X - 80f, dz = instance.Z - 80f;
                Assert.Greater(Math.Sqrt(dx * dx + dz * dz), 25f - 0.001f, "no instance inside a reserved pad");
                Assert.GreaterOrEqual(instance.SinkMeters, ForestDensityRules.MinSinkMeters);
                Assert.LessOrEqual(instance.SinkMeters, ForestDensityRules.MaxSinkMeters);
                Assert.Greater(instance.Scale, 0.5f);
                Assert.Less(instance.Scale, 1.4f);
            }
            Assert.Greater(groves.Count, 0, "instances carry the grove they belong to");

            // Clustering, not a uniform sprinkle: inside one grove, the canopy sits closer to the centre than
            // the boulders do. Checked as "canopy instances are on average nearer their grove's own canopy".
            float canopyTotal = 0f;
            int canopyCount = 0;
            foreach (var instance in plan)
            {
                if (instance.Layer != ForestLayer.Canopy) continue;
                float nearest = float.MaxValue;
                foreach (var other in plan)
                {
                    if (other.Layer != ForestLayer.Canopy || other.GroveIndex != instance.GroveIndex) continue;
                    float dx = instance.X - other.X, dz = instance.Z - other.Z;
                    float distance = (float)Math.Sqrt(dx * dx + dz * dz);
                    if (distance > 0.01f && distance < nearest) nearest = distance;
                }
                if (nearest < float.MaxValue)
                {
                    canopyTotal += nearest;
                    canopyCount++;
                }
            }
            Assert.Greater(canopyCount, 0);
            float averageNeighbour = canopyTotal / canopyCount;
            Assert.Less(averageNeighbour, ForestDensityRules.MaxGroveRadiusMeters,
                "canopy trees must share a grove, not be spread across the whole area");
        }

        [Test]
        public void AreaTooSmallIsPlannedEmptyRatherThanThrowing()
        {
            Assert.AreEqual(0, ForestGrovePlanner.Plan(0f, 0f, 10f, 10f, Seed, 5, true).Count);
            Assert.AreEqual(0, ForestGrovePlanner.Plan(-150f, -150f, 150f, 150f, Seed, 5, true, groveCount: 0).Count);
            Assert.AreEqual(0, ForestGrovePlanner.CountOf(null, ForestLayer.Canopy));
        }

        [Test]
        public void TintsStayInsideEightPercentOfTheAuthoredTone()
        {
            ForestDensityRules.BaseToneFor(ForestLayer.Canopy, out float baseR, out float baseG, out float baseB);
            for (int index = 0; index < 200; index++)
            {
                ForestDensityRules.TintFor(Seed, index, baseR, baseG, baseB,
                    out float red, out float green, out float blue);
                Assert.GreaterOrEqual(red, baseR * (1f - ForestDensityRules.TintVariation) - 0.001f, "index " + index);
                Assert.LessOrEqual(red, baseR * (1f + ForestDensityRules.TintVariation) + 0.001f, "index " + index);
                Assert.GreaterOrEqual(green, baseG * (1f - ForestDensityRules.TintVariation) - 0.001f);
                Assert.LessOrEqual(green, baseG * (1f + ForestDensityRules.TintVariation) + 0.001f);
                Assert.GreaterOrEqual(blue, baseB * (1f - ForestDensityRules.TintVariation) - 0.001f);
                Assert.LessOrEqual(blue, baseB * (1f + ForestDensityRules.TintVariation) + 0.001f);
                Assert.AreEqual(0f, red - Tint(Seed, index, baseR, baseG, baseB, 0), 0.0001f,
                    "the same seed and index must always give the same tint");
            }
        }

        static float Tint(ulong seed, int index, float baseR, float baseG, float baseB, int channel)
        {
            ForestDensityRules.TintFor(seed, index, baseR, baseG, baseB,
                out float red, out float green, out float blue);
            return channel == 0 ? red : channel == 1 ? green : blue;
        }

        [Test]
        public void LayersHaveDistinctEarthTonesAndHeights()
        {
            var tones = new HashSet<string>();
            foreach (ForestLayer layer in Enum.GetValues(typeof(ForestLayer)))
            {
                ForestDensityRules.BaseToneFor(layer, out float red, out float green, out float blue);
                Assert.Greater(green, blue, layer + " is a forest: green outweighs blue");
                Assert.Greater(red + green + blue, 0.2f, layer + " must not be black");
                tones.Add(red.ToString("0.00") + "/" + green.ToString("0.00") + "/" + blue.ToString("0.00"));
                Assert.Greater(ForestDensityRules.HeightFor(layer), 0f);
            }
            Assert.GreaterOrEqual(tones.Count, 5, "the layers must be distinguishable from each other");
            Assert.Greater(ForestDensityRules.HeightFor(ForestLayer.Canopy),
                ForestDensityRules.HeightFor(ForestLayer.Sapling));
            Assert.Greater(ForestDensityRules.HeightFor(ForestLayer.Sapling),
                ForestDensityRules.HeightFor(ForestLayer.Shrub));
            Assert.Greater(ForestDensityRules.HeightFor(ForestLayer.Shrub),
                ForestDensityRules.HeightFor(ForestLayer.Ground));
        }
    }
}
