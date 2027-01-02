using System.Collections.Generic;
using NUnit.Framework;
using Wayfinder.World;

namespace Wayfinder.Tests
{
    /// <summary>
    /// Phase I5, part B: dressing the verge. Deterministic props on both shoulders, never inside the 8 m driving
    /// corridor, never on a reserved pad, always slightly sunk — and never a collider, which is the reason a verge
    /// full of deadwood cannot change how the rig drives over it.
    /// </summary>
    public class RoadsidePropRulesTests
    {
        const ulong Seed = 481516UL;

        static List<GroveClearRoute> Route(float length = 400f) =>
            new List<GroveClearRoute> { new GroveClearRoute(0f, 0f, length, 0f, 0f) };

        static List<RoadsideProp> Plan(WorldBiome biome = WorldBiome.Forest, bool desktop = true,
            int level = 5, IReadOnlyList<GroveKeepout> keepouts = null) =>
            RoadsidePropRules.Plan(Route(), keepouts, biome, desktop, Seed, level);

        [Test]
        public void OnlyLevelThreeAndAboveDressesTheVerge()
        {
            Assert.IsFalse(RoadsidePropRules.ActiveAtLevel(0));
            Assert.IsFalse(RoadsidePropRules.ActiveAtLevel(2));
            Assert.IsTrue(RoadsidePropRules.ActiveAtLevel(3));
            Assert.AreEqual(3, RoadsidePropRules.MinimumLevel);
            Assert.AreEqual(0, Plan(level: 2).Count, "a LEVEL 2 verge stays exactly as it was");
        }

        [Test]
        public void TheSameSeedPlansTheSameVerge()
        {
            var a = Plan();
            var b = Plan();
            Assert.Greater(a.Count, 0);
            Assert.AreEqual(a.Count, b.Count);
            for (int i = 0; i < a.Count; i++)
            {
                Assert.AreEqual(a[i].Kind, b[i].Kind);
                Assert.AreEqual(a[i].X, b[i].X, 0.0001f);
                Assert.AreEqual(a[i].Z, b[i].Z, 0.0001f);
                Assert.AreEqual(a[i].Scale, b[i].Scale, 0.0001f);
                Assert.AreEqual(a[i].SinkMeters, b[i].SinkMeters, 0.0001f);
            }
        }

        [Test]
        public void EveryPropSitsOnTheVergeOutsideTheDrivingCorridorAndInsideTheTintBand()
        {
            var plan = Plan();
            Assert.Greater(plan.Count, 4);
            foreach (var prop in plan)
            {
                // The authored route runs along +X, so the offset from the centreline is |z|.
                Assert.GreaterOrEqual(System.Math.Abs(prop.Z), RoadsidePropRules.MinimumOffsetMeters - 0.001f,
                    "nothing may stand inside the 8 m driving corridor");
                Assert.LessOrEqual(System.Math.Abs(prop.Z), RoadsidePropRules.MaximumOffsetMeters + 0.001f,
                    "beyond the verge it is just forest");
                Assert.GreaterOrEqual(prop.SinkMeters, RoadsidePropRules.MinSinkMeters);
                Assert.LessOrEqual(prop.SinkMeters, RoadsidePropRules.MaxSinkMeters);
                Assert.Greater(prop.Scale, 0.5f);
                Assert.Less(prop.Scale, 1.5f);

                RoadsidePropRules.ToneFor(prop.Kind, out float r, out float g, out float b);
                Assert.GreaterOrEqual(prop.TintR, r * (1f - RoadsidePropRules.TintVariation) - 0.001f);
                Assert.LessOrEqual(prop.TintR, r * (1f + RoadsidePropRules.TintVariation) + 0.001f);
                Assert.GreaterOrEqual(prop.TintG, g * (1f - RoadsidePropRules.TintVariation) - 0.001f);
                Assert.LessOrEqual(prop.TintG, g * (1f + RoadsidePropRules.TintVariation) + 0.001f);
                Assert.GreaterOrEqual(prop.TintB, b * (1f - RoadsidePropRules.TintVariation) - 0.001f);
                Assert.LessOrEqual(prop.TintB, b * (1f + RoadsidePropRules.TintVariation) + 0.001f);
            }
        }

        [Test]
        public void PropsAlternateBetweenTheTwoShoulders()
        {
            var plan = Plan(desktop: true);
            bool anyPositive = false, anyNegative = false;
            foreach (var prop in plan)
            {
                if (prop.Z > 0f) anyPositive = true;
                if (prop.Z < 0f) anyNegative = true;
            }
            Assert.IsTrue(anyPositive && anyNegative, "both verges are dressed, not just the passenger side");
        }

        [Test]
        public void ADenserDesktopBandDressesTheRoadMoreOften()
        {
            Assert.Greater(RoadsidePropRules.SpacingMeters(true), 0f);
            Assert.Less(RoadsidePropRules.SpacingMeters(true), RoadsidePropRules.SpacingMeters(false),
                "the desktop walks a shorter beat between props");
            Assert.Greater(Plan(desktop: true).Count, Plan(desktop: false).Count);
        }

        [Test]
        public void BiomeDecidesWhichPropsTheRoadCarries()
        {
            var highlands = new Dictionary<RoadsidePropKind, int>();
            var forest = new Dictionary<RoadsidePropKind, int>();
            for (int i = 0; i < 64; i++)
            {
                var hill = RoadsidePropRules.KindFor(WorldBiome.Highlands, Seed, i);
                highlands[hill] = highlands.TryGetValue(hill, out int h) ? h + 1 : 1;
                var wood = RoadsidePropRules.KindFor(WorldBiome.Forest, Seed, i);
                forest[wood] = forest.TryGetValue(wood, out int f) ? f + 1 : 1;
            }
            Assert.Greater(highlands[RoadsidePropKind.Cairn], 20, "a highland pass is cairn country");
            Assert.Greater(forest[RoadsidePropKind.TrailPost], 10);
            Assert.AreEqual(RoadsidePropKind.TrailPost, RoadsidePropRules.KindFor(WorldBiome.City, Seed, 3),
                "a city verge is marked, not stacked with stones");
        }

        [Test]
        public void ReservedPadsStayClearAndEmptyRoutesPlanNothing()
        {
            var keepouts = new List<GroveKeepout> { new GroveKeepout(100f, 0f, 40f) };
            var plan = Plan(keepouts: keepouts);
            foreach (var prop in plan)
            {
                float dx = prop.X - 100f, dz = prop.Z;
                Assert.Greater(System.Math.Sqrt(dx * dx + dz * dz), 40f - 0.001f, "no prop grows on a reserved pad");
            }
            Assert.AreEqual(0, RoadsidePropRules.Plan(null, null, WorldBiome.Forest, true, Seed, 5).Count);
            Assert.AreEqual(0, RoadsidePropRules.Plan(new List<GroveClearRoute>(), null, WorldBiome.Forest, true,
                Seed, 5).Count);
            Assert.AreEqual(0, RoadsidePropRules.CountOf(null, RoadsidePropKind.Cairn));
        }
    }
}
