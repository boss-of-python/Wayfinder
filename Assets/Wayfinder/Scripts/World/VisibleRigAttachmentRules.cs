using System;
using System.Collections.Generic;

namespace Wayfinder.World
{
    /// <summary>Which parts should be visible on the truck right now (§F3).</summary>
    public struct RigAttachmentState : IEquatable<RigAttachmentState>
    {
        public bool HasSnorkel;
        public bool HasRoofRack;
        public bool HasWinchBumper;
        public bool HasExpeditionLights;
        public int CargoCrateCount;
        public int RelicBadgeCount;

        public bool Equals(RigAttachmentState other) =>
            HasSnorkel == other.HasSnorkel &&
            HasRoofRack == other.HasRoofRack &&
            HasWinchBumper == other.HasWinchBumper &&
            HasExpeditionLights == other.HasExpeditionLights &&
            CargoCrateCount == other.CargoCrateCount &&
            RelicBadgeCount == other.RelicBadgeCount;

        public override bool Equals(object obj) => obj is RigAttachmentState other && Equals(other);

        public override int GetHashCode() =>
            (HasSnorkel ? 1 : 0) | (HasRoofRack ? 2 : 0) | (HasWinchBumper ? 4 : 0) | (HasExpeditionLights ? 8 : 0) |
            (CargoCrateCount << 4) | (RelicBadgeCount << 8);

        public static bool operator ==(RigAttachmentState a, RigAttachmentState b) => a.Equals(b);
        public static bool operator !=(RigAttachmentState a, RigAttachmentState b) => !a.Equals(b);
    }

    /// <summary>
    /// Maps the researched loadout and the cargo load to bolts-on parts (Phase F3). Engine-free, so the mapping
    /// is unit-tested rather than eyeballed: a module in the right slot grows a snorkel, a winch bumper, a light
    /// bar or a roof rack, and crates only ever ride <i>on</i> a rack.
    /// </summary>
    public static class VisibleRigAttachmentRules
    {
        public const int MaxCargoCrates = 4;
        public const int MaxRelicBadges = 5;
        /// <summary>Fraction of payload capacity that fills one crate.</summary>
        public const float CargoRatioPerCrate = 0.2f;

        /// <summary>Id matching is deliberately loose ("module.snorkel.t2", "snorkel", "SNORKEL-1").</summary>
        public static bool MatchesModule(string moduleId, string keyword)
        {
            if (string.IsNullOrEmpty(moduleId) || string.IsNullOrEmpty(keyword)) return false;
            return moduleId.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static int CratesFor(float cargoMassKg, float cargoCapacityKg)
        {
            if (cargoMassKg <= 0f || cargoCapacityKg <= 0f) return 0;
            float ratio = cargoMassKg / cargoCapacityKg;
            int crates = (int)Math.Floor(ratio / CargoRatioPerCrate + 0.0001f);
            // One crate as soon as anything meaningful is aboard: a 40 kg load on a 400 kg rack should show.
            if (crates == 0 && ratio > 0f) crates = 1;
            return Math.Clamp(crates, 0, MaxCargoCrates);
        }

        public static RigAttachmentState From(IReadOnlyList<string> moduleIds, float cargoMassKg,
            float cargoCapacityKg, int completedRelicSets)
        {
            var state = default(RigAttachmentState);
            if (moduleIds != null)
            {
                for (int i = 0; i < moduleIds.Count; i++)
                {
                    string id = moduleIds[i];
                    if (MatchesModule(id, "snorkel")) state.HasSnorkel = true;
                    if (MatchesModule(id, "rack")) state.HasRoofRack = true;
                    if (MatchesModule(id, "winch")) state.HasWinchBumper = true;
                    if (MatchesModule(id, "light")) state.HasExpeditionLights = true;
                }
            }

            state.CargoCrateCount = state.HasRoofRack ? CratesFor(cargoMassKg, cargoCapacityKg) : 0;
            state.RelicBadgeCount = Math.Clamp(completedRelicSets, 0, MaxRelicBadges);
            return state;
        }
    }
}
