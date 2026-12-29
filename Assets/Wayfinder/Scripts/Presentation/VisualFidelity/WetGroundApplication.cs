using System;
using System.Collections.Generic;
using Wayfinder.Core;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Prompt 6 / LEVEL 5 wet ground, engine-free half: turns the existing
    /// <see cref="WetGroundRules"/> ladder into the concrete numbers a URP Lit
    /// terrain material can consume (smoothness, base-colour multiplier) plus the
    /// global shader properties the driver publishes.
    ///
    /// Stock URP Lit has no wetness input, so the mobile path re-writes the
    /// generated terrain materials at run time: smoothness climbs toward the
    /// puddle value, albedo darkens (never brightens) and the realtime probe
    /// supplies the reflection. The half-resolution mirrored pass stays KI-052.
    /// </summary>
    public readonly struct WetGroundApplication
    {
        /// <summary>Global shader properties published for Wayfinder's own shaders.</summary>
        public const string WetnessGlobal = "_WayfinderWetness";
        public const string PuddleRoughnessGlobal = "_WayfinderPuddleRoughness";
        public const string DampRoughnessGlobal = "_WayfinderDampRoughness";
        public const string DarkenGlobal = "_WayfinderWetDarken";

        public readonly bool Enabled;
        /// <summary>0 = bone dry, 1 = sheet water. Rises with the ladder.</summary>
        public readonly float Wetness;
        public readonly float PuddleRoughness;
        public readonly float DampRoughness;
        /// <summary>Multiplier applied to terrain albedo (<= 1).</summary>
        public readonly float AlbedoMultiplier;
        /// <summary>Smoothness a fully wet (puddle) surface reaches.</summary>
        public readonly float PuddleSmoothness;

        public WetGroundApplication(bool enabled, float wetness, float puddleRoughness, float dampRoughness,
            float albedoMultiplier, float puddleSmoothness)
        {
            Enabled = enabled;
            Wetness = enabled ? MathUtil.Clamp01(wetness) : 0f;
            PuddleRoughness = puddleRoughness;
            DampRoughness = dampRoughness;
            AlbedoMultiplier = enabled ? MathUtil.Clamp01(albedoMultiplier) : 1f;
            PuddleSmoothness = enabled ? MathUtil.Clamp01(puddleSmoothness) : 0f;
        }

        /// <summary>
        /// LEVEL 5 is "it has just rained": damp everywhere, puddles in the low
        /// spots. LEVEL &gt;= 8 (weather) pushes wetness to its ceiling because rain
        /// is actively falling; below LEVEL 5 nothing changes.
        /// </summary>
        public static WetGroundApplication FromProfile(VisualFidelityProfile profile)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            if (profile.Level < 5) return default;
            float wetness = profile.Level >= 8 ? 1f : 0.7f;
            // Blend the damp and puddle albedo factors by wetness so the darkening
            // is monotonic and never brighter than dry ground.
            float dampFactor = WetGroundRules.DampAlbedoFactor;
            float puddleFactor = WetGroundRules.PuddleAlbedoFactor;
            float albedo = dampFactor + (puddleFactor - dampFactor) * MathUtil.Clamp01((wetness - 0.4f) / 0.6f);
            return new WetGroundApplication(true, wetness,
                profile.PuddleRoughness <= 0f ? WetGroundRules.PuddleRoughness : profile.PuddleRoughness,
                profile.DampGroundRoughness <= 0f ? WetGroundRules.DampRoughness : profile.DampGroundRoughness,
                albedo,
                1f - (profile.PuddleRoughness <= 0f ? WetGroundRules.PuddleRoughness : profile.PuddleRoughness));
        }

        /// <summary>Blended roughness for a surface class at the current wetness.</summary>
        public float RoughnessFor(WetGroundClass wet)
        {
            if (!Enabled) return WetGroundRules.RoughnessFor(WetGroundClass.Dry);
            float dry = WetGroundRules.DryRoughness;
            float target = wet == WetGroundClass.Puddle ? PuddleRoughness
                : wet == WetGroundClass.Damp ? DampRoughness
                : dry;
            return dry + (target - dry) * Wetness;
        }

        /// <summary>Per-material smoothness to write (URP Lit smoothness = 1 - roughness).</summary>
        public float SmoothnessFor(WetGroundClass wet) => 1f - RoughnessFor(wet);

        /// <summary>Albedo multiplier for a surface class (never above 1).</summary>
        public float AlbedoFactorFor(WetGroundClass wet)
        {
            if (!Enabled) return 1f;
            float target = WetGroundRules.AlbedoFactorFor(wet);
            return 1f + (Math.Min(1f, target) - 1f) * Wetness * (wet == WetGroundClass.Dry ? 0.35f : 1f);
        }

        /// <summary>Refresh distance for the following reflection probe: small enough
        /// that puddles track the vehicle, large enough that a phone does not re-render
        /// the probe every frame.</summary>
        public static float ProbeRefreshDistanceMeters(VisualFidelityTier tier)
        {
            switch (tier)
            {
                case VisualFidelityTier.High: return 12f;
                case VisualFidelityTier.Balanced: return 20f;
                default: return 0f; // no realtime probe on the lowest tier
            }
        }

        public List<string> Validate()
        {
            var errors = new List<string>();
            if (!Enabled) return errors;
            if (Wetness < 0f || Wetness > 1f) errors.Add("wetness must be inside [0,1]");
            if (PuddleRoughness > DampRoughness) errors.Add("puddles must be smoother than damp ground");
            if (AlbedoMultiplier > 1f) errors.Add("wet ground must never brighten");
            if (AlbedoFactorFor(WetGroundClass.Puddle) > 1f) errors.Add("puddle albedo factor must not brighten");
            if (SmoothnessFor(WetGroundClass.Puddle) <= SmoothnessFor(WetGroundClass.Dry))
                errors.Add("puddles must be smoother than dry ground");
            return errors;
        }
    }
}
