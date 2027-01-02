using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Wayfinder.Core;
using Wayfinder.Platform;
using Wayfinder.World;
using Wayfinder.Simulation;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Live LEVEL switch for the visual-fidelity ladder (prompt 1: keys 0–9).
    /// Applies the engine-free <see cref="VisualFidelityProfile"/> to URP:
    /// HDR buffer flag, the single end-of-frame tonemapping/grade volume,
    /// sun + sky lighting, height fog, anisotropic filtering, a realtime
    /// reflection probe (LEVEL 5 mobile path), weather streaks and camera
    /// weight (LEVEL 8). It touches NOTHING else — no physics, no vehicle,
    /// no input mapping, no object placement — and LEVEL 0 restores every
    /// captured original, which is what makes a LEVEL 0 capture identical
    /// to the pre-ladder game.
    ///
    /// UNITY-UNVERIFIED (KI-050): this file is type-checked against the URP
    /// stub surface and syntax-checked headlessly; no editor has compiled or
    /// run it yet. Motion blur is added by reflection so a URP version
    /// without it degrades to a warning instead of a compile break.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(200)]
    public sealed class VisualFidelityDriver : MonoBehaviour
    {
        [Header("LEVEL (0 = today's look, 9 = film grade)")]
        [Range(0, 9)] public int requestedLevel;
        public VisualFidelityTier visualTier = VisualFidelityTier.Balanced;
        public bool useTierOverride;
        public bool listenForDigitKeys = true;

        [Header("References (auto-found when left empty)")]
        public Camera cameraOverride;
        public Light sunOverride;
        public ChaseCameraBehaviour chaseCamera;
        public VolumetricConeView coneView;
        public Transform vehicleBody;
        /// <summary>Hosts (camera/accessibility settings) set this; LEVEL 8 shake obeys it.</summary>
        public bool reducedCameraMotion;
        /// <summary>Set by the capture command so weather is identical in both frames of a pair.</summary>
        public bool freezeWeatherForCapture;
        public float frozenWeatherTime = 12.5f;

        public int RequestedLevel { get; private set; }
        public int EffectiveLevel { get; private set; }
        public VisualFidelityProfile CurrentProfile { get; private set; }
        public Camera Camera => _cam;

        Camera _cam;
        UniversalAdditionalCameraData _cameraData;
        UniversalRenderPipelineAsset _urpAsset;
        Light _sun;
        Volume _volume;
        VolumeProfile _profile;
        Tonemapping _tonemapping;
        Bloom _bloom;
        ColorAdjustments _colorAdjustments;
        Vignette _vignette;
        FilmGrain _filmGrain;
        ChromaticAberration _chromaticAberration;
        object _motionBlurComponent;
        bool _motionBlurTried;
        ReflectionProbe _probe;
        bool _probeCreatedByDriver;
        bool _probeRendered;

        // Prompt 4: sky environment (PMREM) + height fog.
        Material _skyboxMaterial;
        bool _skyboxCreatedByDriver;
        InstancedScatterView _scatterView;
        WorldStreamer _streamer;
        ForestSceneryView _forestView;
        HeightFogParams _heightFog;

        // Captured originals (restored at LEVEL 0 / on disable).
        bool _captured;
        bool _origAllowHdr;
        bool _origFog;
        Color _origFogColor;
        FogMode _origFogMode;
        float _origFogStart;
        float _origFogEnd;
        float _origFogDensity;
        AmbientMode _origAmbientMode;
        float _origAmbientIntensity;
        float _origReflectionIntensity;
        float _origSunIntensity;
        Color _origSunColor;
        LightShadows _origSunShadows;
        Material _origSkybox;
        Color _origAmbientSky;
        Color _origAmbientEquator;
        Color _origAmbientGround;
        AnisotropicFiltering _origAniso;
        bool _origPostProcessing;
        bool _origRequiresDepth;
        float _origChaseSmoothing;
        float _origProbeIntensity;
        bool _origProbeEnabled;
        int _origUrpShadowCascadeCount;
        float _origUrpShadowDistance;
        float _origCascade2Split;
        Vector2 _origCascade3Split;
        Vector3 _origCascade4Split;
        bool _hasOrigUrpShadows;
        bool _warnedMissingUrpAsset;

        // Weather streaks (LEVEL 8) are drawn by WeatherStreaksView; the driver only
        // advances time and hands the view its level/tier.
        WeatherStreaksView _weatherView;
        DynamicClimateView _climateView;
        VehicleMaterialBinder _materialBinder;
        float _weatherTime;

        /// <summary>
        /// Rain strength for the audio mix (ISS-030), 0 when it is dry. Read from the same
        /// weather view the visuals use, so the hiss cannot disagree with the streaks.
        /// </summary>
        public float CurrentRainIntensity => _weatherView == null ? 0f : _weatherView.RainIntensity;

        /// <summary>Wind strength for the audio bed (ISS-030); dust biomes are the windy ones.</summary>
        public float CurrentWindIntensity
        {
            get
            {
                if (_weatherView == null) return 0f;
                switch (_weatherView.ActiveMode)
                {
                    case WeatherMode.Dust: return 1f;
                    case WeatherMode.Rain: return 0.6f;
                    case WeatherMode.Snow: return 0.35f;
                    default: return 0.25f;
                }
            }
        }
        Vector3 _lastVehiclePos;
        float _vehicleSpeedKph;
        float _shakeTime;
        Vector3 _cameraShakeOffset;

        // Phase B2 systems (prompts 5-10).
        AmbientOcclusionSettings _aoSettings;
        string _aoNote = "ao idle";
        WetGroundApplication _wetGround;
        readonly WetGroundMaterials _wetMaterials = new WetGroundMaterials();
        bool _wetCaptured;
        // Phase G2: real 1K ground textures, bound only at LEVEL 2+ and only when a file actually ships.
        GroundTextureBinder _groundTextures;
        bool _groundTexturesCaptured;
        int _lastGroundChunkCount;
        float _nextGroundScanAt;
        /// <summary>Floor between two ground re-scans, in seconds: a streamed drive never scans more than this often.</summary>
        const float GroundRescanIntervalSeconds = 0.5f;
        DynamicLightRig _lightRig;
        WheelSprayView _sprayView;

        // Phase H1 (LEVEL 5+). The sky dome, the floating-matter field and the standing-water integral are all
        // additive: every global they publish is exactly zero at LEVEL 0, so the baseline picture is untouched.
        AtmosphericSkyView _skyView;
        AtmosphereMotesView _motesView;
        VehicleVisualDynamicsView _dynamicsView;
        VehicleEffectsView _effectsView;
        WaterSurfaceView _waterView;
        WildlifeView _wildlifeView;
        WildlifeEcosystemView _ecosystemView;
        RelicBeaconView _relicView;
        PuddleState _puddles;
        bool _puddlesSeeded;
        static readonly int PuddleFillId = Shader.PropertyToID("_WayfinderPuddleFill");
        static readonly int PuddleRippleId = Shader.PropertyToID("_WayfinderRippleIntensity");

        VehicleGroundShadow[] _groundShadows = System.Array.Empty<VehicleGroundShadow>();
        ShadowsMidtonesHighlights _splitToning;
        SplitToneGrade _grade;

        /// <summary>Standing water right now (fill + ripple), for HUD/diagnostics and the tests' benefit.</summary>
        public PuddleState Puddles => _puddles;

        /// <summary>The atmosphere the sky view last applied, or null when the dome is not active.</summary>
        public SkyAtmosphere CurrentSky => _skyView != null && _skyView.Active ? _skyView.LastAtmosphere : null;

        /// <summary>Phase J: the sky's time of day, 0..1 (0.25 dawn, 0.5 noon, 0.75 dusk). Drives the wildlife activity curve.</summary>
        public float SkyTimeOfDay01 => _skyView != null ? _skyView.TimeOfDay01 : 0.42f;

        /// <summary>
        /// The biome under the camera (Phase I5). Used by the views that dress a region differently — a highland
        /// verge carries cairns, a wetland one carries driftwood — without any of them holding world state.
        /// </summary>
        public Wayfinder.World.WorldBiome CurrentBiome
        {
            get
            {
                var anchor = _cam != null ? _cam.transform.position : transform.position;
                return Wayfinder.World.WorldHydrology.NearestBiome(anchor.x, anchor.z);
            }
        }

        void Awake()
        {
            _cam = cameraOverride != null ? cameraOverride : GetComponent<Camera>();
            if (_cam == null) _cam = Camera.main;
            if (chaseCamera == null && _cam != null) chaseCamera = _cam.GetComponent<ChaseCameraBehaviour>();
            if (coneView == null) coneView = FindFirstObjectByType<VolumetricConeView>();
            _scatterView = FindFirstObjectByType<InstancedScatterView>();
            _forestView = FindFirstObjectByType<ForestSceneryView>();
            _streamer = FindFirstObjectByType<WorldStreamer>();
            CaptureOriginals();
            EnsureVolume();
            EnsureFidelityViews();
            if (vehicleBody != null) _lastVehiclePos = vehicleBody.position;
        }

        void Start()
        {
            // BUG 3: a shader that is stripped from the player build, or that failed to compile for the device's
            // graphics API, draws MAGENTA — the Moto G45 reported exactly that on trees and ground while the
            // editor was correct. One scan at start-up (never per frame) moves any such renderer onto URP Lit and
            // logs how many it fixed, so the next device log names the failure instead of showing it.
            ShaderGuard.RepairAll(
                FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None));
            SetLevel(requestedLevel);
        }

        void CaptureOriginals()
        {
            if (_captured) return;
            _captured = true;
            if (_cam == null) _cam = Camera.main;
            _cameraData = EnsureCameraData();
            _origAllowHdr = _cam != null && _cam.allowHDR;
            _origFog = RenderSettings.fog;
            _origFogColor = RenderSettings.fogColor;
            _origFogMode = RenderSettings.fogMode;
            _origFogStart = RenderSettings.fogStartDistance;
            _origFogEnd = RenderSettings.fogEndDistance;
            _origFogDensity = RenderSettings.fogDensity;
            _origAmbientMode = RenderSettings.ambientMode;
            _origAmbientIntensity = RenderSettings.ambientIntensity;
            _origReflectionIntensity = RenderSettings.reflectionIntensity;
            _origAniso = QualitySettings.anisotropicFiltering;
            _origSkybox = RenderSettings.skybox;
            _origAmbientSky = RenderSettings.ambientSkyColor;
            _origAmbientEquator = RenderSettings.ambientEquatorColor;
            _origAmbientGround = RenderSettings.ambientGroundColor;
            if (chaseCamera != null) _origChaseSmoothing = chaseCamera.positionSmoothingSeconds;

            _sun = sunOverride;
            if (_sun == null) _sun = RenderSettings.sun;
            if (_sun == null)
            {
                var lights = FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                for (int i = 0; i < lights.Length; i++)
                    if (lights[i].type == LightType.Directional) { _sun = lights[i]; break; }
            }
            if (_sun != null)
            {
                _origSunIntensity = _sun.intensity;
                _origSunColor = _sun.color;
                _origSunShadows = _sun.shadows;
            }

            _origPostProcessing = _cameraData != null && _cameraData.renderPostProcessing;
            _origRequiresDepth = _cameraData != null && _cameraData.requiresDepthTexture;

            _urpAsset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (_urpAsset != null)
            {
                _origUrpShadowCascadeCount = _urpAsset.shadowCascadeCount;
                _origUrpShadowDistance = _urpAsset.shadowDistance;
                _origCascade2Split = _urpAsset.cascade2Split;
                _origCascade3Split = _urpAsset.cascade3Split;
                _origCascade4Split = _urpAsset.cascade4Split;
                _hasOrigUrpShadows = true;
            }

            _probe = FindFirstObjectByType<ReflectionProbe>();
            if (_probe != null)
            {
                _origProbeIntensity = _probe.intensity;
                _origProbeEnabled = _probe.enabled;
            }
        }

        VisualFidelityTier ActiveTier()
        {
            if (useTierOverride) return visualTier;
            string name = "Balanced";
            try
            {
                int index = QualitySettings.GetQualityLevel();
                var names = QualitySettings.names;
                if (names != null && index >= 0 && index < names.Length) name = names[index];
            }
            catch (Exception) { /* headless stub / odd editor state: stay Balanced */ }
            // Phase H4: a desktop's own quality names ("Very High", "Ultra") mean the full ladder; only an
            // explicit low/balanced tier is allowed to cap the desktop build.
            return PlatformRealismProfile.ResolveTier(name);
        }

        /// <summary>Switches LEVEL live. The effective level is the request capped
        /// by the active tier; <see cref="CurrentProfile"/> is the applied table.</summary>
        public void SetLevel(int requested)
        {
            if (!_captured) CaptureOriginals();
            RequestedLevel = VisualFidelity.ClampLevel(requested);
            var tier = ActiveTier();
            int effective;
            CurrentProfile = VisualFidelityProfile.CappedFor(RequestedLevel, tier, out effective);
            EffectiveLevel = effective;
            ApplyProfile(CurrentProfile);
            ApplyPlatformBudget(CurrentProfile);
            if (coneView != null) coneView.SetLevelActive(CurrentProfile.Has(VisualFeature.VolumetricLight));
        }

        /// <summary>
        /// Phase H4: the platform half of the budget. The LEVEL decides *what* is on; this decides how far the
        /// shadow reach goes, how many chunk builds a frame may take and (through the views' own Configure) how
        /// big the motes/wildlife/plume pools are. LEVEL 0 and 1 resolve to the baseline budget, so the desktop
        /// split cannot move the picture the parity contract pins.
        /// </summary>
        void ApplyPlatformBudget(VisualFidelityProfile profile)
        {
            var applied = PlatformRealismProfile.Applied(profile != null ? profile.Level : VisualFidelity.MinLevel);
            if (_streamer == null) _streamer = FindFirstObjectByType<WorldStreamer>();
            if (_streamer != null && _streamer.BuildScheduler != null)
            {
                // Restored to the scheduler's own default at LEVEL 0-1 and in OnDisable.
                _streamer.BuildScheduler.MaxChunksPerFrame = Mathf.Max(
                    ChunkBuildScheduler.DefaultMaxChunksPerFrame, applied.ChunkBuildBudgetPerFrame);
            }
        }

        public string StatusLine()
        {
            var p = CurrentProfile;
            if (p == null) return "LEVEL unset";
            string line = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "{0} (effective {1}, tier {2}, tonemap {3}, cost ~{4:0.00})",
                VisualFidelity.Name(RequestedLevel), EffectiveLevel, ActiveTier(), p.Tonemapping, p.EstimatedCostUnits);
            // Prompt 2: total instanced copies + draws, so the HUD/build log can
            // show the cost without opening the profiler.
            if (_scatterView != null)
                line += string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    ", avenue {0} instances / {1} draws", _scatterView.InstanceCount, _scatterView.DrawCallCount);
            if (_forestView != null)
                line += string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    ", forest {0} instances / {1} draws", _forestView.InstanceCount, _forestView.DrawCallCount);
            // Prompts 5-10: the AO/wet/light/weather state, so the HUD and the build
            // log can prove what each LEVEL actually switched on (KI-050's rule).
            if (_aoSettings.Enabled) line += ", ao " + _aoNote;
            if (_wetGround.Enabled)
                line += string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    ", wet {0:0.##}", _wetGround.Wetness);
            if (_lightRig != null && _lightRig.lightsActive)
                line += string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    ", {0} real lights", _lightRig.ActiveLightCount);
            if (_weatherView != null && _weatherView.ActiveCount > 0)
                line += string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    ", weather {0} x{1}", _weatherView.ActiveMode, _weatherView.ActiveCount);
            if (_grade.Enabled) line += ", " + _grade;
            // Phase G2: proves whether a real texture set is in play, or the build is still on generated maps.
            if (_groundTextures != null && _groundTextures.Active)
                line += ", ground tex " + _groundTextures.BoundRendererCount;
            else if (GroundTextureCatalog.LoadedCount > 0)
                line += ", ground tex shipped/level-gated";
            return line;
        }

        void ApplyProfile(VisualFidelityProfile profile)
        {
            // ISS-019: HDR emissives (lit windows, lamps, tail lights) only from LEVEL 6.
            if (_scatterView == null) _scatterView = FindFirstObjectByType<InstancedScatterView>();
            if (_scatterView != null)
                _scatterView.SetEmissivesEnabled(VisualFidelityProfile.EmissivesEnabledAt(profile.Level));
            if (_cam == null) _cam = Camera.main;
            if (_cam != null)
            {
                _cam.transform.position -= _cameraShakeOffset;
                _cameraShakeOffset = Vector3.zero;
                _cam.allowHDR = profile.EnableHdrBuffer;
                _cameraData = EnsureCameraData();
                if (_cameraData != null)
                {
                    _cameraData.renderPostProcessing = profile.Level >= 3 ? true : _origPostProcessing;
                    _cameraData.requiresDepthTexture = profile.Level >= 4 ? true : _origRequiresDepth;
                }
            }

            ApplyVolume(profile);

            // Fog (prompt 4: sky-horizon height fog).
            if (profile.HeightFogEnabled)
            {
                RenderSettings.fog = true;
                RenderSettings.fogMode = FogMode.Linear;
                RenderSettings.fogColor = ToColor(profile.FogColor);
                RenderSettings.fogStartDistance = profile.FogStartMeters;
                RenderSettings.fogEndDistance = profile.FogEndMeters;
                RenderSettings.fogDensity = profile.FogDensity;
            }
            else
            {
                RenderSettings.fog = _origFog;
                RenderSettings.fogColor = _origFogColor;
                RenderSettings.fogMode = _origFogMode;
                RenderSettings.fogStartDistance = _origFogStart;
                RenderSettings.fogEndDistance = _origFogEnd;
                RenderSettings.fogDensity = _origFogDensity;
            }

            // Sky-lit shadows (prompt 4): ambient light comes from the sky, not flat colour.
            if (profile.Level >= 3)
            {
                RenderSettings.ambientMode = AmbientMode.Skybox;
                RenderSettings.ambientIntensity = profile.SkyEnvironmentIntensity;
                RenderSettings.reflectionIntensity = profile.SkyEnvironmentIntensity;
            }
            else
            {
                RenderSettings.ambientMode = _origAmbientMode;
                RenderSettings.ambientIntensity = _origAmbientIntensity;
                RenderSettings.reflectionIntensity = _origReflectionIntensity;
                // LEVEL 3 tints the trilight colours to match its sky; LEVEL 0
                // must put the scene's own ambient colours back untouched.
                RenderSettings.ambientSkyColor = _origAmbientSky;
                RenderSettings.ambientEquatorColor = _origAmbientEquator;
                RenderSettings.ambientGroundColor = _origAmbientGround;
            }

            ApplySkyEnvironment(profile);
            ApplyHeightFog(profile);

            // One main light with direction/colour/shadows (prompt 4).
            if (_sun != null)
            {
                if (profile.Level >= 3)
                {
                    _sun.color = ToColor(profile.MainLightColor);
                    _sun.intensity = profile.MainLightIntensity;
                    _sun.shadows = LightShadows.Soft;
                }
                else
                {
                    _sun.color = _origSunColor;
                    _sun.intensity = _origSunIntensity;
                    _sun.shadows = _origSunShadows;
                }
            }
            ApplyUrpShadows(profile);

            // Anisotropic filtering so the ground stays sharp in the distance (prompt 3).
            QualitySettings.anisotropicFiltering =
                profile.AnisotropicFilteringLevel > 0 ? AnisotropicFiltering.ForceEnable : _origAniso;

            ApplyProbe(profile);

            // Prompts 5-10: AO + contact shadow, wet ground, real-light pool,
            // weather/spray budgets, split-tone grade.
            ApplyAmbientOcclusion(profile);
            ApplyWetGround(profile);
            ApplyGroundTextures(profile);
            ApplyFidelityViews(profile);
            // Camera weight (prompt 9): extra follow lag from LEVEL 8 only.
            if (chaseCamera != null && _captured)
            {
                chaseCamera.positionSmoothingSeconds = _origChaseSmoothing + profile.CameraLagSeconds;
            }
        }

        /// <summary>
        /// Phase G2 teardown: restore every rebound renderer and free the material instances this driver made.
        /// The textures themselves belong to the build and are never destroyed.
        /// </summary>
        void OnDestroy()
        {
            if (_groundTextures != null) _groundTextures.Dispose();
            _groundTextures = null;
            ReleaseDriverSkybox();
        }

        /// <summary>
        /// Destroys the procedural sky material this driver instantiated. The skybox is handed back to the captured
        /// original <i>first</i>, so no live <c>RenderSettings.skybox</c> ever points at a destroyed material.
        /// Shipped skybox assets are never destroyed: only the driver-created instance is.
        /// </summary>
        void ReleaseDriverSkybox()
        {
            if (_skyboxMaterial == null || !_skyboxCreatedByDriver) return;
            if (RenderSettings.skybox == _skyboxMaterial)
                RenderSettings.skybox = _captured ? _origSkybox : null;
            Destroy(_skyboxMaterial);
            _skyboxMaterial = null;
            _skyboxCreatedByDriver = false;
        }

        /// <summary>
        /// KI-055 debug frame: force the grade to a grey, sunless, bloom-free look so
        /// an SSAO-only capture shows what the AO pass alone darkens. The next
        /// <see cref="SetLevel"/> call rebuilds the grade from the profile, so this
        /// never leaks into a normal frame.
        /// </summary>
        public void ApplyDebugGrade(float sunScale, float saturation, float bloom)
        {
            if (_colorAdjustments != null)
            {
                _colorAdjustments.active = true;
                SetFloat(_colorAdjustments.saturation, saturation);
                SetFloat(_colorAdjustments.postExposure, 0f);
                SetFloat(_colorAdjustments.contrast, 0f);
                if (_colorAdjustments.colorFilter != null)
                {
                    _colorAdjustments.colorFilter.overrideState = true;
                    _colorAdjustments.colorFilter.value = Color.white;
                }
            }
            if (_bloom != null)
            {
                _bloom.active = bloom > 0f;
                if (bloom > 0f) SetFloat(_bloom.intensity, bloom);
            }
            if (_sun != null && sunScale >= 0f) _sun.intensity = _sun.intensity * sunScale;
        }

        void ApplyVolume(VisualFidelityProfile profile)
        {
            EnsureVolume();
            if (_profile == null) return;

            if (_tonemapping != null)
            {
                bool on = profile.Level >= 3;
                _tonemapping.active = on;
                if (on && _tonemapping.mode != null)
                {
                    _tonemapping.mode.overrideState = true;
                    _tonemapping.mode.value = profile.Tonemapping == VisualTonemapping.Aces
                        ? TonemappingMode.ACES
                        : (profile.Tonemapping == VisualTonemapping.Neutral ? TonemappingMode.Neutral : TonemappingMode.None);
                }
            }
            if (_bloom != null)
            {
                bool on = profile.Has(VisualFeature.EmissiveAndBloom);
                _bloom.active = on;
                if (on)
                {
                    SetFloat(_bloom.threshold, profile.BloomThreshold);
                    SetFloat(_bloom.intensity, profile.BloomIntensity);
                    SetFloat(_bloom.scatter, profile.BloomScatter);
                }
            }
            if (_colorAdjustments != null)
            {
                bool on = profile.Has(VisualFeature.FilmGrade);
                _colorAdjustments.active = on;
                if (on)
                {
                    SetFloat(_colorAdjustments.postExposure, profile.ExposureStops);
                    SetFloat(_colorAdjustments.saturation, (profile.GradeSaturationScale - 1f) * 100f);
                    SetFloat(_colorAdjustments.contrast, 12f);
                    SetFloat(_colorAdjustments.hueShift, 0f);
                    if (_colorAdjustments.colorFilter != null)
                    {
                        _colorAdjustments.colorFilter.overrideState = true;
                        // Teal shadows / amber highlights approximated by a warm-neutral filter;
                        // per-luma split-toning needs a custom pass (KI-054).
                        _colorAdjustments.colorFilter.value = new Color(1.0f, 0.99f, 0.96f, 1f);
                    }
                }
            }
            // Prompt 10 / KI-054: true split-toning through URP's native
            // ShadowsMidtonesHighlights component (LEVEL 9 only).
            if (_splitToning != null)
            {
                _grade = SplitToneGrade.FromProfile(profile);
                _splitToning.active = _grade.Enabled;
                if (_grade.Enabled)
                {
                    SetVector4(_splitToning.shadows, new Vector4(_grade.ShadowR, _grade.ShadowG, _grade.ShadowB, 0f));
                    SetVector4(_splitToning.midtones, new Vector4(_grade.MidtoneR, _grade.MidtoneG, _grade.MidtoneB, 0f));
                    SetVector4(_splitToning.highlights, new Vector4(_grade.HighlightR, _grade.HighlightG, _grade.HighlightB, 0f));
                    SetMin(_splitToning.shadowsStart, SplitToneGrade.ShadowsStart);
                    SetMin(_splitToning.shadowsEnd, SplitToneGrade.ShadowsEnd);
                    SetMin(_splitToning.highlightsStart, SplitToneGrade.HighlightsStart);
                    SetMin(_splitToning.highlightsEnd, SplitToneGrade.HighlightsEnd);
                }
            }
            if (_vignette != null)
            {
                bool on = profile.Has(VisualFeature.FilmGrade);
                _vignette.active = on;
                if (on) SetFloat(_vignette.intensity, profile.VignetteStrength);
            }
            if (_filmGrain != null)
            {
                bool on = profile.Has(VisualFeature.FilmGrade);
                _filmGrain.active = on;
                if (on) SetFloat(_filmGrain.intensity, profile.GrainStrength);
            }
            if (_chromaticAberration != null)
            {
                bool on = profile.Has(VisualFeature.FilmGrade);
                _chromaticAberration.active = on;
                if (on) SetFloat(_chromaticAberration.intensity, profile.ChromaticAberrationStrength);
            }
            ApplyMotionBlurReflection(profile);
        }

        static void SetFloat(VolumeParameter<float> parameter, float value)
        {
            if (parameter == null) return;
            parameter.overrideState = true;
            parameter.value = value;
        }

        static void SetVector4(Vector4Parameter parameter, Vector4 value)
        {
            if (parameter == null) return;
            parameter.overrideState = true;
            parameter.value = value;
        }

        /// <summary>
        /// URP 17 declares the ShadowsMidtonesHighlights band limits as
        /// <c>MinFloatParameter</c> (a lower bound only), not ClampedFloatParameter —
        /// KI-059. Clamp to the luminance window before writing.
        /// </summary>
        static void SetMin(MinFloatParameter parameter, float value)
        {
            if (parameter == null) return;
            parameter.overrideState = true;
            parameter.value = Mathf.Clamp(value, 0f, 1f);
        }

        static Color ToColor(LinearRgb rgb) => new Color(rgb.R, rgb.G, rgb.B, 1f);

        UniversalAdditionalCameraData EnsureCameraData()
        {
            if (_cam == null) return null;
            var data = _cam.GetComponent<UniversalAdditionalCameraData>();
            return data != null ? data : _cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
        }

        void ApplyUrpShadows(VisualFidelityProfile profile)
        {
            if (_urpAsset == null)
                _urpAsset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (_urpAsset == null)
            {
                if (!_warnedMissingUrpAsset)
                {
                    _warnedMissingUrpAsset = true;
                    Debug.LogWarning("[Wayfinder] URP asset unavailable; visual-fidelity shadow settings were not applied.");
                }
                return;
            }

            if (profile.Level >= 3)
            {
                // Phase H4: from LEVEL 3 the platform owns the shadow reach — 80 m / 2 cascades on a phone,
                // 180 m / 4 on a desktop — and LEVEL 0-2 keep the baseline's own values on both builds.
                _urpAsset.shadowCascadeCount = PlatformRealismProfile.ShadowCascadesFor(profile.Level);
                _urpAsset.shadowDistance = PlatformRealismProfile.ShadowDistanceFor(profile.Level);
                _urpAsset.cascade2Split = 0.15f;
                _urpAsset.cascade3Split = new Vector2(0.10f, 0.30f);
                _urpAsset.cascade4Split = new Vector3(0.07f, 0.20f, 0.45f);
            }
            else if (_hasOrigUrpShadows)
            {
                _urpAsset.shadowCascadeCount = _origUrpShadowCascadeCount;
                _urpAsset.shadowDistance = _origUrpShadowDistance;
                _urpAsset.cascade2Split = _origCascade2Split;
                _urpAsset.cascade3Split = _origCascade3Split;
                _urpAsset.cascade4Split = _origCascade4Split;
            }
        }

        /// <summary>
        /// Prompt 4: a real procedural skybox (cool sky tint, warm horizon in the
        /// fog colour) plus <c>DynamicGI.UpdateEnvironment()</c> so ambient light
        /// and the reflection probe come from a baked PMREM sky cubemap instead
        /// of flat Trilight colour. LEVEL 0 restores the scene's own skybox.
        /// </summary>
        void ApplySkyEnvironment(VisualFidelityProfile profile)
        {
            // Phase H1: at LEVEL 5+ the elevation-keyed dome (Wayfinder/Sky, AtmosphericSkyView) replaces the
            // stock procedural skybox. Apply() restores any skybox it had taken over as soon as the level drops
            // below 5, so the LEVEL 3-4 path below (and the LEVEL 0 restore) still own their own ranges.
            if (_skyView != null && _skyView.Apply(profile))
                return;

            if (profile.Level < 3)
            {
                RenderSettings.skybox = _captured ? _origSkybox : RenderSettings.skybox;
                ReleaseDriverSkybox();
                return;
            }

            var shader = Shader.Find("Skybox/Procedural");
            if (shader == null)
            {
                Debug.LogWarning("[Wayfinder] Skybox/Procedural shader missing; sky ambient stays flat.");
                return;
            }
            if (_skyboxMaterial == null)
            {
                _skyboxMaterial = new Material(shader) { name = "WayfinderProceduralSky" };
                _skyboxCreatedByDriver = true;
            }

            var sky = ToColor(profile.SkyAmbientColor);
            var horizon = ToColor(profile.FogColor);
            _skyboxMaterial.SetColor("_SkyTint", new Color(sky.r * 0.85f, sky.g * 0.92f, Mathf.Min(1f, sky.b * 1.1f), 1f));
            _skyboxMaterial.SetColor("_GroundColor", new Color(horizon.r * 0.55f, horizon.g * 0.55f, horizon.b * 0.5f, 1f));
            _skyboxMaterial.SetFloat("_AtmosphereThickness", 0.85f);
            _skyboxMaterial.SetFloat("_Exposure", 1.1f);
            _skyboxMaterial.SetFloat("_SunSize", 0.04f);
            _skyboxMaterial.SetFloat("_SunSizeConvergence", 5f);
            RenderSettings.skybox = _skyboxMaterial;
            // Trilight colours track the sky so a level that reads the ambient
            // probe (rather than the skybox) still sees the same gradient.
            RenderSettings.ambientSkyColor = Color.Lerp(sky, horizon, 0.25f);
            RenderSettings.ambientEquatorColor = horizon;
            RenderSettings.ambientGroundColor = Color.Lerp(horizon, new Color(0.16f, 0.15f, 0.13f, 1f), 0.6f);
            DynamicGI.UpdateEnvironment();
        }

        /// <summary>
        /// Prompt 4 height fog: export the engine-free <see cref="HeightFogParams"/>
        /// as global shader properties for Wayfinder's own shaders. Stock URP Lit
        /// surfaces keep the homogeneous distance fog set above; the full-screen
        /// height-haze pass arrives with the LEVEL 7 volumetric feature.
        /// </summary>
        void ApplyHeightFog(VisualFidelityProfile profile)
        {
            _heightFog = HeightFogParams.FromProfile(profile);
            Shader.SetGlobalFloat(HeightFogEnabledId, _heightFog.Enabled ? 1f : 0f);
            var c = _heightFog.Color;
            Shader.SetGlobalColor(HeightFogColorId, new Color(c.R, c.G, c.B, 1f));
            Shader.SetGlobalFloat(HeightFogDensityId, _heightFog.Density);
            Shader.SetGlobalFloat(HeightFogStartHeightId, _heightFog.StartHeightMeters);
            Shader.SetGlobalFloat(HeightFogFalloffId, _heightFog.FalloffMeters);
            Shader.SetGlobalFloat(HeightFogMaxOpacityId, HeightFogParams.MaxOpacity);
        }

        static readonly int HeightFogEnabledId = Shader.PropertyToID("_WayfinderHeightFogEnabled");
        static readonly int HeightFogColorId = Shader.PropertyToID("_WayfinderHeightFogColor");
        static readonly int HeightFogDensityId = Shader.PropertyToID("_WayfinderHeightFogDensity");
        static readonly int HeightFogStartHeightId = Shader.PropertyToID("_WayfinderHeightFogStartHeight");
        static readonly int HeightFogFalloffId = Shader.PropertyToID("_WayfinderHeightFogFalloff");
        static readonly int HeightFogMaxOpacityId = Shader.PropertyToID("_WayfinderHeightFogMaxOpacity");

        void EnsureVolume()
        {
            if (_profile != null) return;
            var go = new GameObject("VisualFidelityVolume");
            go.transform.SetParent(transform, false);
            _volume = go.AddComponent<Volume>();
            _volume.isGlobal = true;
            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _profile.name = "WayfinderVisualFidelityProfile";
            _volume.sharedProfile = _profile;

            _tonemapping = _profile.Add<Tonemapping>(true);
            _bloom = _profile.Add<Bloom>(true);
            _colorAdjustments = _profile.Add<ColorAdjustments>(true);
            _vignette = _profile.Add<Vignette>(true);
            _filmGrain = _profile.Add<FilmGrain>(true);
            _chromaticAberration = _profile.Add<ChromaticAberration>(true);
            // KI-054: URP has no SplitToning; ShadowsMidtonesHighlights is its
            // native equivalent and is what LEVEL 9's teal/amber grade writes to.
            _splitToning = _profile.Add<ShadowsMidtonesHighlights>(true);        }

        /// <summary>
        /// URP's MotionBlur volume component by reflection: present in recent
        /// URP, absent in older ones. Absence degrades LEVEL 8 to weather +
        /// camera weight with a one-time warning instead of a compile break
        /// (the per-pixel reprojection pass is KI-051 either way).
        /// </summary>
        void ApplyMotionBlurReflection(VisualFidelityProfile profile)
        {
            bool on = profile.Has(VisualFeature.WeatherAndMotion);
            if (_motionBlurComponent == null)
            {
                if (_motionBlurTried || _profile == null) return;
                _motionBlurTried = true;
                try
                {
                    var type = Type.GetType("UnityEngine.Rendering.Universal.MotionBlur, Unity.RenderPipelines.Universal.Runtime");
                    if (type == null)
                    {
                        Debug.LogWarning("[Wayfinder] URP MotionBlur component not found; LEVEL 8 motion blur is skipped (KI-051).");
                        return;
                    }
                    var add = _profile.GetType().GetMethod("Add", BindingFlags.Public | BindingFlags.Instance,
                        null, new[] { typeof(bool) }, null);
                    if (add == null) return;
                    _motionBlurComponent = add.MakeGenericMethod(type).Invoke(_profile, new object[] { true });
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[Wayfinder] Could not add URP MotionBlur: " + ex.Message);
                    _motionBlurComponent = null;
                }
                if (_motionBlurComponent == null) return;
            }

            try
            {
                var componentType = _motionBlurComponent.GetType();
                SetReflectedBool(componentType, _motionBlurComponent, "active", on);
                if (on)
                {
                    SetReflectedFloatParameter(componentType, _motionBlurComponent, "intensity", 0.35f);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Wayfinder] MotionBlur apply failed: " + ex.Message);
            }
        }

        static void SetReflectedBool(Type type, object instance, string name, bool value)
        {
            var field = type.GetField(name, BindingFlags.Public | BindingFlags.Instance);
            if (field != null && field.FieldType == typeof(bool)) { field.SetValue(instance, value); return; }
            var prop = type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
            if (prop != null && prop.CanWrite) prop.SetValue(instance, value, null);
        }

        static void SetReflectedFloatParameter(Type type, object instance, string name, float value)
        {
            object parameter = null;
            var field = type.GetField(name, BindingFlags.Public | BindingFlags.Instance);
            if (field != null) parameter = field.GetValue(instance);
            if (parameter == null)
            {
                var prop = type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
                if (prop != null) parameter = prop.GetValue(instance, null);
            }
            if (parameter == null) return;
            var paramType = parameter.GetType();
            var overrideProp = paramType.GetProperty("overrideState", BindingFlags.Public | BindingFlags.Instance);
            if (overrideProp != null && overrideProp.CanWrite) overrideProp.SetValue(parameter, true, null);
            var valueProp = paramType.GetProperty("value", BindingFlags.Public | BindingFlags.Instance);
            if (valueProp != null && valueProp.CanWrite) valueProp.SetValue(parameter, value, null);
        }

        void ApplyProbe(VisualFidelityProfile profile)
        {
            // LEVEL 5 mobile path: a realtime ReflectionProbe following the
            // camera gives wet, low-roughness ground its sharp specular
            // reflections. The sheet's mirrored-camera planar pass is KI-052.
            if (profile.Level >= 5)
            {
                if (_probe == null)
                {
                    var go = new GameObject("VisualFidelityReflectionProbe");
                    go.transform.SetParent(transform, false);
                    _probe = go.AddComponent<ReflectionProbe>();
                    _probeCreatedByDriver = true;
                    _probe.mode = ReflectionProbeMode.Realtime;
                    _probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
                    _probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
                    _probe.boxProjection = true;
                    _probe.blendDistance = 2f;
                    _origProbeIntensity = _probe.intensity;
                    _origProbeEnabled = _probe.enabled;
                }
                _probe.enabled = true;
                _probe.intensity = profile.SkyEnvironmentIntensity;
                // Prompt 6: the probe follows the camera and only re-renders after the
                // vehicle has moved far enough that a stale reflection would show.
                // Refreshing every frame is what melts a phone's battery, and
                // snapping the probe to the camera each frame makes reflections swim.
                Vector3 focus = vehicleBody != null ? vehicleBody.position
                    : (_cam != null ? _cam.transform.position : _probe.transform.position);
                float refreshDistance = WetGroundApplication.ProbeRefreshDistanceMeters(ActiveTier());
                bool moved = Vector3.Distance(focus, _probe.transform.position) > Mathf.Max(0.5f, refreshDistance);
                if (moved) _probe.transform.position = new Vector3(focus.x, focus.y + 1.2f, focus.z);
                if (_probe.refreshMode == ReflectionProbeRefreshMode.ViaScripting && (moved || !_probeRendered))
                {
                    _probe.RenderProbe();
                    _probeRendered = true;
                }
            }
            else if (_probe != null)
            {
                _probe.intensity = _captured ? _origProbeIntensity : _probe.intensity;
                if (_probeCreatedByDriver) _probe.enabled = false;
                else _probe.enabled = _captured ? _origProbeEnabled : _probe.enabled;
            }
        }

        /// <summary>
        /// Creates or adopts the Phase B2 views exactly once. They are MonoBehaviours
        /// on the camera/vehicle object, so nothing here allocates per level switch
        /// (the KI-056 lifecycle rule: never build engine objects in field
        /// initialisers, only in Awake/Start or an explicit ensure method).
        /// </summary>
        void EnsureFidelityViews()
        {
            _weatherView = GetComponent<WeatherStreaksView>();
            if (_weatherView == null) _weatherView = gameObject.AddComponent<WeatherStreaksView>();
            _weatherView.driver = this;

            _skyView = GetComponent<AtmosphericSkyView>();
            if (_skyView == null) _skyView = gameObject.AddComponent<AtmosphericSkyView>();
            _skyView.driver = this;
            _skyView.weatherView = _weatherView;

            _motesView = GetComponent<AtmosphereMotesView>();
            if (_motesView == null) _motesView = gameObject.AddComponent<AtmosphereMotesView>();
            _motesView.driver = this;
            _motesView.weatherView = _weatherView;

            _lightRig = GetComponent<DynamicLightRig>();
            if (_lightRig == null) _lightRig = gameObject.AddComponent<DynamicLightRig>();
            _lightRig.driver = this;

            _sprayView = vehicleBody != null ? vehicleBody.GetComponent<WheelSprayView>() : null;
            if (_sprayView == null && vehicleBody != null) _sprayView = vehicleBody.gameObject.AddComponent<WheelSprayView>();
            if (_sprayView != null) _sprayView.driver = this;

            // Phase H2: chassis weight transfer and the reactive lamps/exhaust ride on the vehicle body, exactly
            // like the spray pool does. Both are no-ops below their own levels.
            if (vehicleBody != null)
            {
                _dynamicsView = vehicleBody.GetComponent<VehicleVisualDynamicsView>();
                if (_dynamicsView == null) _dynamicsView = vehicleBody.gameObject.AddComponent<VehicleVisualDynamicsView>();
                _dynamicsView.driver = this;

                _effectsView = vehicleBody.GetComponent<VehicleEffectsView>();
                if (_effectsView == null) _effectsView = vehicleBody.gameObject.AddComponent<VehicleEffectsView>();
                _effectsView.driver = this;

                // Phase I2: the authored material families (paint, rubber, glass, steel) ride on the rig itself.
                _materialBinder = vehicleBody.GetComponent<VehicleMaterialBinder>();
                if (_materialBinder == null) _materialBinder = vehicleBody.gameObject.AddComponent<VehicleMaterialBinder>();
                _materialBinder.driver = this;
                _materialBinder.weathering = vehicleBody.GetComponent<VehicleWeatheringView>();
            }

            // Phase H3: water bodies, ambient wildlife and the relic beacons. All three are LEVEL 5+ and all three
            // are no-ops (or restore what they captured) below it.
            _waterView = GetComponent<WaterSurfaceView>();
            if (_waterView == null) _waterView = gameObject.AddComponent<WaterSurfaceView>();
            _waterView.driver = this;

            _wildlifeView = GetComponent<WildlifeView>();
            if (_wildlifeView == null) _wildlifeView = gameObject.AddComponent<WildlifeView>();
            _wildlifeView.driver = this;

            // Phase I3: the living ecosystem — land animals and fish, alongside the birds rather than instead of them.
            _ecosystemView = GetComponent<WildlifeEcosystemView>();
            if (_ecosystemView == null) _ecosystemView = gameObject.AddComponent<WildlifeEcosystemView>();
            _ecosystemView.driver = this;

            // Phase I4: the living climate. One evaluator, forwarded to the sky, the streaks, the ground, the
            // water, the wildlife and the audio. A no-op below LEVEL 5, like everything else on this list.
            _climateView = GetComponent<DynamicClimateView>();
            if (_climateView == null) _climateView = gameObject.AddComponent<DynamicClimateView>();
            _climateView.driver = this;
            _climateView.skyView = _skyView;
            _climateView.weatherView = _weatherView;
            _climateView.waterView = _waterView;
            _climateView.wildlifeView = _wildlifeView;
            _climateView.ecosystemView = _ecosystemView;
            _climateView.freezeForCapture = freezeWeatherForCapture;
            _climateView.ambientAudio = FindFirstObjectByType<AmbientAudioView>();

            _relicView = GetComponent<RelicBeaconView>();
            if (_relicView == null) _relicView = gameObject.AddComponent<RelicBeaconView>();
            _relicView.driver = this;

            _groundShadows = FindObjectsByType<VehicleGroundShadow>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        }

        /// <summary>Prompt 5: SSAO + the soft contact shadow under every rig.</summary>
        void ApplyAmbientOcclusion(VisualFidelityProfile profile)
        {
            _aoSettings = AmbientOcclusionSettings.FromProfile(profile, ActiveTier());
            string note;
            AmbientOcclusionController.Apply(_aoSettings, out note);
            _aoNote = note;

            if (_groundShadows == null || _groundShadows.Length == 0)
                _groundShadows = FindObjectsByType<VehicleGroundShadow>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < _groundShadows.Length; i++)
                if (_groundShadows[i] != null) _groundShadows[i].Apply(_aoSettings);
        }

        /// <summary>
        /// Phase H1 part B: integrates standing water over time instead of switching it with the level.
        /// The old path set <c>_WayfinderWetness</c> from <see cref="VisualFidelityProfile"/> alone, so the ground
        /// went from dry to soaked in one frame and never dried. Now the fill rises while it rains, dries far more
        /// slowly afterwards, and ripples stop before the ground has finished soaking away
        /// (<see cref="PuddleWetnessRules"/>). Below LEVEL 6 the globals are pinned to zero, which keeps the
        /// ground shader's wet terms exactly neutral — and LEVEL 0 pixel-identical.
        /// </summary>
        void StepPuddles()
        {
            var profile = CurrentProfile;
            int level = profile != null ? profile.Level : RequestedLevel;
            if (level < PuddleWetnessRules.MinimumLevel)
            {
                if (_puddles.Fill != 0f || _puddles.Ripple != 0f)
                {
                    _puddles = default;
                    _puddlesSeeded = false;
                    PublishPuddles();
                }
                return;
            }

            var anchor = _cam != null ? _cam.transform.position : transform.position;
            var biome = Wayfinder.World.WorldHydrology.NearestBiome(anchor.x, anchor.z);
            if (!_puddlesSeeded)
            {
                _puddles = PuddleWetnessRules.Initial(biome);
                _puddlesSeeded = true;
            }
            // Same weather source the streak field uses, so rain, spray and puddles can never disagree.
            WeatherMode mode = _weatherView != null && _weatherView.isActiveAndEnabled
                ? _weatherView.ActiveMode
                : WeatherRules.ModeFor(biome);
            _puddles = PuddleWetnessRules.Step(_puddles, AtmosphericSkyRules.FromWeatherMode(mode), biome,
                Time.deltaTime);
            PublishPuddles();
        }

        void PublishPuddles()
        {
            Shader.SetGlobalFloat(PuddleFillId, _puddles.Fill);
            Shader.SetGlobalFloat(PuddleRippleId, PuddleWetnessRules.RippleStrengthFor(_puddles));
            // Phase I4: the ground's wetness is the climate's, not a constant. The static damp level is kept as a
            // floor so the authored look at LEVEL 5-7 survives, and the rain takes it the rest of the way.
            var climate = ClimateNow;
            if (climate.HasValue && _wetGround.Enabled)
            {
                float wetness = Mathf.Max(_wetGround.Wetness * 0.5f, climate.Value.GroundWetness01);
                Shader.SetGlobalFloat(WetGroundApplication.WetnessGlobal, wetness);
            }
        }

        /// <summary>Prompt 6: publishes the wet-ground globals the Wayfinder shaders read and
        /// re-tunes the stock URP Lit ground materials (smoothness up, albedo down).
        /// LEVEL &lt; 5 restores every captured original, so LEVEL 0 stays identical.
        /// </summary>
        void ApplyWetGround(VisualFidelityProfile profile)
        {
            _wetGround = WetGroundApplication.FromProfile(profile);
            Shader.SetGlobalFloat(WetGroundApplication.WetnessGlobal, _wetGround.Wetness);
            Shader.SetGlobalFloat(WetGroundApplication.PuddleRoughnessGlobal, _wetGround.PuddleRoughness);
            Shader.SetGlobalFloat(WetGroundApplication.DampRoughnessGlobal, _wetGround.DampRoughness);
            Shader.SetGlobalFloat(WetGroundApplication.DarkenGlobal, _wetGround.AlbedoMultiplier);
            // KI-051: the ripple normal perturbation and the mirrored planar pass are
            // still pending; the globals below let a future ground shader opt in.
            Shader.SetGlobalFloat("_WayfinderRippleStrength",
                profile.Has(VisualFeature.WeatherAndMotion) ? 1f : 0f);

            if (!_wetCaptured)
            {
                _wetCaptured = true;
                _wetMaterials.Capture(FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None));
            }
            _wetMaterials.Apply(_wetGround);
        }

        /// <summary>
        /// Phase G2: swaps the generated 256 px ground maps for real 1K CC0 maps when the project ships them.
        /// Below LEVEL 2 every renderer is put back where it was, so the LEVEL 0 parity contract survives a
        /// texture being dropped into <c>Resources/Textures/Ground/</c>. With no files (today) this costs one
        /// cache lookup per ground material and allocates nothing.
        /// </summary>
        void ApplyGroundTextures(VisualFidelityProfile profile)
        {
            if (_groundTextures == null) _groundTextures = new GroundTextureBinder();
            if (!_groundTexturesCaptured)
            {
                _groundTexturesCaptured = true;
                CaptureGroundRenderers();
            }
            // Wetness drives the smoothness blend, so the same gravel is matte in dry weather and glistens in a
            // downpour (SurfaceTextureRules.SmoothnessFor). Clamped to 0..1 by the property.
            var climate = ClimateNow;
            _groundTextures.Wetness01 = climate.HasValue ? Mathf.Clamp01(climate.Value.PrecipitationIntensity01) : 0f;
            _groundTextures.Apply(profile != null ? profile.Level : 0);
        }

        /// <summary>
        /// One ground scan: every renderer in the scene whose material is one of the eight ground surfaces.
        /// Runs at start-up and then only when the streamed world has added or dropped a chunk — never per frame.
        /// </summary>
        void CaptureGroundRenderers()
        {
            if (_groundTextures == null) return;
            _groundTextures.Prune();
            _groundTextures.Capture(FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None));
            _lastGroundChunkCount = _streamer != null ? _streamer.LiveChunkObjectCount : 0;
            _nextGroundScanAt = Time.unscaledTime + GroundRescanIntervalSeconds;
        }

        /// <summary>
        /// BUG 5: the streamed world builds its terrain chunks *after* the driver's first apply, so a one-shot scan
        /// at start-up found no ground at all and every chunk kept the generated 256 px brown map — flat, repeating
        /// brown ground with no real texture on it. This watches the streamer's live chunk count (one int compare,
        /// no scan) and re-scans at most twice a second while it changes, so chunks that stream in during a drive
        /// arrive wearing the CC0 sets too. Below LEVEL 2 nothing happens at all: the LEVEL 0 parity baseline must
        /// not be able to change because a file was added.
        /// </summary>
        void TickGroundRecapture()
        {
            if (_groundTextures == null || _streamer == null) return;
            if (_streamer.LiveChunkObjectCount == _lastGroundChunkCount) return;
            if (Time.unscaledTime < _nextGroundScanAt) return;
            CaptureGroundRenderers();
        }

        /// <summary>Prompts 7-9: pooled lights, vehicle lamps, weather and spray budgets.</summary>
        void ApplyFidelityViews(VisualFidelityProfile profile)
        {
            ApplyWind(profile);
            if (_lightRig != null) _lightRig.Configure(profile, ActiveTier());
            if (_motesView != null) _motesView.Configure(profile, ActiveTier());
            if (_sprayView != null) _sprayView.Configure(profile, ActiveTier());
            if (_dynamicsView != null) _dynamicsView.Configure(profile, ActiveTier());
            if (_effectsView != null) _effectsView.Configure(profile, ActiveTier());
            if (_waterView != null) _waterView.Configure(profile, ActiveTier());
            if (_wildlifeView != null) _wildlifeView.Configure(profile, ActiveTier());
            if (_ecosystemView != null) _ecosystemView.Configure(profile, ActiveTier());
            if (_relicView != null) _relicView.Configure(profile, ActiveTier());

            var lights = FindObjectsByType<VehicleLightRig>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < lights.Length; i++)
                if (lights[i] != null) lights[i].SetActive(profile.Has(VisualFeature.EmissiveAndBloom));

            if (_climateView != null) _climateView.Configure(profile, ActiveTier());
            if (_materialBinder != null) _materialBinder.levelOverride = profile != null ? profile.Level : RequestedLevel;
            if (_weatherView != null && (_climateView == null || !_climateView.Active))
            {
                var biome = Wayfinder.World.WorldHydrology.NearestBiome(
                    _cam != null ? _cam.transform.position.x : transform.position.x,
                    _cam != null ? _cam.transform.position.z : transform.position.z);
                _weatherView.Configure(profile, ActiveTier(), WeatherRules.ModeFor(biome));
            }
        }

        /// <summary>
        /// Phase F3: the global the foliage shader reads. Strictly zero below LEVEL 2, so the baseline picture
        /// (and the LEVEL 0 parity contract) is untouched, and the clock only advances when there is wind to
        /// animate.
        /// </summary>
        void ApplyWind(VisualFidelityProfile profile)
        {
            bool windy = profile != null && RequestedLevel >= 2;
            _windStrength = windy ? (profile.Has(VisualFeature.WeatherAndMotion) ? 1f : 0.55f) : 0f;
            Shader.SetGlobalFloat("_WayfinderWindStrength", _windStrength);
            if (_windStrength > 0f) Shader.SetGlobalFloat("_WayfinderWindTime", Time.unscaledTime);

            // Phase I5: the ground detail every LEVEL 3+ terrain shader reads. Strictly off below LEVEL 3, so the
            // LEVEL 0-2 parity contract holds by construction rather than by remembering to check.
            bool groundDetail = Wayfinder.World.TerrainSurfaceRules.ActiveAtLevel(RequestedLevel);
            Shader.SetGlobalFloat("_WayfinderGroundMacro", groundDetail ? 1f : 0f);
            Shader.SetGlobalColor("_WayfinderRockColor", RockTone);
            if (!groundDetail)
            {
                Shader.SetGlobalFloat("_WayfinderCloudShadow", 0f);
                Shader.SetGlobalVector("_WayfinderCloudShadowOffset", Vector4.zero);
            }

            // The default wind vector, replaced by the climate the moment it is active (DynamicClimateView owns
            // it from LEVEL 5). A calm, steady breeze along +X so a LEVEL 3-4 forest still breathes.
            bool foliageWind = Wayfinder.World.FoliageWindRules.ActiveAtLevel(RequestedLevel);
            if (foliageWind && (_climateView == null || !_climateView.Active))
            {
                Wayfinder.World.FoliageWindRules.WindPacked(foliageWind ? 4f : 0f, 0f, Time.unscaledTime,
                    out float windX, out float windY, out float windPhase, out float windSway);
                Shader.SetGlobalVector("_WayfinderWindVec", new Vector4(windX, windY, windPhase, windSway));
            }
            else if (!foliageWind)
            {
                Shader.SetGlobalVector("_WayfinderWindVec", Vector4.zero);
            }

            // Backlit foliage: the sun's elevation (from the sky ladder when it is running, otherwise a midday
            // default) and the cloud cover decide how much light comes through the needles.
            var sky = CurrentSky;
            float elevation = sky != null ? sky.SunElevationDeg : 30f;
            float cloudCover = _climateView != null && _climateView.Active ? _climateView.Snapshot.CloudCover01 : 0.2f;
            float backlit = foliageWind
                ? Wayfinder.World.FoliageWindRules.BacklitWeight(elevation, cloudCover, -1f)
                : 0f;
            Shader.SetGlobalFloat("_WayfinderFoliageBacklit", backlit);
            Shader.SetGlobalColor("_WayfinderFoliageGlowColor", FoliageGlow);
        }

        /// <summary>The authored granite tone steep ground blends toward (Phase I5).</summary>
        static readonly Color RockTone = new Color(0.44f, 0.43f, 0.40f, 1f);
        /// <summary>The warm light a backlit canopy transmits at golden hour (Phase I5).</summary>
        static readonly Color FoliageGlow = new Color(1f, 0.74f, 0.42f, 1f);

        /// <summary>
        /// Phase I5: how visible a headlight beam is in the air it crosses. Rain, snow and mist scatter light, so
        /// the cone brightens in bad weather and fades to nothing in daylight — the difference between a beam you
        /// can see in a downpour and one that looks switched off.
        /// </summary>
        void UpdateBeamScatter()
        {
            if (coneView == null) return;
            var climate = ClimateNow;
            var sky = CurrentSky;
            bool night = sky != null ? sky.IsNight : false;
            // BUG 4: the cones follow the sun. Published every frame (not once), so a sunset that happens while the
            // player is driving switches the beams on instead of leaving two white cones over the bonnet all day.
            coneView.sunElevationDegrees = sky != null
                ? sky.SunElevationDeg
                : AtmosphericSkyRules.SunElevationDeg(0.42f);
            float precipitation = climate.HasValue ? climate.Value.PrecipitationIntensity01 : 0f;
            float fog = climate.HasValue ? climate.Value.FogDensity01 : 0f;
            float gain = VehicleEffectsRules.BeamScatterGain(precipitation, fog, night);
            // The authored LEVEL 7 cone already carries BeamBaseGain; normalise so a dry clear night is unchanged.
            coneView.scatterGain = Mathf.Clamp(gain / Mathf.Max(0.001f, VehicleEffectsRules.BeamBaseGain), 0f, 2.5f);
        }

        float _windStrength;

        /// <summary>Current foliage sway amplitude; exactly 0 at LEVEL 0 and LEVEL 1.</summary>
        public float WindStrength => _windStrength;

        void Update()
        {
            UpdateVehicleSpeed();
            StepPuddles();
            UpdateBeamScatter();
            TickGroundRecapture();
            if (!freezeWeatherForCapture)
            {
                _weatherTime += Time.deltaTime;
            }

            if (!listenForDigitKeys) return;
            var keyboard = Keyboard.current;
            if (keyboard == null) return;
            if (keyboard.digit0Key.wasPressedThisFrame) SetLevel(0);
            else if (keyboard.digit1Key.wasPressedThisFrame) SetLevel(1);
            else if (keyboard.digit2Key.wasPressedThisFrame) SetLevel(2);
            else if (keyboard.digit3Key.wasPressedThisFrame) SetLevel(3);
            else if (keyboard.digit4Key.wasPressedThisFrame) SetLevel(4);
            else if (keyboard.digit5Key.wasPressedThisFrame) SetLevel(5);
            else if (keyboard.digit6Key.wasPressedThisFrame) SetLevel(6);
            else if (keyboard.digit7Key.wasPressedThisFrame) SetLevel(7);
            else if (keyboard.digit8Key.wasPressedThisFrame) SetLevel(8);
            else if (keyboard.digit9Key.wasPressedThisFrame) SetLevel(9);
        }

        void UpdateVehicleSpeed()
        {
            if (vehicleBody == null) return;
            float dt = Time.unscaledDeltaTime;
            if (dt > 0.0001f)
            {
                _vehicleSpeedKph = Vector3.Distance(vehicleBody.position, _lastVehiclePos) / dt * 3.6f;
            }
            _lastVehiclePos = vehicleBody.position;
        }

        /// <summary>
        /// The live draw path. Every instanced field the fidelity level turns on is drawn here, once per frame, in
        /// the order that keeps transparency sane: weather, wheel spray, floating matter, exhaust, then the living
        /// world (birds, fireflies, herd, shoal) and the relic beacons.
        ///
        /// Until this fix only <see cref="DrawWeather"/> and <see cref="DrawWheelSpray"/> were called here — motes,
        /// exhaust, wildlife, the ecosystem and the relic beacons were drawn **only** from
        /// <see cref="RenderImmediate"/>, which the offline capture tool calls and gameplay never does. On a phone
        /// that meant a world with no animals, no birds, no fish, no exhaust and no beacons at any LEVEL.
        /// </summary>
        void LateUpdate()
        {
            var cam = _cam != null ? _cam : Camera.main;
            if (cam == null) return;
            DrawWeather(cam);
            DrawWheelSpray(cam);
            DrawMotes(cam);
            DrawExhaust(cam);
            DrawWildlife(cam);
            DrawEcosystem(cam);
            DrawRelicBeacons(cam);
            ApplyCameraShake();
        }

        float WeatherNow() => freezeWeatherForCapture ? frozenWeatherTime : _weatherTime;

        public void RenderImmediate(Camera camera)
        {
            DrawWeather(camera);
            DrawWheelSpray(camera);
            DrawMotes(camera);
            DrawExhaust(camera);
            DrawWildlife(camera);
            DrawEcosystem(camera);
            DrawRelicBeacons(camera);
        }

        /// <summary>Phase H3: ambient wildlife (WildlifeView).</summary>
        void DrawWildlife(Camera camera)
        {
            if (_wildlifeView == null) return;
            _wildlifeView.freezeForCapture = freezeWeatherForCapture;
            _wildlifeView.frozenTimeSeconds = frozenWeatherTime;
            _wildlifeView.Draw(camera);
        }

        /// <summary>Phase I3: land animals and fish (WildlifeEcosystemView).</summary>
        void DrawEcosystem(Camera camera)
        {
            if (_ecosystemView == null) return;
            _ecosystemView.freezeForCapture = freezeWeatherForCapture;
            _ecosystemView.frozenTimeSeconds = frozenWeatherTime;
            _ecosystemView.Draw(camera);
        }

        /// <summary>Phase H3 / KI-047: the visible relic beacons (RelicBeaconView).</summary>
        void DrawRelicBeacons(Camera camera)
        {
            if (_relicView == null) return;
            _relicView.freezeForCapture = freezeWeatherForCapture;
            _relicView.frozenTimeSeconds = frozenWeatherTime;
            _relicView.Draw(camera);
        }

        /// <summary>The relic beacon view, so the session owner can hand it the authored relics.</summary>
        public RelicBeaconView RelicBeacons => _relicView;
        /// <summary>The wildlife view, so the horn can startle it.</summary>
        public WildlifeView Wildlife => _wildlifeView;
        /// <summary>Phase I3: the land-animal herd and the fish shoal.</summary>
        public WildlifeEcosystemView WildlifeEcosystem => _ecosystemView;
        /// <summary>Phase H3: the water view, whose wake the fish react to.</summary>
        public WaterSurfaceView Water => _waterView;

        /// <summary>Phase I4: the climate view that owns the living weather (null until the views exist).</summary>
        public DynamicClimateView Climate => _climateView;

        /// <summary>
        /// The climate snapshot this frame, or <c>null</c> below LEVEL 5 (where the static per-biome weather
        /// still governs). Every view reads the same snapshot, so they can never disagree.
        /// </summary>
        /// <summary>Phase I2: the binder that owns the rig's authored material families (null before Awake).</summary>
        public VehicleMaterialBinder Materials => _materialBinder;

        public Wayfinder.World.ClimateSnapshot? ClimateNow =>
            _climateView != null && _climateView.Active ? _climateView.Snapshot : (Wayfinder.World.ClimateSnapshot?)null;

        /// <summary>The pace the player chose in Settings (Phase I4); applied by <c>VerticalSliceDriver</c>.</summary>
        public void SetClimatePace(Wayfinder.World.ClimatePace pace)
        {
            if (_climateView != null) _climateView.SetPace(pace);
        }

        /// <summary>Phase H2: the pooled exhaust plume (VehicleEffectsView).</summary>
        void DrawExhaust(Camera camera)
        {
            if (_effectsView == null) return;
            _effectsView.Draw(camera);
        }

        /// <summary>Phase H1: the instanced floating-matter field (AtmosphereMotesView).</summary>
        void DrawMotes(Camera camera)
        {
            if (_motesView == null) return;
            _motesView.freezeForCapture = freezeWeatherForCapture;
            _motesView.frozenTimeSeconds = frozenWeatherTime;
            _motesView.Draw(camera);
        }

        /// <summary>Prompt 9: the instanced weather field (WeatherStreaks.shader).</summary>
        void DrawWeather(Camera camera)
        {
            if (_weatherView == null) return;
            _weatherView.freezeForCapture = freezeWeatherForCapture;
            _weatherView.frozenTimeSeconds = frozenWeatherTime;
            _weatherView.Draw(camera);
        }

        /// <summary>Prompt 9: pooled wheel spray (visual only; never touches physics).</summary>
        void DrawWheelSpray(Camera camera)
        {
            if (_sprayView == null) return;
            _sprayView.Draw(camera);
        }

        void ApplyCameraShake()
        {
            var profile = CurrentProfile;
            if (profile == null || _cam == null) return;
            _cam.transform.position -= _cameraShakeOffset;
            _cameraShakeOffset = Vector3.zero;
            float speed = _vehicleSpeedKph;
            float amp = WeatherMotionRules.CameraShakeAmplitude(speed, profile.CameraShakeAtHighSpeed, reducedCameraMotion);
            if (amp <= 0f) return;
            _shakeTime += Time.unscaledDeltaTime;
            long frame = (long)(_shakeTime * 30f);
            float nx = WeatherMotionRules.GrainValue((ulong)VisualFidelity.CanonicalVisualSeed, frame) - 0.5f;
            float ny = WeatherMotionRules.GrainValue((ulong)VisualFidelity.CanonicalVisualSeed ^ 0x9E37UL, frame) - 0.5f;
            _cameraShakeOffset = new Vector3(nx, ny, 0f) * amp * 2f;
            _cam.transform.position += _cameraShakeOffset;
        }

        public string GameplayFingerprint()
        {
            Transform body = vehicleBody;
            if (body == null)
            {
                var go = GameObject.Find("PlayerVehicle") ?? GameObject.Find("ScoutS1");
                body = go != null ? go.transform : (_cam != null ? _cam.transform : transform);
            }
            var p = body.position;
            var e = body.eulerAngles;
            return VisualCaptureCompare.GameplayFingerprint(
                (ulong)VisualFidelity.CanonicalVisualSeed, p.x, p.y, p.z, e.y, 0, 0);
        }

        void OnDisable()
        {
            // Phase H4: never leave a widened chunk budget behind on the shared scheduler.
            if (_streamer != null && _streamer.BuildScheduler != null)
                _streamer.BuildScheduler.MaxChunksPerFrame = ChunkBuildScheduler.DefaultMaxChunksPerFrame;
            // Leaving the ladder restores the scene exactly (LEVEL 0 semantics),
            // except when the whole scene is going away.
            if (_captured && CurrentProfile != null && CurrentProfile.Level != 0)
            {
                var baseline = VisualFidelityProfile.ForLevel(0);
                ApplyProfile(baseline);
                if (coneView != null) coneView.SetLevelActive(false);
                CurrentProfile = baseline;
                EffectiveLevel = 0;
            }
        }
    }
}
