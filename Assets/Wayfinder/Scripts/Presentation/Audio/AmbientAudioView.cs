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
            // One generator, different colour per biome: rainforest is bright leaf-noise,
            // swamp is darker and slower, canyon is wind-forward, city is a low hum.
            float cutoff = bed == AmbientBed.Forest ? 0.65f
                : bed == AmbientBed.Wetlands ? 0.35f
                : bed == AmbientBed.Canyon ? 0.5f
                : bed == AmbientBed.City ? 0.25f
                : 0.45f;
            uint seed = (uint)(1000 + (int)bed);
            ReplaceClip(_bed, ProceduralAudio.Noise("ambient_" + bed, cutoff, 2.0f, seed));
            if (_rain.clip == null)
                ReplaceClip(_rain, ProceduralAudio.Noise("ambient_rain", 0.85f, 2.0f, 77u));
        }

        static void ReplaceClip(AudioSource source, AudioClip clip)
        {
            if (source == null) return;
            var previous = source.clip;
            source.clip = clip;
            if (previous != null && previous != clip) Destroy(previous);
        }

        /// <summary>Applies player settings and the weather (0..1 rain).</summary>
        public void ApplySettings(float master, float ambient, float rainIntensity, float wind)
        {
            masterVolume = Mathf.Clamp01(master);
            ambientVolume = Mathf.Clamp01(ambient);
            rain01 = Mathf.Clamp01(rainIntensity);
            wind01 = Mathf.Clamp01(wind);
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
            ProceduralAudio.ReleaseSource(_bed);
            ProceduralAudio.ReleaseSource(_rain);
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
