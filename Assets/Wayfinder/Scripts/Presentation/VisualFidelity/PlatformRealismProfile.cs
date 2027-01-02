using System;
using System.Globalization;
using Wayfinder.Core;
using Wayfinder.World;
using Wayfinder.Presentation;

namespace Wayfinder.Presentation
{
    /// <summary>Which build this is: a phone (Android/iOS) or a desktop (Windows/macOS/Linux).</summary>
    public enum BuildPlatformProfile
    {
        MobilePhone = 0,
        DesktopLaptop = 1,
    }

    /// <summary>
    /// Phase H4, part A: the per-build budget that sits *on top* of the LEVEL ladder.
    ///
    /// <para>
    /// The ladder in <see cref="VisualFidelityProfile"/> answers "how much realism does this LEVEL buy?".
    /// This answers a different question: "how much of it can this machine afford?". The same LEVEL 9 is
    /// capped at 96 air motes, 24 pooled birds, a 32-puff exhaust plume, 512 px ground maps and an 80 m
    /// shadow reach on a Moto G45, and allowed 256 / 48 / 64 / 2048 px / 180 m with four cascades on an i5
    /// laptop. Every number here is a *render* budget: nothing in this struct can reach the physics tick, the
    /// vehicle model, the economy, the campaign, the save file or a difficulty table, which is what keeps the
    /// two builds the same game (asserted by <c>PlatformRealismProfileTests</c>).
    /// </para>
    /// <para>
    /// LEVEL 0 and 1 are exempt from the split: <see cref="AppliedRealismBudget.ForLevel"/> returns
    /// <see cref="AppliedRealismBudget.Baseline"/> there, so the baseline picture is byte-identical on both
    /// platforms — the LEVEL 0 parity contract the whole ladder rests on.
    /// </para>
    /// </summary>
    public readonly struct PlatformRealismBudget
    {
        public readonly BuildPlatformProfile Platform;
        public readonly string Name;
        public readonly int MaxVisualLevel;
        public readonly int DefaultVisualLevel;
        /// <summary>Square size of a procedural PBR ground map (2^10 = 1024, 512 on mobile).</summary>
        public readonly int ProceduralGroundTexturePixels;
        /// <summary>The same map at LEVEL 8+, where the grade can carry the extra detail.</summary>
        public readonly int ProceduralGroundTexturePixelsUltra;
        public readonly float ScatterDensityMultiplier;
        public readonly float ShadowDistanceMeters;
        public readonly int ShadowCascades;
        public readonly int ChunkBuildBudgetPerFrame;
        public readonly int MaxAirMotes;
        public readonly int MaxWildlife;
        public readonly int MaxExhaustPuffs;
        public readonly bool ShowTouchControlsByDefault;

        PlatformRealismBudget(BuildPlatformProfile platform, string name, int maxVisualLevel, int defaultVisualLevel,
            int groundPixels, int groundPixelsUltra, float scatterDensity, float shadowDistance, int shadowCascades,
            int chunkBudget, int maxAirMotes, int maxWildlife, int maxExhaustPuffs, bool touchControls)
        {
            Platform = platform;
            Name = name;
            MaxVisualLevel = maxVisualLevel;
            DefaultVisualLevel = defaultVisualLevel;
            ProceduralGroundTexturePixels = groundPixels;
            ProceduralGroundTexturePixelsUltra = groundPixelsUltra;
            ScatterDensityMultiplier = scatterDensity;
            ShadowDistanceMeters = shadowDistance;
            ShadowCascades = shadowCascades;
            ChunkBuildBudgetPerFrame = chunkBudget;
            MaxAirMotes = maxAirMotes;
            MaxWildlife = maxWildlife;
            MaxExhaustPuffs = maxExhaustPuffs;
            ShowTouchControlsByDefault = touchControls;
        }

        /// <summary>
        /// Android/iOS. The pools are the Phase H1–H3 sizes, which were sized for the Moto G45's thermal and
        /// RAM budgets in the first place — the mobile build is the reference build, the desktop one is the
        /// bigger one.
        /// </summary>
        public static readonly PlatformRealismBudget Mobile = new PlatformRealismBudget(
            BuildPlatformProfile.MobilePhone, "Mobile (Moto G45)", VisualFidelity.MaxLevel, 7,
            groundPixels: 512, groundPixelsUltra: 512, scatterDensity: 1f, shadowDistance: 80f, shadowCascades: 2,
            chunkBudget: 1, maxAirMotes: 96, maxWildlife: 24, maxExhaustPuffs: 32, touchControls: true);

        /// <summary>
        /// Windows/macOS/Linux standalone, tuned for an Intel i5 laptop's integrated or entry discrete GPU:
        /// everything the phone has, with the pools, the shadow reach and the ground maps doubled — not
        /// "unlimited", because an i5 laptop is still a laptop.
        /// </summary>
        public static readonly PlatformRealismBudget Desktop = new PlatformRealismBudget(
            BuildPlatformProfile.DesktopLaptop, "Desktop Ultra (i5 laptop)", VisualFidelity.MaxLevel, VisualFidelity.MaxLevel,
            groundPixels: 1024, groundPixelsUltra: 2048, scatterDensity: 2f, shadowDistance: 180f, shadowCascades: 4,
            chunkBudget: 2, maxAirMotes: 256, maxWildlife: 48, maxExhaustPuffs: 64, touchControls: false);

        public static PlatformRealismBudget For(BuildPlatformProfile platform) =>
            platform == BuildPlatformProfile.DesktopLaptop ? Desktop : Mobile;

        /// <summary>The budget applied at <paramref name="level"/>; see <see cref="AppliedRealismBudget"/>.</summary>
        public AppliedRealismBudget AppliedTo(int level) => AppliedRealismBudget.ForLevel(this, level);

        public override string ToString() => string.Format(CultureInfo.InvariantCulture,
            "{0}: LEVEL ≤{1} (default {2}), ground {3}/{4} px, scatter ×{5:0.##}, shadows {6:0} m ×{7}, chunks {8}/frame, " +
            "motes {9}, wildlife {10}, exhaust {11}, touch HUD {12}",
            Name, MaxVisualLevel, DefaultVisualLevel, ProceduralGroundTexturePixels, ProceduralGroundTexturePixelsUltra,
            ScatterDensityMultiplier, ShadowDistanceMeters, ShadowCascades, ChunkBuildBudgetPerFrame,
            MaxAirMotes, MaxWildlife, MaxExhaustPuffs, ShowTouchControlsByDefault ? "on" : "off");
    }

    /// <summary>
    /// The budget actually in force at one LEVEL on one platform. LEVEL 0 and 1 hand back exactly the
    /// baseline numbers, so the split provably cannot touch the level the parity contract pins.
    /// </summary>
    public readonly struct AppliedRealismBudget
    {
        /// <summary>The LEVEL this budget was resolved for.</summary>
        public readonly int Level;
        public readonly int GroundTexturePixels;
        public readonly float ScatterDensityMultiplier;
        public readonly float ShadowDistanceMeters;
        public readonly int ShadowCascades;
        public readonly int ChunkBuildBudgetPerFrame;
        public readonly int MaxAirMotes;
        public readonly int MaxWildlife;
        public readonly int MaxExhaustPuffs;

        AppliedRealismBudget(int level, int groundPixels, float scatterDensity, float shadowDistance, int shadowCascades,
            int chunkBudget, int maxAirMotes, int maxWildlife, int maxExhaustPuffs)
        {
            Level = level;
            GroundTexturePixels = groundPixels;
            ScatterDensityMultiplier = scatterDensity;
            ShadowDistanceMeters = shadowDistance;
            ShadowCascades = shadowCascades;
            ChunkBuildBudgetPerFrame = chunkBudget;
            MaxAirMotes = maxAirMotes;
            MaxWildlife = maxWildlife;
            MaxExhaustPuffs = maxExhaustPuffs;
        }

        /// <summary>
        /// LEVEL 0: the pre-split numbers. Ground maps are the shipped 512 px set (LEVEL 2 is the first level
        /// that builds PBR at all), scatter density is 1, shadows and chunk streaming are the LEVEL 0 profile's
        /// own values, and none of the LEVEL 5+ pools exist yet — so every platform number below is inert.
        /// </summary>
        public static readonly AppliedRealismBudget Baseline = new AppliedRealismBudget(
            VisualFidelity.MinLevel,
            groundPixels: PbrSetGenerator.GroundTexturePixels,
            scatterDensity: 1f,
            shadowDistance: VisualFidelityProfile.BaselineShadowDistanceMeters,
            shadowCascades: VisualFidelityProfile.BaselineShadowCascadeCount,
            chunkBudget: 1,
            maxAirMotes: 0,
            maxWildlife: 0,
            maxExhaustPuffs: 0);

        /// <summary>The baseline budget tagged with <paramref name="level"/> (identical at LEVEL 0 and 1).</summary>
        public static AppliedRealismBudget BaselineAt(int level) => new AppliedRealismBudget(
            VisualFidelity.ClampLevel(level), Baseline.GroundTexturePixels, Baseline.ScatterDensityMultiplier,
            Baseline.ShadowDistanceMeters, Baseline.ShadowCascades, Baseline.ChunkBuildBudgetPerFrame,
            Baseline.MaxAirMotes, Baseline.MaxWildlife, Baseline.MaxExhaustPuffs);

        public bool IsBaseline => Level <= 1;

        public static AppliedRealismBudget ForLevel(PlatformRealismBudget budget, int level)
        {
            int clamped = VisualFidelity.ClampLevel(level);
            // The hard gate: the two levels the parity contract pins never see a platform number.
            if (clamped <= 1) return BaselineAt(clamped);

            int groundPixels = clamped >= 2
                ? (clamped >= 8 ? budget.ProceduralGroundTexturePixelsUltra : budget.ProceduralGroundTexturePixels)
                : PbrSetGenerator.GroundTexturePixels;

            float shadowDistance = clamped >= VisualFidelity.LevelForFeature(VisualFeature.DirectionalSkyLighting)
                ? budget.ShadowDistanceMeters
                : Baseline.ShadowDistanceMeters;
            int cascades = clamped >= VisualFidelity.LevelForFeature(VisualFeature.DirectionalSkyLighting)
                ? budget.ShadowCascades
                : Baseline.ShadowCascades;

            return new AppliedRealismBudget(
                clamped,
                groundPixels,
                clamped >= VisualFidelity.LevelForFeature(VisualFeature.ProceduralInstancing)
                    ? budget.ScatterDensityMultiplier
                    : 1f,
                shadowDistance,
                cascades,
                clamped >= VisualFidelity.LevelForFeature(VisualFeature.ProceduralInstancing)
                    ? budget.ChunkBuildBudgetPerFrame
                    : Baseline.ChunkBuildBudgetPerFrame,
                clamped >= AtmosphereMoteRules.MinimumLevel ? budget.MaxAirMotes : 0,
                clamped >= WildlifeFlock.MinimumLevel ? budget.MaxWildlife : 0,
                clamped >= VehicleEffectsRules.MinimumLevel ? budget.MaxExhaustPuffs : 0);
        }

        public override string ToString() => string.Format(CultureInfo.InvariantCulture,
            "LEVEL {0}: ground {1} px, scatter ×{2:0.##}, shadows {3:0} m ×{4}, chunks {5}, motes {6}, wildlife {7}, exhaust {8}",
            Level, GroundTexturePixels, ScatterDensityMultiplier, ShadowDistanceMeters, ShadowCascades,
            ChunkBuildBudgetPerFrame, MaxAirMotes, MaxWildlife, MaxExhaustPuffs);
    }

    /// <summary>
    /// The single place the build platform is decided, and the single place a platform number is looked up.
    ///
    /// <para>
    /// <see cref="Current"/> is a compile-time constant per target: a Standalone player (or any build with
    /// <c>WAYFINDER_DESKTOP_ULTRA</c> defined) is <see cref="BuildPlatformProfile.DesktopLaptop"/>, everything
    /// else is <see cref="BuildPlatformProfile.MobilePhone"/>. <see cref="SetOverride"/> exists so the headless
    /// tests can assert both profiles in one process; it is never called by game code.
    /// </para>
    /// </summary>
    public static class PlatformRealismProfile
    {
        /// <summary>Scripting define <c>BuildCommands.BuildWindowsDesktop</c> adds for the desktop build.</summary>
        public const string DesktopUltraDefine = "WAYFINDER_DESKTOP_ULTRA";

        static BuildPlatformProfile? _override;

        /// <summary>The platform this copy of the game was built for.</summary>
        public static BuildPlatformProfile Current
        {
            get
            {
                if (_override.HasValue) return _override.Value;
#if UNITY_STANDALONE_WIN || UNITY_STANDALONE_OSX || UNITY_STANDALONE_LINUX || WAYFINDER_DESKTOP_ULTRA
                return BuildPlatformProfile.DesktopLaptop;
#else
                return BuildPlatformProfile.MobilePhone;
#endif
            }
        }

        /// <summary>This build's budget.</summary>
        public static PlatformRealismBudget Budget => PlatformRealismBudget.For(Current);

        /// <summary>The budget in force at <paramref name="level"/> right now (honours <see cref="SetOverride"/>).</summary>
        public static AppliedRealismBudget Applied(int level) => PlatformRealismProfile.Budget.AppliedTo(level);

        /// <summary>Test-only: force a platform. Pass null to return to the compile-time answer.</summary>
        public static void SetOverride(BuildPlatformProfile? platform) => _override = platform;

        public static void ClearOverride() => _override = null;

        /// <summary>
        /// The quality tier for a Unity quality-level name. The project always ships the same three names
        /// (BatteryLow / Balanced / High — see <c>ProjectSetup.ConfigureQualityTiers</c>), but they mean
        /// different things on the two machines: on a phone "Balanced" is a real cap, while on a laptop it is
        /// still a laptop. So a desktop only drops below the full ladder for the explicit battery tier, and any
        /// name it does not recognise is the full ladder too. A player who wants less on a desktop picks
        /// BatteryLow on purpose.
        /// </summary>
        public static VisualFidelityTier ResolveTier(string qualityName)
        {
            string trimmed = (qualityName ?? string.Empty).Trim();
            var parsed = VisualFidelityTierRules.ParseTier(trimmed);
            if (Current == BuildPlatformProfile.DesktopLaptop && parsed != VisualFidelityTier.BatteryLow)
                return VisualFidelityTier.High;
            return parsed;
        }

        /// <summary>
        /// Where the ladder opens on a fresh install: LEVEL 7 on a phone (the mobile tier cap), LEVEL 9 on a
        /// desktop. Never above <see cref="PlatformRealismBudget.MaxVisualLevel"/>, never below LEVEL 0.
        /// </summary>
        public static int DefaultVisualLevel => VisualFidelity.ClampLevel(Math.Min(Budget.DefaultVisualLevel, Budget.MaxVisualLevel));

        /// <summary>Highest LEVEL this build may reach (the tier still caps below it on a phone).</summary>
        public static int MaxVisualLevel => VisualFidelity.ClampLevel(Budget.MaxVisualLevel);

        /// <summary>Touch drive pads are hidden by default on a desktop; a settings toggle overrides this.</summary>
        public static bool TouchControlsVisible(bool? playerOverride) =>
            playerOverride ?? Budget.ShowTouchControlsByDefault;

        /// <summary>
        /// Shadow reach at <paramref name="level"/>. From LEVEL 3 the platform owns it: 80 m with two cascades
        /// on a phone (cheaper than the ladder's reference 120 m/two-and-four and inside the Moto G45 budget),
        /// 180 m with four on a desktop. LEVEL 0–2 stay at the LEVEL 0 baseline, so both builds cast the
        /// baseline's shadows exactly.
        /// </summary>
        public static float ShadowDistanceFor(int level) => Applied(level).ShadowDistanceMeters;

        /// <summary>Shadow cascades at <paramref name="level"/>; see <see cref="ShadowDistanceFor"/>.</summary>
        public static int ShadowCascadesFor(int level) => Applied(level).ShadowCascades;

        /// <summary>Air-mote cap at <paramref name="level"/> — 0 below the level that has motes at all.</summary>
        public static int MoteCap(int level) => Applied(level).MaxAirMotes;

        /// <summary>Wildlife cap at <paramref name="level"/>; the biome's own count still decides the real number.</summary>
        public static int WildlifeCap(int level) => Applied(level).MaxWildlife;

        /// <summary>
        /// Land-animal cap at <paramref name="level"/> (Phase I3): 0 below LEVEL 5, 8 on a phone, 16 on a desktop,
        /// so the ecosystem doubles with the rest of the platform split without touching gameplay.
        /// </summary>
        public static int LandAnimalCap(int level) =>
            World.WildlifeEcosystemRules.LandAnimalCap(Applied(level).Level, Current == BuildPlatformProfile.DesktopLaptop);

        /// <summary>Fish-school cap at <paramref name="level"/> (Phase I3): 0 below LEVEL 5, 14 mobile, 28 desktop.</summary>
        public static int FishSchoolCap(int level) =>
            World.WildlifeEcosystemRules.FishCap(Applied(level).Level, Current == BuildPlatformProfile.DesktopLaptop);

        /// <summary>Exhaust-puff cap at <paramref name="level"/>.</summary>
        public static int ExhaustCap(int level) => Applied(level).MaxExhaustPuffs;

        /// <summary>Chunk builds allowed per frame at <paramref name="level"/>.</summary>
        public static int ChunkBuildBudget(int level) => Applied(level).ChunkBuildBudgetPerFrame;

        /// <summary>Avenue/forest scatter density at <paramref name="level"/> (1 = the LEVEL 0 layout).</summary>
        public static float ScatterDensity(int level) => Applied(level).ScatterDensityMultiplier;

        /// <summary>
        /// Phase I2: the grove density band at <paramref name="level"/> on this platform — 3.5× on a Moto G45,
        /// 6× on a laptop, 1× below LEVEL 3. The avenue's street furniture keeps its own
        /// <see cref="ScatterDensity"/> split; this is the forest itself (<see cref="ForestDensityRules"/>).
        /// </summary>
        public static float ForestDensity(int level) =>
            ForestDensityRules.DensityMultiplier(VisualFidelity.ClampLevel(level),
                Current == BuildPlatformProfile.DesktopLaptop);

        /// <summary>Phase I2: how far from the camera that density band reaches, metres (65 mobile / 110 desktop).</summary>
        public static float ForestNearRadius(int level) =>
            ForestDensityRules.NearRadiusMeters(VisualFidelity.ClampLevel(level),
                Current == BuildPlatformProfile.DesktopLaptop);

        /// <summary>Procedural ground map size at <paramref name="level"/>.</summary>
        public static int GroundTexturePixels(int level) => Applied(level).GroundTexturePixels;

        /// <summary>
        /// Everything the platform split is allowed to change, in one string. The parity test asserts both
        /// profiles produce the *same* fingerprint — a new gameplay knob cannot be tuned per platform without
        /// showing up here.
        /// </summary>
        public static string GameplayParityFingerprint()
        {
            return string.Format(CultureInfo.InvariantCulture,
                "seed={0};save={1};spawn={2};grip={3:G9};lowgear={4:G9};interact={5:G9}",
                Wayfinder.World.WorldConstants.CanonicalWorldSeed,
                Wayfinder.Persistence.SaveService.CurrentSchemaVersion,
                Wayfinder.World.SpawnBudgetRules.DefaultPerFrame,
                Wayfinder.Simulation.SurfaceTable.EffectiveGripCap,
                Wayfinder.Simulation.DrivetrainModeRules.LowGearTopSpeedKph,
                Wayfinder.Campaign.SliceFieldController.InteractionMaxSpeedKph);
        }

        public static string Describe() =>
            Budget + " | applied " + Applied(DefaultVisualLevel) + " | fingerprint " + GameplayParityFingerprint();
    }
}
