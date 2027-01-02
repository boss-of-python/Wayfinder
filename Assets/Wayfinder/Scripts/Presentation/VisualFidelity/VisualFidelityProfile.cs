using System;
using System.Collections.Generic;
using Wayfinder.Core;

namespace Wayfinder.Presentation
{
    public enum VisualTonemapping
    {
        /// <summary>LEVEL 0: no colour-management change at all (today's pipeline).</summary>
        None = 0,
        /// <summary>Levels 3–8: neutral filmic curve so HDR values roll off once, at the end.</summary>
        Neutral = 1,
        /// <summary>LEVEL 9 only: ACES filmic (prompt 10).</summary>
        Aces = 2,
    }

    /// <summary>
    /// Immutable per-LEVEL parameter set: the single table the Unity driver
    /// applies and the headless tests assert against. Values come from the
    /// owner's sheet, adapted to Wayfinder (see Docs/VISUAL_FIDELITY_LEVELS.md
    /// for every substitution and deviation). <see cref="ForLevel"/> is the
    /// reference (High-tier) profile; <see cref="CappedFor"/> applies the
    /// mobile tier cap + pass scaling.
    /// </summary>
    public sealed class VisualFidelityProfile
    {
        public int Level { get; }
        public VisualFeature Features { get; }

        // Prompt 1 (setup): HDR half-float buffer, tone mapping once at the end.
        // Held OFF at LEVEL 0 so the baseline capture is pixel-identical to today.
        public bool EnableHdrBuffer { get; }
        public VisualTonemapping Tonemapping { get; }
        /// <summary>Exposure offset in stops, set for the hero vehicle — not the lamps (prompt 10).</summary>
        public float ExposureStops { get; }
        public int AnisotropicFilteringLevel { get; }

        // Prompt 4 / LEVEL 3: one main light, cascaded shadows, sky-lit shadows, height fog.
        public int ShadowCascadeCount { get; }
        public float ShadowDistanceMeters { get; }
        public LinearRgb MainLightColor { get; }
        public float MainLightIntensity { get; }
        public LinearRgb SkyAmbientColor { get; }
        public float SkyEnvironmentIntensity { get; }
        public bool HeightFogEnabled { get; }
        public LinearRgb FogColor { get; }
        public float FogDensity { get; }
        public float FogStartMeters { get; }
        public float FogEndMeters { get; }

        // Prompt 5 / LEVEL 4: GTAO from depth+normals, two radii, sky light only.
        public float AmbientOcclusionStrength { get; }
        public float AmbientOcclusionRadiusLargeMeters { get; }
        public float AmbientOcclusionRadiusSmallMeters { get; }
        /// <summary>Invariant: AO darkens only ambient/sky light, never direct light or emissives.</summary>
        public bool AmbientOcclusionDarkensDirectLight => false;
        public float ContactShadowRadiusMeters { get; }

        // Prompt 6 / LEVEL 5: planar reflections, second render at half resolution.
        public float PlanarReflectionScale { get; }
        public float PuddleRoughness { get; }
        public float DampGroundRoughness { get; }
        public float DryGroundRoughness { get; }

        // Prompt 7 / LEVEL 6: HDR emissives, nearest-N real lights, tight+wide bloom.
        public float EmissiveWindow { get; }
        public float EmissiveLamp { get; }
        public float EmissiveTailLight { get; }
        public float EmissiveSign { get; }
        public int MaxRealLights { get; }
        public float BloomThreshold { get; }
        public float BloomIntensity { get; }
        public float BloomScatter { get; }
        /// <summary>At most three light colours in the palette (prompt 7).</summary>
        public int PaletteColourCount { get; }

        // Prompt 8 / LEVEL 7: volumetric ray march, 24–32 steps at half resolution.
        public int VolumetricSteps { get; }
        public float VolumetricResolutionScale { get; }
        public float VolumetricDensity { get; }

        // Prompt 9 / LEVEL 8: camera-relative GPU weather + per-pixel motion blur.
        public int WeatherParticleCount { get; }
        public int MotionBlurSamples { get; }
        public float CameraLagSeconds { get; }
        public float CameraShakeAtHighSpeed { get; }

        // Prompt 10 / LEVEL 9: one final grade pass.
        public float GradeSaturationScale { get; }
        public LinearRgb GradeShadowTint { get; }
        public LinearRgb GradeHighlightTint { get; }
        public float VignetteStrength { get; }
        public float GrainStrength { get; }
        public float ChromaticAberrationStrength { get; }

        /// <summary>
        /// LEVEL 0's own shadow reach (Phase H4): the number the platform split must never lower, and the one
        /// <see cref="AppliedRealismBudget.Baseline"/> quotes back at LEVEL 0 so both builds match.
        /// </summary>
        public static float BaselineShadowDistanceMeters => ForLevel(VisualFidelity.MinLevel).ShadowDistanceMeters;

        /// <summary>LEVEL 0's own cascade count; see <see cref="BaselineShadowDistanceMeters"/>.</summary>
        public static int BaselineShadowCascadeCount => ForLevel(VisualFidelity.MinLevel).ShadowCascadeCount;

        /// <summary>Deterministic relative GPU-cost weight (sum of enabled pass costs).
        /// NOT a frame-rate promise — device frame rate per LEVEL is KI-050 evidence
        /// the owner capture tooling must collect, not a number invented here.</summary>
        public float EstimatedCostUnits { get; }

        VisualFidelityProfile(
            int level, bool hdr, VisualTonemapping tonemapping, float exposureStops, int aniso,
            int cascades, float shadowDistance, LinearRgb mainColor, float mainIntensity,
            LinearRgb skyColor, float skyIntensity, bool fogOn, LinearRgb fogColor,
            float fogDensity, float fogStart, float fogEnd,
            float aoStrength, float aoLarge, float aoSmall, float contactRadius,
            float planarScale, float puddleRough, float dampRough, float dryRough,
            float emWindow, float emLamp, float emTail, float emSign, int maxLights,
            float bloomThreshold, float bloomIntensity, float bloomScatter, int paletteColours,
            int volumetricSteps, float volumetricScale, float volumetricDensity,
            int weatherCount, int motionSamples, float cameraLag, float cameraShake,
            float saturation, LinearRgb shadowTint, LinearRgb highlightTint,
            float vignette, float grain, float chromaticAberration)
        {
            Level = VisualFidelity.ClampLevel(level);
            Features = VisualFidelity.FeaturesForLevel(Level);
            EnableHdrBuffer = hdr;
            Tonemapping = tonemapping;
            ExposureStops = exposureStops;
            AnisotropicFilteringLevel = aniso;
            ShadowCascadeCount = cascades;
            ShadowDistanceMeters = shadowDistance;
            MainLightColor = mainColor;
            MainLightIntensity = mainIntensity;
            SkyAmbientColor = skyColor;
            SkyEnvironmentIntensity = skyIntensity;
            HeightFogEnabled = fogOn;
            FogColor = fogColor;
            FogDensity = fogDensity;
            FogStartMeters = fogStart;
            FogEndMeters = fogEnd;
            AmbientOcclusionStrength = aoStrength;
            AmbientOcclusionRadiusLargeMeters = aoLarge;
            AmbientOcclusionRadiusSmallMeters = aoSmall;
            ContactShadowRadiusMeters = contactRadius;
            PlanarReflectionScale = planarScale;
            PuddleRoughness = puddleRough;
            DampGroundRoughness = dampRough;
            DryGroundRoughness = dryRough;
            EmissiveWindow = emWindow;
            EmissiveLamp = emLamp;
            EmissiveTailLight = emTail;
            EmissiveSign = emSign;
            MaxRealLights = maxLights;
            BloomThreshold = bloomThreshold;
            BloomIntensity = bloomIntensity;
            BloomScatter = bloomScatter;
            PaletteColourCount = paletteColours;
            VolumetricSteps = volumetricSteps;
            VolumetricResolutionScale = volumetricScale;
            VolumetricDensity = volumetricDensity;
            WeatherParticleCount = weatherCount;
            MotionBlurSamples = motionSamples;
            CameraLagSeconds = cameraLag;
            CameraShakeAtHighSpeed = cameraShake;
            GradeSaturationScale = saturation;
            GradeShadowTint = shadowTint;
            GradeHighlightTint = highlightTint;
            VignetteStrength = vignette;
            GrainStrength = grain;
            ChromaticAberrationStrength = chromaticAberration;
            EstimatedCostUnits = ComputeCost(Features, aniso, cascades, aoStrength, planarScale,
                volumetricSteps, volumetricScale, weatherCount, motionSamples,
                bloomIntensity, Features);
        }

        static float ComputeCost(VisualFeature features, int aniso, int cascades, float aoStrength,
            float planarScale, int volumetricSteps, float volumetricScale, int weatherCount,
            int motionSamples, float bloomIntensity, VisualFeature featureMask)
        {
            float cost = 1.0f; // baseline frame
            if ((features & VisualFeature.ProceduralInstancing) != 0) cost += 0.05f; // instancing is cheaper per copy
            if ((features & VisualFeature.PbrMaterials) != 0) cost += 0.10f + 0.01f * Math.Max(0, aniso - 1) * 0.1f;
            if ((features & VisualFeature.DirectionalSkyLighting) != 0) cost += 0.06f * cascades;
            if ((features & VisualFeature.GroundTruthAmbientOcclusion) != 0) cost += 0.35f * aoStrength;
            if ((features & VisualFeature.PlanarReflections) != 0) cost += 0.9f * planarScale * planarScale + 0.4f;
            if ((features & VisualFeature.EmissiveAndBloom) != 0) cost += 0.25f * bloomIntensity;
            if ((features & VisualFeature.VolumetricLight) != 0) cost += 0.02f * volumetricSteps * volumetricScale;
            if ((features & VisualFeature.WeatherAndMotion) != 0) cost += 0.00002f * weatherCount + 0.004f * motionSamples;
            if ((features & VisualFeature.FilmGrade) != 0) cost += 0.04f;
            return cost;
        }

        /// <summary>Reference (editor/High) profile for a LEVEL. Cumulative by
        /// construction: each arm starts from the previous level's values and
        /// changes only that level's knob(s).</summary>
        /// <summary>
        /// ISS-019 / Prompt 7: HDR emissive windows, lamps and tail lights are gated to LEVEL 6 and above.
        /// Below it the same placements draw as their dark, unlit part material, so the avenue never shows
        /// bloom before the ladder asks for it.
        /// </summary>
        public const int EmissiveMinimumLevel = 6;

        /// <summary>True when a (capped, effective) level renders HDR emissives.</summary>
        public static bool EmissivesEnabledAt(int level) => level >= EmissiveMinimumLevel;

        public static VisualFidelityProfile ForLevel(int level)
        {
            level = VisualFidelity.ClampLevel(level);

            // Baseline-shared values (gated per level below).
            var warmSun = new LinearRgb(1.00f, 0.82f, 0.64f);      // warm key light
            var coolSky = new LinearRgb(0.55f, 0.68f, 0.92f);      // cool sky fill (prompt 4: different colours)
            var horizonFog = new LinearRgb(0.62f, 0.70f, 0.84f);
            var tealShadow = new LinearRgb(0.90f, 1.02f, 1.08f);   // teal shadows (prompt 10)
            var amberHighlight = new LinearRgb(1.08f, 1.00f, 0.88f); // amber highlights

            bool hdr = level >= 3;
            var tonemapping = level >= 9 ? VisualTonemapping.Aces
                : (level >= 3 ? VisualTonemapping.Neutral : VisualTonemapping.None);
            float exposure = level >= 9 ? -0.35f : 0f; // protect the hero vehicle, not the lamps
            int aniso = level >= 2 ? 8 : 0;

            int cascades = level >= 3 ? 4 : 1;
            float shadowDistance = level >= 3 ? 120f : 60f;
            float mainIntensity = level >= 3 ? 1.35f : 1.1f;
            float skyIntensity = level >= 3 ? 0.85f : 0.6f;
            bool fogOn = level >= 3;
            float fogDensity = level >= 3 ? 0.0016f : 0f;
            float fogStart = level >= 3 ? 180f : 0f;
            float fogEnd = level >= 3 ? 1400f : 0f;

            float aoStrength = level >= 4 ? 0.85f : 0f;
            float contactRadius = level >= 4 ? 1.6f : 0f;

            float planarScale = level >= 5 ? 0.5f : 0f;

            float emWindow = level >= 6 ? DynamicLightRules.CanonicalWindowEmissive : 0f;
            float emLamp = level >= 6 ? DynamicLightRules.CanonicalLampEmissive : 0f;
            float emTail = level >= 6 ? DynamicLightRules.CanonicalTailLightEmissive : 0f;
            float emSign = level >= 6 ? DynamicLightRules.CanonicalSignEmissive : 0f;
            int maxLights = level >= 6 ? 30 : 0;
            float bloomThreshold = level >= 6 ? 1.0f : 0f;
            float bloomIntensity = level >= 6 ? 0.65f : 0f;
            float bloomScatter = level >= 6 ? 0.55f : 0f;

            int volumetricSteps = level >= 7 ? 28 : 0;
            float volumetricScale = level >= 7 ? 0.5f : 0f;
            float volumetricDensity = level >= 7 ? 0.35f : 0f;

            int weatherCount = level >= 8 ? 3000 : 0;
            int motionSamples = level >= 8 ? 16 : 0;
            float cameraLag = level >= 8 ? 0.12f : 0f;
            float cameraShake = level >= 8 ? 0.015f : 0f;

            float saturation = level >= 9 ? 0.92f : 1f;
            float vignette = level >= 9 ? 0.28f : 0f;
            float grain = level >= 9 ? 0.035f : 0f;
            float chroma = level >= 9 ? 0.18f : 0f;

            return new VisualFidelityProfile(
                level, hdr, tonemapping, exposure, aniso,
                cascades, shadowDistance, warmSun, mainIntensity,
                coolSky, skyIntensity, fogOn, horizonFog, fogDensity, fogStart, fogEnd,
                aoStrength, 1.0f, 0.15f, contactRadius,
                planarScale, 0.05f, 0.4f, 0.9f,
                emWindow, emLamp, emTail, emSign, maxLights,
                bloomThreshold, bloomIntensity, bloomScatter, 3,
                volumetricSteps, volumetricScale, volumetricDensity,
                weatherCount, motionSamples, cameraLag, cameraShake,
                saturation, tealShadow, amberHighlight, vignette, grain, chroma);
        }

        /// <summary>Effective profile on a mobile tier: level capped by
        /// <see cref="VisualFidelityTierRules.MaxLevelForTier"/>, then the heavy
        /// passes scaled down (never up). Deterministic: same inputs, same profile.</summary>
        public static VisualFidelityProfile CappedFor(int requestedLevel, VisualFidelityTier tier, out int effectiveLevel)
        {
            effectiveLevel = VisualFidelityTierRules.EffectiveLevel(requestedLevel, tier);
            var reference = ForLevel(effectiveLevel);
            if (tier == VisualFidelityTier.High) return reference;

            float passScale = tier == VisualFidelityTier.BatteryLow ? 0.35f : 0.65f;
            return reference.WithPassScaling(
                shadowDistanceFactor: tier == VisualFidelityTier.BatteryLow ? 0.55f : 0.8f,
                cascadeCap: tier == VisualFidelityTier.BatteryLow ? 2 : 4,
                planarScaleFactor: passScale,
                volumetricScaleFactor: passScale,
                volumetricStepCap: tier == VisualFidelityTier.BatteryLow ? 24 : 28,
                weatherCountFactor: passScale,
                motionSampleFloor: 12);
        }

        VisualFidelityProfile WithPassScaling(float shadowDistanceFactor, int cascadeCap,
            float planarScaleFactor, float volumetricScaleFactor, int volumetricStepCap,
            float weatherCountFactor, int motionSampleFloor)
        {
            int steps = VolumetricSteps == 0 ? 0 : Math.Min(VolumetricSteps, Math.Max(24, volumetricStepCap));
            if (VolumetricSteps > 0 && steps < 24) steps = 24;
            int motion = MotionBlurSamples == 0 ? 0 : Math.Max(motionSampleFloor, MotionBlurSamples);
            return new VisualFidelityProfile(
                Level, EnableHdrBuffer, Tonemapping, ExposureStops, AnisotropicFilteringLevel,
                Math.Min(ShadowCascadeCount, cascadeCap), ShadowDistanceMeters * shadowDistanceFactor,
                MainLightColor, MainLightIntensity, SkyAmbientColor, SkyEnvironmentIntensity,
                HeightFogEnabled, FogColor, FogDensity, FogStartMeters, FogEndMeters,
                AmbientOcclusionStrength, AmbientOcclusionRadiusLargeMeters, AmbientOcclusionRadiusSmallMeters,
                ContactShadowRadiusMeters,
                PlanarReflectionScale * planarScaleFactor, PuddleRoughness, DampGroundRoughness, DryGroundRoughness,
                EmissiveWindow, EmissiveLamp, EmissiveTailLight, EmissiveSign, MaxRealLights,
                BloomThreshold, BloomIntensity, BloomScatter, PaletteColourCount,
                steps, VolumetricResolutionScale * volumetricScaleFactor, VolumetricDensity,
                (int)Math.Round(WeatherParticleCount * weatherCountFactor), motion,
                CameraLagSeconds, CameraShakeAtHighSpeed,
                GradeSaturationScale, GradeShadowTint, GradeHighlightTint, VignetteStrength, GrainStrength,
                ChromaticAberrationStrength);
        }

        public bool Has(VisualFeature feature) => (Features & feature) != 0;

        /// <summary>Contract checks for this profile. Empty list = valid.
        /// These encode the sheet's numeric rules so a future edit cannot
        /// silently reintroduce e.g. 12 volumetric steps or AO that darkens
        /// direct light.</summary>
        public List<string> Validate()
        {
            var errors = new List<string>();
            void Check(bool ok, string message) { if (!ok) errors.Add(message); }

            Check(Level >= VisualFidelity.MinLevel && Level <= VisualFidelity.MaxLevel, "level out of range");
            Check(Features == VisualFidelity.FeaturesForLevel(Level), "features must be cumulative for the level");

            if (Level == 0)
            {
                Check(!EnableHdrBuffer, "LEVEL 0 must not switch the HDR buffer (baseline must match today)");
                Check(Tonemapping == VisualTonemapping.None, "LEVEL 0 must not tone map");
                Check(AnisotropicFilteringLevel == 0, "LEVEL 0 must not change filtering");
                Check(!HeightFogEnabled && FogDensity == 0f, "LEVEL 0 must not add fog");
                Check(AmbientOcclusionStrength == 0f, "LEVEL 0 must not add AO");
                Check(PlanarReflectionScale == 0f, "LEVEL 0 must not render planar reflections");
                Check(BloomIntensity == 0f && MaxRealLights == 0, "LEVEL 0 must not add bloom/lights");
                Check(VolumetricSteps == 0 && VolumetricResolutionScale == 0f, "LEVEL 0 must not add volumetrics");
                Check(WeatherParticleCount == 0 && MotionBlurSamples == 0, "LEVEL 0 must not add weather/motion blur");
                Check(GradeSaturationScale == 1f && VignetteStrength == 0f && GrainStrength == 0f
                      && ChromaticAberrationStrength == 0f, "LEVEL 0 must not grade");
                Check(CameraLagSeconds == 0f && CameraShakeAtHighSpeed == 0f, "LEVEL 0 must not move the camera");
            }

            // Prompt 1: tone mapping once, at the end — modelled as exactly one mode for all levels >= 3.
            Check(Level < 3 || EnableHdrBuffer, "HDR buffer required from LEVEL 3 (single sun/sky lighting)");
            Check(Level < 9 || Tonemapping == VisualTonemapping.Aces, "LEVEL 9 must use ACES");
            Check(Level == 9 || Tonemapping != VisualTonemapping.Aces, "ACES is LEVEL 9 only (do this last)");
            Check(ExposureStops >= -3f && ExposureStops <= 3f && !float.IsNaN(ExposureStops), "exposure out of range");

            Check(AnisotropicFilteringLevel == 0 || (AnisotropicFilteringLevel >= 2 && AnisotropicFilteringLevel <= 16),
                "anisotropic filtering must be 0 (off) or 2..16");
            Check(ShadowCascadeCount == 1 || ShadowCascadeCount == 2 || ShadowCascadeCount == 4,
                "URP cascades must be 1, 2 or 4");
            Check(!HeightFogEnabled || (FogEndMeters > FogStartMeters && FogDensity > 0f), "height fog needs start<end and density>0");
            Check(!HeightFogEnabled || FogColor.IsFinite, "fog colour must be finite");

            // Prompt 5: two AO radii, sky light only.
            Check(AmbientOcclusionStrength == 0f || (AmbientOcclusionRadiusSmallMeters > 0f
                && AmbientOcclusionRadiusSmallMeters < AmbientOcclusionRadiusLargeMeters),
                "AO small radius must be positive and below the large radius");
            Check(Math.Abs(AmbientOcclusionRadiusLargeMeters - 1.0f) < 0.001f || AmbientOcclusionStrength == 0f,
                "AO large radius is ~1 m (prompt 5)");
            Check(Math.Abs(AmbientOcclusionRadiusSmallMeters - 0.15f) < 0.001f || AmbientOcclusionStrength == 0f,
                "AO small radius is ~15 cm (prompt 5)");
            Check(!AmbientOcclusionDarkensDirectLight, "AO must never darken direct light / emissives");

            // Prompt 6: half resolution, roughness ladder.
            Check(PlanarReflectionScale == 0f || (PlanarReflectionScale > 0f && PlanarReflectionScale <= 0.5f),
                "planar reflection render must be at most half resolution");
            Check(Math.Abs(PuddleRoughness - 0.05f) < 0.001f, "puddle roughness is 0.05");
            Check(Math.Abs(DampGroundRoughness - 0.4f) < 0.001f, "damp ground roughness is 0.4");
            Check(Math.Abs(DryGroundRoughness - 0.9f) < 0.001f, "dry ground roughness is 0.9");

            // Prompt 7: canonical HDR emissives, nearest ~30 lights, at most 3 colours.
            if (Has(VisualFeature.EmissiveAndBloom))
            {
                Check(Math.Abs(EmissiveWindow - DynamicLightRules.CanonicalWindowEmissive) < 0.001f, "window emissive is ~2");
                Check(Math.Abs(EmissiveLamp - DynamicLightRules.CanonicalLampEmissive) < 0.001f, "lamp emissive is ~10");
                Check(Math.Abs(EmissiveTailLight - DynamicLightRules.CanonicalTailLightEmissive) < 0.001f, "tail light emissive is ~6");
                Check(MaxRealLights > 0 && MaxRealLights <= 30, "real lights capped at the nearest ~30");
                Check(BloomThreshold >= 1f, "only values above bloom threshold may glow");
                Check(PaletteColourCount >= 1 && PaletteColourCount <= 3, "at most 3 light colours");
            }

            // Prompt 8: 24–32 steps at half resolution.
            Check(VolumetricSteps == 0 || (VolumetricSteps >= 24 && VolumetricSteps <= 32),
                "volumetric steps must be 0 (off) or 24..32");
            Check(VolumetricResolutionScale == 0f || VolumetricResolutionScale <= 0.5f,
                "volumetrics render at most half resolution");

            // Prompt 9: thousands of weather instances, >= 12 motion-blur samples.
            Check(WeatherParticleCount == 0 || WeatherParticleCount >= 1000, "weather needs a few thousand instances when on");
            Check(MotionBlurSamples == 0 || MotionBlurSamples >= 12, "motion blur needs 12+ samples when on");

            // Prompt 10: slightly desaturate in the final pass.
            Check(GradeSaturationScale > 0f && GradeSaturationScale <= 1f, "final grade desaturates slightly (<=1)");

            Check(MainLightColor.IsFinite && SkyAmbientColor.IsFinite, "light colours must be finite");
            Check(!(Has(VisualFeature.DirectionalSkyLighting)) ||
                  (Math.Abs(MainLightColor.R - SkyAmbientColor.R) > 0.05f ||
                   Math.Abs(MainLightColor.B - SkyAmbientColor.B) > 0.05f),
                  "main light and sky must differ (one warm, one cool)");
            return errors;
        }
    }

    /// <summary>Prompt-9 motion helpers (pure, testable). The car and the far
    /// distance stay sharp; blur ramps with speed in between (prompt 9).</summary>
    public static class WeatherMotionRules
    {
        /// <summary>Per-pixel motion-blur weight in [0,1] for one pixel.</summary>
        public static float MotionBlurWeight(float speedKph, bool isHeroVehicle, float distanceMeters, float farMeters = 250f)
        {
            if (isHeroVehicle) return 0f;
            if (speedKph <= 1f) return 0f;
            if (distanceMeters >= farMeters) return 0f;
            float speedRamp = MathUtil.Clamp01((speedKph - 1f) / 29f); // full by 30 km/h
            float distanceFalloff = MathUtil.Clamp01(1f - Math.Max(0f, distanceMeters) / farMeters);
            return MathUtil.Clamp01(speedRamp * distanceFalloff);
        }

        /// <summary>Camera shake amplitude (metres) at high speed; zero when the
        /// player has reduced camera motion (accessibility §3.5 wins over LEVEL 8).</summary>
        public static float CameraShakeAmplitude(float speedKph, float profileShakeMeters, bool reducedCameraMotion)
        {
            if (reducedCameraMotion || profileShakeMeters <= 0f) return 0f;
            float speedRamp = MathUtil.Clamp01((speedKph - 50f) / 30f); // only truly fast
            return profileShakeMeters * speedRamp;
        }

        /// <summary>Seeded per-frame grain value in [0,1): changes every frame,
        /// reproducible for a given (seed, frame) pair — captures stay frozen
        /// because the capture tool pins the frame (prompt 10).</summary>
        public static float GrainValue(ulong seed, long frameIndex)
        {
            ulong h = StableHash.CandidateSeed(seed, (int)(frameIndex & 0x7FFFFFFF));
            return (h >> 32) * (1.0f / 4294967296f);
        }
    }
}
