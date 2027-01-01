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
        // Phase H3: one-shots that are not loops — the horn and the contract jingle.
        AudioSource _horn;
        AudioSource _contract;

        // Phase G1: which clips belong to the build (never destroy) and which this process synthesised.
        bool _engineLoaded, _tyreLoaded, _impactLoaded, _winchLoaded, _hornLoaded, _contractLoaded;
        string _tyreSlot = AudioClipSlots.TyreGravel;
        float _lastCompression;
        float _winchClickTimer;
        float _engineGain;
        float _tyreGain;

        public string LastNote { get; private set; } = string.Empty;

        /// <summary>
        /// The clips currently held by the sources. Exposed so the lifetime test can prove that
        /// teardown destroys them (REM-001) and so the debug overlay can show what is playing.
        /// </summary>
        public AudioClip[] Clips => new[]
        {
            _engine != null ? _engine.clip : null,
            _tyre != null ? _tyre.clip : null,
            _impact != null ? _impact.clip : null,
            _winch != null ? _winch.clip : null,
            _horn != null ? _horn.clip : null,
            _contract != null ? _contract.clip : null,
        };

        /// <summary>How many times the contract jingle has actually been played (KI-065 closure evidence).</summary>
        public int ContractCuePlayCount { get; private set; }
        /// <summary>How many times the horn has sounded.</summary>
        public int HornPlayCount { get; private set; }
        /// <summary>True when <c>contract_complete</c> came from a shipped <c>Resources</c> asset rather than the synth.</summary>
        public bool ContractClipIsShippedAsset => _contract != null && _contractLoaded;
        /// <summary>Current engine mix, exposed for the driver's debug overlay.</summary>
        public AudioMix EngineMix { get; private set; }
        /// <summary>Current tyre mix.</summary>
        public AudioMix TyreMix { get; private set; }

        void Awake()
        {
            if (controller == null) controller = GetComponentInParent<VehicleController>();
            // Phase G1: a real clip when Resources/Audio ships one, the procedural synth otherwise. The
            // ownership flag per source is what keeps OnDestroy from destroying a build asset.
            var engine = AudioClipCatalog.Resolve(AudioClipSlots.EngineIdle,
                () => ProceduralAudio.EngineHum(), out _engineLoaded);
            var tyreSurface = controller != null ? controller.CurrentSurface : SurfaceType.PackedDirt;
            _tyreSlot = AudioClipSlots.TyreSlot(tyreSurface);
            var tyre = AudioClipCatalog.Resolve(_tyreSlot, () => ProceduralAudio.TyreLoop(_tyreSlot),
                out _tyreLoaded);
            var impact = AudioClipCatalog.Resolve(AudioClipSlots.ImpactThud,
                () => ProceduralAudio.Click("impact", 0.09f), out _impactLoaded);
            var winch = AudioClipCatalog.Resolve(AudioClipSlots.WinchReel,
                () => ProceduralAudio.WinchRatchet(), out _winchLoaded);

            var horn = AudioClipCatalog.Resolve(AudioClipSlots.Horn,
                () => ProceduralAudio.AirHorn(), out _hornLoaded);
            var contract = AudioClipCatalog.Resolve(AudioClipSlots.ContractComplete,
                () => ProceduralAudio.WarmTriad(), out _contractLoaded);

            _engine = CreateSource("Engine", engine, loop: true);
            _tyre = CreateSource("Tyres", tyre, loop: true);
            _impact = CreateSource("Impact", impact, loop: false);
            _winch = CreateSource("Winch", winch, loop: false);
            _horn = CreateSource("Horn", horn, loop: false);
            _contract = CreateSource("Contract", contract, loop: false);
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

        /// <summary>
        /// Sounds the air horn. This is the only consumer of the <c>horn</c> slot: a shipped <c>horn.ogg</c> wins,
        /// the dual-tone synth covers it otherwise, and the wildlife view is startled by its own call site.
        /// </summary>
        public void PlayHorn()
        {
            if (_horn == null || muted) return;
            _horn.volume = Mathf.Clamp01(0.85f * masterVolume * Mathf.Max(0.05f, sfxVolume));
            _horn.Play();
            HornPlayCount++;
        }

        /// <summary>
        /// Plays <c>contract_complete</c> on a contract turn-in (KI-065). Resolved through
        /// <see cref="AudioClipCatalog"/>, so the shipped CC0 jingle plays when it exists and the synth triad covers
        /// a build that has not shipped one; the clip's ownership decides whether teardown frees it.
        /// </summary>
        public void PlayContractComplete()
        {
            if (_contract == null || muted) return;
            _contract.volume = Mathf.Clamp01(0.9f * masterVolume * Mathf.Max(0.05f, sfxVolume));
            _contract.Play();
            ContractCuePlayCount++;
            LastNote = "contract_complete (" + (_contractLoaded ? "shipped clip" : "synth fallback") + ")";
        }

        /// <summary>Applies player settings (0..1 sliders). Muted wins over any slider value.</summary>
        public void ApplySettings(float master, float sfx)
        {
            masterVolume = Mathf.Clamp01(master);
            sfxVolume = Mathf.Clamp01(sfx);
            muted = AudioTelemetryRules.IsMuted(masterVolume, sfxVolume);
            PushVolumes();
        }

        void OnDestroy()
        {
            // REM-001: the clips are native objects created by ProceduralAudio, and a scene
            // unload does not free them — release them here or every Title <-> slice round trip
            // leaks audio memory on the phone.
            Release(_engine, _engineLoaded);
            Release(_tyre, _tyreLoaded);
            Release(_impact, _impactLoaded);
            Release(_winch, _winchLoaded);
            Release(_horn, _hornLoaded);
            Release(_contract, _contractLoaded);
            _horn = null;
            _contract = null;
            _engine = null;
            _tyre = null;
            _impact = null;
            _winch = null;
        }

        /// <summary>
        /// Frees a source's clip only when this process made it. A <c>Resources.Load</c> asset belongs to the
        /// build and destroying it would punch a hole in every other view playing the same clip.
        /// </summary>
        static void Release(AudioSource source, bool loadedFromResources)
        {
            if (source == null) return;
            if (AudioClipLifetime.ShouldDestroy(source.clip != null, loadedFromResources))
            {
                ProceduralAudio.ReleaseSource(source);
                return;
            }
            source.Stop();
            source.clip = null;
        }

        /// <summary>Swaps the tyre loop when the wheels move onto a different kind of ground (§G1).</summary>
        void SyncTyreClip()
        {
            if (_tyre == null) return;
            string slot = AudioClipSlots.TyreSlot(controller.CurrentSurface);
            if (slot == _tyreSlot) return;
            _tyreSlot = slot;
            bool loaded;
            var next = AudioClipCatalog.Resolve(slot,
                () => ProceduralAudio.TyreLoop(slot), out loaded);
            var previous = _tyre.clip;
            _tyre.clip = next;
            _tyre.Play();
            if (AudioClipLifetime.ShouldDestroy(previous != null, _tyreLoaded))
                ProceduralAudio.ReleaseSource(_tyre, previous);
            _tyreLoaded = loaded;
        }

        void Update()
        {
            if (controller == null || _engine == null || _tyre == null) return;
            SyncTyreClip();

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

            if (controller.HasWinch && _winch != null)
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
