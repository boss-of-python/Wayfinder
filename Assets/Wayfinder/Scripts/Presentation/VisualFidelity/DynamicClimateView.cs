using UnityEngine;
using Wayfinder.Core;
using Wayfinder.World;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Phase I4, part B: the one place the living climate is evaluated, and the one place it is handed on.
    ///
    /// <para>
    /// <see cref="DynamicClimateRules"/> is a pure function; this view is the pipe. Every frame (at LEVEL 5+
    /// only) it evaluates one <see cref="ClimateSnapshot"/> and publishes it to the systems that should react:
    /// the dome (cloud cover, storm darkening, sheet lightning), the streak field (density, slant, rain vs
    /// snow), the ground (wetness), the water (chop), the wildlife (birds sheltering, animals slowing) and the
    /// audio (a delayed low-pass rumble after each flash). Nothing here decides the weather — it only forwards
    /// it — which is why the sky, the puddles and the HUD can never disagree about whether it is raining.
    /// </para>
    /// <para>
    /// A frozen capture pins the clock at <see cref="frozenSeconds"/>, so a screenshot pair differs only by the
    /// LEVEL it was taken at, never by which second the shutter happened to land on.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(228)]
    public sealed class DynamicClimateView : MonoBehaviour
    {
        public const int MinimumLevel = DynamicClimateRules.MinimumLevel;

        [Header("References (auto-found when left empty)")]
        public VisualFidelityDriver driver;
        public AtmosphericSkyView skyView;
        public WeatherStreaksView weatherView;
        public WaterSurfaceView waterView;
        public WildlifeView wildlifeView;
        public WildlifeEcosystemView ecosystemView;
        public AmbientAudioView ambientAudio;

        [Header("Pace")]
        /// <summary>The pace the player chose in Settings; persisted as a string in the settings file.</summary>
        public ClimatePace pace = ClimatePace.Dynamic;

        [Header("Determinism")]
        public bool freezeForCapture;
        /// <summary>The exact second a capture is pinned to. 600 s into the cycle is a settled forest afternoon.</summary>
        public float frozenSeconds = 240f;
        /// <summary>Seeds the front pattern; the canonical world seed by default.</summary>
        public ulong seed = WorldConstants.CanonicalWorldSeed;

        /// <summary>False below <see cref="MinimumLevel"/>: the static per-biome weather is untouched there.</summary>
        public bool Active { get; private set; }
        /// <summary>The snapshot every other view reads this frame.</summary>
        public ClimateSnapshot Snapshot { get; private set; }
        public WorldBiome Biome { get; private set; } = WorldBiome.Forest;
        public string LastNote { get; private set; } = "climate idle";
        /// <summary>Rumbles scheduled and played since the view went live (a device-gate measurement aid).</summary>
        public int ThunderCount { get; private set; }
        /// <summary>Snapshots evaluated since the view went live.</summary>
        public int Evaluations { get; private set; }

        /// <summary>HUD text for the climate micro-badge: "16°C · Light Rain" (localised by the caller).</summary>
        public string BadgeWeatherKey => WeatherKeyFor(Snapshot);

        float _seconds;
        float _thunderCountdown = -1f;
        float _pendingThunderLoudness;
        bool _wasFlashing;
        AudioSource _thunderSource;
        AudioClip _thunderClip;
        float _birdActivity = 1f;
        float _animalPace = 1f;

        void Awake()
        {
            if (driver == null) driver = FindFirstObjectByType<VisualFidelityDriver>();
            if (skyView == null) skyView = FindFirstObjectByType<AtmosphericSkyView>();
            if (weatherView == null) weatherView = FindFirstObjectByType<WeatherStreaksView>();
            if (waterView == null) waterView = FindFirstObjectByType<WaterSurfaceView>();
            if (wildlifeView == null) wildlifeView = FindFirstObjectByType<WildlifeView>();
            if (ecosystemView == null) ecosystemView = FindFirstObjectByType<WildlifeEcosystemView>();
            if (ambientAudio == null) ambientAudio = FindFirstObjectByType<AmbientAudioView>();
            _seconds = frozenSeconds;
        }

        /// <summary>Called by the driver whenever the ladder changes. Below the minimum it releases everything.</summary>
        public bool Configure(VisualFidelityProfile profile, VisualFidelityTier activeTier)
        {
            bool wanted = profile != null && profile.Level >= MinimumLevel;
            if (!wanted)
            {
                Active = false;
                if (weatherView != null) weatherView.useClimate = false;
                if (skyView != null) skyView.useClimate = false;
                if (waterView != null) waterView.ChopScale = 1f;
                if (wildlifeView != null) wildlifeView.activityScale = 1f;
                if (ecosystemView != null) ecosystemView.weatherPaceScale = 1f;
                if (ambientAudio != null) ambientAudio.weatherOverride = false;
                LastNote = profile == null ? "climate: no profile" : "climate off at LEVEL " + profile.Level;
                return false;
            }

            Active = true;
            if (weatherView != null) weatherView.useClimate = true;
            if (skyView != null) skyView.useClimate = true;
            LastNote = "climate LEVEL " + profile.Level + " " + DynamicClimateRules.ToSetting(pace) +
                       " (" + DynamicClimateRules.CycleSecondsFor(pace).ToString("0") + " s/front)";
            return true;
        }

        /// <summary>The settings toggle: Calm → Dynamic → Dramatic → Calm, applied immediately.</summary>
        public ClimatePace CyclePace()
        {
            pace = DynamicClimateRules.Next(pace);
            LastNote = "climate pace " + DynamicClimateRules.ToSetting(pace);
            return pace;
        }

        /// <summary>Applies the value the settings file carried (a missing or unknown pace reads Dynamic).</summary>
        public void SetPace(ClimatePace newPace) => pace = newPace;

        void Update()
        {
            if (!Active) return;
            float dt = Time.deltaTime;
            if (!freezeForCapture) _seconds += dt;

            Biome = ResolveBiome();
            float timeOfDay = skyView != null ? skyView.TimeOfDay01 : 0.5f;
            var snapshot = DynamicClimateRules.Evaluate(_seconds, timeOfDay, Biome, pace, seed);
            Snapshot = snapshot;
            Evaluations++;

            _birdActivity = DynamicClimateRules.BirdActivityFor(snapshot);
            _animalPace = DynamicClimateRules.LandAnimalPaceFor(snapshot);

            Publish();
            TickThunder(dt, snapshot);
        }

        WorldBiome ResolveBiome()
        {
            var cam = driver != null ? driver.Camera : Camera.main;
            if (cam == null) return Biome;
            var position = cam.transform.position;
            return WorldHydrology.NearestBiome(position.x, position.z);
        }

        static readonly int WindVecId = Shader.PropertyToID("_WayfinderWindVec");
        static readonly int CloudShadowId = Shader.PropertyToID("_WayfinderCloudShadow");
        static readonly int CloudShadowOffsetId = Shader.PropertyToID("_WayfinderCloudShadowOffset");

        /// <summary>Hands the snapshot to everything that reacts to weather. Never allocates.</summary>
        void Publish()
        {
            var snapshot = Snapshot;

            // Phase I5: the cloud shade the terrain reads. The strength is authored by TerrainSurfaceRules (a
            // clear sky casts none), and the offset is dragged across the world by the same wind the rain leans
            // in — one SetGlobal each, no per-frame allocation.
            Wayfinder.World.TerrainSurfaceRules.CloudShadowOffset(_seconds, snapshot.WindSpeedMps,
                snapshot.WindDirectionRad, out float shadowX, out float shadowZ);
            Shader.SetGlobalFloat(CloudShadowId,
                Wayfinder.World.TerrainSurfaceRules.CloudShadowStrength(snapshot.CloudCover01,
                    snapshot.PrecipitationIntensity01));
            Shader.SetGlobalVector(CloudShadowOffsetId, new Vector4(shadowX, shadowZ, 0f, 0f));

            if (skyView != null) skyView.ApplyClimate(snapshot);
            if (weatherView != null)
                weatherView.ApplyClimate(snapshot, Biome, freezeForCapture);
            if (waterView != null) waterView.ChopScale = 1f + 0.85f * Mathf.Clamp01(snapshot.WindSpeedMps / 12f);
            // The foliage sway reads the climate's own wind, so a storm leans the trees in the same direction the
            // rain is travelling. LEVEL < 5 leaves the driver's own calm vector in place.
            Wayfinder.World.FoliageWindRules.WindPacked(snapshot.WindSpeedMps, snapshot.WindDirectionRad,
                _seconds, out float windX, out float windY, out float windPhase, out float windSway);
            Shader.SetGlobalVector(WindVecId, new Vector4(windX, windY, windPhase, windSway));
            if (wildlifeView != null) wildlifeView.activityScale = _birdActivity;
            if (ecosystemView != null) ecosystemView.weatherPaceScale = _animalPace;
            if (ambientAudio != null)
                ambientAudio.ApplyWeather(snapshot.PrecipitationIntensity01,
                    Mathf.Clamp01(snapshot.WindSpeedMps / DynamicClimateRules.MaxWindSpeedMps),
                    snapshot.IsSnowing);
        }

        /// <summary>
        /// One rumble per flash, heard a couple of seconds later — the whole point of distant thunder is that
        /// the light arrives before the sound.
        /// </summary>
        void TickThunder(float dt, in ClimateSnapshot snapshot)
        {
            bool flashing = snapshot.LightningFlash01 > 0.55f;
            if (flashing && !_wasFlashing)
            {
                _thunderCountdown = DynamicClimateRules.ThunderDelayFor(_seconds);
                _pendingThunderLoudness = DynamicClimateRules.ThunderLoudnessFor(snapshot,
                    (float)((_seconds * 0.37) % 1.0));
            }
            _wasFlashing = flashing;

            if (_thunderCountdown < 0f) return;
            _thunderCountdown -= dt;
            if (_thunderCountdown > 0f) return;
            _thunderCountdown = -1f;
            PlayThunder(_pendingThunderLoudness);
        }

        void PlayThunder(float loudness)
        {
            ThunderCount++;
            if (loudness <= 0.02f) return;
            if (_thunderSource == null)
            {
                // Created once, on the first strike, and destroyed with the view: no field initialiser ever
                // touches a UnityEngine object (§9.4, KI-056).
                _thunderSource = gameObject.AddComponent<AudioSource>();
                _thunderSource.playOnAwake = false;
                _thunderSource.spatialBlend = 0f;
                _thunderSource.loop = false;
                // The distant, low-passed character is baked into the clip itself
                // (ProceduralAudio.ThunderSamples runs two low passes and a long decay), so no filter
                // component is added to the rig for a sound that plays four times a minute.
                _thunderClip = ProceduralAudio.Thunder();
            }
            if (_thunderClip == null || _thunderSource == null) return;
            _thunderSource.volume = Mathf.Clamp01(loudness);
            _thunderSource.pitch = Mathf.Lerp(0.92f, 1.06f, (_seconds * 0.61f) % 1f);
            _thunderSource.PlayOneShot(_thunderClip, Mathf.Clamp01(loudness));
            LastNote = "climate thunder (delay " + DynamicClimateRules.ThunderDelayFor(_seconds).ToString("0.0") + " s)";
        }

        void OnDestroy()
        {
            if (_thunderSource != null) Destroy(_thunderSource);
            // The clip is ours (built here, never a Resources asset): release it with the view.
            if (_thunderClip != null) Destroy(_thunderClip);
            _thunderClip = null;
            _thunderSource = null;
        }

        /// <summary>
        /// The localisation key the HUD badge uses for a snapshot's weather. Literal keys, so
        /// <c>validate_content</c> can prove both languages have them.
        /// </summary>
        public static string WeatherKeyFor(in ClimateSnapshot snapshot)
        {
            switch (snapshot.DominantWeather)
            {
                case WeatherState.Overcast: return "climate.weather.overcast";
                case WeatherState.Rain: return "climate.weather.rain";
                case WeatherState.Storm: return "climate.weather.storm";
                case WeatherState.Fog: return "climate.weather.fog";
                case WeatherState.Snow: return "climate.weather.snow";
                case WeatherState.Wind: return "climate.weather.wind";
                default: return "climate.weather.clear";
            }
        }

        /// <summary>The English fallback for the same key, so the badge never shows a raw key.</summary>
        public static string WeatherFallbackFor(in ClimateSnapshot snapshot)
        {
            switch (snapshot.DominantWeather)
            {
                case WeatherState.Overcast: return "Overcast";
                case WeatherState.Rain: return "Light rain";
                case WeatherState.Storm: return "Storm";
                case WeatherState.Fog: return "Fog";
                case WeatherState.Snow: return "Snow";
                case WeatherState.Wind: return "Windy";
                default: return "Clear";
            }
        }

        /// <summary>The badge text: "16°C · Light Rain". One string build per HUD refresh, not per frame.</summary>
        public static string BadgeText(in ClimateSnapshot snapshot, System.Func<string, string, string> loc)
        {
            string weather = loc != null
                ? loc(WeatherKeyFor(snapshot), WeatherFallbackFor(snapshot))
                : WeatherFallbackFor(snapshot);
            return Mathf.RoundToInt(snapshot.TemperatureCelsius) + "°C · " + weather;
        }
    }
}
