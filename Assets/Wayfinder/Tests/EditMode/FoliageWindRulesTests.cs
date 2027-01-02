using NUnit.Framework;
using Wayfinder.World;

namespace Wayfinder.Tests
{
    /// <summary>
    /// Phase I5, part A: wind in the canopy. The packed vector the instanced shader reads, the height weighting that
    /// keeps trunks planted, the sway ceiling that stops a storm uprooting a pine, and the backlit rim that only
    /// exists when the sun is low and behind the foliage.
    /// </summary>
    public class FoliageWindRulesTests
    {
        [Test]
        public void OnlyLevelThreeAndAboveSways()
        {
            Assert.IsFalse(FoliageWindRules.ActiveAtLevel(0));
            Assert.IsFalse(FoliageWindRules.ActiveAtLevel(1));
            Assert.IsTrue(FoliageWindRules.ActiveAtLevel(3));
            Assert.AreEqual(3, FoliageWindRules.MinimumLevel);
        }

        [Test]
        public void SwayGrowsWithTheWindAndStopsAtTheAuthoredCeiling()
        {
            Assert.AreEqual(0f, FoliageWindRules.SwayPerMeter(0f), 0.0001f, "a dead calm moves nothing");
            float breeze = FoliageWindRules.SwayPerMeter(FoliageWindRules.ReferenceWindMps);
            Assert.Greater(breeze, 0f);
            Assert.AreEqual(FoliageWindRules.ReferenceSway, breeze, 0.004f,
                "the reference breeze produces the authored sway");

            float previous = 0f;
            for (float speed = 0f; speed <= DynamicClimateRules.MaxWindSpeedMps; speed += 1f)
            {
                float sway = FoliageWindRules.SwayPerMeter(speed);
                Assert.GreaterOrEqual(sway, previous - 0.0001f, "sway never falls as the wind rises");
                Assert.LessOrEqual(sway, FoliageWindRules.MaxSway + 0.0001f);
                previous = sway;
            }

            // A gale is capped, not unbounded: this is what keeps a tree in the ground.
            Assert.AreEqual(FoliageWindRules.MaxSway, FoliageWindRules.SwayPerMeter(80f), 0.0001f);
        }

        [Test]
        public void GustsBreatheOnASlowPeriodAndStayInsideTheEnvelope()
        {
            float min = 1f, max = 0f;
            for (float t = 0f; t < 60f; t += 0.25f)
            {
                float gust = FoliageWindRules.GustEnvelope(t);
                Assert.GreaterOrEqual(gust, 0f);
                Assert.LessOrEqual(gust, 1f);
                if (gust < min) min = gust;
                if (gust > max) max = gust;
            }
            Assert.Less(min, 0.25f, "the canopy must get a rest between gusts");
            Assert.Greater(max, 0.75f, "…and a real gust at the top of the period");
            Assert.AreEqual(FoliageWindRules.GustEnvelope(12.5f), FoliageWindRules.GustEnvelope(12.5f), 0.0001f);
        }

        [Test]
        public void ThePackedVectorCarriesDirectionSpeedPhaseAndAmplitude()
        {
            FoliageWindRules.WindPacked(8f, 0f, 3f, out float x, out float y, out float z, out float w);
            Assert.AreEqual(8f, x, 0.001f, "wind blowing east packs into +x");
            Assert.AreEqual(0f, y, 0.001f);
            Assert.Greater(z, 0f, "the phase advances with time");
            Assert.AreEqual(FoliageWindRules.SwayPerMeter(8f), w, 0.0001f);

            FoliageWindRules.WindPacked(8f, (float)(System.Math.PI * 0.5), 3f, out float north, out float east, out _, out _);
            Assert.AreEqual(0f, north, 0.001f);
            Assert.AreEqual(8f, east, 0.001f, "a quarter turn moves the packed vector to +y");

            FoliageWindRules.WindPacked(0f, 1.1f, 3f, out float cx, out float cy, out _, out float cw);
            Assert.AreEqual(0f, cx, 0.0001f);
            Assert.AreEqual(0f, cy, 0.0001f);
            Assert.AreEqual(0f, cw, 0.0001f);
        }

        [Test]
        public void TrunksStayPlantedWhileTheCrownMoves()
        {
            Assert.AreEqual(0f, FoliageWindRules.HeightWeight(-0.5f, 6f), 0.0001f, "below the base nothing moves");
            Assert.AreEqual(0f, FoliageWindRules.HeightWeight(0f, 6f), 0.0001f);
            Assert.AreEqual(1f, FoliageWindRules.HeightWeight(6f, 6f), 0.0001f, "the crown carries the full sway");
            Assert.AreEqual(1f, FoliageWindRules.HeightWeight(0.4f, 0f), 0.0001f,
                "a flat billboard is swayed as a whole");

            float previous = -1f;
            for (float y = 0f; y <= 6f; y += 0.5f)
            {
                float weight = FoliageWindRules.HeightWeight(y, 6f);
                Assert.GreaterOrEqual(weight, previous - 0.0001f);
                previous = weight;
            }
            // Quadratic, so the middle of a trunk barely moves: a trunk bends, it does not shear.
            Assert.Less(FoliageWindRules.HeightWeight(3f, 6f), 0.4f);
        }

        [Test]
        public void TheBacklitRimNeedsALowSunBehindTheCanopy()
        {
            // Sun high overhead: no glow.
            Assert.AreEqual(0f, FoliageWindRules.BacklitWeight(70f, 0f, 0.2f), 0.0001f);
            // Sun below the horizon: no glow.
            Assert.AreEqual(0f, FoliageWindRules.BacklitWeight(-6f, 0f, -0.9f), 0.0001f);
            // Golden hour, sun behind the needles, clear sky: the strongest glow.
            float golden = FoliageWindRules.BacklitWeight(5f, 0f, -0.85f);
            Assert.Greater(golden, FoliageWindRules.BacklitStrength * 0.6f);
            Assert.LessOrEqual(golden, FoliageWindRules.BacklitStrength + 0.0001f);

            // Same sun, but the light is at our back: nothing to see through.
            Assert.AreEqual(0f, FoliageWindRules.BacklitWeight(5f, 0f, 0.9f), 0.0001f);
            // Same geometry, overcast: the disc is gone, so the rim all but disappears.
            float overcast = FoliageWindRules.BacklitWeight(5f, 1f, -0.85f);
            Assert.Less(overcast, golden * 0.35f);

            // And it fades monotonically as the sun climbs.
            float previous = golden + 1f;
            for (float elevation = 4f; elevation <= 34f; elevation += 2f)
            {
                float weight = FoliageWindRules.BacklitWeight(elevation, 0f, -0.85f);
                Assert.LessOrEqual(weight, previous + 0.0001f);
                previous = weight;
            }
        }

        [Test]
        public void AGustLeansTheCanopyWithoutBreakingIt()
        {
            Assert.AreEqual(0f, FoliageWindRules.GustLean(0f), 0.0001f);
            Assert.AreEqual(FoliageWindRules.GustGain, FoliageWindRules.GustLean(1f), 0.0001f);
            Assert.Less(FoliageWindRules.GustLean(1f), 1f, "the gust is an addition, not a replacement");
            Assert.AreEqual(FoliageWindRules.GustGain, FoliageWindRules.GustLean(5f), 0.0001f, "clamped");
        }
    }
}
