using System;

namespace Wayfinder.World
{
    /// <summary>What the player just saw. One entry per species that is worth a quiet word.</summary>
    public enum WildlifeSighting
    {
        None = 0,
        ForestStag,
        Ibex,
        Fox,
        Coyote,
        Heron,
        StrayDog,
        TroutShoal,
        CarpShoal
    }

    /// <summary>
    /// Phase I3: the discovery cue. When the player comes within <see cref="SightingRadiusMeters"/> of a species they
    /// have not seen on this visit, the HUD shows one short translucent chip for <see cref="CueSeconds"/> and then
    /// forgets about it. Never a marker, never a waypoint, never a pause — the world is meant to be the guide.
    ///
    /// Pure C#, so the "once per species per visit" rule is testable without a HUD.
    /// </summary>
    public static class WildlifeSightingRules
    {
        /// <summary>A species this close counts as seen.</summary>
        public const float SightingRadiusMeters = 32f;
        /// <summary>How long the chip lingers: fade in and out inside this, never longer.</summary>
        public const float CueSeconds = 2f;
        /// <summary>Fraction of the cue spent fading in (and, mirrored, fading out).</summary>
        public const float CueFadeFraction = 0.35f;
        /// <summary>Highest alpha the chip ever reaches — a hint, not an announcement.</summary>
        public const float CueMaxAlpha = 0.72f;

        public const int SpeciesCount = 8;

        /// <summary>Which sighting a land animal is, in the biome it was found in.</summary>
        public static WildlifeSighting ForLandAnimal(LandAnimalKind kind, WorldBiome biome)
        {
            switch (kind)
            {
                case LandAnimalKind.Deer: return WildlifeSighting.ForestStag;
                case LandAnimalKind.AlpineIbex: return WildlifeSighting.Ibex;
                case LandAnimalKind.RedFox: return WildlifeSighting.Fox;
                case LandAnimalKind.Coyote: return WildlifeSighting.Coyote;
                case LandAnimalKind.WadingHeron: return WildlifeSighting.Heron;
                case LandAnimalKind.StrayDog: return WildlifeSighting.StrayDog;
                default: return WildlifeSighting.None;
            }
        }

        /// <summary>Which sighting a fish is.</summary>
        public static WildlifeSighting ForFish(FishKind kind) =>
            kind == FishKind.RiverTrout ? WildlifeSighting.TroutShoal
            : kind == FishKind.WetlandCarp ? WildlifeSighting.CarpShoal
            : WildlifeSighting.None;

        /// <summary>Stable index for the seen-log (1..<see cref="SpeciesCount"/>; 0 is "nothing").</summary>
        public static int IndexOf(WildlifeSighting sighting) =>
            sighting == WildlifeSighting.None ? 0 : Math.Min(SpeciesCount, (int)sighting);

        /// <summary>
        /// Alpha of the chip at <paramref name="cueSeconds"/> into the 2-second cue: fade in, hold, fade out. 0
        /// outside the cue, so there is nothing to draw (and nothing to read) the rest of the time.
        /// </summary>
        public static float CueAlpha(float cueSeconds)
        {
            if (cueSeconds <= 0f || cueSeconds >= CueSeconds) return 0f;
            float fade = Math.Max(0.01f, CueSeconds * CueFadeFraction);
            float t = cueSeconds < fade ? cueSeconds / fade
                : (cueSeconds > CueSeconds - fade ? (CueSeconds - cueSeconds) / fade : 1f);
            return CueMaxAlpha * Math.Min(1f, Math.Max(0f, t));
        }
    }

    /// <summary>
    /// "Once per species, per visit." A visit is one biome: crossing into another biome clears the log, because a
    /// stag in the forest and the same stag seen after a lap of the canyon are two different moments.
    /// </summary>
    public sealed class WildlifeSightingLog
    {
        readonly bool[] _seen = new bool[WildlifeSightingRules.SpeciesCount + 1];
        WorldBiome _biome = (WorldBiome)(-1);

        /// <summary>The biome this log belongs to; <c>-1</c> before the first visit.</summary>
        public WorldBiome Biome => _biome;
        /// <summary>How many distinct species have been announced on this visit.</summary>
        public int SeenCount { get; private set; }

        /// <summary>Starts a new visit: everything is unseen again. Called when the biome changes.</summary>
        public void BeginVisit(WorldBiome biome)
        {
            if (biome == _biome) return;
            _biome = biome;
            SeenCount = 0;
            for (int i = 0; i < _seen.Length; i++) _seen[i] = false;
        }

        /// <summary>True the first time this species is offered on this visit, false afterwards. Announces nothing.</summary>
        public bool TryRecord(WildlifeSighting sighting)
        {
            int index = WildlifeSightingRules.IndexOf(sighting);
            if (index <= 0 || _seen[index]) return false;
            _seen[index] = true;
            SeenCount++;
            return true;
        }

        /// <summary>Has this species been announced on this visit?</summary>
        public bool HasSeen(WildlifeSighting sighting)
        {
            int index = WildlifeSightingRules.IndexOf(sighting);
            return index > 0 && _seen[index];
        }
    }
}
