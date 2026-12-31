using System;

namespace Wayfinder.Campaign
{
    /// <summary>
    /// Opt-in Hardcore Expedition mode (Phase F4.5). Additive and off by default: an existing save, and every
    /// normal test, behaves exactly as before. Engine-free so the three modifiers are asserted, not assumed.
    /// </summary>
    public static class HardcoreModeRules
    {
        /// <summary>Hardcore burns 25 % more fuel.</summary>
        public const float FuelBurnMultiplier = 1.25f;
        /// <summary>And darkens the night ambient to 70 %.</summary>
        public const float NightAmbientMultiplier = 0.7f;

        public static float FuelMultiplierFor(bool hardcore) => hardcore ? FuelBurnMultiplier : 1f;

        /// <summary>Hardcore means driving between hubs: fast travel is off.</summary>
        public static bool FastTravelAllowed(bool hardcore) => !hardcore;

        public static float AmbientMultiplierFor(bool hardcore) => hardcore ? NightAmbientMultiplier : 1f;

        /// <summary>Only the night phase is darkened; a hardcore noon is as bright as any other noon.</summary>
        public static float NightAmbientFor(bool hardcore, bool isNight) => isNight ? AmbientMultiplierFor(hardcore) : 1f;
    }
}
