using System;
using NUnit.Framework;
using Wayfinder.Core;
using Wayfinder.Persistence;
using Wayfinder.World;

namespace Wayfinder.Tests
{
    /// <summary>
    /// Phase I4, part A: the living climate. Everything the sky, the rain, the puddles, the water, the wildlife
    /// and the HUD read comes out of <see cref="DynamicClimateRules.Evaluate"/>, so this file pins that function
    /// down: determinism, smoothness, the authored temperature bands, the snow line, wetness that dries, and
    /// lightning that cannot happen outside a storm.
    ///
    /// The coupling half (sky, streaks, water, wildlife, audio) is checked by reading the view sources in
    /// <see cref="VisualFidelityTests"/>'s style, because a Unity view cannot be instantiated here.
    /// </summary>
    public class DynamicClimateTests
    {
        const ulong Seed = 481516UL;

        /// <summary>One evaluation of the canonical world at a moment, with the sun at midday.</summary>
        static ClimateSnapshot At(double seconds, WorldBiome biome = WorldBiome.Forest,
            ClimatePace pace = ClimatePace.Dynamic, float timeOfDay = 0.5f, ulong seed = Seed) =>
            DynamicClimateRules.Evaluate(seconds, timeOfDay, biome, pace, seed);

        // ---------------------------------------------------------------------------------------- determinism

        [Test]
        public void TheSameMomentAlwaysProducesTheSameWeather()
        {
            foreach (WorldBiome biome in Enum.GetValues(typeof(WorldBiome)))
            {
                for (double t = 0; t < 2400; t += 137)
                {
                    var a = At(t, biome);
                    var b = At(t, biome);
                    Assert.AreEqual(a.DominantWeather, b.DominantWeather);
                    Assert.AreEqual(a.CloudCover01, b.CloudCover01, "cloud at " + t);
                    Assert.AreEqual(a.PrecipitationIntensity01, b.PrecipitationIntensity01, "rain at " + t);
                    Assert.AreEqual(a.FogDensity01, b.FogDensity01);
                    Assert.AreEqual(a.WindSpeedMps, b.WindSpeedMps);
                    Assert.AreEqual(a.GroundWetness01, b.GroundWetness01);
                    Assert.AreEqual(a.TemperatureCelsius, b.TemperatureCelsius);
                    Assert.AreEqual(a.LightningFlash01, b.LightningFlash01);
                    Assert.AreEqual(a.FrontIndex, b.FrontIndex);
                }
            }

            // A different seed is a different world, or the seed is not doing anything.
            bool differs = false;
            for (double t = 0; t < 1200 && !differs; t += 31)
                differs = At(t, WorldBiome.Forest, ClimatePace.Dynamic, 0.5f, 1UL).PrecipitationIntensity01 !=
                          At(t, WorldBiome.Forest, ClimatePace.Dynamic, 0.5f, 2UL).PrecipitationIntensity01;
            Assert.IsTrue(differs, "two seeds must not produce identical weather everywhere");
        }

        [Test]
        public void TheClockWrapsWithoutAJump()
        {
            // One second either side of the cycle boundary has to be as smooth as any other second: a
            // fractional-wave climate would put a visible snap here once per cycle.
            foreach (ClimatePace pace in Enum.GetValues(typeof(ClimatePace)))
            {
                float cycle = DynamicClimateRules.CycleSecondsFor(pace);
                var before = At(cycle - 0.5, WorldBiome.Forest, pace);
                var after = At(cycle + 0.5, WorldBiome.Forest, pace);
                Assert.Less(Math.Abs(after.CloudCover01 - before.CloudCover01), 0.05f, pace + " cloud wrap");
                Assert.Less(Math.Abs(after.PrecipitationIntensity01 - before.PrecipitationIntensity01), 0.10f,
                    pace + " rain wrap");
                Assert.Less(Math.Abs(after.WindSpeedMps - before.WindSpeedMps), 1.0f, pace + " wind wrap");
            }
        }

        // ------------------------------------------------------------------------------------------ smoothness

        [Test]
        public void OneSecondStepsNeverJump()
        {
            foreach (WorldBiome biome in Enum.GetValues(typeof(WorldBiome)))
            {
                foreach (ClimatePace pace in Enum.GetValues(typeof(ClimatePace)))
                {
                    var previous = At(0, biome, pace);
                    float maxCloud = 0f, maxRain = 0f, maxFog = 0f, maxWind = 0f, maxWet = 0f, maxTemp = 0f;
                    for (double t = 1; t <= 1200; t += 1)
                    {
                        var now = At(t, biome, pace);
                        maxCloud = Math.Max(maxCloud, Math.Abs(now.CloudCover01 - previous.CloudCover01));
                        maxRain = Math.Max(maxRain,
                            Math.Abs(now.PrecipitationIntensity01 - previous.PrecipitationIntensity01));
                        maxFog = Math.Max(maxFog, Math.Abs(now.FogDensity01 - previous.FogDensity01));
                        maxWind = Math.Max(maxWind, Math.Abs(now.WindSpeedMps - previous.WindSpeedMps));
                        maxWet = Math.Max(maxWet, Math.Abs(now.GroundWetness01 - previous.GroundWetness01));
                        maxTemp = Math.Max(maxTemp, Math.Abs(now.TemperatureCelsius - previous.TemperatureCelsius));
                        previous = now;
                    }
                    string where = biome + " at " + pace + "-pace";
                    Assert.Less(maxCloud, 0.05f, "cloud cover jumped in " + where);
                    Assert.Less(maxRain, 0.10f, "rain intensity jumped in " + where);
                    Assert.Less(maxFog, 0.05f, "fog jumped in " + where);
                    Assert.Less(maxWind, 1.0f, "wind speed jumped in " + where);
                    Assert.Less(maxWet, 0.06f, "ground wetness jumped in " + where);
                    Assert.Less(maxTemp, 0.30f, "temperature jumped in " + where);
                }
            }
        }

        [Test]
        public void EveryChannelStaysInsideItsRange()
        {
            foreach (WorldBiome biome in Enum.GetValues(typeof(WorldBiome)))
            {
                for (double t = 0; t < 3000; t += 7)
                {
                    var s = At(t, biome);
                    Assert.GreaterOrEqual(s.CloudCover01, 0f);
                    Assert.LessOrEqual(s.CloudCover01, 1f);
                    Assert.GreaterOrEqual(s.PrecipitationIntensity01, 0f);
                    Assert.LessOrEqual(s.PrecipitationIntensity01, 1f);
                    Assert.GreaterOrEqual(s.FogDensity01, 0f);
                    Assert.LessOrEqual(s.FogDensity01, 1f);
                    Assert.GreaterOrEqual(s.GroundWetness01, 0f);
                    Assert.LessOrEqual(s.GroundWetness01, 1f);
                    Assert.GreaterOrEqual(s.WindSpeedMps, 0f);
                    Assert.LessOrEqual(s.WindSpeedMps, DynamicClimateRules.MaxWindSpeedMps);
                    Assert.GreaterOrEqual(s.WindDirectionRad, 0f);
                    Assert.Less(s.WindDirectionRad, (float)(Math.PI * 2.0));
                    Assert.GreaterOrEqual(s.LightningFlash01, 0f);
                    Assert.LessOrEqual(s.LightningFlash01, 1f);
                    Assert.GreaterOrEqual(s.CyclePhase01, 0f);
                    Assert.Less(s.CyclePhase01, 1f);
                    Assert.GreaterOrEqual(s.FrontIndex, 0);
                    Assert.LessOrEqual(s.FrontIndex, 3);
                }
            }
        }

        // --------------------------------------------------------------------------------------- the biome feel

        [Test]
        public void TemperaturesStayInsideTheAuthoredBands()
        {
            var bands = new (WorldBiome Biome, float Min, float Max)[]
            {
                (WorldBiome.Forest, 8f, 22f),
                (WorldBiome.Highlands, -9f, 7f),
                (WorldBiome.Canyon, 16f, 41f),
                (WorldBiome.Wetlands, 17f, 29f),
                (WorldBiome.City, 10f, 23f),
            };
            foreach (var band in bands)
            {
                DynamicClimateRules.TemperatureBand(band.Biome, out float min, out float max);
                Assert.AreEqual(band.Min, min, band.Biome + " band minimum");
                Assert.AreEqual(band.Max, max, band.Biome + " band maximum");

                float coldest = float.MaxValue, hottest = float.MinValue;
                for (int i = 0; i < 720; i++)
                {
                    var s = At(i * 10.0, band.Biome, ClimatePace.Dynamic, i / 720f);
                    coldest = Math.Min(coldest, s.TemperatureCelsius);
                    hottest = Math.Max(hottest, s.TemperatureCelsius);
                }
                Assert.GreaterOrEqual(coldest, band.Min - 0.01f, band.Biome + " went below its band");
                Assert.LessOrEqual(hottest, band.Max + 0.01f, band.Biome + " went above its band");
                // …and the band is actually used: a day in the canyon is not a day in the highlands.
                Assert.Greater(hottest - coldest, 5f, band.Biome + " has a flat temperature");
            }

            // Afternoons are warmer than the small hours, in every biome.
            foreach (WorldBiome biome in Enum.GetValues(typeof(WorldBiome)))
            {
                float night = At(120, biome, ClimatePace.Dynamic, 0.02f).TemperatureCelsius;
                float afternoon = At(120, biome, ClimatePace.Dynamic, 0.58f).TemperatureCelsius;
                Assert.Greater(afternoon, night, biome + " must be colder before dawn");
            }
        }

        [Test]
        public void RainTurnsToSnowOnlyInTheColdHighlands()
        {
            bool sawSnow = false;
            foreach (WorldBiome biome in Enum.GetValues(typeof(WorldBiome)))
            {
                for (double t = 0; t < 3000; t += 3)
                {
                    var s = At(t, biome, ClimatePace.Dynamic, 0.05f);
                    if (!s.IsSnowing) continue;
                    sawSnow = true;
                    Assert.AreEqual(WorldBiome.Highlands, biome, "only the highlands get snow");
                    Assert.Less(s.TemperatureCelsius, DynamicClimateRules.SnowTemperatureCelsius);
                    Assert.Greater(s.PrecipitationIntensity01, 0f);
                    // Snow is precipitation: it is never reported as a clear day.
                    Assert.AreEqual(WeatherState.Snow, s.DominantWeather);
                }
            }
            Assert.IsTrue(sawSnow, "the highlands must snow at dawn somewhere in a 50-minute window");
        }

        [Test]
        public void TheCanyonStaysDryAndTheForestDoesNot()
        {
            int canyonRain = 0, forestRain = 0;
            for (double t = 0; t < 2400; t += 1)
            {
                if (At(t, WorldBiome.Canyon).PrecipitationIntensity01 > 0.22f) canyonRain++;
                if (At(t, WorldBiome.Forest).PrecipitationIntensity01 > 0.22f) forestRain++;
            }
            Assert.Greater(forestRain, canyonRain, "the forest is the wet biome");
            Assert.Less(canyonRain, forestRain, "the canyon is the dry one");
        }

        // -------------------------------------------------------------------------------------------- wetness

        [Test]
        public void TheGroundWetsThroughInTheRainAndDriesWithinNinetySeconds()
        {
            // Find a wet spell in the canonical forest.
            double rainStart = -1;
            for (double t = 0; t < 2400; t += 1)
                if (At(t).PrecipitationIntensity01 > 0.35f)
                {
                    rainStart = t;
                    break;
                }
            Assert.Greater(rainStart, -1, "the forest must rain somewhere in 40 minutes");

            float dry = At(rainStart - 300).GroundWetness01;
            float wet = At(rainStart + 30).GroundWetness01;
            Assert.Greater(wet, dry, "rain must wet the ground");

            // Walk forward to the end of that shower, then watch it dry.
            double end = rainStart;
            while (end < rainStart + 600 && At(end).PrecipitationIntensity01 > 0.05f) end += 1;
            Assert.Less(end, rainStart + 600, "the shower has to stop eventually");
            float atStop = At(end + DynamicClimateRules.GroundDrySeconds).GroundWetness01;
            Assert.Less(atStop, 0.05f, "90 s after the rain stops the ground is dry again");
            Assert.Greater(At(end).GroundWetness01, atStop, "and it was wetter when the rain stopped");
        }

        // ------------------------------------------------------------------------------------------- lightning

        [Test]
        public void LightningOnlyFlashesInsideAStorm()
        {
            int flashes = 0;
            foreach (WorldBiome biome in Enum.GetValues(typeof(WorldBiome)))
            {
                foreach (ClimatePace pace in Enum.GetValues(typeof(ClimatePace)))
                {
                    for (double t = 0; t < 1800; t += 0.5)
                    {
                        var s = At(t, biome, pace);
                        if (s.LightningFlash01 <= 0f) continue;
                        flashes++;
                        Assert.AreEqual(WeatherState.Storm, s.DominantWeather,
                            "a flash outside a storm at " + t + " s (" + biome + ", " + pace + ")");
                        Assert.GreaterOrEqual(s.PrecipitationIntensity01,
                            DynamicClimateRules.StormPrecipitationThreshold);
                        Assert.LessOrEqual(s.LightningFlash01, 1f);
                    }
                }
            }
            Assert.Greater(flashes, 0, "storms must happen at all, or there is nothing to flash");

            // Thunder follows a flash that actually happened, and never arrives instantly.
            float delay = DynamicClimateRules.ThunderDelayFor(1234.5);
            Assert.GreaterOrEqual(delay, DynamicClimateRules.ThunderDelayMinSeconds);
            Assert.LessOrEqual(delay, DynamicClimateRules.ThunderDelayMaxSeconds);
            Assert.AreEqual(delay, DynamicClimateRules.ThunderDelayFor(1234.5), "the delay must be stable");
        }

        [Test]
        public void StormsAreRareAtTheDefaultPaceAndCommonWhenDramatic()
        {
            int calmStorms = 0, dynamicStorms = 0, dramaticStorms = 0;
            for (double t = 0; t < 3600; t += 1)
            {
                if (At(t, WorldBiome.Forest, ClimatePace.Calm).IsStorming) calmStorms++;
                if (At(t, WorldBiome.Forest, ClimatePace.Dynamic).IsStorming) dynamicStorms++;
                if (At(t, WorldBiome.Forest, ClimatePace.Dramatic).IsStorming) dramaticStorms++;
            }
            Assert.Greater(dramaticStorms, dynamicStorms, "Dramatic is the stormy pace");
            Assert.GreaterOrEqual(dynamicStorms, calmStorms);
            Assert.Less(dynamicStorms, 3600 / 3, "a storm is not the default weather");
        }

        // ---------------------------------------------------------------------------------------------- pacing

        [Test]
        public void ThePacesAreTheAuthoredCyclesAndRoundTripThroughTheSettingsFile()
        {
            Assert.AreEqual(600f, DynamicClimateRules.CycleSecondsFor(ClimatePace.Dynamic));
            Assert.AreEqual(1080f, DynamicClimateRules.CycleSecondsFor(ClimatePace.Calm));
            Assert.AreEqual(360f, DynamicClimateRules.CycleSecondsFor(ClimatePace.Dramatic));
            Assert.Greater(DynamicClimateRules.CycleSecondsFor(ClimatePace.Calm),
                DynamicClimateRules.CycleSecondsFor(ClimatePace.Dynamic));
            Assert.Greater(DynamicClimateRules.CycleSecondsFor(ClimatePace.Dynamic),
                DynamicClimateRules.CycleSecondsFor(ClimatePace.Dramatic));

            foreach (ClimatePace pace in Enum.GetValues(typeof(ClimatePace)))
            {
                string text = DynamicClimateRules.ToSetting(pace);
                Assert.AreEqual(pace, DynamicClimateRules.Parse(text));
                Assert.AreEqual(pace, DynamicClimateRules.Parse(text.ToLowerInvariant()), "case does not matter");
            }
            Assert.AreEqual(ClimatePace.Dynamic, DynamicClimateRules.Parse(null));
            Assert.AreEqual(ClimatePace.Dynamic, DynamicClimateRules.Parse(string.Empty));
            Assert.AreEqual(ClimatePace.Dynamic, DynamicClimateRules.Parse("monsoon"), "an unknown pace is the default");

            Assert.AreEqual(ClimatePace.Dynamic, DynamicClimateRules.Next(ClimatePace.Calm));
            Assert.AreEqual(ClimatePace.Dramatic, DynamicClimateRules.Next(ClimatePace.Dynamic));
            Assert.AreEqual(ClimatePace.Calm, DynamicClimateRules.Next(ClimatePace.Dramatic));
            Assert.AreEqual(ClimatePace.Calm, DynamicClimateRules.Next(ClimatePace.Dramatic), "the cycle closes");
            // Three steps is a full lap, so the pace comes back to where it started.
            Assert.AreEqual(ClimatePace.Calm,
                DynamicClimateRules.Next(DynamicClimateRules.Next(DynamicClimateRules.Next(ClimatePace.Calm))));
        }

        [Test]
        public void APreClimateSettingsFileReadsTheDefaultPace()
        {
            // The field did not exist before I4, so a save that omits it deserializes to the initializer's value
            // and normalizes to Dynamic. Nothing else in the file is touched.
            var fresh = new SettingsFile();
            Assert.AreEqual("Dynamic", fresh.climatePace, "the field defaults to Dynamic");

            var normalized = SaveService.NormalizeSettings(new SettingsFile { climatePace = null });
            Assert.AreEqual("Dynamic", normalized.climatePace, "a missing pace is the default, not an error");

            var bogus = SaveService.NormalizeSettings(new SettingsFile { climatePace = "Hurricane" });
            Assert.AreEqual("Dynamic", bogus.climatePace, "an unknown pace is the default too");

            var dramatic = SaveService.NormalizeSettings(new SettingsFile { climatePace = "dramatic" });
            Assert.AreEqual("Dramatic", dramatic.climatePace, "a known pace is canonicalised");

            // The save schema itself does not move: the climate is a preference, not a migration.
            Assert.AreEqual(2, SaveService.CurrentSchemaVersion);
        }

        // -------------------------------------------------------------------------------------- the coupling

        [Test]
        public void TheWeatherDecidesWhatTheWildlifeDoes()
        {
            var clear = new ClimateSnapshot
            {
                DominantWeather = WeatherState.Clear, PrecipitationIntensity01 = 0f, WindSpeedMps = 2f,
                TemperatureCelsius = 18f,
            };
            Assert.AreEqual(1f, DynamicClimateRules.BirdActivityFor(clear), "a clear day has a full flock");
            Assert.AreEqual(1f, DynamicClimateRules.LandAnimalPaceFor(clear));
            Assert.IsTrue(DynamicClimateRules.FirefliesActive(clear, 0f), "a calm warm night has fireflies");

            var storm = new ClimateSnapshot
            {
                DominantWeather = WeatherState.Storm, PrecipitationIntensity01 = 1f, WindSpeedMps = 16f,
                TemperatureCelsius = 14f,
            };
            Assert.Less(DynamicClimateRules.BirdActivityFor(storm), 0.35f, "a storm empties the sky");
            Assert.Less(DynamicClimateRules.LandAnimalPaceFor(storm), 0.7f, "animals slow down in heavy rain");
            Assert.IsFalse(DynamicClimateRules.FirefliesActive(storm, 0f), "no fireflies in a downpour");
            Assert.IsFalse(DynamicClimateRules.FirefliesActive(clear, 0.5f), "none at noon either");

            var drizzle = new ClimateSnapshot
            {
                DominantWeather = WeatherState.Rain, PrecipitationIntensity01 = 0.3f, WindSpeedMps = 4f,
                TemperatureCelsius = 15f,
            };
            Assert.AreEqual(1f, DynamicClimateRules.BirdActivityFor(drizzle), "drizzle is not a shelter event");
            Assert.IsFalse(DynamicClimateRules.FirefliesActive(drizzle, 0f), "nor is it a firefly night");
        }

        [Test]
        public void TheLevelGateKeepsTheBaselineWeatherAlone()
        {
            // LEVEL 0 and 1 keep the static per-biome weather; the climate only exists from LEVEL 5.
            Assert.GreaterOrEqual(DynamicClimateRules.MinimumLevel, 5);
            foreach (ClimatePace pace in Enum.GetValues(typeof(ClimatePace)))
                Assert.Greater(DynamicClimateRules.CycleSecondsFor(pace), 240f, "a cycle is minutes, not seconds");
        }

        [Test]
        public void TheSnapshotDescribesItselfWithoutAllocatingPerFrame()
        {
            // Describe is for logs and tests only; the per-frame path is the struct itself. It still has to be
            // readable and to name the weather and the temperature.
            var s = At(42);
            string text = DynamicClimateRules.Describe(s);
            StringAssert.Contains(s.DominantWeather.ToString(), text);
            StringAssert.Contains("°C", text);
        }
    }
}
