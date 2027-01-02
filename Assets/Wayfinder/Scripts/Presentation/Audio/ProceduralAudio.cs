using System;
using UnityEngine;
using Wayfinder.Core;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Placeholder sound synthesis (ISS-030). Until licensed WAV/OGG assets exist, every
    /// audio source in the game plays a deterministic procedural clip instead of silence:
    /// an engine hum, filtered noise for tyres/wind/rain, a short click for the winch and
    /// a tone for UI. They are documented as placeholders in <c>Docs/ASSET_MANIFEST.csv</c>
    /// and replaced 1:1 by real clips without touching gameplay code.
    ///
    /// Everything is generated in <c>Awake</c>/<c>Start</c> (never in a field initializer —
    /// KI-056), uses a fixed seed so the same clip is produced every run (which is also why
    /// the tests can assert on durations and sample counts), and costs a few hundred
    /// kilobytes of memory at most.
    /// </summary>
    public static class ProceduralAudio
    {
        public const int SampleRate = 22050;

        /// <summary>Engine hum: a firing pulse plus two harmonics, so it has a "cylinder" character.</summary>
        public static AudioClip EngineHum(string name = "engine_hum")
        {
            const float seconds = 1.0f;
            int samples = Mathf.RoundToInt(SampleRate * seconds);
            var data = new float[samples];
            // 60 Hz firing rate is a plausible 4-cylinder idle-ish throb at this pitch.
            const float fundamental = 60f;
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)SampleRate;
                float pulse = Mathf.Sin(2f * Mathf.PI * fundamental * t);
                float second = 0.45f * Mathf.Sin(2f * Mathf.PI * fundamental * 2f * t);
                float third = 0.2f * Mathf.Sin(2f * Mathf.PI * fundamental * 3f * t);
                // Slight amplitude wobble so the loop is not a pure tone.
                float wobble = 0.85f + 0.15f * Mathf.Sin(2f * Mathf.PI * 2.5f * t);
                data[i] = 0.32f * (pulse + second + third) * wobble;
            }
            return FromSamples(name, data);
        }

        /// <summary>Looping filtered noise: tyres on gravel/mud, wind, rain — one generator, different tone.</summary>
        public static AudioClip Noise(string name, float cutoff01 = 0.5f, float seconds = 1.0f, uint seed = 12345u)
        {
            int samples = Mathf.RoundToInt(SampleRate * Mathf.Max(0.05f, seconds));
            var data = new float[samples];
            var random = new System.Random(unchecked((int)seed));
            // One-pole low-pass: cutoff01 0 = very dark rumble, 1 = bright hiss.
            float alpha = Mathf.Clamp(0.02f + 0.9f * cutoff01, 0.02f, 0.95f);
            float state = 0f;
            for (int i = 0; i < samples; i++)
            {
                float white = (float)(random.NextDouble() * 2.0 - 1.0);
                state += alpha * (white - state);
                data[i] = state * 1.6f;
            }
            // Fade the seam so the loop does not click.
            FadeSeam(data, Mathf.Min(256, samples / 8));
            return FromSamples(name, data);
        }

        /// <summary>Short ratchet click for the winch (one-shots, pitch-spread by the caller).</summary>
        public static AudioClip Click(string name = "winch_click", float seconds = 0.05f)
        {
            int samples = Mathf.RoundToInt(SampleRate * Mathf.Max(0.01f, seconds));
            var data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)samples;
                float envelope = Mathf.Exp(-18f * t);
                data[i] = 0.6f * envelope * Mathf.Sin(2f * Mathf.PI * 1400f * (i / (float)SampleRate));
            }
            return FromSamples(name, data);
        }

        /// <summary>A short UI tone: two-note confirm, used for taps that change state.</summary>
        public static AudioClip UiTone(string name = "ui_tone", float seconds = 0.12f)
        {
            int samples = Mathf.RoundToInt(SampleRate * Mathf.Max(0.02f, seconds));
            var data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)samples;
                float envelope = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t * 1.4f)) * Mathf.Exp(-3f * t);
                float freq = t < 0.5f ? 660f : 880f;
                data[i] = 0.28f * envelope * Mathf.Sin(2f * Mathf.PI * freq * (i / (float)SampleRate));
            }
            return FromSamples(name, data);
        }

        /// <summary>Wraps raw samples into a clip. Streaming is off: these are short loops.</summary>
        public static AudioClip FromSamples(string name, float[] data)
        {
            if (data == null || data.Length == 0) throw new ArgumentException("samples required", nameof(data));
            for (int i = 0; i < data.Length; i++) data[i] = Mathf.Clamp(data[i], -1f, 1f);
            var clip = AudioClip.Create(name, data.Length, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>
        /// Stops a source and destroys the clip it was holding (REM-001).
        ///
        /// <see cref="AudioClip.Create"/> makes a native object; Unity does not collect it when a
        /// scene unloads, so a view that builds its clips in <c>Awake</c> must release them in
        /// <c>OnDestroy</c> or every Title -> VerticalSlice -> WorldShell round trip leaks audio
        /// memory on the device. The clip is detached from the source before it is destroyed so a
        /// late callback cannot read a destroyed object.
        /// </summary>
        public static void ReleaseSource(AudioSource source)
        {
            if (source == null) return;
            source.Stop();
            var clip = source.clip;
            source.clip = null;
            if (clip != null) UnityEngine.Object.Destroy(clip);
        }

        /// <summary>
        /// Frees a specific clip that a source used to hold (Phase G1). The tyre loop swaps clips by surface,
        /// so the old clip must be released even though the source keeps playing with a new one.
        /// </summary>
        public static void ReleaseSource(AudioSource source, AudioClip clip)
        {
            if (clip == null) return;
            if (source != null && source.clip == clip) source.clip = null;
            UnityEngine.Object.Destroy(clip);
        }

        static void FadeSeam(float[] data, int fadeSamples)
        {
            if (fadeSamples <= 0) return;
            int n = Mathf.Min(fadeSamples, data.Length / 2);
            for (int i = 0; i < n; i++)
            {
                float gain = i / (float)n;
                data[i] *= gain;
                data[data.Length - 1 - i] *= gain;
            }
        }

        // ---------------------------------------------------------------------------------------
        // Phase M5 Batch 2, Fallback C1: the ten slots no CC0 clip matched (see
        // Docs/ASSET_MANIFEST.csv "reason" column) get a better placeholder than one-pole noise:
        // per-biome spectral shaping, granular gravel, a squelching mud loop, a winch ratchet and a
        // warm triad. Every generator is deterministic (fixed seed), returns plain float[] so the
        // edit-mode tests can assert on the samples without an AudioSource, and ends through
        // <see cref="LoopSeamBlend"/> so a looping clip does not tick at the seam.
        // ---------------------------------------------------------------------------------------

        /// <summary>Fade length used by every looping bed/tyre clip, in seconds.</summary>
        public const float LoopSeamSeconds = 0.2f;

        /// <summary>Per-biome ambience bed as samples (mono, <see cref="SampleRate"/>).</summary>
        public static float[] BedSamples(AmbientBed bed, float seconds = 2.0f)
        {
            int n = Mathf.RoundToInt(SampleRate * Mathf.Max(0.6f, seconds));
            uint seed = (uint)(7919 * (1 + (int)bed) + 17);
            float[] data;
            switch (bed)
            {
                case AmbientBed.Forest:
                {
                    // Leaf rustle over a slow canopy swell.
                    var leaves = NoiseBuffer(n, seed);
                    LowPass(leaves, 0.62f);
                    HighPass(leaves, 0.18f);
                    var trunk = Gusts(NoiseBuffer(n, seed + 1), 0.4f, 0.21f, seed + 2);
                    LowPass(trunk, 0.09f);
                    data = Mix(0.62f, leaves, 0.38f, trunk);
                    Flutter(data, 0.07f, 7.3f);
                    break;
                }
                case AmbientBed.Wetlands:
                {
                    // Damp, slow, with water lapping and the odd bullfrog thump.
                    var water = NoiseBuffer(n, seed);
                    LowPass(water, 0.26f);
                    var swell = Gusts(NoiseBuffer(n, seed + 1), 0.45f, 0.13f, seed + 2);
                    LowPass(swell, 0.06f);
                    data = Mix(0.7f, water, 0.3f, swell);
                    Flutter(data, 0.18f, 0.85f);
                    AddBubbles(data, seed + 3, 1.6f, 0.22f, 150f, 70f, 0.05f);
                    break;
                }
                case AmbientBed.Canyon:
                {
                    // Wind-forward: a thin, whistling, gusting draught between rock walls.
                    var wind = NoiseBuffer(n, seed);
                    LowPass(wind, 0.5f);
                    HighPass(wind, 0.24f);
                    data = Gusts(wind, 0.55f, 0.17f, seed + 1);
                    AddWhistle(data, 618f, 0.075f, 0.23f, seed + 2);
                    break;
                }
                case AmbientBed.City:
                {
                    // A low distant hum; deliberately the calmest bed in the set.
                    var traffic = NoiseBuffer(n, seed);
                    LowPass(traffic, 0.07f);
                    data = Gusts(traffic, 0.2f, 0.09f, seed + 1);
                    AddTone(data, 55f, 0.18f, 0f);
                    AddTone(data, 110f, 0.06f, 0.7f);
                    break;
                }
                case AmbientBed.Highlands:
                {
                    // Thin, exposed, stronger gusts than the canyon and no shelter in the low end.
                    var wind = NoiseBuffer(n, seed);
                    LowPass(wind, 0.58f);
                    HighPass(wind, 0.3f);
                    data = Gusts(wind, 0.62f, 0.19f, seed + 1);
                    AddWhistle(data, 942f, 0.05f, 0.31f, seed + 2);
                    break;
                }
                default:
                {
                    // Silence has no bed; a caller that asks anyway gets a quiet neutral room tone
                    // rather than a hard failure (the volume rule keeps it inaudible).
                    var room = NoiseBuffer(n, seed);
                    LowPass(room, 0.08f);
                    data = room;
                    break;
                }
            }

            NormalisePeak(data, 0.5f);
            return LoopSeamBlend(data, Mathf.RoundToInt(SampleRate * LoopSeamSeconds));
        }

        /// <summary>A biome ambience bed as a looping clip.</summary>
        public static AudioClip Bed(AmbientBed bed, float seconds = 2.0f) =>
            FromSamples("ambient_" + bed, BedSamples(bed, seconds));

        /// <summary>Rain bed as samples: bright hiss plus sparse droplets.</summary>
        public static float[] RainSamples(float seconds = 2.0f)
        {
            int n = Mathf.RoundToInt(SampleRate * Mathf.Max(0.6f, seconds));
            var data = NoiseBuffer(n, 4242u);
            LowPass(data, 0.72f);
            HighPass(data, 0.42f);
            Flutter(data, 0.12f, 5.1f);
            AddBubbles(data, 99u, 26f, 0.16f, 1500f, 900f, 0.012f);
            NormalisePeak(data, 0.5f);
            return LoopSeamBlend(data, Mathf.RoundToInt(SampleRate * LoopSeamSeconds));
        }

        /// <summary>Rain bed as a looping clip.</summary>
        public static AudioClip RainBed(float seconds = 2.0f) =>
            FromSamples("ambient_rain", RainSamples(seconds));

        /// <summary>
        /// Phase I4: a distant thunder rumble. Brown-ish noise under a low pass, with a slow roll-off swell
        /// and a sub-bass weight so it reads as a front a kilometre away rather than a door slamming. Not
        /// looping: the climate view plays it once per flash, delayed by
        /// <see cref="Wayfinder.World.DynamicClimateRules.ThunderDelayFor(float)"/>'s cousin for doubles.
        /// </summary>
        public static float[] ThunderSamples(float seconds = 2.4f)
        {
            int n = Mathf.RoundToInt(SampleRate * Mathf.Max(1.0f, seconds));
            var data = NoiseBuffer(n, 7717u);
            LowPass(data, 0.06f);      // kill everything above a few hundred Hz: distance eats the treble
            LowPass(data, 0.05f);
            // Envelope: a fast swell, a long rolling decay, and a second smaller roll at 60 % of the tail.
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / n;
                float attack = Mathf.Clamp01(t / 0.06f);
                float decay = Mathf.Exp(-3.2f * t);
                float roll = 0.35f * Mathf.Exp(-6.5f * Mathf.Abs(t - 0.62f));
                data[i] *= (attack * decay + roll) * 0.9f;
            }
            NormalisePeak(data, 0.42f);
            return data;
        }

        /// <summary>Distant thunder as a one-shot clip.</summary>
        public static AudioClip Thunder(float seconds = 2.4f) =>
            FromSamples("climate_thunder", ThunderSamples(seconds));

        /// <summary>
        /// Looping tyre bed for a slot: gravel crunches, mud squelches, sealed road is a smooth
        /// tread howl. These are the C1 placeholders for <c>tire_gravel</c>/<c>tire_mud</c>/<c>tire_asphalt</c>.
        /// </summary>
        public static float[] TyreSamples(string slot, float seconds = 1.0f)
        {
            int n = Mathf.RoundToInt(SampleRate * Mathf.Max(0.3f, seconds));
            uint seed = slot == AudioClipSlots.TyreMud ? 2207u
                : slot == AudioClipSlots.TyreAsphalt ? 3313u
                : 1103u;
            float[] data;
            if (slot == AudioClipSlots.TyreMud)
            {
                // Squelch: dark rolling noise, a slow suction wobble and low bubbles pulling out of the ruts.
                data = NoiseBuffer(n, seed);
                LowPass(data, 0.11f);
                Flutter(data, 0.45f, 4.6f);
                AddBubbles(data, seed + 1, 7f, 0.3f, 150f, 62f, 0.045f);
            }
            else if (slot == AudioClipSlots.TyreAsphalt)
            {
                // Tread howl: a narrow band with a 12 Hz pattern.
                data = NoiseBuffer(n, seed);
                LowPass(data, 0.38f);
                HighPass(data, 0.05f);
                Flutter(data, 0.16f, 12f);
            }
            else
            {
                // Gravel: broad crunch with 55 loose stones a second rolling under the tyre.
                data = NoiseBuffer(n, seed);
                LowPass(data, 0.55f);
                HighPass(data, 0.12f);
                AddGrains(data, seed + 1, 55f, 0.8f, 3f);
            }

            NormalisePeak(data, 0.55f);
            return LoopSeamBlend(data, Mathf.RoundToInt(SampleRate * LoopSeamSeconds / 2f));
        }

        /// <summary>Looping tyre clip for a slot, with the procedural fallback baked in.</summary>
        public static AudioClip TyreLoop(string slot, float seconds = 1.0f) =>
            FromSamples(string.IsNullOrEmpty(slot) ? "tyres" : slot, TyreSamples(slot, seconds));

        /// <summary>
        /// Winch ratchet as samples: eleven pawl clicks over a low motor hum, which is what the
        /// <c>winch_reel</c> slot should sound like while the cable is taken up.
        /// </summary>
        public static float[] WinchSamples(float seconds = 0.6f)
        {
            int n = Mathf.RoundToInt(SampleRate * Mathf.Max(0.1f, seconds));
            var data = new float[n];
            AddTone(data, 92f, 0.12f, 0f);
            var random = new System.Random(5077);
            float clicksPerSecond = 11f;
            int count = Mathf.Max(1, Mathf.RoundToInt(clicksPerSecond * seconds));
            for (int c = 0; c < count; c++)
            {
                int start = Mathf.RoundToInt(n * (c + 0.5f) / count);
                // Alternate the two pawl pitches so the ratchet does not sound like a metronome.
                float freq = c % 2 == 0 ? 1480f : 1860f;
                int length = Mathf.Min(n - start, Mathf.RoundToInt(SampleRate * 0.035f));
                for (int i = 0; i < length; i++)
                {
                    float t = i / (float)SampleRate;
                    float envelope = Mathf.Exp(-90f * t);
                    float transient = (float)(random.NextDouble() * 2.0 - 1.0) * 0.25f;
                    data[start + i] += envelope * (0.5f * Mathf.Sin(2f * Mathf.PI * freq * t) + transient);
                }
            }
            NormalisePeak(data, 0.6f);
            return data;
        }

        /// <summary>Winch ratchet as a one-shot clip.</summary>
        public static AudioClip WinchRatchet(float seconds = 0.6f) =>
            FromSamples(AudioClipSlots.WinchReel, WinchSamples(seconds));

        /// <summary>
        /// Warm triad as samples: a soft C major arpeggio (C4-E4-G4-C5) for the
        /// <c>contract_complete</c> slot when no shipped clip covers it.
        /// </summary>
        public static float[] TriadSamples(float seconds = 0.9f)
        {
            int n = Mathf.RoundToInt(SampleRate * Mathf.Max(0.2f, seconds));
            var data = new float[n];
            float[] steps = { 261.63f, 329.63f, 392.00f, 523.25f };
            int stride = Mathf.Max(1, n / 8);
            for (int s = 0; s < steps.Length; s++)
            {
                int start = s * stride;
                for (int i = 0; start + i < n; i++)
                {
                    float t = i / (float)SampleRate;
                    float attack = Mathf.Clamp01(t / 0.008f);
                    float envelope = attack * Mathf.Exp(-2.6f * t);
                    float tone = Mathf.Sin(2f * Mathf.PI * steps[s] * t)
                                 + 0.35f * Mathf.Sin(2f * Mathf.PI * steps[s] * 2f * t)
                                 + 0.12f * Mathf.Sin(2f * Mathf.PI * steps[s] * 3f * t);
                    data[start + i] += 0.22f * envelope * tone;
                }
            }
            NormalisePeak(data, 0.45f);
            return data;
        }

        /// <summary>Warm triad as a one-shot clip.</summary>
        public static AudioClip WarmTriad(float seconds = 0.9f) =>
            FromSamples(AudioClipSlots.ContractComplete, TriadSamples(seconds));

        /// <summary>
        /// Warm dual-tone air horn for the <c>horn</c> slot (Phase H3): two slightly detuned reed tones (a fifth
        /// apart) through a fast attack and a slow release, with a breathy noise floor so it reads as air rather
        /// than as a pair of sine waves. <paramref name="seconds"/> is the length the player holds the button.
        /// </summary>
        public static float[] HornSamples(float seconds = 0.6f)
        {
            int n = Mathf.RoundToInt(SampleRate * Mathf.Max(0.1f, seconds));
            var data = new float[n];
            float[] reeds = { 392.00f, 466.16f };   // G4 + Bb4: a major third, which is what an air horn sounds like
            var random = new System.Random(8123);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                // 12 ms attack, then a slow exponential release that ends the clip rather than cutting it.
                float attack = Mathf.Clamp01(t / 0.012f);
                float release = Mathf.Clamp01((n - i) / (SampleRate * 0.12f));
                float envelope = attack * release;
                float tone = 0f;
                for (int r = 0; r < reeds.Length; r++)
                {
                    tone += Mathf.Sin(2f * Mathf.PI * reeds[r] * t)
                            + 0.22f * Mathf.Sin(2f * Mathf.PI * reeds[r] * 2f * t)
                            + 0.08f * Mathf.Sin(2f * Mathf.PI * reeds[r] * 3f * t);
                }
                float breath = (float)(random.NextDouble() * 2.0 - 1.0) * 0.06f;
                data[i] = envelope * (0.42f * tone / reeds.Length + breath);
            }
            NormalisePeak(data, 0.7f);
            return data;
        }

        /// <summary>Air horn as a one-shot clip.</summary>
        public static AudioClip AirHorn(float seconds = 0.6f) =>
            FromSamples(AudioClipSlots.Horn, HornSamples(seconds));

        /// <summary>
        /// Seam-matched loop crossfade. The last <paramref name="fadeSamples"/> samples are mixed into
        /// the head and the array is shortened by that amount, so the resulting clip's end runs
        /// continuously into its own start. The fade starts on the zero crossing nearest the intended
        /// splice point, so the crossfade cannot beat against itself, and every loop play uses the
        /// original signal's continuity at one end and this blend at the other.
        /// </summary>
        public static float[] LoopSeamBlend(float[] data, int fadeSamples)
        {
            if (data == null || data.Length < 16) return data;
            int fade = Mathf.Clamp(fadeSamples, 8, data.Length / 4);
            int splice = NearestZeroCrossing(data, data.Length - fade, fade / 2);
            splice = Mathf.Clamp(splice, fade, data.Length - fade);
            int length = splice;
            var looped = new float[length];
            Array.Copy(data, looped, length);
            for (int i = 0; i < fade; i++)
            {
                // Raised-cosine weights: 0 at the splice (all tail) to 1 at the end of the fade (all head).
                float w = 0.5f - 0.5f * Mathf.Cos(Mathf.PI * i / (fade - 1f));
                looped[i] = data[i] * w + data[splice + i] * (1f - w);
            }
            return looped;
        }

        /// <summary>
        /// How big the jump at the loop seam is, in units of the clip's own average sample-to-sample
        /// step. A seamless loop stays near 1; a clipped (ticking) loop is many times larger.
        /// </summary>
        public static float SeamJumpRatio(float[] data)
        {
            if (data == null || data.Length < 4) return 0f;
            float step = 0f;
            for (int i = 1; i < data.Length; i++) step += Mathf.Abs(data[i] - data[i - 1]);
            step /= data.Length - 1;
            if (step <= 1e-9f) return 0f;
            return Mathf.Abs(data[0] - data[data.Length - 1]) / step;
        }

        /// <summary>Root-mean-square of a buffer; the tests use it to prove a clip is audible.</summary>
        public static float Rms(float[] data)
        {
            if (data == null || data.Length == 0) return 0f;
            float sum = 0f;
            for (int i = 0; i < data.Length; i++) sum += data[i] * data[i];
            return Mathf.Sqrt(sum / data.Length);
        }

        static float[] NoiseBuffer(int samples, uint seed)
        {
            var random = new System.Random(unchecked((int)seed));
            var data = new float[samples];
            for (int i = 0; i < samples; i++) data[i] = (float)(random.NextDouble() * 2.0 - 1.0);
            return data;
        }

        /// <summary>One-pole low pass, in place. cutoff01 0 = dark rumble, 1 = barely filtered.</summary>
        static void LowPass(float[] data, float cutoff01)
        {
            float alpha = Mathf.Clamp(0.02f + 0.9f * cutoff01, 0.02f, 0.95f);
            float state = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                state += alpha * (data[i] - state);
                data[i] = state;
            }
        }

        /// <summary>One-pole high pass, in place: removes the DC/rumble a low-passed noise keeps.</summary>
        static void HighPass(float[] data, float cutoff01)
        {
            float alpha = Mathf.Clamp(0.02f + 0.9f * cutoff01, 0.02f, 0.95f);
            float state = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                state += alpha * (data[i] - state);
                data[i] -= state;
            }
        }

        static float[] Mix(float a, float[] x, float b, float[] y)
        {
            int n = Mathf.Min(x.Length, y.Length);
            var mixed = new float[n];
            for (int i = 0; i < n; i++) mixed[i] = a * x[i] + b * y[i];
            return mixed;
        }

        /// <summary>Slow random swell: what makes wind and water sound like wind and water.</summary>
        static float[] Gusts(float[] data, float depth, float rateHz, uint seed)
        {
            var random = new System.Random(unchecked((int)seed));
            float phase = (float)(random.NextDouble() * Math.PI * 2.0);
            // Two detuned swells so the gust cycle is not an obvious periodic LFO.
            float second = 1.7f * rateHz;
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)SampleRate;
                float lfo = 0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * rateHz * t + phase);
                lfo += 0.25f * Mathf.Sin(2f * Mathf.PI * second * t + phase * 0.5f);
                data[i] *= 1f - depth + depth * Mathf.Clamp01(lfo);
            }
            return data;
        }

        /// <summary>Fast amplitude wobble: leaf flutter, water lap, tread pattern.</summary>
        static void Flutter(float[] data, float depth, float rateHz)
        {
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)SampleRate;
                data[i] *= 1f - depth + depth * (0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * rateHz * t));
            }
        }

        /// <summary>A faint whistle riding on a wind bed (canyon and highlands).</summary>
        static void AddWhistle(float[] data, float freq, float amplitude, float rateHz, uint seed)
        {
            var random = new System.Random(unchecked((int)seed));
            float phase = (float)(random.NextDouble() * Mathf.PI * 2.0);
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)SampleRate;
                float swell = 0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * rateHz * t + phase);
                data[i] += amplitude * swell * Mathf.Sin(2f * Mathf.PI * freq * t);
            }
        }

        static void AddTone(float[] data, float freq, float amplitude, float phaseOffset)
        {
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)SampleRate;
                data[i] += amplitude * Mathf.Sin(2f * Mathf.PI * freq * t + phaseOffset);
            }
        }

        /// <summary>Loose stones / water droplets: short noise grains at a fixed average rate.</summary>
        static void AddGrains(float[] data, uint seed, float perSecond, float gain, float grainMs)
        {
            var random = new System.Random(unchecked((int)seed));
            int grain = Mathf.Max(8, Mathf.RoundToInt(SampleRate * grainMs / 1000f));
            int count = Mathf.RoundToInt(perSecond * data.Length / (float)SampleRate);
            for (int g = 0; g < count; g++)
            {
                int start = random.Next(0, Mathf.Max(1, data.Length - grain));
                float sign = random.Next(2) == 0 ? 1f : -1f;
                for (int i = 0; i < grain; i++)
                {
                    float envelope = Mathf.Exp(-6f * i / (float)grain);
                    data[start + i] += gain * sign * envelope * (float)(random.NextDouble() * 2.0 - 1.0);
                }
            }
        }

        /// <summary>Low bubbles pulling out of mud, or droplets in rain: a short downward sweep.</summary>
        static void AddBubbles(float[] data, uint seed, float perSecond, float gain,
            float startHz, float endHz, float seconds)
        {
            var random = new System.Random(unchecked((int)seed));
            int length = Mathf.Max(16, Mathf.RoundToInt(SampleRate * seconds));
            int count = Mathf.RoundToInt(perSecond * data.Length / (float)SampleRate);
            for (int b = 0; b < count; b++)
            {
                int start = random.Next(0, Mathf.Max(1, data.Length - length));
                float phase = 0f;
                for (int i = 0; i < length; i++)
                {
                    float u = i / (float)length;
                    float freq = Mathf.Lerp(startHz, endHz, u);
                    phase += 2f * Mathf.PI * freq / SampleRate;
                    float envelope = Mathf.Sin(Mathf.PI * u) * (1f - u);
                    data[start + i] += gain * envelope * Mathf.Sin(phase);
                }
            }
        }

        /// <summary>Picks the zero crossing closest to <paramref name="centre"/>, clamped to the buffer.</summary>
        static int NearestZeroCrossing(float[] data, int centre, int radius)
        {
            int lo = Mathf.Clamp(centre - Mathf.Max(1, radius), 1, data.Length - 1);
            int hi = Mathf.Clamp(centre + Mathf.Max(1, radius), lo, data.Length - 1);
            int best = Mathf.Clamp(centre, lo, hi);
            float bestDistance = float.MaxValue;
            for (int i = lo; i <= hi; i++)
            {
                bool crosses = (data[i - 1] <= 0f && data[i] > 0f) || (data[i - 1] >= 0f && data[i] < 0f);
                if (!crosses) continue;
                float distance = Mathf.Abs(i - centre);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = i;
                }
            }
            return best;
        }

        static void NormalisePeak(float[] data, float peak)
        {
            float max = 0f;
            for (int i = 0; i < data.Length; i++) max = Mathf.Max(max, Mathf.Abs(data[i]));
            if (max <= 1e-6f) return;
            float gain = peak / max;
            for (int i = 0; i < data.Length; i++) data[i] *= gain;
        }
    }
}
