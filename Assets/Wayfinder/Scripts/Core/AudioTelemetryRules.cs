using System;

namespace Wayfinder.Core
{
    /// <summary>Which mix bus a sound belongs to; settings attenuate the buses independently (§19).</summary>
    public enum AudioBus
    {
        Master = 0,
        Sfx = 1,
        Ambient = 2,
        Ui = 3
    }

    /// <summary>How a surface sounds, grouped from the 11 physics <see cref="SurfaceType"/>s.</summary>
    public enum AudioSurfaceClass
    {
        Dirt = 0,
        Gravel = 1,
        Asphalt = 2,
        Mud = 3,
        Water = 4,
        Snow = 5,
        Ice = 6
    }

    /// <summary>The continuous background bed a biome plays (§19 ambient).</summary>
    public enum AmbientBed
    {
        Silence = 0,
        Forest = 1,
        Wetlands = 2,
        Canyon = 3,
        City = 4,
        Highlands = 5,
        Rain = 6
    }

    /// <summary>A pitch/volume pair for one looping source.</summary>
    public readonly struct AudioMix
    {
        public readonly float Pitch;
        public readonly float Volume;
        public AudioMix(float pitch, float volume) { Pitch = pitch; Volume = volume; }
        public override string ToString() => $"pitch {Pitch:0.00} vol {Volume:0.00}";
    }

    /// <summary>
    /// Engine-free audio telemetry (ISS-030): turns driving numbers into the pitch,
    /// volume, click rate and bed levels an <c>AudioSource</c> can consume.
    ///
    /// Nothing here touches Unity, so the whole audio mix is unit-tested headlessly —
    /// which is the only part of audio that can be verified without listening. The
    /// numbers are authored starting points for the owner's tuning pass, not measured
    /// loudness; no claim of "sounds right" follows from any of it.
    /// </summary>
    public static class AudioTelemetryRules
    {
        // ---- engine ------------------------------------------------------------
        public const float IdleRpm = 800f;
        public const float RedlineRpm = 4400f;
        public const float MinEnginePitch = 0.72f;
        public const float MaxEnginePitch = 1.85f;
        public const float MinEngineVolume = 0.18f;
        public const float MaxEngineVolume = 0.85f;

        /// <summary>Engine pitch/volume for a rev counter and throttle (0..1).</summary>
        public static AudioMix Engine(float rpm, float throttle01)
        {
            float span = Math.Max(1f, RedlineRpm - IdleRpm);
            float load = MathUtil.Clamp01((rpm - IdleRpm) / span);
            float throttle = MathUtil.Clamp01(throttle01);
            float pitch = MinEnginePitch + (MaxEnginePitch - MinEnginePitch) * load;
            // Throttle adds a little top-end bite without changing the gear-locked pitch.
            pitch += 0.06f * throttle;
            float volume = MinEngineVolume + (MaxEngineVolume - MinEngineVolume) * (0.65f * load + 0.35f * throttle);
            return new AudioMix(pitch, MathUtil.Clamp01(volume));
        }

        // ---- tyres -------------------------------------------------------------
        // Relative loudness per surface: gravel and mud are the noisy ones, asphalt hums,
        // snow muffles and ice is nearly silent until it breaks away.
        static readonly float[] SurfaceWeight =
        {
            0.55f, // Dirt
            0.85f, // Gravel
            0.45f, // Asphalt
            0.75f, // Mud
            0.65f, // Water
            0.35f, // Snow
            0.20f, // Ice
        };

        /// <summary>Groups the 11 physics surfaces into the 7 the mixer distinguishes.</summary>
        public static AudioSurfaceClass Classify(SurfaceType surface)
        {
            switch (surface)
            {
                case SurfaceType.IntactAsphalt:
                case SurfaceType.BrokenAsphalt:
                    return AudioSurfaceClass.Asphalt;
                case SurfaceType.Gravel:
                    return AudioSurfaceClass.Gravel;
                case SurfaceType.Grass:
                case SurfaceType.Sand:
                    return AudioSurfaceClass.Dirt;
                case SurfaceType.Rock:
                    return AudioSurfaceClass.Gravel;
                case SurfaceType.ShallowMud:
                case SurfaceType.DeepMud:
                    return AudioSurfaceClass.Mud;
                case SurfaceType.PackedSnow:
                    return AudioSurfaceClass.Snow;
                case SurfaceType.Ice:
                    return AudioSurfaceClass.Ice;
                default:
                    return AudioSurfaceClass.Dirt;
            }
        }

        /// <summary>Tyre noise for a surface class at a speed: louder and higher with speed, never above 1.</summary>
        public static AudioMix Tyre(AudioSurfaceClass surface, float speedKph)
        {
            float weight = SurfaceWeight[(int)surface];
            float speed = Math.Max(0f, speedKph);
            // Roll-off: audible from walking pace, saturating around 80 km/h.
            float speedCurve = MathUtil.Clamp01((float)Math.Sqrt(speed / 80f));
            float volume = weight * speedCurve * 0.55f;
            float pitch = 0.85f + 0.5f * speedCurve;
            return new AudioMix(pitch, MathUtil.Clamp01(volume));
        }

        /// <summary>True when a surface should add a splash/loose-gravel layer on top.</summary>
        public static bool WantsSurfaceLayer(AudioSurfaceClass surface, float speedKph) =>
            speedKph > 6f &&
            (surface == AudioSurfaceClass.Water || surface == AudioSurfaceClass.Gravel ||
             surface == AudioSurfaceClass.Mud);

        // ---- suspension --------------------------------------------------------
        /// <summary>
        /// A single impact sound when a wheel compresses sharply in one step. Uses the
        /// change in compression, not the absolute value, so creeping over a rock is
        /// silent while dropping off a ledge is not.
        /// </summary>
        public static bool SuspensionImpact(float previousCompression, float currentCompression,
            float speedKph, float threshold = 0.045f, float minSpeedKph = 3f)
        {
            if (speedKph < minSpeedKph) return false;
            float delta = currentCompression - previousCompression;
            return delta >= threshold;
        }

        /// <summary>Impact volume 0..1 from the compression step and speed.</summary>
        public static float ImpactVolume(float compressionDelta, float speedKph)
        {
            float delta = Math.Max(0f, compressionDelta);
            float speed = MathUtil.Clamp01(speedKph / 60f);
            return MathUtil.Clamp01(0.35f * delta / 0.1f + 0.5f * speed * MathUtil.Clamp01(delta / 0.2f));
        }

        // ---- winch -------------------------------------------------------------
        /// <summary>Ratchet clicks per second: slow while slack, a buzz at full tension.</summary>
        public static float WinchClickRate(float tension01)
        {
            float t = MathUtil.Clamp01(tension01);
            return 2f + 22f * t * t;
        }

        // ---- ambience ----------------------------------------------------------
        /// <summary>Biome bed for a content biome id; unknown ids fall back to the forest bed.</summary>
        public static AmbientBed BedForBiome(string biome)
        {
            if (string.IsNullOrEmpty(biome)) return AmbientBed.Silence;
            switch (biome.Trim().ToLowerInvariant())
            {
                case "forest": return AmbientBed.Forest;
                case "wetlands": return AmbientBed.Wetlands;
                case "canyon": return AmbientBed.Canyon;
                case "city": return AmbientBed.City;
                case "highlands": return AmbientBed.Highlands;
                default: return AmbientBed.Forest;
            }
        }

        /// <summary>Base bed volume before weather is layered on (rain replaces the bed at full strength).</summary>
        public static float BedVolume(AmbientBed bed, float wind01, float rain01)
        {
            if (bed == AmbientBed.Silence) return 0f;
            float wind = MathUtil.Clamp01(wind01);
            float rain = MathUtil.Clamp01(rain01);
            float baseLevel = bed == AmbientBed.City ? 0.32f : 0.28f;
            float level = baseLevel + 0.22f * wind;
            // Rain is its own bed; it takes over rather than stacking.
            level = level + (0.45f + 0.3f * rain - level) * rain;
            return MathUtil.Clamp01(level);
        }

        /// <summary>Rain bed strength for the current weather (0 when it is not raining).</summary>
        public static float RainBedVolume(float rainIntensity01) => MathUtil.Clamp01(rainIntensity01) * 0.7f;

        // ---- settings ----------------------------------------------------------
        /// <summary>
        /// Linear gain for a bus: master × bus setting. Every slider is 0..1 and the
        /// product is what an <c>AudioSource</c> gets, so the four sliders cannot fight
        /// each other (§19 audio settings).
        /// </summary>
        public static float Gain(float master, float bus) => MathUtil.Clamp01(master) * MathUtil.Clamp01(bus);

        /// <summary>Gain for a specific sound: master × its bus × the source's own level.</summary>
        public static float Gain(float master, float bus, float sourceLevel) =>
            Gain(master, bus) * MathUtil.Clamp01(sourceLevel);

        /// <summary>A muted bus is exactly zero, never "very quiet" (so a test can assert it).</summary>
        public static bool IsMuted(float master, float bus) => Gain(master, bus) <= 0.0001f;

        /// <summary>Decibels for a mixer send; -80 dB is treated as silence.</summary>
        public static float ToDecibels(float linearGain)
        {
            float g = MathUtil.Clamp01(linearGain);
            return g <= 0.0001f ? -80f : 20f * (float)Math.Log10(g);
        }
    }
}
