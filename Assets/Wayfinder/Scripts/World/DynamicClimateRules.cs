using System;
using System.Globalization;
using Wayfinder.Core;

namespace Wayfinder.World
{
    /// <summary>
    /// Phase I4: how fast the weather lives. Persisted as a string in the settings file so an older save
    /// (which never wrote the field) reads <see cref="Dynamic"/> and behaves exactly like a fresh install.
    /// </summary>
    public enum ClimatePace
    {
        /// <summary>Long, settled weather: ~18 minutes per front cycle.</summary>
        Calm = 0,
        /// <summary>The default: ~10 minutes per front cycle, the pace the HUD badge is authored against.</summary>
        Dynamic = 1,
        /// <summary>Short, argumentative weather: ~6 minutes per cycle, more storms and more fronts.</summary>
        Dramatic = 2,
    }

    /// <summary>
    /// One instant of the living climate, as the sky, the rain, the ground, the water, the wildlife, the
    /// audio and the HUD all need it. A plain struct with no reference fields: it is produced once per
    /// evaluation and never allocated, so a per-frame publish costs nothing on the GC.
    /// </summary>
    public struct ClimateSnapshot
    {
        /// <summary>The label the sky, the streaks and the HUD agree on.</summary>
        public WeatherState DominantWeather;
        /// <summary>0..1 continuous cloud coverage — the label is derived from it, not the other way round.</summary>
        public float CloudCover01;
        /// <summary>0..1 rain (or snow) intensity. The streak field's density and alpha ride this.</summary>
        public float PrecipitationIntensity01;
        /// <summary>0..1 fog thickness; wetlands and forest dawns are the ones that fill in.</summary>
        public float FogDensity01;
        /// <summary>0..18 m/s. Slants the streaks, chops the water, sways the trees.</summary>
        public float WindSpeedMps;
        /// <summary>Wind bearing, radians counter-clockwise from +X in the XZ plane.</summary>
        public float WindDirectionRad;
        /// <summary>0..1 how wet the ground is: rises while it rains, evaporates over ~90 s afterwards.</summary>
        public float GroundWetness01;
        /// <summary>0..1 brief distant sheet lightning. Only ever non-zero inside a storm.</summary>
        public float LightningFlash01;
        /// <summary>Dry-bulb temperature in Celsius, inside the biome's authored band.</summary>
        public float TemperatureCelsius;
        /// <summary>True when precipitation falls as snow rather than rain (Highlands below 1.5 °C).</summary>
        public bool IsSnowing;
        /// <summary>Seconds in one front cycle for the pace that produced this snapshot.</summary>
        public float CycleSeconds;
        /// <summary>Where in the cycle this moment sits, 0..1.</summary>
        public float CyclePhase01;
        /// <summary>Which front of the cycle is in charge (a calm one and a wet one are different fronts).</summary>
        public int FrontIndex;

        public bool IsStorming => DominantWeather == WeatherState.Storm;
        public bool IsRaining => DominantWeather == WeatherState.Rain || DominantWeather == WeatherState.Storm;

        public override string ToString() => DynamicClimateRules.Describe(this);
    }

    /// <summary>
    /// Phase I4, part A: the climate itself, engine-free so the weather can be asserted without a sky.
    ///
    /// <para>
    /// <b>Why a pure function.</b> <see cref="Evaluate"/> takes the simulation clock, the time of day, the
    /// biome, the pace and a seed and returns the same <see cref="ClimateSnapshot"/> every time. That is what
    /// makes a frozen capture reproducible frame-for-frame, what lets the tests step a simulated hour of
    /// weather in a millisecond, and what stops the sky, the rain, the puddles and the wildlife from ever
    /// disagreeing about whether it is raining: they all read one snapshot.
    /// </para>
    /// <para>
    /// <b>Why it looks continuous.</b> Every channel is a sum of a few sine waves of the cycle phase at
    /// incommensurate frequencies, so weather arrives the way it does in life — a sky that thickens for two
    /// minutes and then breaks — instead of snapping between states at a timer. The weather *label* is derived
    /// from the continuous channels (storm ⇐ heavy rain, fog ⇐ thick wet air, wind ⇐ a windy channel), which is
    /// why the label can change while nothing in the picture jumps.
    /// </para>
    /// <para>
    /// <b>Wetness is a history, not a switch.</b> Rain wets the ground while it falls and the ground dries
    /// over about 90 s afterwards, so <see cref="ClimateSnapshot.GroundWetness01"/> is an exponentially
    /// weighted integral of the last 90 s of precipitation, evaluated analytically from the same smooth
    /// precipitation function (no per-frame state, no allocation, still deterministic).
    /// </para>
    /// </summary>
    public static class DynamicClimateRules
    {
        /// <summary>Lowest LEVEL that has a living climate at all. Below it the static per-biome weather rules.</summary>
        public const int MinimumLevel = 5;

        /// <summary>Seconds in one front cycle at <see cref="ClimatePace.Dynamic"/> (the default pace).</summary>
        public const float DynamicCycleSeconds = 600f;
        /// <summary>Seconds in one front cycle at <see cref="ClimatePace.Calm"/> (~18 minutes).</summary>
        public const float CalmCycleSeconds = 1080f;
        /// <summary>Seconds in one front cycle at <see cref="ClimatePace.Dramatic"/> (6 minutes).</summary>
        public const float DramaticCycleSeconds = 360f;

        /// <summary>Strongest wind the climate will ever report, m/s.</summary>
        public const float MaxWindSpeedMps = 18f;
        /// <summary>Above this precipitation the weather counts as a storm, not rain.</summary>
        public const float StormPrecipitationThreshold = 0.72f;
        /// <summary>Above this precipitation the weather counts as rain (or snow).</summary>
        public const float RainPrecipitationThreshold = 0.22f;
        /// <summary>Above this fog density the weather counts as fog.</summary>
        public const float FogWeatherThreshold = 0.45f;
        /// <summary>Above this wind speed the weather counts as wind (a dust line, a swaying treeline).</summary>
        public const float WindWeatherThresholdMps = 11f;
        /// <summary>Above this cloud cover the weather counts as overcast when nothing wetter is happening.</summary>
        public const float OvercastCloudThreshold = 0.55f;
        /// <summary>Below this temperature precipitation falls as snow in the Highlands.</summary>
        public const float SnowTemperatureCelsius = 1.5f;
        /// <summary>How long the ground takes to dry once the rain stops, seconds.</summary>
        public const float GroundDrySeconds = 90f;
        /// <summary>How far back the wetness history reaches, seconds — five drying half-lives.</summary>
        public const float WetnessHistorySeconds = 90f;
        /// <summary>Samples in the wetness history integral (look-back step = 90 s / 12 = 7.5 s).</summary>
        public const int WetnessHistorySamples = 12;
        /// <summary>Seconds between sheet-lightning pulses inside a storm.</summary>
        public const float LightningPeriodSeconds = 2.6f;
        /// <summary>Fraction of a lightning period the flash is visible for.</summary>
        public const float LightningFlashFraction = 0.055f;
        /// <summary>Seconds between thunder hearing the strike — the front is a kilometre away.</summary>
        public const float ThunderDelayMinSeconds = 1.2f;
        public const float ThunderDelayMaxSeconds = 3.5f;

        /// <summary>Seconds in one front cycle for a pace.</summary>
        public static float CycleSecondsFor(ClimatePace pace)
        {
            switch (pace)
            {
                case ClimatePace.Calm: return CalmCycleSeconds;
                case ClimatePace.Dramatic: return DramaticCycleSeconds;
                default: return DynamicCycleSeconds;
            }
        }

        /// <summary>Parses the persisted settings string; anything unrecognised is the default pace.</summary>
        public static ClimatePace Parse(string pace)
        {
            if (string.IsNullOrEmpty(pace)) return ClimatePace.Dynamic;
            string trimmed = pace.Trim();
            if (string.Equals(trimmed, "Calm", StringComparison.OrdinalIgnoreCase)) return ClimatePace.Calm;
            if (string.Equals(trimmed, "Dramatic", StringComparison.OrdinalIgnoreCase)) return ClimatePace.Dramatic;
            return ClimatePace.Dynamic;
        }

        /// <summary>The settings-file spelling of a pace (round-trips through <see cref="Parse"/>).</summary>
        public static string ToSetting(ClimatePace pace)
        {
            switch (pace)
            {
                case ClimatePace.Calm: return "Calm";
                case ClimatePace.Dramatic: return "Dramatic";
                default: return "Dynamic";
            }
        }

        /// <summary>The next pace in the settings cycle (Calm → Dynamic → Dramatic → Calm).</summary>
        public static ClimatePace Next(ClimatePace pace) =>
            pace == ClimatePace.Calm ? ClimatePace.Dynamic
            : pace == ClimatePace.Dynamic ? ClimatePace.Dramatic
            : ClimatePace.Calm;

        /// <summary>The authored temperature band for a biome: (min at dawn, max mid-afternoon) in Celsius.</summary>
        public static void TemperatureBand(WorldBiome biome, out float minCelsius, out float maxCelsius)
        {
            switch (biome)
            {
                case WorldBiome.Highlands: minCelsius = -9f; maxCelsius = 7f; return;
                case WorldBiome.Canyon: minCelsius = 16f; maxCelsius = 41f; return;
                case WorldBiome.Wetlands: minCelsius = 17f; maxCelsius = 29f; return;
                case WorldBiome.City: minCelsius = 10f; maxCelsius = 23f; return;
                default: minCelsius = 8f; maxCelsius = 22f; return;   // forest
            }
        }

        /// <summary>
        /// The climate at one instant. Pure, allocation-free and deterministic in
        /// (<paramref name="simulationSeconds"/>, <paramref name="timeOfDay01"/>, <paramref name="biome"/>,
        /// <paramref name="pace"/>, <paramref name="seed"/>).
        /// </summary>
        public static ClimateSnapshot Evaluate(double simulationSeconds, float timeOfDay01, WorldBiome biome,
            ClimatePace pace, ulong seed)
        {
            float cycle = CycleSecondsFor(pace);
            if (cycle <= 0f) cycle = DynamicCycleSeconds;

            // Cycle phase. A negative clock (a debug scrub) still maps onto [0, 1).
            double seconds = simulationSeconds;
            float phase = (float)(((seconds % cycle) + cycle) % cycle) / cycle;

            // Four seeded offsets, so two worlds with different seeds get different weather on the same day
            // but each world repeats exactly.
            float o1 = SeedPhase(seed, 1);
            float o2 = SeedPhase(seed, 2);
            float o3 = SeedPhase(seed, 3);
            float o4 = SeedPhase(seed, 4);

            // Continuous channels. Terrain-scale weather is the sum of a slow front, a mid wave and a ripple;
            // none of the three dominates, which is what keeps the sky from looking metronomic.
            float drama = pace == ClimatePace.Dramatic ? 1.18f : (pace == ClimatePace.Calm ? 0.88f : 1f);
            // Integer wave frequencies only: a fractional one would not close at the cycle boundary and would
            // put a visible jump in the weather once per cycle.
            float cloud = Clamp01(0.48f + 0.34f * Wave(phase, 1f, o1) + 0.18f * Wave(phase, 3f, o2) +
                                  0.10f * Wave(phase, 5f, o3));
            cloud = Clamp01(0.5f + (cloud - 0.5f) * drama);

            float moisture = Clamp01(0.45f + 0.35f * Wave(phase, 1f, o2 + 0.31f) +
                                     0.25f * Wave(phase, 3f, o4 + 0.17f));
            float windChannel = Clamp01(0.24f + 0.34f * Wave(phase, 2f, o3 + 0.43f) +
                                        0.22f * Wave(phase, 5f, o1 + 0.09f));
            float windMps = MaxWindSpeedMps * Clamp01(windChannel * (pace == ClimatePace.Dramatic ? 1.10f : 1f));

            // Precipitation needs both a wet air mass and a lid over it. Two smoothstep ramps multiplied
            // together give a fast onset and a long tail-off with a continuous first derivative, so rain
            // arrives over seconds rather than snapping on. The pace's own storminess scales the peak, which
            // is why a storm is a Dramatic-pace event and a Dynamic world only sees one now and then.
            float wet = SmoothStep(moisture, 0.52f, 0.95f);
            float lid = SmoothStep(cloud, 0.40f, 0.95f);
            // The canyon is the dry biome and the wetlands the wet one: a dry air mass is a dry air mass.
            float precipitation = Clamp01(wet * lid * StorminessFor(pace) * PrecipitationBiasFor(biome));

            // Fog: thick wet air that is not falling out as rain, plus dawn valley fog in the forest and the
            // wetlands (cold, still, humid air pools in the low ground at sunrise).
            float dawn = SmoothStep(1f - Math.Abs(NormalizeTimeOfDay(timeOfDay01) - 0.25f) * 8f, 0f, 1f);
            float fog = Clamp01(SmoothStep(moisture, 0.62f, 0.97f) * (1f - 0.85f * precipitation) * 0.85f);
            if (biome == WorldBiome.Forest || biome == WorldBiome.Wetlands)
                fog = Clamp01(fog + dawn * 0.35f * SmoothStep(moisture, 0.45f, 0.85f));

            // Wetness is the last 90 s of rain through an exponential window; it is computed before the
            // temperature because the ground cools the air it is standing in.
            float wetness = Clamp01(WetnessIntegral(simulationSeconds, cycle, biome, pace, seed));

            // Temperature: the biome's band across the day, cooled by cloud and rain, and warmed in the canyon
            // by the dry wind (a downslope wind is hot air, not cold).
            TemperatureBand(biome, out float minCelsius, out float maxCelsius);
            float dayCurve = DayCurve(timeOfDay01);
            float temperature = minCelsius + (maxCelsius - minCelsius) * dayCurve;
            // Only slow terms move the temperature: the 90 s wetness, the cloud cover, and (in the canyon) the
            // downslope wind — so a degree takes minutes, never a frame.
            temperature -= 2.5f * wetness + 1.2f * cloud;
            if (biome == WorldBiome.Canyon) temperature += 1.5f * SmoothStep(windMps, 8f, 18f) * (1f - precipitation);
            // Never outside the authored band: the HUD promises 8–22 °C in the forest, so the climate keeps
            // that promise instead of drifting a degree either side of it.
            temperature = Math.Max(minCelsius, Math.Min(maxCelsius, temperature));

            bool snowing = biome == WorldBiome.Highlands && temperature < SnowTemperatureCelsius &&
                           precipitation > 0.18f;

            // Lightning needs a real storm; it flashes for a few frames, then goes away for seconds.
            float storm = SmoothStep(precipitation, StormPrecipitationThreshold, 0.96f);
            float lightning = 0f;
            if (storm > 0f)
            {
                double pulse = (seconds + o1 * LightningPeriodSeconds) / LightningPeriodSeconds;
                float frac = (float)(pulse - Math.Floor(pulse));
                if (frac < LightningFlashFraction) lightning = storm * (1f - frac / LightningFlashFraction);
            }

            var snapshot = new ClimateSnapshot
            {
                CloudCover01 = cloud,
                PrecipitationIntensity01 = precipitation,
                FogDensity01 = fog,
                WindSpeedMps = windMps,
                WindDirectionRad = WindBearing(phase, o4),
                GroundWetness01 = wetness,
                LightningFlash01 = lightning,
                TemperatureCelsius = temperature,
                IsSnowing = snowing,
                CycleSeconds = cycle,
                CyclePhase01 = phase,
                FrontIndex = (int)Math.Floor(phase * 4f),
            };
            snapshot.DominantWeather = DominantFor(snapshot);
            // Sheet lightning belongs to a thunderstorm and nothing else: a blizzard over the highlands is not
            // one, however hard it is snowing.
            if (snapshot.DominantWeather != WeatherState.Storm) snapshot.LightningFlash01 = 0f;
            return snapshot;
        }

        /// <summary>The label for a snapshot: the most dramatic thing that is actually happening.</summary>
        public static WeatherState DominantFor(in ClimateSnapshot snapshot)
        {
            // Snow first: a heavy snow shower is a snow shower, not a thunderstorm that happens to be white.
            if (snapshot.IsSnowing) return WeatherState.Snow;
            if (snapshot.PrecipitationIntensity01 >= StormPrecipitationThreshold) return WeatherState.Storm;
            if (snapshot.PrecipitationIntensity01 >= RainPrecipitationThreshold) return WeatherState.Rain;
            if (snapshot.FogDensity01 >= FogWeatherThreshold) return WeatherState.Fog;
            if (snapshot.WindSpeedMps >= WindWeatherThresholdMps) return WeatherState.Wind;
            if (snapshot.CloudCover01 >= OvercastCloudThreshold) return WeatherState.Overcast;
            return WeatherState.Clear;
        }

        /// <summary>Fraction of the biome's birds that stay airborne in this weather (they shelter in a storm).</summary>
        public static float BirdActivityFor(in ClimateSnapshot snapshot)
        {
            if (snapshot.PrecipitationIntensity01 <= 0.65f) return 1f;
            // From 0.65 to 1.0 the flock thins to a quarter: the rest are under the canopy.
            return 1f - 0.75f * SmoothStep(snapshot.PrecipitationIntensity01, 0.65f, 1f);
        }

        /// <summary>Fireflies only fly on a calm, warm, dry night.</summary>
        public static bool FirefliesActive(in ClimateSnapshot snapshot, float timeOfDay01) =>
            snapshot.PrecipitationIntensity01 < 0.25f && snapshot.WindSpeedMps < 10f &&
            snapshot.TemperatureCelsius > 8f && DayCurve(timeOfDay01) < 0.18f;

        /// <summary>Ground animals move at this fraction of their usual pace in heavy weather.</summary>
        public static float LandAnimalPaceFor(in ClimateSnapshot snapshot) =>
            snapshot.PrecipitationIntensity01 <= 0.55f
                ? 1f
                : 1f - 0.45f * SmoothStep(snapshot.PrecipitationIntensity01, 0.55f, 1f);

        /// <summary>How far the vehicles' paint gloss drops because the air is wet (rain rinses, mist dulls less).</summary>
        public static float RainGlossFactor(in ClimateSnapshot snapshot) =>
            snapshot.PrecipitationIntensity01 >= 0.15f ? 1f : 1f - 0.25f * snapshot.GroundWetness01;

        /// <summary>Thunder arrives this long after the flash that caused it, seconds (deterministic).</summary>
        public static float ThunderDelayFor(double simulationSeconds)
        {
            double index = Math.Floor(simulationSeconds / LightningPeriodSeconds);
            float unit = (float)((index * 0.61803398875) % 1.0);
            return ThunderDelayMinSeconds + (ThunderDelayMaxSeconds - ThunderDelayMinSeconds) * unit;
        }

        /// <summary>0..1 loudness of the thunder for a flash: near strikes are louder, storms are loud.</summary>
        public static float ThunderLoudnessFor(in ClimateSnapshot snapshot, float seedVariance)
        {
            float chance = Clamp01(0.35f + 0.65f * snapshot.PrecipitationIntensity01);
            return chance * Clamp01(0.55f + 0.45f * seedVariance);
        }

        /// <summary>One-line description for logs and the HUD's climate badge.</summary>
        public static string Describe(in ClimateSnapshot s) =>
            string.Format(CultureInfo.InvariantCulture,
                "{0} {1:0.0}°C cloud {2:0.00} rain {3:0.00} fog {4:0.00} wind {5:0.0} m/s wet {6:0.00}{7}",
                s.DominantWeather, s.TemperatureCelsius, s.CloudCover01, s.PrecipitationIntensity01,
                s.FogDensity01, s.WindSpeedMps, s.GroundWetness01, s.IsSnowing ? " (snow)" : string.Empty);

        // ------------------------------------------------------------------ math helpers (no allocations)

        static float Wave(float phase, float frequency, float offset) =>
            (float)Math.Sin(2.0 * Math.PI * (frequency * phase + offset));

        static float SeedPhase(ulong seed, int index)
        {
            ulong mixed = seed * 6364136223846793005UL + (ulong)(long)index * 1442695040888963407UL;
            mixed ^= mixed >> 33;
            return (float)((mixed >> 11) % 10000UL) / 10000f;
        }

        /// <summary>
        /// A 0..1 ramp with a continuous derivative: the difference between rain that fades in and rain that
        /// switches on. Every threshold in this file uses it for that reason.
        /// </summary>
        static float SmoothStep(float value, float from, float to)
        {
            if (to <= from) return value >= to ? 1f : 0f;
            float t = Clamp01((value - from) / (to - from));
            return t * t * (3f - 2f * t);
        }

        /// <summary>
        /// The biome's own bias on precipitation: the canyon's air is dry even when the front is wet, and the
        /// wetlands hold the rain a little longer. Multiplicative, so a clear day stays a clear day everywhere.
        /// </summary>
        public static float PrecipitationBiasFor(WorldBiome biome)
        {
            switch (biome)
            {
                case WorldBiome.Canyon: return 0.62f;
                case WorldBiome.Wetlands: return 1.15f;
                case WorldBiome.Highlands: return 1.05f;
                case WorldBiome.Forest: return 1.08f;
                default: return 1f;   // city
            }
        }

        /// <summary>How much of the wet air mass becomes precipitation at this pace.</summary>
        public static float StorminessFor(ClimatePace pace)
        {
            switch (pace)
            {
                case ClimatePace.Calm: return 0.94f;
                case ClimatePace.Dramatic: return 1.40f;
                default: return 1.28f;
            }
        }

        static float Clamp01(float value) => value < 0f ? 0f : (value > 1f ? 1f : value);

        static float NormalizeTimeOfDay(float timeOfDay01)
        {
            if (float.IsNaN(timeOfDay01) || float.IsInfinity(timeOfDay01)) return 0f;
            float wrapped = timeOfDay01 - (float)Math.Floor(timeOfDay01);
            return wrapped < 0f ? wrapped + 1f : wrapped;
        }

        /// <summary>0 at midnight, 1 in the mid-afternoon: the shape of a temperate day's temperature.</summary>
        static float DayCurve(float timeOfDay01)
        {
            float t = NormalizeTimeOfDay(timeOfDay01);
            // Peak at 0.58 (≈14:00), minimum at 0.08 (just before dawn).
            float shifted = (float)Math.Cos(2.0 * Math.PI * (t - 0.58));
            return Clamp01(0.5f + 0.5f * shifted);
        }

        static float WindBearing(float phase, float offset)
        {
            // The bearing wanders over the cycle instead of snapping with the front.
            float bearing = (float)(Math.PI * 2.0 * (phase + offset));
            return NormalizeAngle(bearing);
        }

        static float NormalizeAngle(float radians)
        {
            double twoPi = Math.PI * 2.0;
            double wrapped = radians % twoPi;
            if (wrapped < 0f) wrapped += twoPi;
            return (float)wrapped;
        }

        /// <summary>
        /// Exponentially weighted integral of the precipitation over the last
        /// <see cref="WetnessHistorySeconds"/>, evaluated by sampling the same pure precipitation function at
        /// <see cref="WetnessHistorySamples"/> points. Costs twelve sine terms; allocates nothing.
        /// </summary>
        static float WetnessIntegral(double simulationSeconds, float cycleSeconds, WorldBiome biome,
            ClimatePace pace, ulong seed)
        {
            float step = WetnessHistorySeconds / WetnessHistorySamples;
            float halfLife = GroundDrySeconds * 0.35f;
            double decayPerStep = Math.Pow(0.5, step / halfLife);
            double weight = 1.0, total = 0.0, weightSum = 0.0;
            for (int i = 0; i < WetnessHistorySamples; i++)
            {
                float past = PrecipitationAt(simulationSeconds - i * step, cycleSeconds, biome, pace, seed);
                total += past * weight;
                weightSum += weight;
                weight *= decayPerStep;
            }
            if (weightSum <= 0.0) return 0f;
            // The weighted mean of the rain that fell, scaled so steady heavy rain soaks the ground fully.
            return Clamp01((float)(total / weightSum) * 2.4f);
        }

        /// <summary>Just the precipitation channel, so the wetness history can be sampled cheaply.</summary>
        static float PrecipitationAt(double simulationSeconds, float cycleSeconds, WorldBiome biome,
            ClimatePace pace, ulong seed)
        {
            float phase = (float)(((simulationSeconds % cycleSeconds) + cycleSeconds) % cycleSeconds) / cycleSeconds;
            float o1 = SeedPhase(seed, 1);
            float o2 = SeedPhase(seed, 2);
            float o3 = SeedPhase(seed, 3);
            float o4 = SeedPhase(seed, 4);
            float drama = pace == ClimatePace.Dramatic ? 1.18f : (pace == ClimatePace.Calm ? 0.88f : 1f);
            float cloud = Clamp01(0.48f + 0.34f * Wave(phase, 1f, o1) + 0.18f * Wave(phase, 3f, o2) +
                                  0.10f * Wave(phase, 5f, o3));
            cloud = Clamp01(0.5f + (cloud - 0.5f) * drama);
            float moisture = Clamp01(0.45f + 0.35f * Wave(phase, 1f, o2 + 0.31f) +
                                     0.25f * Wave(phase, 3f, o4 + 0.17f));
            return Clamp01(SmoothStep(moisture, 0.52f, 0.95f) * SmoothStep(cloud, 0.40f, 0.95f) *
                           StorminessFor(pace));
        }
    }
}
