using System;
using Wayfinder.Core;
using Wayfinder.World;

namespace Wayfinder.Presentation
{
    /// <summary>What a floating speck is, which decides whether it glows, rises or falls.</summary>
    public enum MoteKind
    {
        /// <summary>Nothing at all — the biome/weather combination has no floating matter.</summary>
        None = 0,
        /// <summary>Wind-blown pollen and seed fluff: pale, slow, gently rising in daylight.</summary>
        Pollen,
        /// <summary>Fireflies at dusk and night: warm-green, glowing, wandering rather than drifting.</summary>
        Fireflies,
        /// <summary>Canyon grit lifted by wind: dark, fast horizontally, sinking.</summary>
        SandWisp,
        /// <summary>Highland ice crystals: white, falling, larger and heavier than pollen.</summary>
        SnowFlurry,
        /// <summary>Sodium-lit city haze motes: grey, barely moving.</summary>
        DustMote
    }

    /// <summary>One biome/weather/time combination's mote budget, resolved once and then reused.</summary>
    public readonly struct MoteProfile
    {
        public readonly MoteKind Kind;
        public readonly LinearRgb Tint;
        public readonly float SizeMeters;
        /// <summary>Horizontal wander speed (m/s).</summary>
        public readonly float DriftMetersPerSecond;
        /// <summary>Vertical speed (m/s): positive rises (pollen), negative falls (snow).</summary>
        public readonly float RiseMetersPerSecond;
        /// <summary>0..1 emissive boost; only fireflies glow.</summary>
        public readonly float Glow;
        /// <summary>Fraction of <see cref="AtmosphereMoteRules.PoolCapacity"/> this profile may use, 0..1.</summary>
        public readonly float CapacityFraction;

        public MoteProfile(MoteKind kind, LinearRgb tint, float sizeMeters, float drift, float rise, float glow,
            float capacityFraction)
        {
            Kind = kind;
            Tint = tint;
            SizeMeters = sizeMeters;
            DriftMetersPerSecond = drift;
            RiseMetersPerSecond = rise;
            Glow = glow;
            CapacityFraction = capacityFraction;
        }

        public bool IsActive => Kind != MoteKind.None && CapacityFraction > 0f;

        public override string ToString() =>
            Kind + " size=" + SizeMeters.ToString("0.000") + "m drift=" + DriftMetersPerSecond.ToString("0.00") +
            " rise=" + RiseMetersPerSecond.ToString("0.00") + " cap=" + CapacityFraction.ToString("0.00");
    }

    /// <summary>
    /// Phase H1, part C: the floating-matter field ("atmospheric motes"), engine-free.
    /// <para>
    /// Three rules keep it cheap and stable on a phone:
    /// </para>
    /// <list type="number">
    /// <item>a <b>hard cap</b> of <see cref="PoolCapacity"/> instances, allocated once — the view never grows
    /// a buffer, so there is no per-frame garbage;</item>
    /// <item>a <b>wrap-around box</b> around the camera: a mote that leaves one face re-enters the opposite
    /// one with the same velocity, so nothing has to be respawned (or randomized) at runtime;</item>
    /// <item>a <b>profile per biome</b>: fireflies only at dusk/night in the wetlands and forest, grit only in
    /// the canyon, flakes only when it snows up high, and nothing at all in heavy rain.</item>
    /// </list>
    /// <para>Motes are visual only: no colliders, no physics queries, no allocations. Below LEVEL 6 the view
    /// draws nothing and <see cref="CountFor"/> returns zero.</para>
    /// </summary>
    public static class AtmosphereMoteRules
    {
        /// <summary>Minimum visual level that draws motes at all.</summary>
        public const int MinimumLevel = 6;
        /// <summary>Mobile instance cap; matches the 96-particle budget in the phase spec.</summary>
        public const int PoolCapacity = 96;
        /// <summary>
        /// The largest pool any platform may ask for (Phase H4: the desktop split draws up to 256). Buffers are
        /// allocated once at this size and the active count is capped per platform, so a desktop build never
        /// reallocates and a phone never pays for the extra matrices.
        /// </summary>
        public const int MaxPoolCapacity = 256;
        /// <summary>Half extent of the wrap box around the camera, in metres.</summary>
        public const float BoxHalfExtentMeters = 18f;
        /// <summary>Below this distance a mote is faded out, so none ever appears in the player's face.</summary>
        public const float NearFadeMeters = 1.4f;
        /// <summary>Fireflies only come out once the sun is at or below this elevation.</summary>
        public const float FireflyMaxSunElevationDeg = 4f;

        static readonly MoteProfile None = new MoteProfile(MoteKind.None, new LinearRgb(0f, 0f, 0f), 0f, 0f, 0f, 0f, 0f);
        static readonly MoteProfile Rain = None;

        static readonly MoteProfile PollenDay = new MoteProfile(
            MoteKind.Pollen, new LinearRgb(0.86f, 0.82f, 0.58f), 0.035f, 0.55f, 0.12f, 0f, 0.60f);
        static readonly MoteProfile FirefliesNight = new MoteProfile(
            MoteKind.Fireflies, new LinearRgb(0.72f, 0.98f, 0.42f), 0.055f, 0.28f, 0.05f, 0.85f, 0.42f);
        static readonly MoteProfile WetlandMist = new MoteProfile(
            MoteKind.DustMote, new LinearRgb(0.74f, 0.80f, 0.78f), 0.045f, 0.35f, 0.02f, 0f, 0.35f);
        static readonly MoteProfile CanyonSand = new MoteProfile(
            MoteKind.SandWisp, new LinearRgb(0.72f, 0.58f, 0.38f), 0.030f, 1.45f, -0.08f, 0f, 0.75f);
        static readonly MoteProfile CanyonDust = new MoteProfile(
            MoteKind.DustMote, new LinearRgb(0.68f, 0.58f, 0.44f), 0.028f, 0.60f, -0.03f, 0f, 0.40f);
        static readonly MoteProfile HighlandFlakes = new MoteProfile(
            MoteKind.SnowFlurry, new LinearRgb(0.92f, 0.95f, 1.00f), 0.070f, 0.45f, -0.55f, 0f, 0.90f);
        static readonly MoteProfile HighlandDust = new MoteProfile(
            MoteKind.DustMote, new LinearRgb(0.78f, 0.80f, 0.84f), 0.030f, 0.90f, 0.06f, 0f, 0.30f);
        static readonly MoteProfile CityHaze = new MoteProfile(
            MoteKind.DustMote, new LinearRgb(0.82f, 0.78f, 0.70f), 0.032f, 0.40f, 0.03f, 0f, 0.45f);
        static readonly MoteProfile CityEmbers = new MoteProfile(
            MoteKind.Fireflies, new LinearRgb(1.00f, 0.74f, 0.42f), 0.040f, 0.22f, 0.09f, 0.70f, 0.25f);

        /// <summary>
        /// The profile for a moment. Weather wins over biome where it must: rain and storms have no floating
        /// matter (the streak field owns that look), and snow up high replaces grit with flakes.
        /// </summary>
        public static MoteProfile For(WorldBiome biome, WeatherState weather, float sunElevationDeg)
        {
            if (weather == WeatherState.Rain || weather == WeatherState.Storm) return Rain;

            bool night = sunElevationDeg <= FireflyMaxSunElevationDeg;
            switch (biome)
            {
                case WorldBiome.Wetlands:
                    if (weather == WeatherState.Snow) return HighlandFlakes;
                    return night ? FirefliesNight : (weather == WeatherState.Fog ? WetlandMist : PollenDay);
                case WorldBiome.Forest:
                    if (weather == WeatherState.Snow) return HighlandFlakes;
                    return night ? FirefliesNight : (weather == WeatherState.Fog ? WetlandMist : PollenDay);
                case WorldBiome.Canyon:
                    if (weather == WeatherState.Snow) return HighlandFlakes;
                    return weather == WeatherState.Wind ? CanyonSand : CanyonDust;
                case WorldBiome.Highlands:
                    if (weather == WeatherState.Snow || weather == WeatherState.Overcast) return HighlandFlakes;
                    return HighlandDust;
                case WorldBiome.City:
                    return night ? CityEmbers : CityHaze;
                default:
                    return None;
            }
        }

        /// <summary>
        /// Instances to draw: zero below <see cref="MinimumLevel"/> or on a battery-low tier, then the
        /// profile's fraction of the pool, then the tier's share of that.
        /// </summary>
        public static int CountFor(MoteProfile profile, int visualLevel, VisualFidelityTier tier)
        {
            if (!profile.IsActive) return 0;
            if (visualLevel < MinimumLevel) return 0;
            float tierShare;
            switch (tier)
            {
                case VisualFidelityTier.BatteryLow: return 0;
                case VisualFidelityTier.Balanced: tierShare = 0.5f; break;
                default: tierShare = 1f; break;
            }
            int count = (int)Math.Round(PoolCapacity * profile.CapacityFraction * tierShare);
            return Math.Max(0, Math.Min(PoolCapacity, count));
        }

        /// <summary>
        /// Wraps one axis into the box centred on <paramref name="centre"/>. A point already inside is returned
        /// unchanged, which is what makes the field seamless: nothing pops at the boundary.
        /// </summary>
        public static float WrapAxis(float value, float centre, float halfExtent)
        {
            if (halfExtent <= 0f) return centre;
            float span = halfExtent * 2f;
            float offset = value - centre;
            if (float.IsNaN(offset)) return centre;
            while (offset >= halfExtent) offset -= span;
            while (offset < -halfExtent) offset += span;
            return centre + offset;
        }

        /// <summary>Wraps a whole mote position in place (floats so the tests can assert it without Unity).</summary>
        public static void Wrap(ref float x, ref float y, ref float z,
            float centreX, float centreY, float centreZ, float halfExtent = BoxHalfExtentMeters)
        {
            x = WrapAxis(x, centreX, halfExtent);
            y = WrapAxis(y, centreY, halfExtent * 0.5f);
            z = WrapAxis(z, centreZ, halfExtent);
        }

        /// <summary>True when the mote's own position is inside the wrap box (used by the view's self-check).</summary>
        public static bool InsideBox(float x, float y, float z, float centreX, float centreY, float centreZ,
            float halfExtent = BoxHalfExtentMeters)
        {
            return Math.Abs(x - centreX) <= halfExtent + 1e-4f
                   && Math.Abs(y - centreY) <= halfExtent * 0.5f + 1e-4f
                   && Math.Abs(z - centreZ) <= halfExtent + 1e-4f;
        }

        /// <summary>
        /// Deterministic per-index noise in 0..1: the field's spawn positions and phases come from this, so a
        /// capture at a frozen time is byte-identical across sessions (no <c>Random</c>, no <c>Time.time</c>
        /// seed). splitmix-style mixing keeps consecutive indices far apart.
        /// </summary>
        public static float Hash01(int index, int channel)
        {
            ulong x = (ulong)(uint)index * 0x9E3779B97F4A7C15ul + (ulong)(uint)(channel + 1) * 0xBF58476D1CE4E5B9ul;
            x ^= x >> 30;
            x *= 0xBF58476D1CE4E5B9ul;
            x ^= x >> 27;
            x *= 0x94D049BB133111EBul;
            x ^= x >> 31;
            return (x >> 40) / 16777216f;   // 24 bits → 0..1, exactly representable in float
        }
    }
}
