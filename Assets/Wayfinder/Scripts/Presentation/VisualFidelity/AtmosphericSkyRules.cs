using System;
using Wayfinder.Core;
using Wayfinder.World;

namespace Wayfinder.Presentation
{
    /// <summary>A direction on the unit sphere, in world space (+Y up). Engine-free so the tests can assert it.</summary>
    public readonly struct SkyDirection
    {
        public readonly float X, Y, Z;

        public SkyDirection(float x, float y, float z)
        {
            float length = (float)Math.Sqrt(x * x + y * y + z * z);
            if (length < 1e-6f)
            {
                X = 0f;
                Y = 1f;
                Z = 0f;
                return;
            }
            X = x / length;
            Y = y / length;
            Z = z / length;
        }

        public float Length => (float)Math.Sqrt(X * X + Y * Y + Z * Z);

        public override string ToString() =>
            "(" + X.ToString("0.000") + ", " + Y.ToString("0.000") + ", " + Z.ToString("0.000") + ")";
    }

    /// <summary>
    /// Everything <c>Wayfinder/Sky</c> needs for one frame: where the sun is, what colour the sky is at four
    /// distinct heights, how much cloud is moving and whether stars are out.
    /// <para>
    /// Phase H1 (LEVEL 5+). The values are a function of exactly three inputs — time of day, weather and
    /// biome — so a capture at a frozen moment is reproducible (prompt 1's rule for every visual generator).
    /// </para>
    /// </summary>
    public sealed class SkyAtmosphere
    {
        /// <summary>Normalized time of day, 0 = midnight, 0.25 = sunrise, 0.5 = noon, 0.75 = sunset.</summary>
        public float TimeOfDay01;
        public WeatherState Weather;
        public WorldBiome Biome;

        /// <summary>Unit vector towards the sun. Below the horizon at night.</summary>
        public SkyDirection SunDirection;
        /// <summary>Degrees above the horizon; negative at night. The one number every colour keys off.</summary>
        public float SunElevationDeg;

        public LinearRgb ZenithColor;
        public LinearRgb HorizonColor;
        public LinearRgb GroundHazeColor;
        public LinearRgb SunDiscColor;

        /// <summary>0..1 strength of the Mie halo around the disc; strongest at the horizon.</summary>
        public float MieGlow;
        /// <summary>0..1 fraction of the dome covered by cloud.</summary>
        public float CloudCoverage;
        /// <summary>Multiplier on the cloud layer's opacity (thicker in a storm than in a thin overcast).</summary>
        public float CloudDensity;
        /// <summary>Cloud scroll speed in dome-fractions per second.</summary>
        public float CloudSpeed;
        /// <summary>0 in daylight, ramping to 1 on a clear night.</summary>
        public float StarVisibility;

        public bool IsNight => SunElevationDeg < -2f;
        public bool SunAboveHorizon => SunElevationDeg > 0f;

        public override string ToString() =>
            "sky t=" + TimeOfDay01.ToString("0.00") + " sun=" + SunElevationDeg.ToString("0.0") + "° " +
            Weather + " " + Biome + " cloud=" + CloudCoverage.ToString("0.00") +
            " stars=" + StarVisibility.ToString("0.00");
    }

    /// <summary>
    /// Phase H1, part A: the procedural Rayleigh/Mie sky dome, engine-free (LEVEL 5+, see
    /// <c>Docs/VISUAL_FIDELITY_LEVELS.md</c>). <see cref="Evaluate"/> is the single source of truth for the
    /// sky's colours and cloud motion; <see cref="AtmosphericSkyView"/> is only the thing that pushes the
    /// numbers at the shader, and <c>Wayfinder/Sky</c> is only the thing that draws them.
    /// <para>
    /// The colour ladder is keyed on sun elevation, not on a clock, so sunrise and sunset share the same
    /// golden band and a storm can darken noon without inventing a separate table: deep night (below −12°),
    /// astronomical twilight (−12°..−2°), golden hour (0°..12°) and full day (above 12°) are interpolated
    /// between four anchor sets.
    /// </para>
    /// </summary>
    public static class AtmosphericSkyRules
    {
        /// <summary>First visual level that draws the new dome (AtmosphericSkyView reads this).</summary>
        public const int MinimumLevel = 5;

        /// <summary>Highest the sun gets at noon. 68° keeps the shadow of a 2 m rig short without going vertical.</summary>
        public const float MaxSunElevationDeg = 68f;

        /// <summary>Elevation below which the sky counts as night for stars and the driver's headlamps.</summary>
        public const float NightElevationDeg = -2f;

        public const float ClearCloudCoverage = 0.15f;
        public const float OvercastCloudCoverage = 0.65f;
        public const float RainCloudCoverage = 0.78f;
        public const float StormCloudCoverage = 0.92f;
        public const float SnowCloudCoverage = 0.80f;
        public const float FogCloudCoverage = 0.55f;
        public const float WindCloudCoverage = 0.35f;

        // ---- anchors: deep night, twilight, golden hour, day -------------------------------------------------
        static readonly LinearRgb NightZenith = new LinearRgb(0.012f, 0.018f, 0.042f);
        static readonly LinearRgb NightHorizon = new LinearRgb(0.035f, 0.045f, 0.085f);
        static readonly LinearRgb TwilightZenith = new LinearRgb(0.055f, 0.070f, 0.180f);
        static readonly LinearRgb TwilightHorizon = new LinearRgb(0.230f, 0.150f, 0.190f);
        static readonly LinearRgb GoldenZenith = new LinearRgb(0.120f, 0.230f, 0.480f);
        static readonly LinearRgb GoldenHorizon = new LinearRgb(0.900f, 0.520f, 0.230f);
        static readonly LinearRgb DayZenith = new LinearRgb(0.150f, 0.380f, 0.780f);
        static readonly LinearRgb DayHorizon = new LinearRgb(0.640f, 0.760f, 0.900f);

        static readonly LinearRgb NightSunDisc = new LinearRgb(0.60f, 0.68f, 0.90f);
        static readonly LinearRgb GoldenSunDisc = new LinearRgb(1.00f, 0.72f, 0.38f);
        static readonly LinearRgb DaySunDisc = new LinearRgb(1.00f, 0.96f, 0.86f);

        /// <summary>Wraps any number of days into 0..1 so a caller cannot hand the dome a runaway clock.</summary>
        public static float NormalizeTimeOfDay(float timeOfDay01)
        {
            if (float.IsNaN(timeOfDay01) || float.IsInfinity(timeOfDay01)) return 0.5f;
            float wrapped = timeOfDay01 - (float)Math.Floor(timeOfDay01);
            // 1.0 - epsilon floors to the same day; keep it strictly inside [0, 1).
            return wrapped >= 1f ? 0f : (wrapped < 0f ? 0f : wrapped);
        }

        /// <summary>
        /// Sun elevation in degrees: a single sine over the day, peaking at <see cref="MaxSunElevationDeg"/> at
        /// noon (0.5), crossing the horizon at 0.25 and 0.75, and bottoming out at midnight.
        /// </summary>
        public static float SunElevationDeg(float timeOfDay01)
        {
            float t = NormalizeTimeOfDay(timeOfDay01);
            return (float)(Math.Sin((t - 0.25f) * Math.PI * 2.0) * MaxSunElevationDeg);
        }

        /// <summary>
        /// Unit vector towards the sun: it rises in the east (+X), sets in the west (−X) and passes high
        /// overhead at noon. Azimuth swings a full turn per day so shadows rotate the way a real day does.
        /// </summary>
        public static SkyDirection SunDirection(float timeOfDay01)
        {
            float t = NormalizeTimeOfDay(timeOfDay01);
            double elevation = SunElevationDeg(t) * Math.PI / 180.0;
            double azimuth = (0.5 - t) * Math.PI * 2.0;    // +π/2 at sunrise (east), −π/2 at sunset (west)
            double horizontal = Math.Cos(elevation);
            return new SkyDirection(
                (float)(Math.Sin(azimuth) * horizontal),
                (float)Math.Sin(elevation),
                (float)(Math.Cos(azimuth) * horizontal));
        }

        /// <summary>
        /// Bridges the two weather vocabularies in the project: <see cref="WeatherMode"/> is what the streak
        /// field and the spray rules speak (None/Rain/Dust/Snow), <see cref="WeatherState"/> is the richer
        /// session state (Clear/Overcast/Rain/Storm/Fog/Snow/Wind). Dust maps to Wind because that is what a
        /// dust storm looks like from inside the sky: fast high cloud and no rain.
        /// </summary>
        public static WeatherState FromWeatherMode(WeatherMode mode)
        {
            switch (mode)
            {
                case WeatherMode.Rain: return WeatherState.Rain;
                case WeatherMode.Dust: return WeatherState.Wind;
                case WeatherMode.Snow: return WeatherState.Snow;
                default: return WeatherState.Clear;
            }
        }

        public static float CloudCoverageFor(WeatherState weather)
        {
            switch (weather)
            {
                case WeatherState.Overcast: return OvercastCloudCoverage;
                case WeatherState.Rain: return RainCloudCoverage;
                case WeatherState.Storm: return StormCloudCoverage;
                case WeatherState.Snow: return SnowCloudCoverage;
                case WeatherState.Fog: return FogCloudCoverage;
                case WeatherState.Wind: return WindCloudCoverage;
                default: return ClearCloudCoverage;
            }
        }

        public static float CloudDensityFor(WeatherState weather)
        {
            switch (weather)
            {
                case WeatherState.Overcast: return 0.65f;
                case WeatherState.Rain: return 0.78f;
                case WeatherState.Storm: return 1.0f;
                case WeatherState.Snow: return 0.80f;
                case WeatherState.Fog: return 0.55f;
                case WeatherState.Wind: return 0.40f;
                default: return 0.35f;
            }
        }

        /// <summary>Dome fractions per second: a storm's cloud moves roughly four times faster than a clear sky's.</summary>
        public static float CloudSpeedFor(WeatherState weather)
        {
            switch (weather)
            {
                case WeatherState.Overcast: return 0.035f;
                case WeatherState.Rain: return 0.055f;
                case WeatherState.Storm: return 0.095f;
                case WeatherState.Snow: return 0.030f;
                case WeatherState.Fog: return 0.012f;
                case WeatherState.Wind: return 0.080f;
                default: return 0.022f;
            }
        }

        /// <summary>
        /// Stars need two things at once: a sun below the horizon and a sky clear enough to see through.
        /// Anything cloudier than "clear" fades them out completely by overcast.
        /// </summary>
        public static float StarVisibilityFor(WeatherState weather, float sunElevationDeg)
        {
            float night = Saturate((-sunElevationDeg - NightElevationDeg) / 10f);
            float clarity = Saturate((0.60f - CloudCoverageFor(weather)) / 0.40f);
            return night * clarity;
        }

        /// <summary>The whole dome for one moment.</summary>
        public static SkyAtmosphere Evaluate(float timeOfDay01, WeatherState weather = WeatherState.Clear,
            WorldBiome biome = WorldBiome.Forest)
        {
            float t = NormalizeTimeOfDay(timeOfDay01);
            float elevation = SunElevationDeg(t);
            var sky = new SkyAtmosphere
            {
                TimeOfDay01 = t,
                Weather = weather,
                Biome = biome,
                SunElevationDeg = elevation,
                SunDirection = SunDirection(t),
                CloudCoverage = CloudCoverageFor(weather),
                CloudDensity = CloudDensityFor(weather),
                CloudSpeed = CloudSpeedFor(weather),
                StarVisibility = StarVisibilityFor(weather, elevation),
                ZenithColor = ZenithFor(elevation),
                HorizonColor = HorizonFor(elevation),
                SunDiscColor = SunDiscFor(elevation)
            };
            sky.MieGlow = MieGlowFor(elevation, weather);
            sky.ZenithColor = GradedForWeather(sky.ZenithColor, weather, isHorizon: false);
            sky.HorizonColor = GradedForWeather(sky.HorizonColor, weather, isHorizon: true);
            sky.SunDiscColor = GradedForWeather(sky.SunDiscColor, weather, isHorizon: false);
            // The haze under the horizon is the horizon colour, flattened and pushed toward the ground: it is
            // what stops the dome from ending in a hard line where the terrain starts.
            sky.GroundHazeColor = BiomeTint(
                new LinearRgb(sky.HorizonColor.R * 0.72f, sky.HorizonColor.G * 0.68f, sky.HorizonColor.B * 0.62f),
                biome, 0.55f);
            sky.HorizonColor = BiomeTint(sky.HorizonColor, biome, 0.35f);
            return sky;
        }

        // ------------------------------------------------------------------ colour ladder

        public static LinearRgb ZenithFor(float sunElevationDeg)
        {
            if (sunElevationDeg <= -12f) return NightZenith;
            if (sunElevationDeg <= -2f) return Lerp(NightZenith, TwilightZenith, T((-12f, -2f), sunElevationDeg));
            if (sunElevationDeg <= 6f) return Lerp(TwilightZenith, GoldenZenith, T((-2f, 6f), sunElevationDeg));
            if (sunElevationDeg <= 20f) return Lerp(GoldenZenith, DayZenith, T((6f, 20f), sunElevationDeg));
            return DayZenith;
        }

        public static LinearRgb HorizonFor(float sunElevationDeg)
        {
            if (sunElevationDeg <= -12f) return NightHorizon;
            if (sunElevationDeg <= -2f) return Lerp(NightHorizon, TwilightHorizon, T((-12f, -2f), sunElevationDeg));
            if (sunElevationDeg <= 5f) return Lerp(TwilightHorizon, GoldenHorizon, T((-2f, 5f), sunElevationDeg));
            if (sunElevationDeg <= 22f) return Lerp(GoldenHorizon, DayHorizon, T((5f, 22f), sunElevationDeg));
            return DayHorizon;
        }

        public static LinearRgb SunDiscFor(float sunElevationDeg)
        {
            if (sunElevationDeg <= -2f) return NightSunDisc;
            if (sunElevationDeg <= 8f) return Lerp(NightSunDisc, GoldenSunDisc, T((-2f, 8f), sunElevationDeg));
            if (sunElevationDeg <= 26f) return Lerp(GoldenSunDisc, DaySunDisc, T((8f, 26f), sunElevationDeg));
            return DaySunDisc;
        }

        /// <summary>
        /// The Mie halo is what makes a sunset read as a sunset: it peaks with the sun near the horizon and is
        /// scattered away by heavy cloud.
        /// </summary>
        public static float MieGlowFor(float sunElevationDeg, WeatherState weather)
        {
            float low = Saturate(1f - Math.Abs(sunElevationDeg) / 24f);
            float above = Saturate((sunElevationDeg + 8f) / 8f);     // no halo once the sun is well down
            float cloud = 1f - CloudCoverageFor(weather) * 0.75f;
            return Saturate(low * above * cloud + 0.08f);
        }

        // ------------------------------------------------------------------ weather + biome grading

        /// <summary>
        /// Cloud does not just dim the sky, it desaturates it: a storm's dome is grey, a snowfall's is white.
        /// The grade is applied after the ladder so noon-under-storm is a dark grey noon, not a fake sunset.
        /// </summary>
        static LinearRgb GradedForWeather(LinearRgb color, WeatherState weather, bool isHorizon)
        {
            switch (weather)
            {
                case WeatherState.Clear:
                    return color;
                case WeatherState.Wind:
                    return Lerp(color, Grey(color, 0.55f), 0.12f);
                case WeatherState.Fog:
                    return Lerp(color, Grey(color, 0.72f), isHorizon ? 0.55f : 0.30f);
                case WeatherState.Overcast:
                    return Lerp(color, Scale(Grey(color, 0.62f), 0.82f), isHorizon ? 0.60f : 0.45f);
                case WeatherState.Rain:
                    return Lerp(color, Scale(Grey(color, 0.52f), 0.70f), isHorizon ? 0.68f : 0.55f);
                case WeatherState.Storm:
                    return Lerp(color, Scale(Grey(color, 0.42f), 0.52f), isHorizon ? 0.78f : 0.68f);
                case WeatherState.Snow:
                    return Lerp(color, Scale(Grey(color, 0.86f), 1.02f), isHorizon ? 0.70f : 0.50f);
                default:
                    return color;
            }
        }

        /// <summary>
        /// Each biome leans the dome its own way: humid olive over the wetlands, dust-warm in the canyon,
        /// thin and cold up high, sodium-lit grey in the city.
        /// </summary>
        public static LinearRgb BiomeTint(LinearRgb color, WorldBiome biome, float amount)
        {
            LinearRgb tint;
            switch (biome)
            {
                case WorldBiome.Wetlands: tint = new LinearRgb(0.92f, 1.02f, 0.90f); break;
                case WorldBiome.Canyon: tint = new LinearRgb(1.06f, 0.98f, 0.88f); break;
                case WorldBiome.Highlands: tint = new LinearRgb(0.94f, 0.98f, 1.08f); break;
                case WorldBiome.City: tint = new LinearRgb(1.02f, 1.00f, 1.02f); break;
                default: tint = new LinearRgb(0.98f, 1.02f, 0.97f); break;   // Forest
            }
            float k = Saturate(amount);
            return new LinearRgb(
                color.R * (1f + (tint.R - 1f) * k),
                color.G * (1f + (tint.G - 1f) * k),
                color.B * (1f + (tint.B - 1f) * k));
        }

        // ------------------------------------------------------------------ helpers

        static LinearRgb Grey(LinearRgb color, float level)
        {
            float mean = color.Mean;
            return new LinearRgb(
                mean * 0.40f + level * 0.60f,
                mean * 0.42f + level * 0.58f,
                mean * 0.46f + level * 0.54f);
        }

        static LinearRgb Lerp(LinearRgb a, LinearRgb b, float t) =>
            new LinearRgb(a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t);

        static LinearRgb Scale(LinearRgb color, float scale) =>
            new LinearRgb(color.R * scale, color.G * scale, color.B * scale);

        static float T((float lo, float hi) range, float value) =>
            Saturate((value - range.lo) / (range.hi - range.lo));

        public static float Saturate(float value) => value < 0f ? 0f : (value > 1f ? 1f : value);
    }
}
