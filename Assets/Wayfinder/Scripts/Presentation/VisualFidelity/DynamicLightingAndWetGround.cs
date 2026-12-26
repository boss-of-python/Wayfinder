using System;
using System.Collections.Generic;
using Wayfinder.Core;

namespace Wayfinder.Presentation
{
    /// <summary>Canonical HDR emissive intensities from prompt 7 (values well
    /// above 1 in the HDR buffer; only these may bloom).</summary>
    public static class DynamicLightRules
    {
        public const float CanonicalWindowEmissive = 2f;
        public const float CanonicalLampEmissive = 10f;
        public const float CanonicalTailLightEmissive = 6f;
        public const float CanonicalSignEmissive = 3f;
        public const float CanonicalEngineGlowEmissive = 1.5f;

        /// <summary>Only the nearest ~30 real lights are ever enabled (prompt 7).</summary>
        public const int MaxRealLights = 30;

        /// <summary>Wayfinder night palette (prompt 7: at most three colours).</summary>
        public const int PaletteWarmAmber = 0;
        public const int PaletteSignalRed = 1;
        public const int PaletteCyanAccent = 2;
        public const int MaxPaletteColours = 3;
    }

    /// <summary>One candidate emissive/real light in the world (engine-free).</summary>
    public readonly struct LightCandidate
    {
        public readonly float X;
        public readonly float Y;
        public readonly float Z;
        /// <summary>HDR emissive intensity (window ~2, lamp ~10, tail light ~6).</summary>
        public readonly float EmissiveIntensity;
        /// <summary>Palette slot 0..2 (warm amber / red / cyan; validated &lt;= 3 distinct).</summary>
        public readonly int PaletteIndex;
        /// <summary>Distance at which this light's influence reaches zero (metres).</summary>
        public readonly float RangeMeters;

        public LightCandidate(float x, float y, float z, float emissiveIntensity, int paletteIndex, float rangeMeters)
        {
            X = x;
            Y = y;
            Z = z;
            EmissiveIntensity = emissiveIntensity;
            PaletteIndex = paletteIndex;
            RangeMeters = rangeMeters;
        }

        public float DistanceTo(float focusX, float focusZ)
        {
            float dx = X - focusX;
            float dz = Z - focusZ;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }
    }

    /// <summary>A selected real light with its distance-faded weight (no popping:
    /// a light entering the nearest-N set at long range enters at weight ~0).</summary>
    public readonly struct SelectedLight
    {
        public readonly LightCandidate Candidate;
        public readonly float DistanceMeters;
        /// <summary>Smooth fade weight in [0,1]: 1 inside the near radius, 0 at/after fade-out.</summary>
        public readonly float Weight;

        public SelectedLight(LightCandidate candidate, float distanceMeters, float weight)
        {
            Candidate = candidate;
            DistanceMeters = distanceMeters;
            Weight = weight;
        }
    }

    public static class DynamicLightSelection
    {
        /// <summary>Smoothstep fade: 0 at/after <paramref name="fadeOutMeters"/>,
        /// 1 at/before <paramref name="fadeInMeters"/>, smooth in between.</summary>
        public static float FadeWeight(float distanceMeters, float fadeInMeters, float fadeOutMeters)
        {
            if (fadeOutMeters <= fadeInMeters) return distanceMeters <= fadeInMeters ? 1f : 0f;
            float t = MathUtil.Clamp01((fadeOutMeters - distanceMeters) / (fadeOutMeters - fadeInMeters));
            return t * t * (3f - 2f * t); // smoothstep
        }

        /// <summary>
        /// Selects the nearest <paramref name="maxLights"/> candidates to the focus
        /// (vehicle), each with a fade weight. Sorting is by (distance, input index)
        /// so ties are deterministic. Lights beyond the cap are excluded; lights
        /// inside the cap but beyond fade-out carry weight 0 (still selected so the
        /// caller can enable them as they approach without a pop).
        /// </summary>
        public static List<SelectedLight> SelectNearest(
            IReadOnlyList<LightCandidate> candidates, float focusX, float focusZ,
            int maxLights = DynamicLightRules.MaxRealLights,
            float fadeInMeters = 18f, float fadeOutMeters = 45f)
        {
            var result = new List<SelectedLight>();
            if (candidates == null || candidates.Count == 0 || maxLights <= 0) return result;

            var indexed = new List<KeyValuePair<int, float>>(candidates.Count);
            for (int i = 0; i < candidates.Count; i++)
                indexed.Add(new KeyValuePair<int, float>(i, candidates[i].DistanceTo(focusX, focusZ)));

            indexed.Sort((a, b) =>
            {
                int byDistance = a.Value.CompareTo(b.Value);
                return byDistance != 0 ? byDistance : a.Key.CompareTo(b.Key);
            });

            int take = Math.Min(maxLights, indexed.Count);
            for (int i = 0; i < take; i++)
            {
                var c = candidates[indexed[i].Key];
                float d = indexed[i].Value;
                result.Add(new SelectedLight(c, d, FadeWeight(d, fadeInMeters, fadeOutMeters)));
            }
            return result;
        }

        /// <summary>True when the candidate set respects the &lt;=3-colour palette rule.</summary>
        public static bool PaletteWithinLimit(IReadOnlyList<LightCandidate> candidates)
        {
            if (candidates == null) return true;
            var seen = new HashSet<int>();
            for (int i = 0; i < candidates.Count; i++)
            {
                seen.Add(candidates[i].PaletteIndex);
                if (seen.Count > DynamicLightRules.MaxPaletteColours) return false;
            }
            return true;
        }

        /// <summary>Effective intensity after distance fade — the value the
        /// renderer multiplies into the real light, so a far light contributes
        /// nothing instead of popping in when it enters the nearest-30 set.</summary>
        public static float EffectiveIntensity(SelectedLight light) =>
            Math.Max(0f, light.Candidate.EmissiveIntensity) * MathUtil.Clamp01(light.Weight);
    }

    public enum WetGroundClass
    {
        Dry = 0,
        Damp = 1,
        Puddle = 2,
    }

    /// <summary>
    /// Prompt 6 wet-ground rules (pure): roughness ladder puddle 0.05 / damp 0.4 /
    /// dry 0.9, wet ground darker (never white), Fresnel-strengthened reflection.
    /// </summary>
    public static class WetGroundRules
    {
        public const float PuddleRoughness = 0.05f;
        public const float DampRoughness = 0.4f;
        public const float DryRoughness = 0.9f;

        /// <summary>Albedo multipliers: wet ground gets darker, never brighter.</summary>
        public const float PuddleAlbedoFactor = 0.55f;
        public const float DampAlbedoFactor = 0.75f;
        public const float DryAlbedoFactor = 1.0f;

        /// <summary>Classify by local depression (metres below the surrounding
        /// high ground — puddles collect in low spots) and distance to a hard edge
        /// (kerb/centreline — puddles/mist collect along edges too).</summary>
        public static WetGroundClass Classify(float depressionMeters, float edgeDistanceMeters,
            float puddleDepressionMeters = 0.03f, float dampDepressionMeters = 0.005f, float edgeBandMeters = 0.6f)
        {
            if (depressionMeters >= puddleDepressionMeters) return WetGroundClass.Puddle;
            bool nearEdge = edgeDistanceMeters >= 0f && edgeDistanceMeters <= edgeBandMeters;
            if (depressionMeters >= dampDepressionMeters || nearEdge && depressionMeters > 0f)
                return WetGroundClass.Damp;
            return WetGroundClass.Dry;
        }

        public static float RoughnessFor(WetGroundClass wet)
        {
            switch (wet)
            {
                case WetGroundClass.Puddle: return PuddleRoughness;
                case WetGroundClass.Damp: return DampRoughness;
                default: return DryRoughness;
            }
        }

        public static float AlbedoFactorFor(WetGroundClass wet)
        {
            switch (wet)
            {
                case WetGroundClass.Puddle: return PuddleAlbedoFactor;
                case WetGroundClass.Damp: return DampAlbedoFactor;
                default: return DryAlbedoFactor;
            }
        }

        /// <summary>Schlick Fresnel: stronger at a flat (grazing) angle.
        /// <paramref name="cosViewNormal"/> is the cosine between view and normal (1 = head-on).</summary>
        public static float Fresnel(float cosViewNormal, float f0 = 0.02f)
        {
            float c = MathUtil.Clamp01(cosViewNormal);
            float m = 1f - c;
            float m2 = m * m;
            return MathUtil.Clamp01(f0 + (1f - f0) * m2 * m2 * m);
        }

        /// <summary>Planar-reflection strength for a surface: Fresnel-shaped,
        /// scaled by wetness so puddles mirror sharply, damp ground only a
        /// blurred ghost, dry ground almost nothing. Never exceeds the puddle case.</summary>
        public static float ReflectionStrength(WetGroundClass wet, float cosViewNormal)
        {
            float fresnel = Fresnel(cosViewNormal);
            float wetScale;
            switch (wet)
            {
                case WetGroundClass.Puddle: wetScale = 1.0f; break;
                case WetGroundClass.Damp: wetScale = 0.35f; break;
                default: wetScale = 0.05f; break;
            }
            return MathUtil.Clamp01(fresnel * wetScale * 1.4f);
        }

        /// <summary>Apply wet darkening to a linear albedo (result never brighter than input).</summary>
        public static LinearRgb Darken(LinearRgb albedo, WetGroundClass wet) =>
            albedo.Scaled(AlbedoFactorFor(wet));
    }
}
