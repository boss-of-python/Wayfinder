using System;

namespace Wayfinder.Core
{
    /// <summary>The three quiet emergencies the screen edge can speak for (Phase F2, §3.5).</summary>
    public enum EdgeWarning
    {
        None = 0,
        LowFuel = 1,
        DeepWater = 2,
        Damage = 3
    }

    /// <summary>
    /// Diegetic edge warnings (Phase F2). Engine-free, because "how alarmed should the player be" is a
    /// rule, not a rendering detail: the view only turns the numbers below into a tint and an alpha.
    ///
    /// The design constraints are the interesting part:
    /// <list type="bullet">
    /// <item>nothing here blocks a touch — the warning is a picture at the edge, never a panel;</item>
    /// <item>the strongest warning wins, so three simultaneous problems do not become a disco;</item>
    /// <item>with reduced camera motion on, the tint is <b>static</b>: no breathing pulse, because a
    /// pulsing edge is exactly the kind of motion that setting exists to remove.</item>
    /// </list>
    /// </summary>
    public static class DiegeticWarningRules
    {
        /// <summary>Fuel fraction that starts the warning (§F2: below 20 %).</summary>
        public const float LowFuelFraction = 0.20f;
        /// <summary>Wading depth as a fraction of the safe depth that starts the warning (§F2: above 75 %).</summary>
        public const float DeepWaterFraction = 0.75f;
        /// <summary>Chassis damage fraction that starts the warning (§F2: above 70 %).</summary>
        public const float DamageFraction = 0.70f;

        /// <summary>Full-strength alpha at the edge; deliberately low so the road stays readable.</summary>
        public const float MaxEdgeAlpha = 0.30f;
        /// <summary>Alpha floor once a warning is active at all.</summary>
        public const float MinEdgeAlpha = 0.10f;

        /// <summary>Severity 0..1 for the low-fuel warning (0 when fuelled).</summary>
        public static float LowFuelSeverity(float fuelFraction) =>
            fuelFraction <= 0f ? 1f : fuelFraction >= LowFuelFraction ? 0f : 1f - fuelFraction / LowFuelFraction;

        /// <summary>Severity 0..1 for deep water; <paramref name="safeDepthM"/> of 0 means the rig cannot wade.</summary>
        public static float DeepWaterSeverity(float waterDepthM, float safeDepthM)
        {
            if (safeDepthM <= 0f) return waterDepthM > 0f ? 1f : 0f;
            float fraction = waterDepthM / safeDepthM;
            if (fraction <= DeepWaterFraction) return 0f;
            if (fraction >= 1f) return 1f;
            return (fraction - DeepWaterFraction) / (1f - DeepWaterFraction);
        }

        /// <summary>Severity 0..1 for chassis damage, given the condition fraction (1 = pristine).</summary>
        public static float DamageSeverity(float conditionFraction)
        {
            if (conditionFraction <= 0f) return 1f;
            float damage = 1f - conditionFraction;
            if (damage <= DamageFraction) return 0f;
            return Math.Min(1f, (damage - DamageFraction) / (1f - DamageFraction));
        }

        /// <summary>
        /// Picks the warning that should be on screen: the most severe of the three, or
        /// <see cref="EdgeWarning.None"/> when everything is calm.
        /// </summary>
        public static EdgeWarning Strongest(float fuelFraction, float waterDepthM, float safeDepthM, float conditionFraction)
        {
            float fuel = LowFuelSeverity(fuelFraction);
            float water = DeepWaterSeverity(waterDepthM, safeDepthM);
            float damage = DamageSeverity(conditionFraction);

            float best = 0f;
            var kind = EdgeWarning.None;
            if (fuel > best)
            {
                best = fuel;
                kind = EdgeWarning.LowFuel;
            }
            if (water > best)
            {
                best = water;
                kind = EdgeWarning.DeepWater;
            }
            if (damage > best)
            {
                best = damage;
                kind = EdgeWarning.Damage;
            }
            return kind;
        }

        public static float Severity(EdgeWarning kind, float fuelFraction, float waterDepthM, float safeDepthM, float conditionFraction)
        {
            switch (kind)
            {
                case EdgeWarning.LowFuel: return LowFuelSeverity(fuelFraction);
                case EdgeWarning.DeepWater: return DeepWaterSeverity(waterDepthM, safeDepthM);
                case EdgeWarning.Damage: return DamageSeverity(conditionFraction);
                default: return 0f;
            }
        }

        /// <summary>
        /// Edge tint alpha. Static (no pulse) under reduced camera motion; otherwise a slow breath, so the
        /// warning reads as "pressure" rather than "alarm clock".
        /// </summary>
        public static float EdgeAlpha(EdgeWarning kind, float severity01, float timeSeconds, bool reducedMotion)
        {
            if (kind == EdgeWarning.None || severity01 <= 0f) return 0f;
            float baseAlpha = MinEdgeAlpha + (MaxEdgeAlpha - MinEdgeAlpha) * Clamp01(severity01);
            if (reducedMotion) return baseAlpha;
            float pulse = 0.85f + 0.15f * (float)Math.Sin(timeSeconds * 2.2f);
            return baseAlpha * pulse;
        }

        static float Clamp01(float value) => value < 0f ? 0f : value > 1f ? 1f : value;
    }
}
