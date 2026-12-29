using System;
using System.Collections.Generic;
using Wayfinder.Core;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Prompt 7 / LEVEL 6 real-light budget: how many actual URP lights a tier may
    /// own, and how the selected nearest lights map onto a fixed pool so nothing
    /// is allocated per frame and nothing pops as the vehicle drives.
    ///
    /// The selection itself is <see cref="DynamicLightSelection"/> (already tested);
    /// this is the pool assignment on top of it.
    /// </summary>
    public static class DynamicLightPool
    {
        public const int HighTierLights = DynamicLightRules.MaxRealLights; // 30
        public const int BalancedTierLights = 8;
        public const int BatteryLowTierLights = 0;

        /// <summary>Pool size for a tier (the pool is allocated once, never resized).</summary>
        public static int CapacityFor(VisualFidelityTier tier)
        {
            switch (tier)
            {
                case VisualFidelityTier.High: return HighTierLights;
                case VisualFidelityTier.Balanced: return BalancedTierLights;
                default: return BatteryLowTierLights;
            }
        }

        /// <summary>One pool slot's assignment for this frame.</summary>
        public readonly struct Assignment
        {
            /// <summary>Index into the pooled Light components.</summary>
            public readonly int PoolIndex;
            public readonly SelectedLight Light;

            public Assignment(int poolIndex, SelectedLight light)
            {
                PoolIndex = poolIndex;
                Light = light;
            }

            public bool Visible => DynamicLightSelection.EffectiveIntensity(Light) > 0.001f;
        }

        /// <summary>
        /// Assigns the nearest lights to pool slots. Slots are reused in distance
        /// order, so a light that leaves the neighbourhood is overwritten by the
        /// nearest newcomer — which enters at weight ~0 thanks to the fade — and no
        /// slot is ever allocated or destroyed at run time.
        /// </summary>
        public static List<Assignment> Assign(IReadOnlyList<LightCandidate> candidates, float focusX, float focusZ,
            VisualFidelityTier tier, float fadeInMeters = 18f, float fadeOutMeters = 45f)
        {
            var assignments = new List<Assignment>();
            int capacity = CapacityFor(tier);
            if (capacity <= 0 || candidates == null || candidates.Count == 0) return assignments;

            var selected = DynamicLightSelection.SelectNearest(candidates, focusX, focusZ, capacity,
                fadeInMeters, fadeOutMeters);
            for (int i = 0; i < selected.Count; i++)
                assignments.Add(new Assignment(i, selected[i]));
            return assignments;
        }

        /// <summary>Palette colour for a slot (warm amber / signal red / cyan accent).</summary>
        public static LinearRgb PaletteColour(int paletteIndex)
        {
            switch (paletteIndex)
            {
                case DynamicLightRules.PaletteSignalRed: return new LinearRgb(0.85f, 0.16f, 0.12f);
                case DynamicLightRules.PaletteCyanAccent: return new LinearRgb(0.20f, 0.62f, 0.72f);
                default: return new LinearRgb(1.00f, 0.72f, 0.38f);
            }
        }

        /// <summary>Light range in metres for a selected light: never beyond the fade-out
        /// distance, so a fading light cannot illuminate a neighbour it "shouldn't".</summary>
        public static float RangeFor(SelectedLight light, float fadeOutMeters = 45f) =>
            Math.Max(0f, Math.Min(light.Candidate.RangeMeters, fadeOutMeters));

        public static List<string> Validate(VisualFidelityTier tier)
        {
            var errors = new List<string>();
            int capacity = CapacityFor(tier);
            if (capacity < 0 || capacity > DynamicLightRules.MaxRealLights)
                errors.Add("tier light budget outside [0,30]");
            if (CapacityFor(VisualFidelityTier.Balanced) > CapacityFor(VisualFidelityTier.High))
                errors.Add("balanced tier must not own more lights than high");
            if (capacity == 0) return errors;

            var candidates = new List<LightCandidate>();
            for (int i = 0; i < DynamicLightRules.MaxRealLights + 10; i++)
                candidates.Add(new LightCandidate(i * 3f, 6f, 0f, 10f, i % 3, 60f));
            var assignments = Assign(candidates, 0f, 0f, tier);
            if (assignments.Count > capacity) errors.Add("assignment exceeded the pool");
            for (int i = 0; i < assignments.Count; i++)
                if (assignments[i].PoolIndex != i) errors.Add("pool slots must be dense and ordered");
            return errors;
        }
    }
}
