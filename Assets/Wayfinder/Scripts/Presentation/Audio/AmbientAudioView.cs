using UnityEngine;
using Wayfinder.Core;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Biome ambience (ISS-030, §19): one looping bed per biome plus a rain bed that takes
    /// over when the weather ladder is wet. Levels come from
    /// <see cref="AudioTelemetryRules.BedVolume"/>; clips are procedural placeholders until
    /// licensed ambience exists.
    ///
    /// Both sources are created in <c>Awake</c> (KI-056) and the crossfade is a plain
    /// volume lerp, so a stalled frame cannot leave two beds at full volume.
    /// </summary>
    public sealed class AmbientAudioView : MonoBehaviour
    {
        [Tooltip("Biome id from the content ('forest', 'wetlands', 'canyon', 'city', 'highlands').")]
        public string biome = "forest";

        [Range(0f, 1f)] public float masterVolume = 1f;
        [Range(0f, 1f)] public float ambientVolume = 0.8f;
        [Range(0f, 1f)] public float wind01 = 0.3f;
        [Range(0f, 1f)] public float rain01;

        AudioSource _bed;
        AudioSource _rain;
        AmbientBed _currentBed = AmbientBed.Silence;

        // Phase G1: ownership flags — a Resources clip belongs to the build and is never destroyed here.
        bool _bedLoaded;
        bool _rainLoaded;

        public AmbientBed CurrentBed => _currentBed;

        /// <summary>The bed and rain clips currently held (lifetime test / debug overlay, REM-001).</summary>
        public AudioClip[] Clips => new[]
        {
            _bed != null ? _bed.clip : null,
            _rain != null ? _rain.clip : null,
        };
        public string LastNote { get; private set; } = string.Empty;

        void Awake()
        {
            _bed = CreateSource("Ambient Bed");
            _rain = CreateSource("Ambient Rain");
            ApplyBiome(biome);
            _bed.Play();
            _rain.Play();
            PushVolumes();
        }

        AudioSource CreateSource(string name)
        {
            var go = new GameObject("Audio " + name);
            go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            source.loop = true;
            source.playOnAwake = false;
            source.spatialBlend = 0f;      // ambience is not positional
            source.dopplerLevel = 0f;
            source.volume = 0f;
            return source;
        }

        /// <summary>Swaps the bed clip for a biome (idempotent).</summary>
        public void ApplyBiome(string biomeId)
        {
            biome = string.IsNullOrEmpty(biomeId) ? biome : biomeId;
            var bed = AudioTelemetryRules.BedForBiome(biome);
            if (bed == _currentBed && _bed.clip != null) return;
            _currentBed = bed;
            // Phase G1: a shipped ambience bed wins; otherwise the Phase M5 Batch 2 synth (Fallback C1)
            // shapes one bed per biome — leaf rustle over a canopy swell for the forest, damp water lap
            // and bullfrog thumps for the wetlands, whistling gusting wind for the canyon and highlands,
            // and a low distant hum for the city.
            string slot = AudioClipSlots.AmbientSlot(bed);
            bool loaded;
            var next = AudioClipCatalog.Resolve(slot, () => ProceduralAudio.Bed(bed), out loaded);
            ReplaceClip(_bed, next, loaded, ref _bedLoaded);
            if (_rain.clip == null)
            {
                bool rainLoaded;
                var rain = AudioClipCatalog.Resolve(AudioClipSlots.AmbientRain,
                    () => ProceduralAudio.RainBed(), out rainLoaded);
                ReplaceClip(_rain, rain, rainLoaded, ref _rainLoaded);
            }
        }

        /// <summary>
        /// Swaps a bed and frees only what this process made (Phase G1): a <c>Resources</c> clip belongs to
        /// the build, so the old procedural clip is destroyed and a loaded one is merely detached.
        /// </summary>
        static void ReplaceClip(AudioSource source, AudioClip clip, bool loadedFromResources, ref bool previousLoaded)
        {
            if (source == null) return;
            var previous = source.clip;
            source.clip = clip;
            if (AudioClipLifetime.ShouldDestroy(previous != null && previous != clip, previousLoaded))
                Destroy(previous);
            previousLoaded = loadedFromResources;
        }

        /// <summary>
        /// Phase I4: while the living climate is running it owns the weather beds (rain, wind), so a settings
        /// change no longer overwrites the rain with the biome's static answer.
        /// </summary>
        public bool weatherOverride;

        /// <summary>Applies player settings and the weather (0..1 rain).</summary>
        public void ApplySettings(float master, float ambient, float rainIntensity, float wind)
        {
            masterVolume = Mathf.Clamp01(master);
            ambientVolume = Mathf.Clamp01(ambient);
            if (!weatherOverride)
            {
                rain01 = Mathf.Clamp01(rainIntensity);
                wind01 = Mathf.Clamp01(wind);
            }
            PushVolumes();
        }

        /// <summary>Phase I4: the climate's rain and wind, straight from the snapshot.</summary>
        public void ApplyWeather(float rainIntensity, float wind, bool snowing)
        {
            weatherOverride = true;
            rain01 = Mathf.Clamp01(rainIntensity);
            wind01 = Mathf.Clamp01(wind);
            // Snow is quieter than rain but the wind under it is not: keep a floor so a blizzard is not silent.
            if (snowing) rain01 = Mathf.Clamp(rain01 * 0.45f, 0.05f, 1f);
            PushVolumes();
        }

        void PushVolumes()
        {
            bool muted = AudioTelemetryRules.IsMuted(masterVolume, ambientVolume);
            float bus = muted ? 0f : AudioTelemetryRules.Gain(masterVolume, ambientVolume);
            if (_bed != null)
                _bed.volume = AudioTelemetryRules.BedVolume(_currentBed, wind01, rain01) * bus;
            if (_rain != null)
                _rain.volume = AudioTelemetryRules.RainBedVolume(rain01) * bus;
            if (muted && _currentBed != AmbientBed.Silence) LastNote = "ambience muted";
            else LastNote = string.Empty;
        }

        void OnDestroy()
        {
            // REM-001: both beds hold runtime-created clips; ReplaceClip() only frees the bed it
            // replaces, so the two still playing at teardown must be released here.
            if (AudioClipLifetime.ShouldDestroy(_bed != null && _bed.clip != null, _bedLoaded))
                ProceduralAudio.ReleaseSource(_bed);
            else if (_bed != null) { _bed.Stop(); _bed.clip = null; }
            if (AudioClipLifetime.ShouldDestroy(_rain != null && _rain.clip != null, _rainLoaded))
                ProceduralAudio.ReleaseSource(_rain);
            else if (_rain != null) { _rain.Stop(); _rain.clip = null; }
            _bed = null;
            _rain = null;
        }

        void OnValidate()
        {
            if (Application.isPlaying)
            {
                ApplyBiome(biome);
                PushVolumes();
            }
        }
    }
}
