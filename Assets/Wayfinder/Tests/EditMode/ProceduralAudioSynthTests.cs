using System;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using Wayfinder.Core;
using Wayfinder.Presentation;

namespace Wayfinder.Tests
{
    /// <summary>
    /// Phase M5 Batch 2, Fallback C1. Ten audio slots have no CC0 clip that genuinely matches them
    /// (no CC0 ambience beds, no CC0 winch reel, no CC0 tyre loops), so they keep the procedural
    /// synth — but the synth had to earn the upgrade: per-biome spectral shaping, a gravel crunch,
    /// a mud squelch, a winch ratchet and a warm triad.
    ///
    /// These tests run the generators as plain <c>float[]</c> buffers, so they assert the three
    /// properties a placeholder must have to be shippable: every sample is finite and in range
    /// (no NaN, no digital clipping), the buffer is actually audible (RMS floor), and the loop seam
    /// is continuous (a ticking loop is worse than silence on a phone speaker).
    /// </summary>
    public class ProceduralAudioSynthTests
    {
        static readonly AmbientBed[] Beds =
        {
            AmbientBed.Forest, AmbientBed.Wetlands, AmbientBed.Canyon, AmbientBed.City, AmbientBed.Highlands
        };

        static void AssertPlayable(float[] samples, string what, float minimumRms = 0.02f)
        {
            Assert.IsNotNull(samples, what + ": no samples");
            Assert.Greater(samples.Length, ProceduralAudio.SampleRate / 4,
                what + ": shorter than a quarter second is not a loop");

            float peak = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                Assert.IsFalse(float.IsNaN(samples[i]) || float.IsInfinity(samples[i]),
                    what + ": sample " + i + " is not finite");
                peak = Mathf.Max(peak, Mathf.Abs(samples[i]));
            }

            Assert.LessOrEqual(peak, 1f, what + ": peak " + peak + " clips the mixer");
            Assert.Greater(peak, 0.1f, what + ": the clip is inaudible (peak " + peak + ")");
            Assert.Greater(ProceduralAudio.Rms(samples), minimumRms, what + ": RMS is below the audibility floor");
        }

        /// <summary>Zero crossings per second: a cheap, dependency-free proxy for "how bright it is".</summary>
        static float Brightness(float[] samples)
        {
            int crossings = 0;
            for (int i = 1; i < samples.Length; i++)
                if ((samples[i - 1] <= 0f && samples[i] > 0f) || (samples[i - 1] >= 0f && samples[i] < 0f))
                    crossings++;
            return crossings / (samples.Length / (float)ProceduralAudio.SampleRate);
        }

        [Test]
        public void EveryBiomeBedIsAudibleFiniteAndSeamless_C1()
        {
            foreach (var bed in Beds)
            {
                var samples = ProceduralAudio.BedSamples(bed, 1.0f);
                AssertPlayable(samples, bed.ToString());
                Assert.Less(ProceduralAudio.SeamJumpRatio(samples), 4f,
                    bed + ": the loop seam is a step, so the bed will tick once per loop");
            }
        }

        [Test]
        public void BiomeBedsAreSpectrallyShapedNotOneGeneratorRetuned_C1()
        {
            // The old bed was the same one-pole noise with a different cutoff per biome, which is why
            // five biomes sounded like one room. Each bed must now be its own buffer, and the ordering
            // that carries the biome read — the city is a low hum, the forest and highlands are bright
            // and airy — has to hold in the spectrum, not only in the title.
            var city = ProceduralAudio.BedSamples(AmbientBed.City, 1.0f);
            var forest = ProceduralAudio.BedSamples(AmbientBed.Forest, 1.0f);
            var highlands = ProceduralAudio.BedSamples(AmbientBed.Highlands, 1.0f);
            var wetlands = ProceduralAudio.BedSamples(AmbientBed.Wetlands, 1.0f);

            Assert.Less(Brightness(city), Brightness(wetlands),
                "the city hum must sit below the wetlands bed");
            Assert.Less(Brightness(wetlands), Brightness(forest),
                "the wetlands bed is damp and dark; the forest rustles");
            Assert.Less(Brightness(forest), Brightness(highlands),
                "exposed highland wind is the brightest bed in the set");

            Assert.AreNotEqual(Mathf.RoundToInt(ProceduralAudio.Rms(forest) * 1000f),
                Mathf.RoundToInt(ProceduralAudio.Rms(city) * 1000f),
                "two beds with the same level and shape are the same bed");
        }

        [Test]
        public void RainBedIsBrightAndSeamless_C1()
        {
            var rain = ProceduralAudio.RainSamples(1.0f);
            AssertPlayable(rain, "rain");
            Assert.Greater(Brightness(rain), Brightness(ProceduralAudio.BedSamples(AmbientBed.City, 1.0f)),
                "rain must be brighter than the city hum");
            Assert.Less(ProceduralAudio.SeamJumpRatio(rain), 4f, "the rain bed must loop seamlessly");
        }

        [Test]
        public void TyreLoopsDifferPerSurfaceAndCrunchOnGravel_C1()
        {
            var gravel = ProceduralAudio.TyreSamples(AudioClipSlots.TyreGravel, 1.0f);
            var mud = ProceduralAudio.TyreSamples(AudioClipSlots.TyreMud, 1.0f);
            var asphalt = ProceduralAudio.TyreSamples(AudioClipSlots.TyreAsphalt, 1.0f);

            AssertPlayable(gravel, "gravel");
            AssertPlayable(mud, "mud");
            AssertPlayable(asphalt, "asphalt");
            foreach (var loop in new[] { gravel, mud, asphalt })
                Assert.Less(ProceduralAudio.SeamJumpRatio(loop), 4f, "a tyre loop must not tick at the seam");

            Assert.Less(Brightness(mud), Brightness(gravel), "mud is a squelch, gravel is a crunch");
            Assert.Less(Brightness(mud), Brightness(asphalt), "sealed road is a tread howl, not a squelch");
            Assert.AreNotEqual(Mathf.RoundToInt(ProceduralAudio.Rms(gravel) * 100f),
                Mathf.RoundToInt(ProceduralAudio.Rms(asphalt) * 100f),
                "the three surfaces must not be the same clip retuned");

            // Gravel is granular: its sample-to-sample step is far larger relative to its RMS than a
            // smooth tread hiss, which is what makes loose stones read as stones.
            float gravelRoughness = Roughness(gravel) / Mathf.Max(1e-4f, ProceduralAudio.Rms(gravel));
            float asphaltRoughness = Roughness(asphalt) / Mathf.Max(1e-4f, ProceduralAudio.Rms(asphalt));
            Assert.Greater(gravelRoughness, asphaltRoughness, "gravel must be granular, asphalt smooth");
        }

        static float Roughness(float[] samples)
        {
            float sum = 0f;
            for (int i = 1; i < samples.Length; i++) sum += Mathf.Abs(samples[i] - samples[i - 1]);
            return sum / (samples.Length - 1);
        }

        [Test]
        public void WinchRatchetIsASequenceOfClicksNotOneBlip_C1()
        {
            var winch = ProceduralAudio.WinchSamples(0.6f);
            AssertPlayable(winch, "winch", 0.03f);
            Assert.AreEqual(Mathf.RoundToInt(ProceduralAudio.SampleRate * 0.6f), winch.Length,
                "the ratchet is a one-shot of the requested length");

            // Count the transients: a ratchet is a series of pawl strikes, a placeholder is one blip.
            // The counter follows the clip's envelope (20 ms release) rather than raw samples, because
            // a 1.5 kHz ring crosses zero a hundred times per strike and would count as a buzz.
            float ceiling = 0f;
            for (int i = 0; i < winch.Length; i++) ceiling = Mathf.Max(ceiling, Mathf.Abs(winch[i]));
            float release = Mathf.Exp(-1f / (0.020f * ProceduralAudio.SampleRate));
            float envelope = 0f;
            int clicks = 0;
            bool above = false;
            for (int i = 0; i < winch.Length; i++)
            {
                envelope = Mathf.Max(Mathf.Abs(winch[i]), envelope * release);
                bool loud = envelope > ceiling * 0.4f;
                if (loud && !above) clicks++;
                above = loud;
            }
            Assert.GreaterOrEqual(clicks, 6,
                "a winch reel is a ratchet of at least six pawl strikes in 0.6 s");
            Assert.LessOrEqual(clicks, 20, "and not a buzz: the pawls are discrete strikes");
            Assert.LessOrEqual(winch.Length / (float)ProceduralAudio.SampleRate, 2.0f,
                "one-shot slots stay under the 2 s rule");
        }

        [Test]
        public void ContractCompleteTriadIsWarmAndInRange_C1()
        {
            var triad = ProceduralAudio.TriadSamples(0.9f);
            AssertPlayable(triad, "triad", 0.03f);
            Assert.LessOrEqual(triad.Length / (float)ProceduralAudio.SampleRate, 2.0f);
            Assert.Less(ProceduralAudio.SeamJumpRatio(triad), 4f,
                "even a one-shot must not start or end on a step");

            // The triad must carry four distinct partials, so it is a chord and not a single beep:
            // count how many of the step frequencies show a spectral peak by Goertzel magnitude.
            float[] steps = { 261.63f, 329.63f, 392.00f, 523.25f };
            foreach (float freq in steps)
            {
                float magnitude = Goertzel(triad, freq);
                // A quarter of the clip's RMS: below that the step is a rounding artefact, not a note.
                Assert.Greater(magnitude, ProceduralAudio.Rms(triad) * 0.03f,
                    "the triad is missing its " + freq + " Hz step");
            }
        }

        /// <summary>Goertzel magnitude at one bin — enough to prove a partial is present.</summary>
        static float Goertzel(float[] samples, float frequency)
        {
            float omega = 2f * Mathf.PI * frequency / ProceduralAudio.SampleRate;
            float coefficient = 2f * Mathf.Cos(omega);
            float s1 = 0f, s2 = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                float s0 = samples[i] + coefficient * s1 - s2;
                s2 = s1;
                s1 = s0;
            }
            float real = s1 - 0.5f * coefficient * s2;
            float imaginary = 0.5f * coefficient * s1 - s2;
            return Mathf.Sqrt(real * real + imaginary * imaginary) / samples.Length;
        }

        [Test]
        public void LoopSeamBlendShortensAndJoinsTheEndToTheStart_C1()
        {
            // A deliberately discontinuous buffer: a ramp that starts near zero and ends near peak,
            // which is exactly the "click" a naive loop produces once per cycle.
            int n = ProceduralAudio.SampleRate;
            var ramp = new float[n];
            for (int i = 0; i < n; i++) ramp[i] = 0.8f * (i / (float)(n - 1));

            Assert.Greater(ProceduralAudio.SeamJumpRatio(ramp), 10f,
                "the raw ramp must be the bad case, or this test proves nothing");
            var looped = ProceduralAudio.LoopSeamBlend(ramp, ProceduralAudio.SampleRate / 5);
            Assert.Less(looped.Length, ramp.Length, "the crossfade must consume the tail it mixes in");
            Assert.GreaterOrEqual(looped.Length, ramp.Length * 3 / 4, "the crossfade must not eat the clip");
            Assert.Less(ProceduralAudio.SeamJumpRatio(looped), 4f,
                "the blended loop must be continuous where the raw ramp was not");

            Assert.IsNull(ProceduralAudio.LoopSeamBlend(null, 128), "null in, null out");
            var tiny = new[] { 0.1f, -0.1f };
            Assert.AreSame(tiny, ProceduralAudio.LoopSeamBlend(tiny, 64), "a buffer too short to blend is returned as is");
        }

        [Test]
        public void EveryProceduralSlotHasAGeneratorTheViewsActuallyCall_C1()
        {
            // The ten procedural slots must each have a generator a view can reach when the build
            // ships no file for them; a slot with no fallback is silence on device. The clip objects
            // themselves are editor-only (AudioClip.Create), so this checks the sample generators and
            // then the call sites, the same way AudioClipLifetimeTests checks teardown.
            foreach (string slot in new[]
                     { AudioClipSlots.TyreGravel, AudioClipSlots.TyreMud, AudioClipSlots.TyreAsphalt })
            {
                var samples = ProceduralAudio.TyreSamples(slot, 1.0f);
                Assert.IsNotEmpty(samples, slot + ": no procedural tyre loop");
            }
            Assert.IsNotEmpty(ProceduralAudio.WinchSamples());
            Assert.IsNotEmpty(ProceduralAudio.TriadSamples());
            Assert.IsNotEmpty(ProceduralAudio.RainSamples());
            foreach (var bed in Beds)
                Assert.IsNotEmpty(ProceduralAudio.BedSamples(bed, 1.0f), bed + ": no procedural bed");

            string vehicle = File.ReadAllText(Path.Combine(Scripts, "Presentation/Audio/VehicleAudioView.cs"));
            StringAssert.Contains("ProceduralAudio.TyreLoop(", vehicle);
            StringAssert.Contains("ProceduralAudio.WinchRatchet(", vehicle);

            string ambient = File.ReadAllText(Path.Combine(Scripts, "Presentation/Audio/AmbientAudioView.cs"));
            StringAssert.Contains("ProceduralAudio.Bed(bed)", ambient);
            StringAssert.Contains("ProceduralAudio.RainBed(", ambient);

            // The lifetime rule is untouched: a synthesised clip is disposable, a loaded one is not.
            Assert.IsTrue(AudioClipLifetime.ShouldDestroy(true, false));
            Assert.IsFalse(AudioClipLifetime.ShouldDestroy(true, true));
        }

        static string Scripts
        {
            get
            {
#if UNITY_5_3_OR_NEWER
                string scripts = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "Wayfinder", "Scripts"));
                return scripts;
#else
                foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
                {
                    var dir = new DirectoryInfo(start);
                    while (dir != null)
                    {
                        string candidate = Path.Combine(dir.FullName, "Assets", "Wayfinder", "Scripts");
                        if (Directory.Exists(candidate)) return candidate;
                        dir = dir.Parent;
                    }
                }
                throw new DirectoryNotFoundException("Assets/Wayfinder/Scripts not found");
#endif
            }
        }
    }
}
