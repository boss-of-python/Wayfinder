using System;
using UnityEngine;
using Wayfinder.Core;
using Wayfinder.World;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Phase H1, part A: the engine half of the procedural sky. <see cref="AtmosphericSkyRules"/> decides what
    /// the sky *is* for a given time of day, weather and biome; this component only hands those numbers to
    /// <c>Wayfinder/Sky</c> as shader globals and owns the material's lifetime.
    ///
    /// Levels below <see cref="MinimumLevel"/> are untouched: <see cref="Apply"/> returns false, any skybox this
    /// view replaced is put back, and the driver's LEVEL 3 procedural sky (or the scene's own skybox at LEVEL 0)
    /// takes over again. That is what keeps LEVEL 0 parity exact.
    ///
    /// The environment probe is refreshed through <c>DynamicGI.UpdateEnvironment()</c> so realtime reflections
    /// actually sample this dome, but on a budget: a PMREM rebake every <see cref="EnvironmentRefreshSeconds"/>
    /// while the sun keeps moving, not once per frame.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(205)]
    public sealed class AtmosphericSkyView : MonoBehaviour
    {
        public const string ShaderName = "Wayfinder/Sky";
        public const string FallbackShaderName = "Skybox/Procedural";

        /// <summary>First visual level that draws the new dome. One definition, in the engine-free rules.</summary>
        public const int MinimumLevel = AtmosphericSkyRules.MinimumLevel;
        /// <summary>Seconds between environment-probe rebakes while the sun is moving.</summary>
        public const float EnvironmentRefreshSeconds = 20f;

        [Header("References (auto-found when left empty)")]
        public VisualFidelityDriver driver;
        /// <summary>Optional simulation clock. When null the view runs its own day cycle.</summary>
        public SimulationTime clock;

        [Header("Time of day")]
        public bool followSimulationClock = true;
        /// <summary>Used when <see cref="clock"/> is null: 0 = midnight, 0.5 = noon. Matches the clock default.</summary>
        public float startTimeOfDay01 = 0.42f;
        /// <summary>Own day cycle length when there is no simulation clock. 0 freezes time.</summary>
        public float dayCycleSeconds = SimulationTime.DayLengthSeconds;
        /// <summary>Capture hook: pins the clock so a screenshot pair differs only by level.</summary>
        public bool freezeForCapture;
        public float frozenTimeOfDay01 = 0.42f;

        [Header("Weather")]
        /// <summary>0 = resolve from the biome each frame; otherwise override the sky's weather.</summary>
        public bool overrideWeather;
        public WeatherState weatherOverride = WeatherState.Clear;
        /// <summary>Reads <see cref="WeatherStreaksView.ActiveMode"/> when present so sky and rain agree.</summary>
        public bool followWeatherView = true;
        public WeatherStreaksView weatherView;

        /// <summary>
        /// Phase I4: when the living climate is running, the sky takes its weather, cloud cover, cloud speed and
        /// lightning from the one snapshot instead of the static per-biome table.
        /// </summary>
        public bool useClimate;

        /// <summary>The climate snapshot this frame; only meaningful while <see cref="useClimate"/> is true.</summary>
        public Wayfinder.World.ClimateSnapshot climate;

        public bool Active { get; private set; }
        /// <summary>True while <see cref="RenderSettings.skybox"/> holds this view's material.</summary>
        public bool OwnsSkybox { get; private set; }
        public SkyAtmosphere LastAtmosphere { get; private set; }
        public WeatherState ActiveWeather { get; private set; }
        public WorldBiome ActiveBiome { get; private set; }
        public string LastNote { get; private set; } = "sky idle";
        /// <summary>Number of environment-probe rebakes performed; asserted by the diagnostics overlay.</summary>
        public int EnvironmentRefreshes { get; private set; }

        Material _material;
        Shader _shader;
        Material _previousSkybox;
        bool _usingFallbackShader;
        float _timeOfDay;
        float _cloudOffsetY;
        float _sinceEnvironmentRefresh;
        float _lastRebakeTimeOfDay = -1f;
        Vector2 _cloudOffset;

        static readonly int ZenithId = Shader.PropertyToID("_WayfinderSkyZenith");
        static readonly int HorizonId = Shader.PropertyToID("_WayfinderSkyHorizon");
        static readonly int GroundId = Shader.PropertyToID("_WayfinderSkyGround");
        static readonly int SunDirectionId = Shader.PropertyToID("_WayfinderSunDirection");
        static readonly int SunDiscId = Shader.PropertyToID("_WayfinderSunDiscColor");
        static readonly int CloudCoverageId = Shader.PropertyToID("_WayfinderCloudCoverage");
        static readonly int CloudDensityId = Shader.PropertyToID("_WayfinderCloudDensity");
        static readonly int CloudOffsetId = Shader.PropertyToID("_WayfinderCloudOffset");
        static readonly int StarVisibilityId = Shader.PropertyToID("_WayfinderStarVisibility");
        static readonly int MieGlowId = Shader.PropertyToID("_WayfinderMieGlow");
        static readonly int ExposureId = Shader.PropertyToID("_WayfinderSkyExposure");
        static readonly int FogZenithId = Shader.PropertyToID("_WayfinderFogZenithColor");
        static readonly int FogHorizonId = Shader.PropertyToID("_WayfinderFogHorizonColor");
        static readonly int FogSunId = Shader.PropertyToID("_WayfinderFogSunColor");
        static readonly int FogSunDirectionId = Shader.PropertyToID("_WayfinderFogSunDirection");

        void Awake()
        {
            if (driver == null) driver = FindFirstObjectByType<VisualFidelityDriver>();
            if (weatherView == null) weatherView = FindFirstObjectByType<WeatherStreaksView>();
            _timeOfDay = AtmosphericSkyRules.NormalizeTimeOfDay(startTimeOfDay01);
        }

        /// <summary>
        /// Called by the driver whenever the ladder changes. Returns true when this view now owns the skybox; on
        /// false the caller must run its own sky path (LEVEL 3–4 procedural, or the LEVEL 0 restore).
        /// </summary>
        public bool Apply(VisualFidelityProfile profile)
        {
            bool wanted = profile != null && profile.Level >= MinimumLevel;
            if (!wanted)
            {
                Active = false;
                ReleaseSkybox();
                LastNote = profile == null ? "sky: no profile" : "sky off at LEVEL " + profile.Level;
                return false;
            }

            if (_material == null) BuildMaterial();
            if (_material == null)
            {
                Active = false;
                ReleaseSkybox();
                return false;
            }

            if (!OwnsSkybox)
            {
                _previousSkybox = RenderSettings.skybox;
                RenderSettings.skybox = _material;
                OwnsSkybox = true;
            }

            Active = true;
            _sinceEnvironmentRefresh = EnvironmentRefreshSeconds;   // rebake on the next LateUpdate
            Publish(0f);
            LastNote = "sky LEVEL " + profile.Level + (_usingFallbackShader ? " (fallback shader)" : "");
            return true;
        }

        void BuildMaterial()
        {
            _shader = Shader.Find(ShaderName);
            _usingFallbackShader = false;
            if (_shader == null)
            {
                _shader = Shader.Find(FallbackShaderName);
                _usingFallbackShader = _shader != null;
                if (_shader == null)
                {
                    LastNote = "sky: neither " + ShaderName + " nor " + FallbackShaderName + " found";
                    return;
                }
                Debug.LogWarning("[Wayfinder] " + ShaderName +
                                 " missing; sky falls back to " + FallbackShaderName + " (clouds/stars off).");
            }
            // Material is created once and destroyed in OnDestroy: it is never a shared asset, and the
            // driver never touches RenderSettings.skybox while this view owns it.
            _material = new Material(_shader) { name = "WayfinderAtmosphereSky" };
        }

        void LateUpdate()
        {
            if (!Active) return;
            float dt = Time.deltaTime;
            AdvanceTime(dt);
            Publish(dt);
        }

        /// <summary>Advances the view's own clock. A capture freezes it; a simulation clock is read, not advanced.</summary>
        void AdvanceTime(float dt)
        {
            if (freezeForCapture)
            {
                _timeOfDay = AtmosphericSkyRules.NormalizeTimeOfDay(frozenTimeOfDay01);
                return;
            }
            if (followSimulationClock && clock != null && SimulationTime.DayLengthSeconds > 0f)
            {
                _timeOfDay = AtmosphericSkyRules.NormalizeTimeOfDay(clock.DayTimeSeconds / SimulationTime.DayLengthSeconds);
                return;
            }
            if (dayCycleSeconds > 0f)
                _timeOfDay = AtmosphericSkyRules.NormalizeTimeOfDay(_timeOfDay + dt / dayCycleSeconds);
        }

        /// <summary>Pushes one frame of the atmosphere at the shader. Called from <see cref="Apply"/> with dt = 0.</summary>
        public void Publish(float deltaSeconds)
        {
            if (_material == null) return;

            ActiveWeather = ResolveWeather();
            ActiveBiome = ResolveBiome();
            var sky = AtmosphericSkyRules.Evaluate(_timeOfDay, ActiveWeather, ActiveBiome);
            if (useClimate) ApplyClimateToSky(sky);
            LastAtmosphere = sky;

            // Cloud scroll integrates the rules' speed; it advances only while the view is live, so a
            // paused capture keeps its cloud shape.
            _cloudOffsetY += sky.CloudSpeed * deltaSeconds;
            _cloudOffsetY -= (float)Math.Floor(_cloudOffsetY);
            _cloudOffset = new Vector2(_cloudOffsetY * 0.35f, _cloudOffsetY);

            _material.SetColor(ZenithId, ToColor(sky.ZenithColor));
            _material.SetColor(HorizonId, ToColor(sky.HorizonColor));
            _material.SetColor(GroundId, ToColor(sky.GroundHazeColor));
            _material.SetColor(SunDiscId, ToColor(sky.SunDiscColor));
            _material.SetVector(SunDirectionId, new Vector4(
                sky.SunDirection.X, sky.SunDirection.Y, sky.SunDirection.Z, 0f));
            _material.SetVector(CloudOffsetId, new Vector4(_cloudOffset.x, _cloudOffset.y, 0f, 0f));
            _material.SetFloat(CloudCoverageId, sky.CloudCoverage);
            _material.SetFloat(CloudDensityId, sky.CloudDensity);
            _material.SetFloat(StarVisibilityId, sky.StarVisibility);
            _material.SetFloat(MieGlowId, sky.MieGlow);
            _material.SetFloat(ExposureId, 1f);

            // The globals exist for anything else that wants the dome (lamps, spray, fog tint) without a
            // material reference; the material above reads the same values.
            Shader.SetGlobalColor(ZenithId, ToColor(sky.ZenithColor));
            Shader.SetGlobalColor(HorizonId, ToColor(sky.HorizonColor));
            Shader.SetGlobalFloat(StarVisibilityId, sky.StarVisibility);
            Shader.SetGlobalVector(SunDirectionId, new Vector4(
                sky.SunDirection.X, sky.SunDirection.Y, sky.SunDirection.Z, sky.SunDirection.Y));

            // Phase I5: aerial perspective. The height fog blends toward the horizon's own tone plus a warm
            // forward-scatter term toward the sun, so a distant ridge is peach at dawn, blue-grey at noon and
            // indigo at night instead of one flat grey wash.
            Shader.SetGlobalColor(FogZenithId, ToColor(sky.ZenithColor));
            Shader.SetGlobalColor(FogHorizonId, ToColor(sky.HorizonColor));
            Shader.SetGlobalColor(FogSunId, ToColor(sky.SunDiscColor));
            Shader.SetGlobalVector(FogSunDirectionId, new Vector4(
                sky.SunDirection.X, sky.SunDirection.Y, sky.SunDirection.Z, 0f));

            RefreshEnvironmentIfDue(sky, deltaSeconds);
        }

        /// <summary>
        /// Phase I4: takes the climate's continuous channels over the discrete per-biome table. Cloud cover and
        /// speed come from the snapshot (so a thickening sky thickens before the label changes), and a lightning
        /// flash lifts the whole dome toward pale blue-white for the two or three frames it lasts.
        /// </summary>
        void ApplyClimateToSky(SkyAtmosphere sky)
        {
            sky.CloudCoverage = Mathf.Lerp(sky.CloudCoverage, Mathf.Clamp01(climate.CloudCover01), 0.85f);
            float density = 0.35f + 0.70f * Mathf.Clamp01(climate.CloudCover01);
            if (climate.DominantWeather == WeatherState.Storm) density = Mathf.Max(density, 0.95f);
            sky.CloudDensity = Mathf.Lerp(sky.CloudDensity, Mathf.Clamp01(density), 0.85f);
            float windFraction = Mathf.Clamp01(climate.WindSpeedMps / Wayfinder.World.DynamicClimateRules.MaxWindSpeedMps);
            sky.CloudSpeed = Mathf.Lerp(sky.CloudSpeed, 0.02f + 0.09f * windFraction, 0.85f);

            float flash = Mathf.Clamp01(climate.LightningFlash01);
            if (flash > 0f)
            {
                float lift = 0.55f * flash;
                sky.ZenithColor = Lerp(sky.ZenithColor, new LinearRgb(0.62f, 0.68f, 0.82f), lift);
                sky.HorizonColor = Lerp(sky.HorizonColor, new LinearRgb(0.80f, 0.84f, 0.92f), lift);
                sky.GroundHazeColor = Lerp(sky.GroundHazeColor, new LinearRgb(0.55f, 0.60f, 0.70f), lift * 0.8f);
                sky.MieGlow = Mathf.Clamp01(sky.MieGlow + flash * 0.35f);
                // A flash washes the stars out, even at night.
                sky.StarVisibility *= 1f - 0.85f * flash;
            }
        }

        static LinearRgb Lerp(LinearRgb a, LinearRgb b, float t) =>
            new LinearRgb(a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t);

        /// <summary>
        /// Called by <see cref="DynamicClimateView"/> once per frame with the snapshot it just evaluated.
        /// </summary>
        public void ApplyClimate(in Wayfinder.World.ClimateSnapshot snapshot)
        {
            climate = snapshot;
            useClimate = true;
        }

        /// <summary>
        /// Realtime reflections only sample the new dome once the PMREM has been rebaked, so this has to run —
        /// but never more often than <see cref="EnvironmentRefreshSeconds"/>, and never when the sun has not
        /// moved enough to matter (0.1 % of a day).
        /// </summary>
        void RefreshEnvironmentIfDue(SkyAtmosphere sky, float deltaSeconds)
        {
            if (_usingFallbackShader) return;
            _sinceEnvironmentRefresh += deltaSeconds;
            float travelled = Math.Abs(sky.TimeOfDay01 - _lastRebakeTimeOfDay);
            travelled = Math.Min(travelled, 1f - travelled);   // wrap at midnight
            if (_sinceEnvironmentRefresh < EnvironmentRefreshSeconds) return;
            if (_lastRebakeTimeOfDay >= 0f && travelled < 0.001f) return;
            _sinceEnvironmentRefresh = 0f;
            _lastRebakeTimeOfDay = sky.TimeOfDay01;
            EnvironmentRefreshes++;
            DynamicGI.UpdateEnvironment();
        }

        WeatherState ResolveWeather()
        {
            if (useClimate) return climate.DominantWeather;
            if (overrideWeather) return weatherOverride;
            if (followWeatherView && weatherView != null && weatherView.isActiveAndEnabled)
                return AtmosphericSkyRules.FromWeatherMode(weatherView.ActiveMode);
            var camera = driver != null ? driver.Camera : Camera.main;
            if (camera == null) return WeatherState.Clear;
            var position = camera.transform.position;
            // No live weather view: derive the sky's weather from the biome exactly as the streak field does,
            // so the two never disagree about whether it is raining.
            return AtmosphericSkyRules.FromWeatherMode(
                WeatherRules.ModeFor(WorldHydrology.NearestBiome(position.x, position.z)));
        }

        WorldBiome ResolveBiome()
        {
            var camera = driver != null ? driver.Camera : Camera.main;
            if (camera == null) return WorldBiome.Forest;
            var position = camera.transform.position;
            return WorldHydrology.NearestBiome(position.x, position.z);
        }

        /// <summary>Explicit time-of-day control for a capture or a debug key.</summary>
        public void SetTimeOfDay01(float timeOfDay01)
        {
            _timeOfDay = AtmosphericSkyRules.NormalizeTimeOfDay(timeOfDay01);
        }

        public float TimeOfDay01 => _timeOfDay;

        void ReleaseSkybox()
        {
            if (!OwnsSkybox) return;
            RenderSettings.skybox = _previousSkybox;
            _previousSkybox = null;
            OwnsSkybox = false;
        }

        void OnDisable()
        {
            Active = false;
            ReleaseSkybox();
        }

        void OnDestroy()
        {
            Active = false;
            ReleaseSkybox();
            if (_material != null)
            {
                // Created here, destroyed here: never a Resources/asset material.
                Destroy(_material);
                _material = null;
            }
        }

        static Color ToColor(LinearRgb color) => new Color(color.R, color.G, color.B, 1f);
    }
}
