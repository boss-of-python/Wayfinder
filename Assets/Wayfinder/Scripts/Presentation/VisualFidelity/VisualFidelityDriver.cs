using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Wayfinder.Core;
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
    /// Compiled by real Unity in cloud runs 51945791273+ (KI-056/057); still
    /// unverified at runtime (KI-050): no editor/device has run it yet.
    /// Shipped scenes enable digit-key switching, and mobile builds get the
    /// on-screen FX button (KI-058). Motion blur is added by reflection so a
    /// URP version without it degrades to a warning instead of a compile break.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VisualFidelityDriver : MonoBehaviour
    {
        [Header("LEVEL (0 = today's look, 9 = film grade)")]
        [Range(0, 9)] public int requestedLevel;
        public VisualFidelityTier visualTier = VisualFidelityTier.Balanced;
        public bool useTierOverride;
        public bool listenForDigitKeys = true;
        /// <summary>On-screen "FX LEVEL n" button (a tap cycles 0->9->0). Drawn only
        /// on mobile platforms, where there is no digit keyboard (KI-058); desktop
        /// and editor captures never see it, so LEVEL 0 stays pixel-identical there.
        /// Disable in the inspector to remove it from mobile gameplay too.</summary>
        public bool showOnScreenLevelButton = true;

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
        AnisotropicFiltering _origAniso;
        bool _origPostProcessing;
        bool _origRequiresDepth;
        float _origChaseSmoothing;
        float _origProbeIntensity;
        bool _origProbeEnabled;

        // Weather streaks (LEVEL 8).
        Mesh _weatherMesh;
        Material _weatherMaterial;
        Vector3[] _weatherOffsets;
        float[] _weatherSpeeds;
        Matrix4x4[] _weatherChunk = new Matrix4x4[1023];
        float _weatherTime;
        Vector3 _lastVehiclePos;
        float _vehicleSpeedKph;
        float _shakeTime;

        void Awake()
        {
            _cam = cameraOverride != null ? cameraOverride : GetComponent<Camera>();
            if (_cam == null) _cam = Camera.main;
            if (chaseCamera == null && _cam != null) chaseCamera = _cam.GetComponent<ChaseCameraBehaviour>();
            if (coneView == null) coneView = FindFirstObjectByType<VolumetricConeView>();
            CaptureOriginals();
            EnsureVolume();
            EnsureWeatherAssets();
            if (vehicleBody != null) _lastVehiclePos = vehicleBody.position;
        }

        void Start()
        {
            SetLevel(requestedLevel);
        }

        void CaptureOriginals()
        {
            if (_captured) return;
            _captured = true;
            if (_cam == null) _cam = Camera.main;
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

            var additional = _cam != null ? _cam.GetComponent<UniversalAdditionalCameraData>() : null;
            _origPostProcessing = additional != null && additional.renderPostProcessing;
            _origRequiresDepth = additional != null && additional.requiresDepthTexture;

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
            return VisualFidelityTierRules.ParseTier(name);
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
            if (coneView != null) coneView.SetLevelActive(CurrentProfile.Has(VisualFeature.VolumetricLight));
        }

        public string StatusLine()
        {
            var p = CurrentProfile;
            if (p == null) return "LEVEL unset";
            return string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "{0} (effective {1}, tier {2}, tonemap {3}, cost ~{4:0.00})",
                VisualFidelity.Name(RequestedLevel), EffectiveLevel, ActiveTier(), p.Tonemapping, p.EstimatedCostUnits);
        }

        void ApplyProfile(VisualFidelityProfile profile)
        {
            if (_cam == null) _cam = Camera.main;
            if (_cam != null)
            {
                _cam.allowHDR = profile.EnableHdrBuffer;
                var additional = _cam.GetComponent<UniversalAdditionalCameraData>();
                if (additional != null)
                {
                    additional.renderPostProcessing = profile.Level >= 3 ? true : _origPostProcessing;
                    additional.requiresDepthTexture = profile.Level >= 4 ? true : _origRequiresDepth;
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
            }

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

            // Anisotropic filtering so the ground stays sharp in the distance (prompt 3).
            QualitySettings.anisotropicFiltering =
                profile.AnisotropicFilteringLevel > 0 ? AnisotropicFiltering.ForceEnable : _origAniso;

            ApplyProbe(profile);

            // Camera weight (prompt 9): extra follow lag from LEVEL 8 only.
            if (chaseCamera != null && _captured)
            {
                chaseCamera.positionSmoothingSeconds = _origChaseSmoothing + profile.CameraLagSeconds;
            }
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

        static Color ToColor(LinearRgb rgb) => new Color(rgb.R, rgb.G, rgb.B, 1f);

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
        }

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
                    SetReflectionRefreshEveryFrame(_probe);
                    _probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
                    _probe.boxProjection = true;
                    _probe.blendDistance = 2f;
                    _origProbeIntensity = _probe.intensity;
                    _origProbeEnabled = _probe.enabled;
                }
                _probe.enabled = true;
                _probe.intensity = profile.SkyEnvironmentIntensity;
                // No manual Render(): cloud run 51944205411 proved this Unity
                // version has no ReflectionProbe.Render() (CS1061) and no
                // ReflectionProbeRefreshMode.ViaScript (CS0117). The realtime
                // probe refreshes per its refresh mode (set above).
            }
            else if (_probe != null)
            {
                _probe.intensity = _captured ? _origProbeIntensity : _probe.intensity;
                if (_probeCreatedByDriver) _probe.enabled = false;
                else _probe.enabled = _captured ? _origProbeEnabled : _probe.enabled;
            }
        }

        /// <summary>Sets the probe's refresh mode to its per-frame value by
        /// reflection, picking whichever enum member name contains "Frame".
        /// Compile-safe across Unity versions whose enum members differ
        /// (cloud run 51944205411: no `ViaScript` member in 6000.3).</summary>
        static void SetReflectionRefreshEveryFrame(ReflectionProbe probe)
        {
            try
            {
                var prop = typeof(ReflectionProbe).GetProperty("refreshMode",
                    BindingFlags.Public | BindingFlags.Instance);
                if (prop == null || !prop.CanWrite || !prop.PropertyType.IsEnum) return;
                string chosen = null;
                foreach (string name in Enum.GetNames(prop.PropertyType))
                {
                    if (name.IndexOf("Frame", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        chosen = name;
                        break;
                    }
                }
                if (chosen == null) return; // leave the editor default untouched
                prop.SetValue(probe, Enum.Parse(prop.PropertyType, chosen), null);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Wayfinder] Could not set reflection probe refresh mode: " + ex.Message);
            }
        }

        void EnsureWeatherAssets()
        {
            _weatherMesh = VisualMeshFactory.UnitBox();
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            if (shader != null)
            {
                _weatherMaterial = new Material(shader) { name = "WayfinderWeather" };
                _weatherMaterial.color = new Color(0.75f, 0.82f, 0.95f, 0.55f);
            }

            var rng = new StableRandom((ulong)VisualFidelity.CanonicalVisualSeed ^ 0x51AB33UL);
            _weatherOffsets = new Vector3[3000];
            _weatherSpeeds = new float[3000];
            for (int i = 0; i < _weatherOffsets.Length; i++)
            {
                _weatherOffsets[i] = new Vector3(
                    rng.Range(-22f, 22f), rng.Range(0f, 22f), rng.Range(-22f, 22f));
                _weatherSpeeds[i] = rng.Range(8f, 14f);
            }
        }

        void OnGUI()
        {
            if (!showOnScreenLevelButton || !Application.isMobilePlatform) return;
            const float w = 176f;
            const float h = 46f;
            string label = EffectiveLevel != RequestedLevel
                ? "FX LEVEL " + RequestedLevel + " (eff " + EffectiveLevel + ") >"
                : "FX LEVEL " + RequestedLevel + "  >";
            if (GUI.Button(new Rect(10f, Screen.height - h - 10f, w, h), label))
                SetLevel((RequestedLevel + 1) % 10);
        }

        void Update()
        {
            _weatherTime += Time.unscaledDeltaTime;
            UpdateVehicleSpeed();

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

        void LateUpdate()
        {
            DrawWeather();
            ApplyCameraShake();
        }

        float WeatherNow() => freezeWeatherForCapture ? frozenWeatherTime : _weatherTime;

        void DrawWeather()
        {
            var profile = CurrentProfile;
            if (profile == null || profile.WeatherParticleCount <= 0 || _weatherMaterial == null || _cam == null) return;

            float t = WeatherNow();
            Vector3 centre = _cam.transform.position;
            Vector3 lean = Vector3.zero;
            if (vehicleBody != null) lean = -vehicleBody.forward * (_vehicleSpeedKph * 0.04f);
            lean += Vector3.down * 0.35f;

            int total = Math.Min(profile.WeatherParticleCount, _weatherOffsets.Length);
            var rotation = Quaternion.Euler(lean.z * 8f, 0f, -lean.x * 8f);
            var scale = new Vector3(0.012f, 0.38f, 0.012f);
            for (int start = 0; start < total; start += _weatherChunk.Length)
            {
                int n = Math.Min(_weatherChunk.Length, total - start);
                for (int i = 0; i < n; i++)
                {
                    int idx = start + i;
                    var o = _weatherOffsets[idx];
                    // Offsets wrap in a 44×44×22 box around the camera; they also
                    // drift with the lean so rain streaks slant with speed.
                    var pos = new Vector3(
                        centre.x + (Mathf.Repeat(o.x + lean.x * t + 22f, 44f) - 22f),
                        centre.y - 2f + Mathf.Repeat(o.y - _weatherSpeeds[idx] * t, 22f),
                        centre.z + (Mathf.Repeat(o.z + lean.z * t + 22f, 44f) - 22f));
                    _weatherChunk[i] = Matrix4x4.TRS(pos, rotation, scale);
                }
                Graphics.DrawMeshInstanced(_weatherMesh, 0, _weatherMaterial, _weatherChunk, n,
                    null, UnityEngine.Rendering.ShadowCastingMode.Off, false, gameObject.layer, _cam);
            }
        }

        void ApplyCameraShake()
        {
            var profile = CurrentProfile;
            if (profile == null || _cam == null) return;
            float speed = _vehicleSpeedKph;
            float amp = WeatherMotionRules.CameraShakeAmplitude(speed, profile.CameraShakeAtHighSpeed, reducedCameraMotion);
            if (amp <= 0f) return;
            _shakeTime += Time.unscaledDeltaTime;
            long frame = (long)(_shakeTime * 30f);
            float nx = WeatherMotionRules.GrainValue((ulong)VisualFidelity.CanonicalVisualSeed, frame) - 0.5f;
            float ny = WeatherMotionRules.GrainValue((ulong)VisualFidelity.CanonicalVisualSeed ^ 0x9E37UL, frame) - 0.5f;
            _cam.transform.position += new Vector3(nx, ny, 0f) * amp * 2f;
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
