using System;
using Wayfinder.Core;

namespace Wayfinder.Presentation
{
    /// <summary>Live telemetry the lamp rules read. Floats and bools only, so the rules stay engine-free.</summary>
    public struct VehicleLampInput
    {
        public bool Braking;
        public bool Reversing;
        public bool ManualHeadlights;
        public bool EngineOn;
        /// <summary>0..1 engine condition (100 in the damage model = 1).</summary>
        public float EngineCondition;
        /// <summary>0..1 winch load; above <see cref="VehicleEffectsRules.WinchHazardThreshold"/> the hazards come on.</summary>
        public float WinchTension;
        public bool DuskOrNight;
        public bool Storm;
        public float TimeSeconds;
    }

    /// <summary>Every lamp on the rig, resolved for one frame.</summary>
    public struct VehicleLampState
    {
        /// <summary>Tail-lamp emissive: dim glow at night, <see cref="VehicleEffectsRules.BrakeBright"/> braking.</summary>
        public float TailGlow;
        public float Brake;
        public float Reverse;
        /// <summary>Blink envelope 0 or 1 at <see cref="VehicleEffectsRules.HazardHz"/>.</summary>
        public float Hazard;
        public bool HeadlightsOn;
        /// <summary>Volumetric beam cones; the driver gates this to LEVEL 7+.</summary>
        public bool BeamsOn;

        public override string ToString() =>
            "tail=" + TailGlow.ToString("0.00") + " brake=" + Brake.ToString("0.00") + " rev=" +
            Reverse.ToString("0.00") + " hazard=" + Hazard.ToString("0.00") +
            (HeadlightsOn ? " heads" : string.Empty) + (BeamsOn ? "+beams" : string.Empty);
    }

    /// <summary>Throttle/health telemetry for the exhaust plume.</summary>
    public struct ExhaustInput
    {
        public float Throttle;
        /// <summary>0..1 of the engine's usable rev range.</summary>
        public float Rpm01;
        /// <summary>0..1 engine condition.</summary>
        public float EngineCondition;
        public float SpeedKph;
        public bool EngineOn;
        /// <summary>Cold, high biomes make the vapour visible at idle.</summary>
        public bool ColdClimate;
        /// <summary>Live air temperature from the climate (Phase I5); ignored unless <see cref="HasTemperature"/>.</summary>
        public float TemperatureCelsius;
        /// <summary>True when the caller actually knows the air temperature.</summary>
        public bool HasTemperature;
        public float TimeSeconds;
    }

    /// <summary>Puff emission and look for one frame.</summary>
    public struct ExhaustPlumeState
    {
        /// <summary>Puffs per second.</summary>
        public float Rate;
        /// <summary>0..1 opacity of a fresh puff.</summary>
        public float Opacity;
        public LinearRgb Tint;
        /// <summary>How long a puff lives, in seconds.</summary>
        public float LifetimeSeconds;

        public bool Emitting => Rate > 0.01f;

        public override string ToString() =>
            "exhaust rate=" + Rate.ToString("0.0") + "/s opacity=" + Opacity.ToString("0.00") +
            " life=" + LifetimeSeconds.ToString("0.0") + "s";
    }

    /// <summary>
    /// Phase H2, part B: lamps and exhaust driven by telemetry, engine-free (LEVEL 4+).
    ///
    /// The point of doing this in rules rather than in the view is that every lamp has a *reason* that can be
    /// asserted: tail lamps glow dim at dusk and go bright crimson the instant the brake is pressed, reverse
    /// lamps are crisp white and belong to reverse alone, hazards blink at exactly
    /// <see cref="HazardHz"/> when the engine is below <see cref="HazardConditionThreshold"/> or the winch is
    /// pulling, and headlights come on for dusk and for storms without being asked. The exhaust plume is the same
    /// idea: a cold highland idle breathes pale vapour, a damaged engine under load makes a dark diesel puff, and
    /// the rate follows throttle and revs rather than a timer.
    /// </summary>
    public static class VehicleEffectsRules
    {
        /// <summary>First visual level that drives emissive lamps from telemetry.</summary>
        public const int MinimumLevel = 4;
        /// <summary>Level at which headlights also light a volumetric cone.</summary>
        public const int BeamMinimumLevel = 7;

        /// <summary>Dim tail glow on an unbraked rig after dark.</summary>
        public const float TailGlowNight = 0.25f;
        /// <summary>Barely-there tail glow in daylight (a lens, not a lamp).</summary>
        public const float TailGlowDay = 0.06f;
        /// <summary>Brake and reverse lamps are full brightness.</summary>
        public const float BrakeBright = 1f;
        public const float ReverseBright = 1f;

        /// <summary>Hazard flash rate (a real hazard relay is 1.5 Hz ±0.25).</summary>
        public const float HazardHz = 1.5f;
        /// <summary>Engine condition under which the hazards come on by themselves.</summary>
        public const float HazardConditionThreshold = 0.30f;
        /// <summary>Winch load above which the hazards come on (the rig is under tension).</summary>
        public const float WinchHazardThreshold = 0.05f;

        /// <summary>Hard cap on live exhaust puffs; the view allocates this once.</summary>
        public const int ExhaustPoolCapacity = 32;
        /// <summary>
        /// Largest plume any platform may pool (Phase H4: the desktop split runs 64). The view sizes its index
        /// buffer once at this cap and the platform budget decides the live size.
        /// </summary>
        public const int MaxExhaustPoolCapacity = 64;
        /// <summary>Idle emission in a warm climate.</summary>
        public const float IdleRateWarm = 3.5f;
        /// <summary>Idle emission in a cold climate (visible vapour).</summary>
        public const float IdleRateCold = 7.5f;
        /// <summary>Emission at full throttle and full revs.</summary>
        public const float FullLoadRate = 22f;
        /// <summary>Multiplier on the rate for a failing engine.</summary>
        public const float DamagedRateMultiplier = 1.4f;
        /// <summary>Below this condition the plume starts to read as smoke rather than vapour.</summary>
        public const float SmokingConditionThreshold = 0.55f;

        static readonly LinearRgb ColdVapour = new LinearRgb(0.86f, 0.89f, 0.92f);
        static readonly LinearRgb WarmVapour = new LinearRgb(0.72f, 0.72f, 0.71f);
        static readonly LinearRgb DieselSmoke = new LinearRgb(0.15f, 0.14f, 0.13f);

        /// <summary>
        /// Square-wave hazard envelope at <see cref="HazardHz"/>: on for the first half of each cycle. A square
        /// wave, not a sine, because a hazard relay switches.
        /// </summary>
        public static float HazardBlink(float timeSeconds)
        {
            if (float.IsNaN(timeSeconds) || float.IsInfinity(timeSeconds)) return 0f;
            float phase = timeSeconds * HazardHz;
            return phase - (float)Math.Floor(phase) < 0.5f ? 1f : 0f;
        }

        /// <summary>True when the hazard relay should be cycling.</summary>
        public static bool HazardsActive(in VehicleLampInput input) =>
            input.EngineOn && (Clamp01(input.EngineCondition) < HazardConditionThreshold ||
                               Clamp01(input.WinchTension) > WinchHazardThreshold);

        /// <summary>The whole lamp set for one frame.</summary>
        public static VehicleLampState Lamps(in VehicleLampInput input)
        {
            bool lit = input.DuskOrNight || input.Storm;
            bool headlights = input.EngineOn && (input.ManualHeadlights || lit);
            var state = new VehicleLampState
            {
                HeadlightsOn = headlights,
                Brake = input.Braking ? BrakeBright : 0f,
                Reverse = input.Reversing ? ReverseBright : 0f
            };
            // A tail lamp is always slightly warm; after dark it glows, and braking overrides everything.
            state.TailGlow = input.Braking
                ? BrakeBright
                : (lit || input.ManualHeadlights ? TailGlowNight : TailGlowDay);
            state.Hazard = HazardsActive(input) ? HazardBlink(input.TimeSeconds) : 0f;
            // Beams follow the headlights; the driver is what actually gates them to LEVEL 7.
            state.BeamsOn = headlights;
            return state;
        }

        /// <summary>Rate, opacity, tint and lifetime of the exhaust plume for one frame.</summary>
        /// <summary>How much a headlight beam brightens as it hits rain, snow or valley mist (fraction).</summary>
        public const float BeamScatterMaxGain = 0.85f;
        /// <summary>The beam's authored base, so a dry clear night keeps its LEVEL 7 look.</summary>
        public const float BeamBaseGain = 0.55f;

        /// <summary>
        /// The multiplier a headlight cone's intensity takes for the air it is shining through: a dry clear night
        /// keeps the authored base, a downpour or a misty highland dawn roughly doubles it (light scattering off
        /// water and dust is exactly what makes a beam visible at all), and daylight leaves nothing to see.
        /// </summary>
        public static float BeamScatterGain(float precipitation01, float fogDensity01, bool night)
        {
            if (!night) return 0f;
            float wet = Clamp01(precipitation01);
            float mist = Clamp01(fogDensity01);
            return BeamBaseGain + BeamScatterMaxGain * Clamp01(wet * 0.75f + mist * 0.9f);
        }

        /// <summary>Below this air temperature an idling engine's breath is visible, whatever the biome says.</summary>
        public const float CondensationTemperatureCelsius = 5f;

        /// <summary>
        /// True when the exhaust is condensing: a cold biome, or a measured air temperature under
        /// <see cref="CondensationTemperatureCelsius"/>. A highland pass at −4 °C and a forest dawn at 3 °C both
        /// make vapour; a canyon noon never does, even though the canyon is a "cold" sky biome in winter.
        /// </summary>
        public static bool IsCondensing(float temperatureCelsius, bool hasTemperature, bool coldBiome) =>
            coldBiome || (hasTemperature && temperatureCelsius < CondensationTemperatureCelsius);

        /// <summary>
        /// How much extra vapour a temperature adds on top of the authored cold-climate look: 0 at the threshold,
        /// 1 at −10 °C and below. This is what makes a highland morning colder than a highland afternoon.
        /// </summary>
        public static float CondensationWeight(float temperatureCelsius, bool hasTemperature)
        {
            if (!hasTemperature) return 0f;
            float t = (CondensationTemperatureCelsius - temperatureCelsius) /
                      (CondensationTemperatureCelsius + 10f);
            return Clamp01(t);
        }

        public static ExhaustPlumeState Exhaust(in ExhaustInput input)
        {
            if (!input.EngineOn)
                return new ExhaustPlumeState { Rate = 0f, Opacity = 0f, Tint = WarmVapour, LifetimeSeconds = 0.4f };

            // Phase I5: condensation follows the actual air temperature when one is supplied, so the plume
            // thickens as the rig climbs into a highland dawn instead of switching on at a biome boundary.
            float condensation = CondensationWeight(input.TemperatureCelsius, input.HasTemperature);
            bool cold = IsCondensing(input.TemperatureCelsius, input.HasTemperature, input.ColdClimate);

            float condition = Clamp01(input.EngineCondition);
            float throttle = Clamp01(input.Throttle);
            float rpm = Clamp01(input.Rpm01);

            float idle = cold ? IdleRateCold : IdleRateWarm;
            // Load is what makes smoke: throttle and revs together, so a blip at a standstill still breathes.
            float load = Clamp01(throttle * 0.7f + rpm * 0.6f);
            float rate = idle + (FullLoadRate - IdleRateWarm) * load;
            // A cold engine idles with more visible vapour even before it is loaded, and colder air means more.
            if (cold) rate += load * 2.5f * (1f + 0.6f * condensation);
            if (condition < SmokingConditionThreshold) rate *= DamagedRateMultiplier;
            // Coasting with the throttle shut and the engine warm and healthy makes almost nothing.
            float speed = Math.Abs(input.SpeedKph);
            if (throttle < 0.05f && rpm < 0.2f && !cold && speed > 5f) rate *= 0.35f;

            float opacity = 0.14f + 0.46f * load;
            if (cold) opacity += 0.10f + 0.08f * condensation;
            if (condition < SmokingConditionThreshold) opacity += 0.18f * (1f - condition / SmokingConditionThreshold);
            opacity = Clamp01(opacity);

            LinearRgb tint;
            if (condition < SmokingConditionThreshold)
            {
                // Damaged: diesel smoke, worse the lower the condition, thinning as it cleans up.
                float smoke = 1f - condition / SmokingConditionThreshold;
                tint = Blend(cold ? ColdVapour : WarmVapour, DieselSmoke, 0.35f + 0.65f * smoke);
            }
            else
            {
                tint = cold ? ColdVapour : WarmVapour;
            }

            float lifetime = 0.9f + 0.9f * load;
            if (cold) lifetime += 0.4f + 0.5f * condensation;
            if (condition < SmokingConditionThreshold) lifetime += 0.6f;
            return new ExhaustPlumeState { Rate = rate, Opacity = opacity, Tint = tint, LifetimeSeconds = lifetime };
        }

        static LinearRgb Blend(LinearRgb a, LinearRgb b, float t)
        {
            float k = Clamp01(t);
            return new LinearRgb(a.R + (b.R - a.R) * k, a.G + (b.G - a.G) * k, a.B + (b.B - a.B) * k);
        }

        static float Clamp01(float value) =>
            float.IsNaN(value) ? 0f : (value < 0f ? 0f : (value > 1f ? 1f : value));
    }
}
