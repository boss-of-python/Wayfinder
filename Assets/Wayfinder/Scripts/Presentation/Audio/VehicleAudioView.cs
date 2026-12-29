using UnityEngine;
using Wayfinder.Core;
using Wayfinder.Simulation;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// The vehicle's voice (ISS-030, §19): engine hum pitched by RPM, tyre roll from the
    /// surface under the wheels, a one-shot on suspension impacts and a ratchet whose rate
    /// follows winch tension.
    ///
    /// All decisions come from <see cref="AudioTelemetryRules"/>, so the mix is tested
    /// headlessly; this class only moves those numbers onto <c>AudioSource</c>s. Every
    /// engine object is created in <c>Awake</c> (KI-056), and every clip is a procedural
    /// placeholder until real assets land (<see cref="ProceduralAudio"/>).
    /// </summary>
    public sealed class VehicleAudioView : MonoBehaviour
    {
        [Tooltip("Optional explicit controller; otherwise found on this object or its parents.")]
        public VehicleController controller;

        [Range(0f, 1f)] public float masterVolume = 1f;
        [Range(0f, 1f)] public float sfxVolume = 1f;
        [Tooltip("Mute everything without touching the mix values (player setting).")]
        public bool muted;

        AudioSource _engine;
        AudioSource _tyre;
        AudioSource _impact;
        AudioSource _winch;
        float _lastCompression;
        float _winchClickTimer;
        float _engineGain;
        float _tyreGain;

        public string LastNote { get; private set; } = string.Empty;
        /// <summary>Current engine mix, exposed for the driver's debug overlay.</summary>
        public AudioMix EngineMix { get; private set; }
        /// <summary>Current tyre mix.</summary>
        public AudioMix TyreMix { get; private set; }

        void Awake()
        {
            if (controller == null) controller = GetComponentInParent<VehicleController>();
            _engine = CreateSource("Engine", ProceduralAudio.EngineHum(), loop: true);
            _tyre = CreateSource("Tyres", ProceduralAudio.Noise("tyres", 0.55f, 1.0f, 11u), loop: true);
            _impact = CreateSource("Impact", ProceduralAudio.Click("impact", 0.09f), loop: false);
            _winch = CreateSource("Winch", ProceduralAudio.Click("winch_click"), loop: false);
            if (controller == null) LastNote = "no VehicleController to listen to";
            else _lastCompression = SuspensionCompression();
        }

        AudioSource CreateSource(string name, AudioClip clip, bool loop)
        {
            var go = new GameObject("Audio " + name);
            go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = loop;
            source.playOnAwake = false;
            source.spatialBlend = 0.4f;          // mostly 2D: the car is always on screen
            source.dopplerLevel = 0f;            // the camera is the listener, no Doppler needed
            source.volume = 0f;
            if (loop) source.Play();
            return source;
        }

        /// <summary>Applies player settings (0..1 sliders). Muted wins over any slider value.</summary>
        public void ApplySettings(float master, float sfx)
        {
            masterVolume = Mathf.Clamp01(master);
            sfxVolume = Mathf.Clamp01(sfx);
            muted = AudioTelemetryRules.IsMuted(masterVolume, sfxVolume);
            PushVolumes();
        }

        void Update()
        {
            if (controller == null) return;

            float speedKph = controller.SpeedKph;
            float throttle = Mathf.Clamp01(InputThrottle());
            float rpm = EstimateRpm(speedKph, throttle);

            EngineMix = AudioTelemetryRules.Engine(rpm, throttle);
            var surface = AudioTelemetryRules.Classify(controller.CurrentSurface);
            TyreMix = AudioTelemetryRules.Tyre(surface, speedKph);
            // Engine pitch also carries speed, so a stationary car at high RPM sounds revved.
            _engine.pitch = EngineMix.Pitch;
            _tyre.pitch = TyreMix.Pitch;
            // Tyres are silent when the car is not moving; the noise clip is a loop, so
            // volume is the gate rather than Play/Stop.
            _engineGain = EngineMix.Volume;
            _tyreGain = AudioTelemetryRules.WantsSurfaceLayer(surface, speedKph)
                ? Mathf.Min(1f, TyreMix.Volume * 1.25f)
                : TyreMix.Volume;
            PushVolumes();

            float compression = SuspensionCompression();
            float delta = compression - _lastCompression;
            if (AudioTelemetryRules.SuspensionImpact(_lastCompression, compression, speedKph))
            {
                _impact.volume = AudioTelemetryRules.ImpactVolume(delta, speedKph) * BusGain();
                _impact.Play();
            }
            _lastCompression = compression;

            if (controller.HasWinch)
            {
                float tension = Mathf.Clamp01(controller.WinchTension01);
                if (tension > 0.01f)
                {
                    _winchClickTimer -= Time.unscaledDeltaTime;
                    if (_winchClickTimer <= 0f)
                    {
                        _winch.volume = Mathf.Lerp(0.15f, 0.5f, tension) * BusGain();
                        _winch.pitch = 0.9f + 0.3f * tension;
                        _winch.Play();
                        float rate = AudioTelemetryRules.WinchClickRate(tension);
                        _winchClickTimer = rate > 0.01f ? 1f / rate : 1f;
                    }
                }
                else _winchClickTimer = 0f;
            }
        }

        void PushVolumes()
        {
            float bus = BusGain();
            if (_engine != null) _engine.volume = _engineGain * bus;
            if (_tyre != null) _tyre.volume = _tyreGain * bus;
        }

        float BusGain() => muted ? 0f : AudioTelemetryRules.Gain(masterVolume, sfxVolume);

        float SuspensionCompression()
        {
            // The controller exposes the rig; compression is read from the rig settings
            // scale rather than a raw WheelCollider so the audio code stays engine-agnostic.
            return controller != null ? Mathf.Clamp01(controller.SuspensionCompression01) : 0f;
        }

        float InputThrottle()
        {
            // The controller drives itself from input; reuse its last commanded throttle so
            // the engine note follows what the player asked for, not the physics result.
            return controller != null ? controller.LastThrottle : 0f;
        }

        static float EstimateRpm(float speedKph, float throttle)
        {
            // A cheap audible stand-in for the gearbox: idle plus road speed plus throttle.
            float rpm = AudioTelemetryRules.IdleRpm + speedKph * 32f + throttle * 900f;
            return Mathf.Clamp(rpm, AudioTelemetryRules.IdleRpm, AudioTelemetryRules.RedlineRpm);
        }
    }
}
