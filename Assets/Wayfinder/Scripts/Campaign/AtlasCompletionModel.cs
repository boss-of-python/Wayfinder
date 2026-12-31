using System;
using System.Collections.Generic;
using Wayfinder.World;

namespace Wayfinder.Campaign
{
    /// <summary>Five countable things per biome (Phase F4.3).</summary>
    public struct AtlasCounts
    {
        public int LandmarksFound;
        public int LandmarksTotal;
        public int RoadsDriven;
        public int RoadsTotal;
        public int RelicsFound;
        public int RelicsTotal;
        public int RelaysRestored;
        public int RelaysTotal;
        public int TrialsCleared;
        public int TrialsTotal;
    }

    /// <summary>One biome's progress, with the five categories kept separate so the HUD can say what is left.</summary>
    public readonly struct AtlasBiomeProgress
    {
        public readonly WorldBiome Biome;
        public readonly int Percent;
        public readonly bool Complete;
        public readonly float LandmarkFraction;
        public readonly float RoadFraction;
        public readonly float RelicFraction;
        public readonly float RelayFraction;
        public readonly float TrialFraction;

        public AtlasBiomeProgress(WorldBiome biome, AtlasCounts counts)
        {
            Biome = biome;
            LandmarkFraction = AtlasCompletionModel.Fraction(counts.LandmarksFound, counts.LandmarksTotal);
            RoadFraction = AtlasCompletionModel.Fraction(counts.RoadsDriven, counts.RoadsTotal);
            RelicFraction = AtlasCompletionModel.Fraction(counts.RelicsFound, counts.RelicsTotal);
            RelayFraction = AtlasCompletionModel.Fraction(counts.RelaysRestored, counts.RelaysTotal);
            TrialFraction = AtlasCompletionModel.Fraction(counts.TrialsCleared, counts.TrialsTotal);
            Percent = AtlasCompletionModel.PercentOf(LandmarkFraction, RoadFraction, RelicFraction, RelayFraction, TrialFraction);
            Complete = Percent >= 100;
        }
    }

    /// <summary>Overall and per-biome Atlas completion.</summary>
    public sealed class AtlasProgress
    {
        public readonly AtlasBiomeProgress[] Biomes;
        public readonly int Percent;

        public AtlasProgress(AtlasBiomeProgress[] biomes, int percent)
        {
            Biomes = biomes;
            Percent = percent;
        }

        public bool Complete => Percent >= 100;
        public int Count => Biomes.Length;
    }

    /// <summary>
    /// 100 % per-biome Atlas Completion (Phase F4.3). Engine-free: the session feeds in the five counts per
    /// biome and this turns them into percentages, so the Journal can always name the next concrete goal
    /// ("Canyon 62 %") instead of a vague sense of progress.
    /// <para>
    /// A category with nothing to collect counts as complete rather than as zero: a biome with no relays
    /// should not be stuck at 80 % forever.
    /// </para>
    /// </summary>
    public static class AtlasCompletionModel
    {
        public static float Fraction(int found, int total)
        {
            if (total <= 0) return 1f;
            float f = (float)found / total;
            return f < 0f ? 0f : f > 1f ? 1f : f;
        }

        public static int PercentOf(params float[] fractions)
        {
            if (fractions == null || fractions.Length == 0) return 0;
            float sum = 0f;
            for (int i = 0; i < fractions.Length; i++) sum += Clamp01(fractions[i]);
            return (int)Math.Floor(sum / fractions.Length * 100f + 0.0001f);
        }

        /// <summary>Builds the whole Atlas from one count block per biome, in the given order.</summary>
        public static AtlasProgress Compute(IReadOnlyList<WorldBiome> biomes, IReadOnlyList<AtlasCounts> counts)
        {
            if (biomes == null || counts == null || biomes.Count == 0 || counts.Count == 0)
                return new AtlasProgress(Array.Empty<AtlasBiomeProgress>(), 0);

            int n = Math.Min(biomes.Count, counts.Count);
            var progress = new AtlasBiomeProgress[n];
            float sum = 0f;
            for (int i = 0; i < n; i++)
            {
                progress[i] = new AtlasBiomeProgress(biomes[i], counts[i]);
                sum += progress[i].Percent;
            }
            int overall = (int)Math.Floor(sum / n + 0.0001f);
            return new AtlasProgress(progress, overall);
        }

        static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
    }
}
