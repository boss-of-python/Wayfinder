using NUnit.Framework;
using Wayfinder.World;

namespace Wayfinder.Tests
{
    /// <summary>
    /// Phase I5: birds and fireflies read the same climate the rain and the wind do. A downpour empties the sky
    /// gradually, a gale does the same, and a wetland night with weather keeps the fireflies in the reeds — no
    /// firefly should ever glow through a thunderstorm.
    /// </summary>
    public class EcosystemWeatherHarmonyTests
    {
        const ulong Seed = 481516UL;

        static WildlifeFlock WetlandNight()
        {
            var pool = new WildlifeFlock();
            pool.Reset(Seed, WorldBiome.Wetlands, night: true, 0f, 0f);
            return pool;
        }

        [Test]
        public void FairWeatherKeepsTheWholeFlockOut()
        {
            Assert.AreEqual(1f, WildlifeFlock.ShelterScale(0f, 0f), 0.0001f);
            Assert.AreEqual(WildlifeFlock.CountFor(WorldBiome.Forest, false),
                WildlifeFlock.CountForWeather(WorldBiome.Forest, false,
                    WildlifeFlock.Capacity, 0f, 0f));
            Assert.IsTrue(WildlifeFlock.FirefliesOut(0f, 0f));
        }

        [Test]
        public void RainAndWindEmptyTheSkyGraduallyAndNeverEntirely()
        {
            float dry = WildlifeFlock.ShelterScale(0f, 0f);
            float drizzle = WildlifeFlock.ShelterScale(0.4f, 2f);
            float storm = WildlifeFlock.ShelterScale(1f, 24f);
            Assert.AreEqual(1f, dry, 0.0001f);
            Assert.Less(drizzle, dry);
            Assert.Less(storm, drizzle);
            Assert.GreaterOrEqual(storm, WildlifeFlock.ShelterFloor - 0.0001f,
                "a storm thins the flock, it does not delete it");
            Assert.LessOrEqual(WildlifeFlock.CountForWeather(WorldBiome.Forest, false,
                WildlifeFlock.Capacity, 1f, 24f), WildlifeFlock.CountFor(WorldBiome.Forest, false));
        }

        [Test]
        public void FirefliesOnlyFlyOnACalmHumidWetlandNight()
        {
            Assert.IsTrue(WildlifeFlock.FirefliesOut(0.1f, 1.5f));
            Assert.IsFalse(WildlifeFlock.FirefliesOut(0.8f, 1.5f), "no fireflies through a downpour");
            Assert.IsFalse(WildlifeFlock.FirefliesOut(0.1f, 12f), "no fireflies in a gale");
            Assert.AreEqual(0, WildlifeFlock.CountForWeather(WorldBiome.Wetlands, true,
                WildlifeFlock.Capacity, 0.9f, 2f));
            Assert.Greater(WildlifeFlock.CountForWeather(WorldBiome.Wetlands, true,
                WildlifeFlock.Capacity, 0f, 0f), 0);
        }

        [Test]
        public void ApplyingWeatherEmptiesAndRefillsTheSameFlock()
        {
            var pool = WetlandNight();
            Assert.Greater(pool.Count, 0);
            int fair = pool.Count;
            pool.ApplyWeather(1f, 2f);
            Assert.AreEqual(0, pool.Count, "rain puts the wetland night's fireflies away");
            Assert.AreEqual(WildlifeKind.None, pool.ActiveKind);

            pool.ApplyWeather(0f, 0f);
            Assert.AreEqual(fair, pool.Count, "the same seed brings the same fireflies back");
            Assert.AreEqual(WildlifeKind.Firefly, pool.ActiveKind);
        }

        [Test]
        public void TheFlockSurvivesAShelteredDayAndItsBirdsStayBirds()
        {
            var pool = new WildlifeFlock();
            pool.Reset(Seed, WorldBiome.Forest, night: false, 120f, -80f);
            int fair = pool.Count;
            pool.ApplyWeather(0.9f, 16f);
            Assert.Less(pool.Count, fair);
            Assert.Greater(pool.Count, 0);
            for (int i = 0; i < pool.Count; i++)
            {
                Assert.AreNotEqual(WildlifeKind.None, WildlifeFlock.KindFor(WorldBiome.Forest, i, false,
                    pool.Count), "a sheltered flock has no holes in it");
            }
            pool.ApplyWeather(0f, 0f);
            Assert.AreEqual(fair, pool.Count);
        }
    }
}
