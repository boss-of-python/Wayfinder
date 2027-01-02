using System;
using UnityEngine;
using UnityEngine.Rendering;
using Wayfinder.Core;
using Wayfinder.World;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Prompt 9 / LEVEL 8 GPU weather (KI-051): a camera-centred box of instanced
    /// streaks drawn with <c>Assets/Wayfinder/Shaders/WeatherStreaks.shader</c>.
    ///
    /// Why the shader does the wrapping: the previous CPU path rebuilt up to 3000
    /// matrices per frame, and any discontinuity in the drift accumulator (a
    /// teleport, a pause, a level switch) snapped the whole field elsewhere — the
    /// ISS-008 bug class. Here the instance matrices are written once per
    /// (mode, count) change and never again; only two scalars advance per frame,
    /// both integrated in <see cref="WeatherRules"/>' spirit.
    ///
    /// The view owns no gameplay state, never touches physics, and is a no-op at
    /// LEVEL &lt; 8 or on a tier whose streak budget is zero.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(210)]
    public sealed class WeatherStreaksView : MonoBehaviour
    {
        public const string ShaderName = "Wayfinder/WeatherStreaks";
        /// <summary>Fallback when the project shader is missing (URP Unlit still instanced).</summary>
        public const string FallbackShaderName = "Universal Render Pipeline/Unlit";

        [Header("Optional overrides (blank = follow the driver)")]
        public Camera cameraOverride;
        public VisualFidelityDriver driver;
        public VisualFidelityTier tier = VisualFidelityTier.High;
        /// <summary>0 = resolve from <see cref="WorldHydrology.NearestBiome"/> each frame.</summary>
        public WeatherMode modeOverride = WeatherMode.None;
        public bool freezeForCapture;
        public float frozenTimeSeconds = 12.5f;
        /// <summary>Snapshot hook for captures: publish these globals every frame.</summary>
        public bool publishRippleGlobals = true;

        public WeatherMode ActiveMode { get; private set; }

        /// <summary>Phase I4: the living climate owns the mode, the density and the slant while this is true.</summary>
        public bool useClimate;
        /// <summary>0..1 of the built streaks that are actually drawn — the climate's rain intensity.</summary>
        public float intensityScale = 1f;
        /// <summary>Wind slant added to the driving shear, in the shader's lean units (-1..1).</summary>
        public float windLean;

        /// <summary>0..1 rain strength for the audio bed: 1 when rain is actually falling.</summary>
        public float RainIntensity =>
            ActiveMode == WeatherMode.Rain && ActiveCount > 0 ? Mathf.Clamp01(intensityScale) : 0f;
        public int ActiveCount { get; private set; }
        public string LastNote { get; private set; } = "weather idle";

        Camera _cam;
        Material _material;
        Mesh _mesh;
        Matrix4x4[] _instances = Array.Empty<Matrix4x4>();
        Matrix4x4[] _chunk = new Matrix4x4[1023];
        int _builtCount;
        WeatherMode _builtMode;
        float _streakLength = 1f;
        float _fall;
        Vector3 _drift;
        float _windPhase;
        float _lampTimer;
        float _lampBrightness;
        Light[] _lights = Array.Empty<Light>();
        float _speedKph;
        Vector3 _lastVehiclePos;
        Vector3 _vehiclePos;
        bool _hasVehiclePos;

        static readonly int CentreId = Shader.PropertyToID("_WayfinderWeatherCentre");
        static readonly int HalfExtentId = Shader.PropertyToID("_WayfinderWeatherHalfExtent");
        static readonly int DriftId = Shader.PropertyToID("_WayfinderWeatherDrift");
        static readonly int FallId = Shader.PropertyToID("_WayfinderWeatherFall");
        static readonly int LeanId = Shader.PropertyToID("_WayfinderWeatherLean");
        static readonly int LampId = Shader.PropertyToID("_WayfinderWeatherLamp");
        static readonly int ModeId = Shader.PropertyToID("_WayfinderWeatherMode");
        static readonly int RippleId = Shader.PropertyToID("_WayfinderRippleStrength");

        /// <summary>
        /// Teardown: this view made its material instance, so it destroys it. The unit-box mesh comes from
        /// the shared <see cref="VisualMeshFactory.UnitBox"/> cache and is deliberately never destroyed here.
        /// </summary>
        void OnDestroy()
        {
            if (_material != null) Destroy(_material);
            _material = null;
            _mesh = null;
        }

        void Awake()
        {
            _cam = cameraOverride != null ? cameraOverride : Camera.main;
            if (driver == null) driver = FindFirstObjectByType<VisualFidelityDriver>();
            if (driver != null && driver.Camera != null) _cam = driver.Camera;
            _mesh = VisualMeshFactory.UnitBox();
            EnsureMaterial();
        }

        void EnsureMaterial()
        {
            if (_material != null) return;
            var shader = Shader.Find(ShaderName);
            bool fallback = shader == null;
            if (fallback) shader = Shader.Find(FallbackShaderName);
            if (shader == null)
            {
                LastNote = "no weather shader";
                Debug.LogWarning("[Wayfinder] Neither " + ShaderName + " nor " + FallbackShaderName +
                                 " is available; weather streaks stay off.");
                return;
            }
            _material = new Material(shader) { name = "WayfinderWeatherStreaks" };
            _material.enableInstancing = true;
            if (_material.HasProperty("_BaseColor"))
                _material.SetColor("_BaseColor", new Color(0.78f, 0.84f, 0.96f, 0.16f));
            if (fallback)
            {
                // URP Unlit needs its blend state spelled out; the Wayfinder shader
                // already declares transparent blending.
                _material.SetFloat("_Surface", 1f);
                _material.SetFloat("_Blend", 0f);
                _material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                _material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                _material.SetFloat("_ZWrite", 0f);
                _material.SetOverrideTag("RenderType", "Transparent");
                _material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                _material.renderQueue = (int)RenderQueue.Transparent;
            }
            LastNote = fallback ? "weather via URP Unlit fallback" : "weather via WeatherStreaks.shader";
        }

        /// <summary>
        /// Called by the driver after every level/tier/vehicle change. Rebuilds the
        /// instance matrices only when the mode or count actually changed.
        /// </summary>
        public void Configure(VisualFidelityProfile profile, VisualFidelityTier activeTier, WeatherMode mode)
        {
            if (profile == null) return;
            tier = activeTier;
            if (modeOverride != WeatherMode.None) mode = modeOverride;
            ActiveMode = mode;

            int count = profile.WeatherParticleCount > 0 ? WeatherRules.StreakCountFor(activeTier) : 0;
            if (count > 0 && profile.WeatherParticleCount < count) count = profile.WeatherParticleCount;
            ActiveCount = count;
            if (count <= 0)
            {
                LastNote = profile.WeatherParticleCount > 0 ? "weather idle (tier budget 0)" : "weather off below LEVEL 8";
                return;
            }
            if (count != _builtCount || mode != _builtMode) Build(count, mode);
        }

        void Build(int count, WeatherMode mode)
        {
            if (_instances.Length < count) _instances = new Matrix4x4[count];
            _streakLength = Mathf.Max(0.02f, WeatherRules.StreakLength(mode));
            var scale = mode == WeatherMode.Rain
                ? new Vector3(0.012f, _streakLength, 0.012f)
                : new Vector3(_streakLength, _streakLength, _streakLength);
            var rotation = Quaternion.identity;
            var rng = new StableRandom((ulong)VisualFidelity.CanonicalVisualSeed ^ 0x51AB33UL);
            float extent = WeatherRules.BoxHalfExtentMeters;
            for (int i = 0; i < count; i++)
            {
                // Offsets are static for the life of the buffer; only the shader
                // moves them, which is what keeps a steering input from teleporting
                // the field.
                var offset = new Vector3(
                    rng.Range(-extent, extent),
                    rng.Range(-extent * 0.5f, extent * 0.5f),
                    rng.Range(-extent, extent));
                _instances[i] = Matrix4x4.TRS(offset, rotation, scale);
            }
            _builtCount = count;
            _builtMode = mode;
            _fall %= Mathf.Max(0.01f, extent);
            LastNote = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "weather {0} x{1} ({2})", mode, count, _streakLength.ToString("0.###"));
        }

        void Update()
        {
            TrackVehicle();
            bool frozen = freezeForCapture || (driver != null && driver.freezeWeatherForCapture);
            float dt = Time.deltaTime;
            if (!frozen && dt > 0f)
            {
                _windPhase += dt * 0.35f;
                _fall += WeatherRules.FallSpeed(ActiveMode) * dt;
                float wind = WeatherRules.WindSpeed(ActiveMode, _windPhase);
                _drift += new Vector3(wind, 0f, wind * 0.35f) * dt;
                float half = WeatherRules.BoxHalfExtentMeters;
                _fall %= half;
                _drift = new Vector3(
                    Mathf.Repeat(_drift.x + half, half * 2f) - half,
                    _drift.y,
                    Mathf.Repeat(_drift.z + half, half * 2f) - half);
            }
            _lampTimer -= dt;
            if (_lampTimer <= 0f)
            {
                _lampTimer = 0.25f;
                RefreshLampBrightness();
            }
        }

        void TrackVehicle()
        {
            var body = driver != null ? driver.vehicleBody : null;
            if (body == null) return;
            _vehiclePos = body.position;
            if (_hasVehiclePos && Time.unscaledDeltaTime > 0.0001f)
                _speedKph = Vector3.Distance(_vehiclePos, _lastVehiclePos) / Time.unscaledDeltaTime * 3.6f;
            _lastVehiclePos = _vehiclePos;
            _hasVehiclePos = true;
        }

        void RefreshLampBrightness()
        {
            if (_lights.Length == 0)
                _lights = FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            Vector3 focus = _cam != null ? _cam.transform.position : transform.position;
            float best = 0f;
            for (int i = 0; i < _lights.Length; i++)
            {
                var light = _lights[i];
                if (light == null || !light.enabled || light.type == LightType.Directional) continue;
                float distance = Vector3.Distance(focus, light.transform.position);
                float value = WeatherRules.LampBrightness(distance, light.range);
                if (value > best) best = value;
            }
            _lampBrightness = best;
        }

        /// <summary>Draws the field for one camera (called by the driver in LateUpdate).</summary>
        public void Draw(Camera camera)
        {
            if (ActiveCount <= 0 || _material == null) return;
            var cam = camera != null ? camera : _cam;
            if (cam == null) return;
            if (!_material.enableInstancing)
            {
                LastNote = "weather material lost instancing";
                return;
            }

            bool frozen = freezeForCapture || (driver != null && driver.freezeWeatherForCapture);
            Vector3 centre = cam.transform.position;
            float shear = WeatherRules.SpeedShear(ActiveMode, _speedKph);
            float lean = shear * 0.55f * Mathf.Sign(_speedKph == 0f ? 1f : _speedKph);
            // Phase I4: the wind slants the fall direction, so a gust reads before the HUD says "windy".
            if (useClimate) lean = Mathf.Clamp(lean + windLean, -1f, 1f);

            _material.SetVector(CentreId, centre);
            _material.SetFloat(HalfExtentId, WeatherRules.BoxHalfExtentMeters);
            _material.SetVector(DriftId, frozen ? Vector3.zero : _drift);
            _material.SetFloat(FallId, frozen ? FallIdForCapture() : _fall);
            _material.SetFloat(LeanId, lean);
            _material.SetFloat(LampId, _lampBrightness);
            _material.SetFloat(ModeId, (float)ActiveMode);
            if (publishRippleGlobals)
                Shader.SetGlobalFloat(RippleId, ActiveCount > 0 ? 1f : 0f);

            // Rain density follows the climate instead of being all-or-nothing: a drizzle is a few streaks,
            // a storm is every streak the tier bought.
            int visible = useClimate
                ? Mathf.Clamp(Mathf.RoundToInt(ActiveCount * Mathf.Clamp01(intensityScale)), 0, ActiveCount)
                : ActiveCount;
            for (int start = 0; start < visible; start += _chunk.Length)
            {
                int n = Math.Min(_chunk.Length, visible - start);
                Array.Copy(_instances, start, _chunk, 0, n);
                Graphics.DrawMeshInstanced(_mesh, 0, _material, _chunk, n,
                    null, UnityEngine.Rendering.ShadowCastingMode.Off, false, gameObject.layer, cam);
            }
        }

        float FallIdForCapture()
        {
            float t = driver != null ? driver.frozenWeatherTime : frozenTimeSeconds;
            return Mathf.Repeat(WeatherRules.FallSpeed(ActiveMode) * t, WeatherRules.BoxHalfExtentMeters);
        }

        /// <summary>
        /// Phase I4: the climate decides the weather, the density and the slant. Rain vs snow is the climate's
        /// call too (Highlands below 1.5 °C), so the two can no longer disagree.
        /// </summary>
        public void ApplyClimate(in Wayfinder.World.ClimateSnapshot snapshot, WorldBiome biome, bool frozen)
        {
            useClimate = true;
            var mode = ModeForClimate(snapshot, biome);
            if (modeOverride != WeatherMode.None) mode = modeOverride;

            if (mode != ActiveMode)
            {
                ActiveMode = mode;
                // Rebuild the field for the new family (rain streaks, snow flakes, dust motes) at the count the
                // tier already bought; nothing is allocated once the buffer is big enough.
                if (mode != WeatherMode.None && _builtCount > 0) Build(_builtCount, mode);
            }

            switch (ActiveMode)
            {
                case WeatherMode.Rain:
                    intensityScale = Mathf.Clamp01(0.12f + 0.95f * snapshot.PrecipitationIntensity01);
                    break;
                case WeatherMode.Snow:
                    intensityScale = Mathf.Clamp01(0.20f + 0.90f * snapshot.PrecipitationIntensity01);
                    break;
                case WeatherMode.Dust:
                    intensityScale = Mathf.Clamp01(0.15f + 0.75f * snapshot.WindSpeedMps /
                        Wayfinder.World.DynamicClimateRules.MaxWindSpeedMps);
                    break;
                default:
                    intensityScale = 0f;
                    break;
            }

            float windFraction = Mathf.Clamp01(snapshot.WindSpeedMps / Wayfinder.World.DynamicClimateRules.MaxWindSpeedMps);
            float bearing = Mathf.Sin(snapshot.WindDirectionRad + Mathf.PI * 0.5f);
            windLean = Mathf.Clamp(bearing * windFraction * 0.8f, -1f, 1f);
        }

        /// <summary>The streak family a snapshot asks for, given the biome it is happening in.</summary>
        public static WeatherMode ModeForClimate(in Wayfinder.World.ClimateSnapshot snapshot, WorldBiome biome)
        {
            switch (snapshot.DominantWeather)
            {
                case WeatherState.Rain:
                case WeatherState.Storm: return WeatherMode.Rain;
                case WeatherState.Snow: return WeatherMode.Snow;
                case WeatherState.Wind: return biome == WorldBiome.Canyon ? WeatherMode.Dust : WeatherMode.None;
                default: return WeatherMode.None;
            }
        }

        public void SetBiome(WorldBiome biome)
        {
            if (modeOverride != WeatherMode.None) return;
            ActiveMode = WeatherRules.ModeFor(biome);
        }
    }
}
