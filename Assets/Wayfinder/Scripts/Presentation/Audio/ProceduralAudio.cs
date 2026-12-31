using System;
using UnityEngine;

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
    }
}
