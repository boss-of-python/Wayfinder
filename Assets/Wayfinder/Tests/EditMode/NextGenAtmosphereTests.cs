using System;
using System.IO;
using NUnit.Framework;
using Wayfinder.Core;
using Wayfinder.Presentation;
using Wayfinder.World;

namespace Wayfinder.Tests
{
    /// <summary>
    /// Phase H1 of the Next-Gen Realism Suite — the atmosphere pass, engine-free half.
    ///
    /// Three new subsystems are asserted here, each with the property that made it worth building rather than
    /// wiring a stock Unity object:
    /// <list type="bullet">
    /// <item><b>A. sky</b> — <see cref="AtmosphericSkyRules"/>: the dome is keyed on sun elevation, so dawn and
    /// dusk share the golden band, storms darken noon without moving the sun, and stars need both a night and a
    /// clear sky;</item>
    /// <item><b>B. puddles</b> — <see cref="PuddleWetnessRules"/>: fill rises ~10× faster than it dries (the
    /// hysteresis), ripples only exist while rain is falling, and the slope gate refuses every vertical surface;</item>
    /// <item><b>C. motes</b> — <see cref="AtmosphereMoteRules"/>: a hard 96-instance pool, a wrap box that never
    /// pops, and a deterministic per-index hash so a capture is reproducible.</item>
    /// </list>
    ///
    /// The last group is the LEVEL 0 contract: nothing may be published, allocated or drawn below the levels these
    /// features start at, and both new shaders must be pinned so an Android build cannot strip them.
    /// </summary>
    public class NextGenAtmosphereTests
    {
        // ================================================================ A. sky dome

        [Test]
        public void TimeOfDayWrapsIntoOneDayAndRejectsNaN()
        {
            Assert.AreEqual(0f, AtmosphericSkyRules.NormalizeTimeOfDay(0f), 1e-6f);
            Assert.AreEqual(0.5f, AtmosphericSkyRules.NormalizeTimeOfDay(0.5f), 1e-6f);
            Assert.AreEqual(0.25f, AtmosphericSkyRules.NormalizeTimeOfDay(2.25f), 1e-5f);
            Assert.AreEqual(0.75f, AtmosphericSkyRules.NormalizeTimeOfDay(-0.25f), 1e-5f);
            Assert.AreEqual(0.5f, AtmosphericSkyRules.NormalizeTimeOfDay(float.NaN), 1e-6f);
            Assert.AreEqual(0.5f, AtmosphericSkyRules.NormalizeTimeOfDay(float.PositiveInfinity), 1e-6f);
            float wrapped = AtmosphericSkyRules.NormalizeTimeOfDay(1f);
            Assert.IsTrue(wrapped >= 0f && wrapped < 1f, "wrapping a whole day must stay strictly inside the day");
        }

        [Test]
        public void SunPeaksAtNoonAndCrossesTheHorizonAtDawnAndDusk()
        {
            Assert.AreEqual(AtmosphericSkyRules.MaxSunElevationDeg, AtmosphericSkyRules.SunElevationDeg(0.5f), 1e-3f);
            Assert.AreEqual(0f, AtmosphericSkyRules.SunElevationDeg(0.25f), 1e-3f, "sunrise is on the horizon");
            Assert.AreEqual(0f, AtmosphericSkyRules.SunElevationDeg(0.75f), 1e-3f, "sunset is on the horizon");
            Assert.AreEqual(-AtmosphericSkyRules.MaxSunElevationDeg, AtmosphericSkyRules.SunElevationDeg(0f), 1e-3f);
            // Monotone climb from dawn to noon, monotone fall from noon to midnight.
            float previous = AtmosphericSkyRules.SunElevationDeg(0.25f);
            for (float t = 0.26f; t <= 0.5f; t += 0.01f)
            {
                float current = AtmosphericSkyRules.SunElevationDeg(t);
                Assert.Greater(current, previous, "the sun must climb between dawn and noon");
                previous = current;
            }
            previous = AtmosphericSkyRules.SunElevationDeg(0.5f);
            for (float t = 0.51f; t <= 0.999f; t += 0.01f)
            {
                float current = AtmosphericSkyRules.SunElevationDeg(t);
                Assert.Less(current, previous, "the sun must set after noon");
                previous = current;
            }
        }

        [Test]
        public void SunRisesInTheEastAndSetsInTheWest()
        {
            var dawn = AtmosphericSkyRules.SunDirection(0.25f);
            var dusk = AtmosphericSkyRules.SunDirection(0.75f);
            Assert.AreEqual(1f, dawn.Length, 1e-3f);
            Assert.Greater(dawn.X, 0.9f, "sunrise is in the east (+X)");
            Assert.Less(dusk.X, -0.9f, "sunset is in the west (−X)");
            var noon = AtmosphericSkyRules.SunDirection(0.5f);
            Assert.Greater(noon.Y, 0.9f, "the noon sun is high overhead");
            Assert.AreEqual(0f, noon.X, 1e-3f);
        }

        [Test]
        public void NoonIsBlueOverheadWhileMidnightIsNearlyBlack()
        {
            var noon = AtmosphericSkyRules.Evaluate(0.5f, WeatherState.Clear, WorldBiome.Forest);
            Assert.Greater(noon.ZenithColor.B, noon.ZenithColor.R, "a noon zenith is blue, not red");
            Assert.Greater(noon.ZenithColor.MaxChannel, 0.3f);

            var night = AtmosphericSkyRules.Evaluate(0.0f, WeatherState.Clear, WorldBiome.Forest);
            Assert.Less(night.ZenithColor.MaxChannel, 0.10f, "midnight is nearly black");
            Assert.Less(night.HorizonColor.MaxChannel, 0.15f);
            Assert.IsTrue(night.IsNight);
            Assert.IsTrue(noon.SunAboveHorizon);
        }

        [Test]
        public void SunsetHorizonIsWarmerThanNoonHorizon()
        {
            var noon = AtmosphericSkyRules.Evaluate(0.5f, WeatherState.Clear, WorldBiome.Forest);
            var sunset = AtmosphericSkyRules.Evaluate(0.735f, WeatherState.Clear, WorldBiome.Forest);
            float noonWarmth = noon.HorizonColor.R / Math.Max(1e-4f, noon.HorizonColor.B);
            float sunsetWarmth = sunset.HorizonColor.R / Math.Max(1e-4f, sunset.HorizonColor.B);
            Assert.Greater(sunsetWarmth, noonWarmth, "the golden hour must warm the horizon");
            Assert.Greater(sunset.SunDiscColor.R, sunset.SunDiscColor.B, "the setting disc itself is warm");
            Assert.Greater(sunset.MieGlow, noon.MieGlow, "the halo is strongest with the sun near the horizon");
        }

        [Test]
        public void CloudCoverageAndSpeedRiseWithWeatherSeverity()
        {
            float clear = AtmosphericSkyRules.CloudCoverageFor(WeatherState.Clear);
            float overcast = AtmosphericSkyRules.CloudCoverageFor(WeatherState.Overcast);
            float rain = AtmosphericSkyRules.CloudCoverageFor(WeatherState.Rain);
            float storm = AtmosphericSkyRules.CloudCoverageFor(WeatherState.Storm);
            Assert.Less(clear, overcast);
            Assert.Less(overcast, rain);
            Assert.Less(rain, storm);
            Assert.LessOrEqual(storm, 1f, "coverage is a fraction, never more than complete");

            Assert.Less(AtmosphericSkyRules.CloudSpeedFor(WeatherState.Clear),
                AtmosphericSkyRules.CloudSpeedFor(WeatherState.Rain));
            Assert.Greater(AtmosphericSkyRules.CloudSpeedFor(WeatherState.Storm),
                AtmosphericSkyRules.CloudSpeedFor(WeatherState.Overcast),
                "a storm's cloud deck moves faster than a flat overcast");
            Assert.Less(AtmosphericSkyRules.CloudDensityFor(WeatherState.Overcast),
                AtmosphericSkyRules.CloudDensityFor(WeatherState.Storm));
        }

        [Test]
        public void StarsNeedBothNightAndAClearSky()
        {
            Assert.AreEqual(0f, AtmosphericSkyRules.StarVisibilityFor(WeatherState.Clear, 40f), 1e-6f,
                "no stars at noon");
            Assert.AreEqual(1f, AtmosphericSkyRules.StarVisibilityFor(WeatherState.Clear, -30f), 1e-4f,
                "a clear night is full of stars");
            Assert.AreEqual(0f, AtmosphericSkyRules.StarVisibilityFor(WeatherState.Overcast, -30f), 1e-6f,
                "cloud hides the stars");
            Assert.AreEqual(0f, AtmosphericSkyRules.StarVisibilityFor(WeatherState.Storm, -30f), 1e-6f);
            // The ramp is smooth, never a step.
            float low = AtmosphericSkyRules.StarVisibilityFor(WeatherState.Clear, -3f);
            float mid = AtmosphericSkyRules.StarVisibilityFor(WeatherState.Clear, -6f);
            float high = AtmosphericSkyRules.StarVisibilityFor(WeatherState.Clear, -12f);
            Assert.Less(low, mid);
            Assert.Less(mid, high);
        }

        [Test]
        public void StormDarkensNoonWithoutMovingTheSun()
        {
            var clear = AtmosphericSkyRules.Evaluate(0.5f, WeatherState.Clear, WorldBiome.Forest);
            var storm = AtmosphericSkyRules.Evaluate(0.5f, WeatherState.Storm, WorldBiome.Forest);
            Assert.AreEqual(clear.SunElevationDeg, storm.SunElevationDeg, 1e-5f, "weather never moves the sun");
            Assert.Less(storm.ZenithColor.Mean, clear.ZenithColor.Mean * 0.85f, "a storm is much darker");
            Assert.Less(storm.HorizonColor.Mean, clear.HorizonColor.Mean * 0.85f);
            Assert.Greater(storm.CloudCoverage, clear.CloudCoverage);
        }

        [Test]
        public void BiomesLeanTheDomeInDifferentDirections()
        {
            var forest = AtmosphericSkyRules.Evaluate(0.5f, WeatherState.Clear, WorldBiome.Forest);
            var canyon = AtmosphericSkyRules.Evaluate(0.5f, WeatherState.Clear, WorldBiome.Canyon);
            var highlands = AtmosphericSkyRules.Evaluate(0.5f, WeatherState.Clear, WorldBiome.Highlands);
            // Same sky, different air: the canyon's horizon is warmer than forest air, the highlands' cooler.
            float forestWarmth = forest.HorizonColor.R / Math.Max(1e-4f, forest.HorizonColor.B);
            Assert.Greater(canyon.HorizonColor.R / Math.Max(1e-4f, canyon.HorizonColor.B), forestWarmth,
                "dust warms the horizon relative to forest air");
            Assert.Greater(highlands.HorizonColor.B / Math.Max(1e-4f, highlands.HorizonColor.R),
                forest.HorizonColor.B / Math.Max(1e-4f, forest.HorizonColor.R),
                "thin highland air is colder than forest air");
            Assert.AreNotEqual(forest.HorizonColor.B, canyon.HorizonColor.B);
            // Every biome still returns a sane dome.
            foreach (WorldBiome biome in Enum.GetValues(typeof(WorldBiome)))
            {
                var sky = AtmosphericSkyRules.Evaluate(0.4f, WeatherState.Clear, biome);
                AssertFinite(sky);
            }
        }

        [Test]
        public void EveryMomentOfEveryWeatherProducesAFiniteSaneDome()
        {
            foreach (WeatherState weather in Enum.GetValues(typeof(WeatherState)))
            {
                for (float t = 0f; t < 1f; t += 0.05f)
                {
                    var sky = AtmosphericSkyRules.Evaluate(t, weather, WorldBiome.Wetlands);
                    AssertFinite(sky);
                    Assert.IsTrue(sky.CloudCoverage >= 0f && sky.CloudCoverage <= 1f);
                    Assert.IsTrue(sky.StarVisibility >= 0f && sky.StarVisibility <= 1f);
                    Assert.IsTrue(sky.MieGlow >= 0f && sky.MieGlow <= 1f);
                    Assert.IsTrue(sky.CloudSpeed >= 0f);
                    Assert.IsTrue(sky.SunDirection.Length > 0.99f && sky.SunDirection.Length < 1.01f);
                }
            }
        }

        [Test]
        public void WeatherModeMappingCoversEveryStreakMode()
        {
            // The streak field speaks WeatherMode; the session speaks WeatherState. Exactly one bridge.
            Assert.AreEqual(WeatherState.Clear, AtmosphericSkyRules.FromWeatherMode(WeatherMode.None));
            Assert.AreEqual(WeatherState.Rain, AtmosphericSkyRules.FromWeatherMode(WeatherMode.Rain));
            Assert.AreEqual(WeatherState.Snow, AtmosphericSkyRules.FromWeatherMode(WeatherMode.Snow));
            Assert.AreEqual(WeatherState.Wind, AtmosphericSkyRules.FromWeatherMode(WeatherMode.Dust),
                "dust reads as wind from inside the sky: fast cloud, no rain");
            // Rain is the only mode that may produce a rippling, starless sky.
            Assert.AreEqual(WeatherState.Rain, AtmosphericSkyRules.FromWeatherMode(WeatherMode.Rain));
            Assert.AreNotEqual(WeatherState.Storm, AtmosphericSkyRules.FromWeatherMode(WeatherMode.Dust),
                "the sky cannot invent a storm the streak field never reported");
        }

        // ================================================================ B. puddles

        [Test]
        public void FillRisesInRainAndDriesFarMoreSlowly()
        {
            var dry = new PuddleState();
            var soaked = dry;
            int soakSteps = 0;
            while (soaked.Fill < 0.999f && soakSteps < 1000)
            {
                soaked = PuddleWetnessRules.Step(soaked, WeatherState.Rain, WorldBiome.Forest, 1f / 60f);
                soakSteps++;
            }
            float soakSeconds = soakSteps / 60f;
            Assert.Less(soakSeconds, 4f, "a steady rain soaks bare ground within a few seconds");
            Assert.AreEqual(1f, soaked.Fill, 1e-3f);

            var drying = soaked;
            int drySteps = 0;
            while (drying.Fill > 0.10f && drySteps < 100000)
            {
                drying = PuddleWetnessRules.Step(drying, WeatherState.Clear, WorldBiome.Forest, 1f / 60f);
                drySteps++;
            }
            float drySeconds = drySteps / 60f;
            Assert.Greater(drySeconds, 10f, "drying is the slow half of the hysteresis");
            Assert.Greater(drySeconds, soakSeconds * 4f, "and it must be dramatically slower than soaking");
        }

        [Test]
        public void StormSoaksFasterThanPlainRain()
        {
            var start = new PuddleState();
            float rainFill = 0f, stormFill = 0f;
            var rain = start;
            var storm = start;
            for (int i = 0; i < 30; i++)   // half a second
            {
                rain = PuddleWetnessRules.Step(rain, WeatherState.Rain, WorldBiome.Canyon, 1f / 60f);
                storm = PuddleWetnessRules.Step(storm, WeatherState.Storm, WorldBiome.Canyon, 1f / 60f);
            }
            rainFill = rain.Fill;
            stormFill = storm.Fill;
            Assert.Greater(stormFill, rainFill);
        }

        [Test]
        public void FillIsHystereticAcrossAShower()
        {
            var state = PuddleWetnessRules.Initial(WorldBiome.Forest);
            for (int i = 0; i < 120; i++) state = PuddleWetnessRules.Step(state, WeatherState.Rain, WorldBiome.Forest, 1f / 60f);
            float afterRain = state.Fill;
            Assert.Greater(afterRain, 0.9f);
            for (int i = 0; i < 120; i++) state = PuddleWetnessRules.Step(state, WeatherState.Clear, WorldBiome.Forest, 1f / 60f);
            Assert.Greater(state.Fill, 0.8f, "two seconds of sun must not undo two seconds of rain");
            Assert.IsFalse(state.Raining);
        }

        [Test]
        public void StepClampsLongFramesInsteadOfTeleporting()
        {
            var oneLongFrame = PuddleWetnessRules.Step(new PuddleState(), WeatherState.Rain, WorldBiome.Forest, 30f);
            var clamped = PuddleWetnessRules.Step(new PuddleState(), WeatherState.Rain, WorldBiome.Forest,
                PuddleWetnessRules.MaxStepSeconds);
            Assert.AreEqual(clamped.Fill, oneLongFrame.Fill, 1e-5f, "a 30 s hitch must not soak the world instantly");
            Assert.LessOrEqual(oneLongFrame.Fill, PuddleWetnessRules.FillRatePerSecond * PuddleWetnessRules.MaxStepSeconds + 1e-4f);
            // Negative and NaN deltas are ignored, not integrated backwards.
            Assert.AreEqual(0f, PuddleWetnessRules.Step(new PuddleState(), WeatherState.Rain, WorldBiome.Forest, -5f).Fill, 1e-6f);
            Assert.AreEqual(0f, PuddleWetnessRules.Step(new PuddleState(), WeatherState.Rain, WorldBiome.Forest, float.NaN).Fill, 1e-6f);
        }

        [Test]
        public void SlopeGateRejectsEveryVerticalSurface()
        {
            // Walls, cliffs and roofs hold nothing.
            Assert.AreEqual(0f, PuddleWetnessRules.PuddleMask(0.0f, 1f), 1e-6f);
            Assert.AreEqual(0f, PuddleWetnessRules.PuddleMask(0.80f, 1f), 1e-6f);
            Assert.AreEqual(0f, PuddleWetnessRules.PuddleMask(PuddleWetnessRules.PuddleSlopeNormalY, 1f), 1e-6f);
            // Flat ground holds the full depth, and the gate is monotone and smooth in between.
            Assert.AreEqual(1f, PuddleWetnessRules.PuddleMask(1f, 1f), 1e-5f);
            float previous = 0f;
            for (float y = PuddleWetnessRules.PuddleSlopeNormalY; y <= 1f; y += 0.01f)
            {
                float mask = PuddleWetnessRules.PuddleMask(y, 1f);
                Assert.GreaterOrEqual(mask + 1e-6f, previous);
                Assert.IsTrue(mask >= 0f && mask <= 1f);
                previous = mask;
            }
            // And it is always proportional to the fill.
            Assert.AreEqual(0f, PuddleWetnessRules.PuddleMask(1f, 0f), 1e-6f);
            Assert.AreEqual(0.5f, PuddleWetnessRules.PuddleMask(1f, 0.5f), 1e-5f);
        }

        [Test]
        public void RipplesExistOnlyWhileItRainsAndOnlyOnWetGround()
        {
            var dry = new PuddleState();
            Assert.AreEqual(0f, PuddleWetnessRules.RippleStrengthFor(dry), 1e-6f, "dry ground cannot ripple");

            var state = PuddleWetnessRules.Initial(WorldBiome.Wetlands);
            for (int i = 0; i < 6; i++) state = PuddleWetnessRules.Step(state, WeatherState.Rain, WorldBiome.Wetlands, 1f / 60f);
            Assert.Greater(PuddleWetnessRules.RippleStrengthFor(state), 0f, "rain on wet ground ripples");

            var calm = state;
            for (int i = 0; i < 60; i++) calm = PuddleWetnessRules.Step(calm, WeatherState.Clear, WorldBiome.Wetlands, 1f / 60f);
            Assert.AreEqual(0f, calm.Ripple, 1e-3f, "the envelope decays once the rain stops");

            // A drizzle on bone-dry desert cannot shimmer: the fill gate suppresses it.
            var desert = new PuddleState();
            var oneFrame = PuddleWetnessRules.Step(desert, WeatherState.Rain, WorldBiome.Canyon, 1f / 60f);
            Assert.Less(PuddleWetnessRules.RippleStrengthFor(oneFrame), 0.05f);
        }

        [Test]
        public void WetlandsStartDampAndCanyonStartsDry()
        {
            var wetlands = PuddleWetnessRules.Initial(WorldBiome.Wetlands);
            var canyon = PuddleWetnessRules.Initial(WorldBiome.Canyon);
            Assert.Greater(wetlands.Fill, canyon.Fill);
            Assert.Greater(wetlands.Fill, 0.3f);
            Assert.Less(canyon.Fill, 0.05f);
            Assert.AreEqual(0f, wetlands.Ripple, 1e-6f, "standing water without rain has no ripples");
            Assert.IsFalse(wetlands.Raining);
        }

        [Test]
        public void DarkeningAndSmoothnessAreMonotoneAndBounded()
        {
            float previousDarken = 2f;
            float previousSmooth = -1f;
            for (float fill = 0f; fill <= 1f; fill += 0.05f)
            {
                float darken = PuddleWetnessRules.WetDarkenFor(fill);
                float smoothness = PuddleWetnessRules.SmoothnessFor(fill);
                Assert.LessOrEqual(darken, previousDarken + 1e-6f, "water only ever darkens the ground");
                Assert.GreaterOrEqual(smoothness, previousSmooth - 1e-6f, "water only ever smooths the ground");
                Assert.IsTrue(darken >= PuddleWetnessRules.SoakedDarken - 1e-6f && darken <= 1f + 1e-6f);
                Assert.IsTrue(smoothness >= PuddleWetnessRules.DampSmoothness - 1e-6f);
                Assert.IsTrue(smoothness <= PuddleWetnessRules.PuddleSmoothness + 1e-6f);
                previousDarken = darken;
                previousSmooth = smoothness;
            }
            Assert.AreEqual(1f, PuddleWetnessRules.WetDarkenFor(0f), 1e-6f, "dry ground is untouched");
        }

        // ================================================================ C. motes

        [Test]
        public void MotesNeverExceedThePoolAndStopBelowLevelSix()
        {
            var profile = AtmosphereMoteRules.For(WorldBiome.Wetlands, WeatherState.Clear, 12f);
            int high = AtmosphereMoteRules.CountFor(profile, 9, VisualFidelityTier.High);
            int balanced = AtmosphereMoteRules.CountFor(profile, 9, VisualFidelityTier.Balanced);
            int battery = AtmosphereMoteRules.CountFor(profile, 9, VisualFidelityTier.BatteryLow);
            Assert.Greater(high, 0);
            Assert.Greater(high, balanced);
            Assert.AreEqual(0, battery, "a battery-low tier draws no motes at all");
            Assert.AreEqual(0, AtmosphereMoteRules.CountFor(profile, 0, VisualFidelityTier.High), "LEVEL 0 is untouched");
            Assert.AreEqual(0, AtmosphereMoteRules.CountFor(profile, AtmosphereMoteRules.MinimumLevel - 1,
                VisualFidelityTier.High));

            foreach (WorldBiome biome in Enum.GetValues(typeof(WorldBiome)))
            {
                foreach (WeatherState weather in Enum.GetValues(typeof(WeatherState)))
                {
                    var p = AtmosphereMoteRules.For(biome, weather, 12f);
                    int count = AtmosphereMoteRules.CountFor(p, 9, VisualFidelityTier.High);
                    Assert.LessOrEqual(count, AtmosphereMoteRules.PoolCapacity);
                    Assert.GreaterOrEqual(count, 0);
                }
            }
        }

        [Test]
        public void HeavyRainHasNoFloatingMatter()
        {
            Assert.AreEqual(MoteKind.None, AtmosphereMoteRules.For(WorldBiome.Forest, WeatherState.Rain, 12f).Kind);
            Assert.AreEqual(MoteKind.None, AtmosphereMoteRules.For(WorldBiome.Wetlands, WeatherState.Storm, 12f).Kind);
            Assert.AreEqual(0, AtmosphereMoteRules.CountFor(
                AtmosphereMoteRules.For(WorldBiome.Canyon, WeatherState.Rain, 12f), 9, VisualFidelityTier.High));
        }

        [Test]
        public void WetlandsGetsFirefliesAtNightAndPollenByDay()
        {
            var night = AtmosphereMoteRules.For(WorldBiome.Wetlands, WeatherState.Clear, -10f);
            var day = AtmosphereMoteRules.For(WorldBiome.Wetlands, WeatherState.Clear, 30f);
            Assert.AreEqual(MoteKind.Fireflies, night.Kind, "fireflies come out at dusk and night");
            Assert.Greater(night.Glow, 0.5f, "and they glow");
            Assert.AreEqual(MoteKind.Pollen, day.Kind, "daylight brings pollen instead");
            Assert.AreEqual(0f, day.Glow);
        }

        [Test]
        public void CanyonWindLiftsGritAndHighlandSnowFalls()
        {
            var grit = AtmosphereMoteRules.For(WorldBiome.Canyon, WeatherState.Wind, 20f);
            Assert.AreEqual(MoteKind.SandWisp, grit.Kind);
            Assert.Greater(grit.DriftMetersPerSecond, 1f, "canyon grit is driven hard by the wind");

            var flakes = AtmosphereMoteRules.For(WorldBiome.Highlands, WeatherState.Snow, 20f);
            Assert.AreEqual(MoteKind.SnowFlurry, flakes.Kind);
            Assert.Less(flakes.RiseMetersPerSecond, 0f, "snow falls");
            Assert.Greater(flakes.SizeMeters, 0.05f);

            var pollen = AtmosphereMoteRules.For(WorldBiome.Forest, WeatherState.Clear, 30f);
            Assert.Greater(pollen.RiseMetersPerSecond, 0f, "pollen rises on the day's thermals");
        }

        [Test]
        public void WrapKeepsEveryMoteInsideTheBoxAndIsIdempotentInside()
        {
            float x = 40f, y = 5f, z = -60f;
            AtmosphereMoteRules.Wrap(ref x, ref y, ref z, 0f, 0f, 0f);
            Assert.IsTrue(AtmosphereMoteRules.InsideBox(x, y, z, 0f, 0f, 0f),
                "a mote outside the box is wrapped back into it");
            // 40 m ≡ 4 m (mod 36 m) and −60 m ≡ 12 m (mod 36 m): wrapped by whole box widths, never rescaled.
            Assert.AreEqual(4f, x, 1e-4f, "wrapping subtracts whole box widths");
            Assert.AreEqual(12f, z, 1e-4f);

            float insideX = 3f, insideY = 1f, insideZ = -4f;
            AtmosphereMoteRules.Wrap(ref insideX, ref insideY, ref insideZ, 0f, 0f, 0f);
            Assert.AreEqual(3f, insideX, 1e-5f, "wrapping a mote that is already inside changes nothing");
            Assert.AreEqual(1f, insideY, 1e-5f);
            Assert.AreEqual(-4f, insideZ, 1e-5f);

            // The box follows the camera: the same mote is inside when the camera moves to it.
            float farX = 100f, farY = 0f, farZ = 0f;
            AtmosphereMoteRules.Wrap(ref farX, ref farY, ref farZ, 100f, 0f, 0f);
            Assert.AreEqual(100f, farX, 1e-4f);
        }

        [Test]
        public void HashIsDeterministicInRangeAndDecorrelated()
        {
            for (int i = 0; i < 200; i++)
            {
                float a = AtmosphereMoteRules.Hash01(i, 0);
                float b = AtmosphereMoteRules.Hash01(i, 1);
                Assert.AreEqual(a, AtmosphereMoteRules.Hash01(i, 0), 0f, "the hash must be a pure function");
                Assert.IsTrue(a >= 0f && a <= 1f);
                Assert.IsTrue(b >= 0f && b <= 1f);
            }
            // Consecutive indices must not walk in a line (a bad hash would make a visible column of motes).
            int increasing = 0;
            for (int i = 0; i < 64; i++)
            {
                if (AtmosphereMoteRules.Hash01(i + 1, 2) > AtmosphereMoteRules.Hash01(i, 2)) increasing++;
            }
            Assert.IsTrue(increasing > 16 && increasing < 48, "the hash should look random across indices");
            Assert.AreNotEqual(AtmosphereMoteRules.Hash01(7, 0), AtmosphereMoteRules.Hash01(7, 1),
                "different channels must not repeat");
        }

        // ================================================================ D. LEVEL 0 + build contract

        [Test]
        public void NewFeaturesStartAtTheDocumentedLevels()
        {
            Assert.AreEqual(5, AtmosphericSkyRules.MinimumLevel, "the dome replaces the LEVEL 3 skybox at LEVEL 5");
            Assert.AreEqual(6, PuddleWetnessRules.MinimumLevel, "standing water is a LEVEL 6 feature");
            Assert.AreEqual(6, AtmosphereMoteRules.MinimumLevel, "floating matter is a LEVEL 6 feature");
            Assert.AreEqual(VisualFidelity.MaxLevel, 9);
            Assert.GreaterOrEqual(AtmosphericSkyRules.MinimumLevel, 5);
            Assert.LessOrEqual(AtmosphereMoteRules.MinimumLevel, VisualFidelity.MaxLevel);
        }

        [Test]
        public void NewShadersArePinnedAndConsumeTheNewGlobals()
        {
            CollectionAssert.Contains(RuntimeShaderCatalog.Pinned, RuntimeShaderCatalog.Sky);
            string viewSource = File.ReadAllText(Path.Combine(RepoRoot(), "Assets", "Wayfinder", "Scripts",
                "Presentation", "VisualFidelity", "AtmosphericSkyView.cs"));
            StringAssert.Contains("ShaderName = \"" + RuntimeShaderCatalog.Sky + "\"", viewSource,
                "the view must resolve the name the catalog pins, or an Android build strips the dome");

            string root = RepoRoot();
            string skyPath = Path.Combine(root, "Assets", "Wayfinder", "Shaders", "WayfinderSky.shader");
            Assert.IsTrue(File.Exists(skyPath), "the sky shader asset must exist");
            string sky = File.ReadAllText(skyPath);
            StringAssert.Contains("Shader \"" + RuntimeShaderCatalog.Sky + "\"", sky);
            foreach (var global in new[]
                     {
                         "_WayfinderSkyZenith", "_WayfinderSkyHorizon", "_WayfinderSkyGround",
                         "_WayfinderSunDirection", "_WayfinderSunDiscColor", "_WayfinderCloudCoverage",
                         "_WayfinderCloudDensity", "_WayfinderCloudOffset", "_WayfinderStarVisibility",
                         "_WayfinderMieGlow", "_WayfinderSkyExposure",
                     })
                StringAssert.Contains(global, sky, "the sky shader must consume " + global);
            StringAssert.Contains("multi_compile_instancing", sky, "the dome must stay instancing-capable");

            string ground = File.ReadAllText(Path.Combine(root, "Assets", "Wayfinder", "Shaders",
                "WayfinderGroundLit.shader"));
            StringAssert.Contains("_WayfinderPuddleFill", ground, "the ground must read the puddle depth");
            StringAssert.Contains("_WayfinderRippleIntensity", ground, "the ground must read the ripple envelope");
            StringAssert.Contains("0.92", ground, "the slope gate's threshold must be visible in the shader");
        }

        [Test]
        public void SkyViewNeverOutlivesItsMaterial()
        {
            // The lifecycle rule that keeps editor runs from leaking (KI-056 class): a material created in
            // Awake/BuildMaterial is destroyed in OnDestroy, and the skybox it took over is put back.
            string source = File.ReadAllText(Path.Combine(RepoRoot(), "Assets", "Wayfinder", "Scripts",
                "Presentation", "VisualFidelity", "AtmosphericSkyView.cs"));
            StringAssert.Contains("void OnDestroy()", source);
            StringAssert.Contains("Destroy(_material)", source, "the view must destroy the material it created");
            StringAssert.Contains("ReleaseSkybox()", source, "and hand the skybox back");
            StringAssert.DoesNotContain("Resources.Load", source, "a Resources asset is never destroyed");
        }

        static void AssertFinite(SkyAtmosphere sky)
        {
            Assert.IsTrue(IsFinite(sky.ZenithColor.R) && IsFinite(sky.ZenithColor.G) && IsFinite(sky.ZenithColor.B));
            Assert.IsTrue(IsFinite(sky.HorizonColor.R) && IsFinite(sky.HorizonColor.G) && IsFinite(sky.HorizonColor.B));
            Assert.IsTrue(IsFinite(sky.GroundHazeColor.R) && IsFinite(sky.GroundHazeColor.G));
            Assert.IsTrue(IsFinite(sky.SunDiscColor.R) && IsFinite(sky.SunDiscColor.G) && IsFinite(sky.SunDiscColor.B));
            Assert.IsTrue(IsFinite(sky.SunElevationDeg));
            Assert.IsTrue(sky.ZenithColor.MaxChannel < 4f, "no channel may blow up; the shader clamps exposure");
            Assert.IsTrue(sky.HorizonColor.MaxChannel < 4f);
        }

        static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        static string RepoRoot()
        {
#if UNITY_5_3_OR_NEWER
            string content = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "Wayfinder", "Content"));
            return Path.GetFullPath(Path.Combine(content, "..", "..", ".."));
#else
            foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            {
                var dir = new DirectoryInfo(start);
                while (dir != null)
                {
                    if (Directory.Exists(Path.Combine(dir.FullName, "Assets", "Wayfinder", "Content")))
                        return dir.FullName;
                    dir = dir.Parent;
                }
            }
            throw new DirectoryNotFoundException("repository root (Assets/Wayfinder/Content) not found");
#endif
        }
    }
}
