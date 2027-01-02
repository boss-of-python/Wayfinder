using System.Collections.Generic;
using NUnit.Framework;
using Wayfinder.World;

namespace Wayfinder.Tests
{
    /// <summary>
    /// Phase I5 biome density audit. The same seed and the same grove plan in each region: the forest is the
    /// authored count, the wetlands are thinner, the highlands trade canopy for boulders, and a city keeps street
    /// trees. Nothing here changes LEVEL 0–2, which plant nothing at all.
    /// </summary>
    public class BiomeDensityAuditTests
    {
        const ulong Seed = 481516UL;

        static List<ForestInstance> Plan(WorldBiome biome, ulong seed = Seed) =>
            ForestGrovePlanner.Plan(0f, 0f, 220f, 220f, seed, 5, desktop: true, groveCount: 12, biome: biome);

        [Test]
        public void TheForestIsTheAuthoredCountAndEveryOtherBiomeIsThinner()
        {
            Assert.AreEqual(1f, ForestDensityRules.BiomeDensityScale(WorldBiome.Forest), 0.0001f);
            Assert.Less(ForestDensityRules.BiomeDensityScale(WorldBiome.Wetlands), 1f);
            Assert.Less(ForestDensityRules.BiomeDensityScale(WorldBiome.Highlands),
                ForestDensityRules.BiomeDensityScale(WorldBiome.Wetlands));
            Assert.Less(ForestDensityRules.BiomeDensityScale(WorldBiome.City),
                ForestDensityRules.BiomeDensityScale(WorldBiome.Highlands));
            Assert.Greater(ForestDensityRules.BiomeDensityScale(WorldBiome.City), 0.2f,
                "a city still has street trees");
        }

        [Test]
        public void TheSameSeedPlantsFewerTreesInTheHillsThanInTheWood()
        {
            int forest = Plan(WorldBiome.Forest).Count;
            int wetlands = Plan(WorldBiome.Wetlands).Count;
            int highlands = Plan(WorldBiome.Highlands).Count;
            int city = Plan(WorldBiome.City).Count;
            Assert.Greater(forest, 0);
            Assert.Less(highlands, forest);
            Assert.Less(wetlands, forest);
            Assert.Less(city, highlands);
        }

        [Test]
        public void HighlandsTradeCanopyForBoulders()
        {
            int forestRock = ForestGrovePlanner.CountOf(Plan(WorldBiome.Forest), ForestLayer.Boulder);
            int hillRock = ForestGrovePlanner.CountOf(Plan(WorldBiome.Highlands), ForestLayer.Boulder);
            int forestLogs = ForestGrovePlanner.CountOf(Plan(WorldBiome.Forest), ForestLayer.FallenLog);
            int hillLogs = ForestGrovePlanner.CountOf(Plan(WorldBiome.Highlands), ForestLayer.FallenLog);
            Assert.Greater(hillRock, 0);
            Assert.Less(hillLogs, forestLogs, "there is less dead timber on a scree slope");
            Assert.Greater(ForestDensityRules.BiomeBoulderBias(WorldBiome.Highlands), 1f);
            Assert.Less(ForestDensityRules.BiomeBoulderBias(WorldBiome.Wetlands), 1f);
            Assert.Less(ForestDensityRules.BiomeBoulderBias(WorldBiome.Highlands),
                ForestDensityRules.BiomeBoulderBias(WorldBiome.Forest) + 1f);
            Assert.Greater(forestRock, 0);
        }

        [Test]
        public void PlannerDefaultsToTheForestSoOldCallersPlantExactlyWhatTheyDid()
        {
            var withDefault = ForestGrovePlanner.Plan(0f, 0f, 220f, 220f, Seed, 5, desktop: true, groveCount: 12);
            var explicitForest = Plan(WorldBiome.Forest);
            Assert.AreEqual(explicitForest.Count, withDefault.Count);
            for (int i = 0; i < withDefault.Count; i++)
            {
                Assert.AreEqual(withDefault[i].X, explicitForest[i].X, 0.0001f);
                Assert.AreEqual(withDefault[i].Z, explicitForest[i].Z, 0.0001f);
            }
        }

        [Test]
        public void BelowLevelThreeTheAuditStaysAtTheBaseline()
        {
            // The planner itself never gates: the view plants nothing below LEVEL 3, and the density multiplier
            // stays at the authored baseline (1×, not 6×) so a level change can never quietly thicken a forest.
            Assert.AreEqual(3, ForestDensityRules.MinimumLevel);
            Assert.AreEqual(1f, ForestDensityRules.DensityMultiplier(0, true), 0.0001f);
            Assert.AreEqual(1f, ForestDensityRules.DensityMultiplier(2, false), 0.0001f);
            Assert.Greater(ForestDensityRules.DensityMultiplier(3, true), ForestDensityRules.DensityMultiplier(3, false));
            // And a biome thin-out cannot zero a grove: even the city keeps its street trees at LEVEL 5.
            Assert.Greater(Plan(WorldBiome.City).Count, 0);
        }
    }
}
