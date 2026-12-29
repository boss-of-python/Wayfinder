using NUnit.Framework;
using Wayfinder.Core;

namespace Wayfinder.Tests
{
    /// <summary>
    /// ISS-030's engine-free half: the numbers that drive every audio source. These are the
    /// only audio claims that can be verified without listening, so they are the only ones
    /// the project makes — nothing here says anything sounds good.
    /// </summary>
    public class AudioTelemetryTests
    {
        [Test]
        public void EnginePitchAndVolumeRiseWithRevAndThrottleWithinBounds()
        {
            var idle = AudioTelemetryRules.Engine(AudioTelemetryRules.IdleRpm, 0f);
            var cruise = AudioTelemetryRules.Engine(2500f, 0.5f);
            var redline = AudioTelemetryRules.Engine(AudioTelemetryRules.RedlineRpm, 1f);

            Assert.Less(idle.Pitch, cruise.Pitch);
            Assert.Less(cruise.Pitch, redline.Pitch);
            Assert.Less(idle.Volume, cruise.Volume);
            Assert.Less(cruise.Volume, redline.Volume);

            foreach (var mix in new[] { idle, cruise, redline })
            {
                Assert.GreaterOrEqual(mix.Pitch, AudioTelemetryRules.MinEnginePitch);
                Assert.LessOrEqual(mix.Pitch, AudioTelemetryRules.MaxEnginePitch + 0.06f + 0.001f);
                Assert.GreaterOrEqual(mix.Volume, 0f);
                Assert.LessOrEqual(mix.Volume, 1f);
            }

            // Above the redline and below idle the mix must clamp, not run away.
            var over = AudioTelemetryRules.Engine(99999f, 5f);
            Assert.LessOrEqual(over.Volume, 1f);
            var under = AudioTelemetryRules.Engine(-100f, -5f);
            Assert.GreaterOrEqual(under.Volume, 0f);
        }

        [Test]
        public void EveryPhysicsSurfaceMapsToAnAudioSurfaceClass()
        {
            foreach (SurfaceType surface in System.Enum.GetValues(typeof(SurfaceType)))
            {
                var cls = AudioTelemetryRules.Classify(surface);
                Assert.IsTrue(System.Enum.IsDefined(typeof(AudioSurfaceClass), cls),
                    surface + " must map to a known audio class");
            }
            Assert.AreEqual(AudioSurfaceClass.Gravel, AudioTelemetryRules.Classify(SurfaceType.Gravel));
            Assert.AreEqual(AudioSurfaceClass.Mud, AudioTelemetryRules.Classify(SurfaceType.DeepMud));
            Assert.AreEqual(AudioSurfaceClass.Asphalt, AudioTelemetryRules.Classify(SurfaceType.BrokenAsphalt));
        }

        [Test]
        public void TyreNoiseGrowsWithSpeedAndDiffersBySurface()
        {
            var still = AudioTelemetryRules.Tyre(AudioSurfaceClass.Gravel, 0f);
            var slow = AudioTelemetryRules.Tyre(AudioSurfaceClass.Gravel, 20f);
            var fast = AudioTelemetryRules.Tyre(AudioSurfaceClass.Gravel, 90f);
            Assert.AreEqual(0f, still.Volume, 0.0001f, "a parked car has silent tyres");
            Assert.Less(slow.Volume, fast.Volume);
            Assert.LessOrEqual(fast.Volume, 1f);

            var asphalt = AudioTelemetryRules.Tyre(AudioSurfaceClass.Asphalt, 50f);
            var gravel = AudioTelemetryRules.Tyre(AudioSurfaceClass.Gravel, 50f);
            var ice = AudioTelemetryRules.Tyre(AudioSurfaceClass.Ice, 50f);
            Assert.Less(asphalt.Volume, gravel.Volume, "gravel is the noisy surface");
            Assert.Less(ice.Volume, asphalt.Volume, "ice is the quiet one");
        }

        [Test]
        public void SuspensionImpactNeedsASharpStepAndSomeSpeed()
        {
            Assert.IsFalse(AudioTelemetryRules.SuspensionImpact(0.20f, 0.21f, 40f), "slow compression is not an impact");
            Assert.IsTrue(AudioTelemetryRules.SuspensionImpact(0.05f, 0.25f, 40f), "a 0.2 step at speed is");
            Assert.IsFalse(AudioTelemetryRules.SuspensionImpact(0.05f, 0.25f, 1f), "creeping over a rock is silent");
            Assert.Greater(AudioTelemetryRules.ImpactVolume(0.2f, 50f), AudioTelemetryRules.ImpactVolume(0.1f, 50f));
        }

        [Test]
        public void WinchClicksAccelerateWithTension()
        {
            float slack = AudioTelemetryRules.WinchClickRate(0f);
            float loaded = AudioTelemetryRules.WinchClickRate(0.5f);
            float max = AudioTelemetryRules.WinchClickRate(1f);
            Assert.Less(slack, loaded);
            Assert.Less(loaded, max);
            Assert.Greater(slack, 0f);
            Assert.LessOrEqual(max, 25f);
            // Out-of-range tension clamps instead of producing a negative or silly rate.
            Assert.AreEqual(max, AudioTelemetryRules.WinchClickRate(4f), 0.001f);
        }

        [Test]
        public void BiomeBedsAndRain()
        {
            Assert.AreEqual(AmbientBed.Forest, AudioTelemetryRules.BedForBiome("forest"));
            Assert.AreEqual(AmbientBed.Wetlands, AudioTelemetryRules.BedForBiome(" Wetlands "));
            Assert.AreEqual(AmbientBed.Highlands, AudioTelemetryRules.BedForBiome("highlands"));
            Assert.AreEqual(AmbientBed.Silence, AudioTelemetryRules.BedForBiome(""));
            Assert.AreEqual(AmbientBed.Forest, AudioTelemetryRules.BedForBiome("unknown-biome"));

            Assert.AreEqual(0f, AudioTelemetryRules.BedVolume(AmbientBed.Silence, 1f, 1f), 0.0001f);
            float dry = AudioTelemetryRules.BedVolume(AmbientBed.Forest, 0f, 0f);
            float windy = AudioTelemetryRules.BedVolume(AmbientBed.Forest, 1f, 0f);
            float raining = AudioTelemetryRules.BedVolume(AmbientBed.Forest, 0f, 1f);
            Assert.Less(dry, windy, "wind raises the bed");
            Assert.Greater(raining, windy, "rain takes the bed over rather than stacking");
            Assert.LessOrEqual(raining, 1f);
            Assert.AreEqual(0f, AudioTelemetryRules.RainBedVolume(0f), 0.0001f);
            Assert.Greater(AudioTelemetryRules.RainBedVolume(1f), 0.5f);
        }

        [Test]
        public void SettingsMultiplyAndMutingIsExactlyZero()
        {
            Assert.AreEqual(0.5f, AudioTelemetryRules.Gain(1f, 0.5f), 0.0001f);
            Assert.AreEqual(0.25f, AudioTelemetryRules.Gain(0.5f, 0.5f), 0.0001f);
            Assert.AreEqual(0.1f, AudioTelemetryRules.Gain(1f, 0.5f, 0.2f), 0.0001f);

            Assert.IsTrue(AudioTelemetryRules.IsMuted(0f, 1f), "master zero mutes everything");
            Assert.IsTrue(AudioTelemetryRules.IsMuted(1f, 0f), "bus zero mutes that bus");
            Assert.IsFalse(AudioTelemetryRules.IsMuted(1f, 0.01f));

            // The four sliders are independent: no combination can exceed 1.
            foreach (var master in new[] { 0f, 0.3f, 1f, 2f, -1f })
                foreach (var bus in new[] { 0f, 0.6f, 1f, 3f })
                    Assert.LessOrEqual(AudioTelemetryRules.Gain(master, bus), 1f);

            Assert.AreEqual(-80f, AudioTelemetryRules.ToDecibels(0f), 0.001f);
            Assert.AreEqual(0f, AudioTelemetryRules.ToDecibels(1f), 0.001f);
            Assert.Less(AudioTelemetryRules.ToDecibels(0.5f), 0f);
        }

        [Test]
        public void SettingsFileCarriesTheFourBusesAndDefaultsAreAudible()
        {
            var settings = new Wayfinder.Persistence.SettingsFile();
            Assert.AreEqual(1f, settings.masterVolume, 0.0001f);
            Assert.AreEqual(0.8f, settings.ambientVolume, 0.0001f);
            Assert.AreEqual(0.9f, settings.uiVolume, 0.0001f);
            Assert.AreEqual(1f, settings.sfxVolume, 0.0001f);
            Assert.IsFalse(AudioTelemetryRules.IsMuted(settings.masterVolume, settings.sfxVolume),
                "a fresh settings file must not be silent");
            Assert.IsFalse(AudioTelemetryRules.IsMuted(settings.masterVolume, settings.ambientVolume));
        }
    }
}
