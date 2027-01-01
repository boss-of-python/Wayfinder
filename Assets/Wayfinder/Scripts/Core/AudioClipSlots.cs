using System;
using System.Collections.Generic;

namespace Wayfinder.Core
{
    /// <summary>
    /// The canonical audio slots (Phase G1). Every view asks for one of these names; the loader looks for
    /// <c>Resources/Audio/&lt;slot&gt;</c> and falls back to the procedural synth when no file is shipped yet.
    /// Engine-free, so the table and the surface/biome mapping are unit-tested rather than remembered.
    /// </summary>
    public static class AudioClipSlots
    {
        public const string EngineIdle = "engine_idle";
        public const string EngineLoad = "engine_load";
        public const string TyreGravel = "tire_gravel";
        public const string TyreMud = "tire_mud";
        public const string TyreAsphalt = "tire_asphalt";
        public const string WinchReel = "winch_reel";
        /// <summary>Suspension bottom-out thud: one-shot, not a loop.</summary>
        public const string ImpactThud = "impact_thud";
        public const string UiClick = "ui_click";
        public const string UiConfirm = "ui_confirm";
        public const string RelayChime = "relay_chime";
        public const string ContractComplete = "contract_complete";
        /// <summary>Dual-tone air horn (Phase H3): one-shot, played while the player holds the horn.</summary>
        public const string Horn = "horn";
        public const string AmbientForest = "ambient_forest";
        public const string AmbientWetlands = "ambient_wetlands";
        public const string AmbientCanyon = "ambient_canyon";
        public const string AmbientCity = "ambient_city";
        public const string AmbientHighlands = "ambient_highlands";
        public const string AmbientRain = "ambient_rain";

        /// <summary>Resource folder every slot lives in, relative to a <c>Resources/</c> directory.</summary>
        public const string ResourceFolder = "Audio";

        public static readonly string[] All =
        {
            EngineIdle, EngineLoad, TyreGravel, TyreMud, TyreAsphalt, WinchReel, ImpactThud,
            UiClick, UiConfirm, RelayChime, ContractComplete, Horn,
            AmbientForest, AmbientWetlands, AmbientCanyon, AmbientCity, AmbientHighlands, AmbientRain
        };

        static readonly HashSet<string> Known = new HashSet<string>(All, StringComparer.Ordinal);

        public static bool IsKnown(string slot) => !string.IsNullOrEmpty(slot) && Known.Contains(slot);

        /// <summary>The path passed to <c>Resources.Load&lt;AudioClip&gt;</c>. Never a leading slash.</summary>
        public static string ResourcePath(string slot) =>
            string.IsNullOrEmpty(slot) ? ResourceFolder : ResourceFolder + "/" + slot;

        /// <summary>The ambience bed for a biome phase; silence has no clip.</summary>
        public static string AmbientSlot(AmbientBed bed)
        {
            switch (bed)
            {
                case AmbientBed.Forest: return AmbientForest;
                case AmbientBed.Wetlands: return AmbientWetlands;
                case AmbientBed.Canyon: return AmbientCanyon;
                case AmbientBed.City: return AmbientCity;
                case AmbientBed.Highlands: return AmbientHighlands;
                case AmbientBed.Rain: return AmbientRain;
                default: return string.Empty;   // Silence: nothing to load
            }
        }

        /// <summary>Which tyre loop a surface should use: mud is its own, sealed road is its own, the rest share gravel.</summary>
        public static string TyreSlot(SurfaceType surface)
        {
            switch (surface)
            {
                case SurfaceType.ShallowMud:
                case SurfaceType.DeepMud:
                    return TyreMud;
                case SurfaceType.IntactAsphalt:
                case SurfaceType.BrokenAsphalt:
                    return TyreAsphalt;
                default:
                    return TyreGravel;
            }
        }

        /// <summary>File extensions the loader can find in a Resources build.</summary>
        public static readonly string[] Extensions = { ".ogg", ".wav" };
    }

    /// <summary>
    /// Clip ownership (Phase G1). A <c>Resources.Load</c> asset belongs to the build and must never be
    /// destroyed; a procedural clip is a native object this process created and must be released or it leaks.
    /// </summary>
    public static class AudioClipLifetime
    {
        /// <summary>True only for clips this process created itself.</summary>
        public static bool IsDisposable(bool loadedFromResources) => !loadedFromResources;

        /// <summary>Whether teardown should call <c>Destroy</c> on this clip.</summary>
        public static bool ShouldDestroy(bool clipExists, bool loadedFromResources) =>
            clipExists && IsDisposable(loadedFromResources);
    }
}
