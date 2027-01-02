using NUnit.Framework;
using Wayfinder.World;

namespace Wayfinder.Tests
{
    /// <summary>
    /// Phase I5, part A: the numbers behind a ground that stops looking tiled. Row and valley macro variation, the
    /// slope band where rock takes over from grass, the albedo/smoothness a soaking raises, and the slow cloud
    /// shadow the living climate drags across a sunlit valley.
    /// </summary>
    public class TerrainSurfaceRulesTests
    {
        [Test]
        public void OnlyLevelThreeAndAboveTouchesTheGround()
        {
            Assert.IsFalse(TerrainSurfaceRules.ActiveAtLevel(0));
            Assert.IsFalse(TerrainSurfaceRules.ActiveAtLevel(2));
            Assert.IsTrue(TerrainSurfaceRules.ActiveAtLevel(3));
            Assert.IsTrue(TerrainSurfaceRules.ActiveAtLevel(9));
            Assert.AreEqual(3, TerrainSurfaceRules.MinimumLevel);
        }

        [Test]
        public void MacroVariationIsDeterministicAndActuallyVaries()
        {
            float a = TerrainSurfaceRules.MacroVariation(123.5f, -45.25f);
            float b = TerrainSurfaceRules.MacroVariation(123.5f, -45.25f);
            Assert.AreEqual(a, b, 0.0001f, "the same world position must always produce the same variation");

            // Two points a few metres apart must differ, or the tile repetition is not broken up at all.
            float nearby = TerrainSurfaceRules.MacroVariation(123.5f + 3.5f, -45.25f);
            Assert.AreNotEqual(a, nearby);

            // …and the whole field must stay inside the authored -1..1 envelope.
            for (float x = -400f; x <= 400f; x += 37f)
            {
                for (float z = -400f; z <= 400f; z += 37f)
                {
                    float value = TerrainSurfaceRules.MacroVariation(x, z);
                    Assert.GreaterOrEqual(value, -1f);
                    Assert.LessOrEqual(value, 1f);
                }
            }
        }

        [Test]
        public void MacroVariationHasNoTilePeriodInsideTheAuthoredScale()
        {
            // A tile repeats; organic variation must not. Sampling a single wavelength and finding an exact match
            // is exactly the bug this phase exists to remove.
            float origin = TerrainSurfaceRules.MacroVariation(0f, 0f);
            float onePeriod = TerrainSurfaceRules.MacroVariation(TerrainSurfaceRules.MacroScaleMeters, 0f);
            float twoPeriods = TerrainSurfaceRules.MacroVariation(TerrainSurfaceRules.MacroScaleMeters * 2f, 0f);
            Assert.Greater(System.Math.Abs(origin - onePeriod) + System.Math.Abs(origin - twoPeriods), 0.05f,
                "the second octave must break the first octave's period");
        }

        [Test]
        public void MacroAlbedoStaysWithinItsContrastBand()
        {
            for (float x = -250f; x <= 250f; x += 13.7f)
            {
                float multiplier = TerrainSurfaceRules.MacroAlbedoMultiplier(x, x * 0.5f);
                Assert.GreaterOrEqual(multiplier, 1f - TerrainSurfaceRules.MacroContrast - 0.0001f);
                Assert.LessOrEqual(multiplier, 1f + TerrainSurfaceRules.MacroContrast + 0.0001f);
            }
        }

        [Test]
        public void RockTakesOverOnSteepFacesAndTheBandIsSoft()
        {
            Assert.AreEqual(0f, TerrainSurfaceRules.RockWeight(1f), 0.0001f, "flat ground is grass and soil");
            Assert.AreEqual(0f, TerrainSurfaceRules.RockWeight(TerrainSurfaceRules.SlopeRockStart), 0.0001f);
            Assert.AreEqual(1f, TerrainSurfaceRules.RockWeight(0f), 0.0001f, "a vertical face is rock");
            Assert.AreEqual(1f, TerrainSurfaceRules.RockWeight(TerrainSurfaceRules.SlopeRockFull), 0.0001f);

            // Normal Y climbs as the face flattens, so the rock weight may only fall.
            float previous = 1.01f;
            for (float normalY = 0.5f; normalY <= 0.80f; normalY += 0.01f)
            {
                float rock = TerrainSurfaceRules.RockWeight(normalY);
                Assert.GreaterOrEqual(rock, 0f);
                Assert.LessOrEqual(rock, 1f);
                Assert.LessOrEqual(rock, previous + 0.0001f, "rock gives way to soil as the ground flattens");
                previous = rock;
                Assert.AreEqual(1f, rock + TerrainSurfaceRules.SoilWeight(normalY), 0.0001f,
                    "the two weights always partition the surface");
            }

            // The threshold band must be wide enough to be a blend, not a cut.
            float mid = TerrainSurfaceRules.RockWeight(
                (TerrainSurfaceRules.SlopeRockStart + TerrainSurfaceRules.SlopeRockFull) * 0.5f);
            Assert.Greater(mid, 0.4f);
            Assert.Less(mid, 0.6f);
        }

        [Test]
        public void WetSoilDarkensMoreThanWetRockAndSmoothnessRises()
        {
            float drySoil = TerrainSurfaceRules.WetAlbedoMultiplier(0f, 0f);
            float wetSoil = TerrainSurfaceRules.WetAlbedoMultiplier(1f, 0f);
            float dryRock = TerrainSurfaceRules.WetAlbedoMultiplier(0f, 1f);
            float wetRock = TerrainSurfaceRules.WetAlbedoMultiplier(1f, 1f);
            Assert.AreEqual(1f, drySoil, 0.0001f);
            Assert.AreEqual(1f, dryRock, 0.0001f);
            Assert.Less(wetSoil, wetRock, "porous soil holds more water than stone does");
            Assert.Less(wetRock, 1f);

            Assert.AreEqual(0.4f, TerrainSurfaceRules.WetSmoothness(0.4f, 0f), 0.0001f);
            Assert.Greater(TerrainSurfaceRules.WetSmoothness(0.4f, 1f), 0.4f);
            Assert.LessOrEqual(TerrainSurfaceRules.WetSmoothness(1f, 1f), 1f);
        }

        [Test]
        public void CloudShadowsNeedACloudySky()
        {
            Assert.AreEqual(0f, TerrainSurfaceRules.CloudShadowStrength(0f, 0f), 0.0001f, "a clear sky casts none");
            Assert.AreEqual(0f, TerrainSurfaceRules.CloudShadowStrength(0.29f, 0f), 0.0001f,
                "scattered cloud still leaves sunlit ground");
            float solid = TerrainSurfaceRules.CloudShadowStrength(0.85f, 0f);
            Assert.Greater(solid, 0.15f);
            Assert.LessOrEqual(solid, TerrainSurfaceRules.CloudShadowContrast);

            float storm = TerrainSurfaceRules.CloudShadowStrength(1f, 1f);
            Assert.Less(storm, TerrainSurfaceRules.CloudShadowStrength(1f, 0f),
                "in a downpour the sun is already gone, so the patches are weaker");
        }

        [Test]
        public void CloudShadowOffsetDriftsWithTheWindAndStopsInACalm()
        {
            TerrainSurfaceRules.CloudShadowOffset(0f, 8f, 1.2f, out float x0, out float z0);
            Assert.AreEqual(0f, x0, 0.0001f);
            Assert.AreEqual(0f, z0, 0.0001f);

            TerrainSurfaceRules.CloudShadowOffset(10f, 0f, 1.2f, out float calmX, out float calmZ);
            Assert.AreEqual(0f, calmX, 0.0001f, "a calm moves nothing");
            Assert.AreEqual(0f, calmZ, 0.0001f);

            TerrainSurfaceRules.CloudShadowOffset(10f, 8f, 0f, out float eastX, out float eastZ);
            TerrainSurfaceRules.CloudShadowOffset(20f, 8f, 0f, out float eastX2, out float eastZ2);
            Assert.Greater(eastX, 0f, "wind blowing east drags the shadow east");
            Assert.AreEqual(0f, eastZ, 0.0001f);
            Assert.AreEqual(eastX * 2f, eastX2, 0.0001f, "twice the time, twice the drift");
            Assert.AreEqual(eastZ, eastZ2, 0.0001f);

            // A storm drags them far faster than a breeze.
            TerrainSurfaceRules.CloudShadowOffset(10f, 4f, 0f, out float breeze, out _);
            Assert.Greater(eastX, breeze);
        }
    }
}
