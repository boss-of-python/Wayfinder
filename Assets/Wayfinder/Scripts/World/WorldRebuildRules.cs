using System;
using System.Collections.Generic;

namespace Wayfinder.World
{
    /// <summary>How a repaired infrastructure site looks in the world.</summary>
    public enum BridgeVisualState
    {
        Unrepaired = 0,
        Repaired = 1
    }

    /// <summary>How a regional relay looks in the world.</summary>
    public enum RelayVisualState
    {
        Dormant = 0,
        Active = 1
    }

    /// <summary>How a rockfall shortcut looks in the world.</summary>
    public enum RockfallVisualState
    {
        Blocked = 0,
        Cleared = 1
    }

    /// <summary>
    /// The campaign facts the world's appearance depends on, copied out of the save-facing services so the
    /// rule layer stays pure. Values are ordinal-sorted on construction so two equivalent campaigns always
    /// produce an equal struct (and therefore equal visuals).
    /// </summary>
    public readonly struct WorldRebuildState : IEquatable<WorldRebuildState>
    {
        readonly string[] _infrastructureFlags;
        readonly string[] _completedMissions;

        public WorldRebuildState(IEnumerable<string> infrastructureFlags, IEnumerable<string> completedMissions)
        {
            _infrastructureFlags = Canonical(infrastructureFlags);
            _completedMissions = Canonical(completedMissions);
        }

        public IReadOnlyList<string> InfrastructureFlags =>
            _infrastructureFlags ?? Array.Empty<string>();

        public IReadOnlyList<string> CompletedMissions =>
            _completedMissions ?? Array.Empty<string>();

        /// <summary>
        /// Infrastructure test with <see cref="Wayfinder.Progression.GarageService.HasInfrastructure"/>
        /// semantics: an empty flag means "always open" (the timber bridge and the wetlands causeway are
        /// never gated), never "missing".
        /// </summary>
        public bool HasFlag(string flag) =>
            string.IsNullOrEmpty(flag) || IndexOf(InfrastructureFlags, flag) >= 0;

        public bool HasMission(string missionId) => IndexOf(CompletedMissions, missionId) >= 0;

        static int IndexOf(IReadOnlyList<string> list, string value)
        {
            if (string.IsNullOrEmpty(value)) return -1;
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i], value, StringComparison.Ordinal)) return i;
            return -1;
        }

        static string[] Canonical(IEnumerable<string> values)
        {
            if (values == null) return Array.Empty<string>();
            var set = new SortedSet<string>(StringComparer.Ordinal);
            foreach (string v in values)
                if (!string.IsNullOrEmpty(v)) set.Add(v);
            return new List<string>(set).ToArray();
        }

        public bool Equals(WorldRebuildState other) =>
            Same(_infrastructureFlags, other._infrastructureFlags) &&
            Same(_completedMissions, other._completedMissions);

        public override bool Equals(object obj) => obj is WorldRebuildState s && Equals(s);

        public override int GetHashCode()
        {
            unchecked
            {
                int h = 17;
                foreach (string f in InfrastructureFlags) h = h * 31 + f.GetHashCode();
                foreach (string m in CompletedMissions) h = h * 31 + m.GetHashCode();
                return h;
            }
        }

        public static bool operator ==(WorldRebuildState a, WorldRebuildState b) => a.Equals(b);
        public static bool operator !=(WorldRebuildState a, WorldRebuildState b) => !a.Equals(b);

        static bool Same(string[] a, string[] b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null) return false;
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
                if (!string.Equals(a[i], b[i], StringComparison.Ordinal)) return false;
            return true;
        }
    }

    /// <summary>
    /// Phase E2 visible world rebuilding: a pure mapping from campaign state to the visual state of the
    /// bridges, regional relays and rockfall shortcuts the player has changed.
    /// <para>
    /// The rule layer owns the *decision*; the view owns the GameObjects. That split is what makes "only on
    /// transition" testable without Unity: a view calls <see cref="RequiresVisualUpdate"/> and does nothing
    /// when it says false, so a per-frame call is a no-op instead of a rebuild.
    /// </para>
    /// Engine-free (Wayfinder.World depends on Wayfinder.Core only).
    /// </summary>
    public static class WorldRebuildRules
    {
        /// <summary>The Q07 infrastructure flag that repairs the Canyon bridge and clears its barriers.</summary>
        public const string CanyonBridgeFlag = "site.canyon.bridge";

        /// <summary>The Q01/Q20 rockfall shortcut flag, cleared by the Forest rockfall mission.</summary>
        public const string RockfallShortcutFlag = "shortcut.forest.rockfall";

        /// <summary>The five regional relays (§6.1). Activating all five is the Q20 terminus condition.</summary>
        public static readonly string[] RegionalRelayIds =
        {
            "relay.forest", "relay.canyon", "relay.city", "relay.wetlands", "relay.highlands"
        };

        public static WorldRebuildState Capture(IEnumerable<string> infrastructureFlags, IEnumerable<string> completedMissions) =>
            new WorldRebuildState(infrastructureFlags, completedMissions);

        /// <summary>Bridges show barriers and a broken span until Q07's infrastructure flag exists.</summary>
        public static BridgeVisualState BridgeState(WorldRebuildState state, string requiredFlag = CanyonBridgeFlag) =>
            state.HasFlag(requiredFlag) ? BridgeVisualState.Repaired : BridgeVisualState.Unrepaired;

        /// <summary>Every authored bridge span in the world, keyed by its infrastructure flag.</summary>
        public static readonly (string id, string flag)[] Bridges =
        {
            ("bridge.canyon.q07", CanyonBridgeFlag),
            ("bridge.forest.timber", ""),
            ("bridge.wetlands.causeway", ""),
        };

        public static BridgeVisualState BridgeStateFor(WorldRebuildState state, string bridgeId)
        {
            foreach (var (id, flag) in Bridges)
                if (string.Equals(id, bridgeId, StringComparison.Ordinal)) return BridgeState(state, flag);
            return BridgeVisualState.Unrepaired;
        }

        /// <summary>A relay's beacon is lit exactly when its infrastructure flag is set.</summary>
        public static RelayVisualState RelayState(WorldRebuildState state, string relayId) =>
            state.HasFlag(relayId) ? RelayVisualState.Active : RelayVisualState.Dormant;

        public static int ActiveRelayCount(WorldRebuildState state)
        {
            int count = 0;
            foreach (string relayId in RegionalRelayIds)
                if (state.HasFlag(relayId)) count++;
            return count;
        }

        /// <summary>True when every regional relay is lit — the Q20 "the frontier is awake" moment.</summary>
        public static bool AllRelaysActive(WorldRebuildState state) => ActiveRelayCount(state) == RegionalRelayIds.Length;

        /// <summary>Rockfall shortcuts reopen once their flag exists, or once the mission that clears them is done.</summary>
        public static RockfallVisualState RockfallState(WorldRebuildState state, string flag = RockfallShortcutFlag) =>
            state.HasFlag(flag) ? RockfallVisualState.Cleared : RockfallVisualState.Blocked;

        /// <summary>
        /// Whether a view must rebuild itself for this transition. Identical state, or a state that only
        /// differs in facts the world does not draw, must return false: that is what keeps a per-frame
        /// poll free of allocations and rebuilds.
        /// </summary>
        public static bool RequiresVisualUpdate(WorldRebuildState previous, WorldRebuildState current)
        {
            if (previous == current) return false;

            if (BridgeSignature(previous) != BridgeSignature(current)) return true;
            if (ActiveRelayCount(previous) != ActiveRelayCount(current)) return true;
            if (RelayMask(previous) != RelayMask(current)) return true;
            if (RockfallState(previous) != RockfallState(current)) return true;
            return false;
        }

        /// <summary>
        /// A cheap, allocation-free "did anything change" token for the two fact lists (§hotfix, PR #57
        /// BUG 4). <see cref="Capture"/> sorts and copies, which is fine once per transition but not once
        /// per frame, so the streamer polls this instead: any added or removed infrastructure flag or
        /// completed mission changes the token, and an unchanged poll returns exactly the same value.
        /// <para>
        /// Order-independent by construction (XOR of rotated per-entry hashes), so a different iteration
        /// order of the same set is not a change. Not cryptographic — a collision would only cost one
        /// skipped rebuild poll, and the next change would still be seen.
        /// </para>
        /// </summary>
        public static int ChangeToken(IEnumerable<string> infrastructureFlags, IEnumerable<string> completedMissions)
        {
            int flagXor = 0, flagSum = 0, flagCount = 0;
            int missionXor = 0, missionSum = 0, missionCount = 0;
            if (infrastructureFlags != null)
            {
                foreach (string flag in infrastructureFlags)
                {
                    if (string.IsNullOrEmpty(flag)) continue;
                    int h = flag.GetHashCode();
                    flagXor ^= h;
                    flagSum += h;
                    flagCount++;
                }
            }
            if (completedMissions != null)
            {
                foreach (string code in completedMissions)
                {
                    if (string.IsNullOrEmpty(code)) continue;
                    int h = code.GetHashCode();
                    missionXor ^= h;
                    missionSum += h;
                    missionCount++;
                }
            }
            unchecked
            {
                // XOR and sum are both order-independent, so two equivalent sets always agree; the counts
                // keep "add one, remove another" from colliding.
                return ((flagXor * 486187739) + (flagSum * 31) + flagCount) * 16777619 +
                       (missionXor * 7) + (missionSum * 131) + missionCount * 8191;
            }
        }

        /// <summary>Human-readable summary of what the world currently shows — used in docs and test failures.</summary>
        public static string Describe(WorldRebuildState state) =>
            $"bridges={BridgeState(state, CanyonBridgeFlag)}; relays={ActiveRelayCount(state)}/{RegionalRelayIds.Length}; " +
            $"rockfall={RockfallState(state)}";

        static int BridgeSignature(WorldRebuildState state)
        {
            int signature = 0;
            for (int i = 0; i < Bridges.Length; i++)
                if (BridgeState(state, Bridges[i].flag) == BridgeVisualState.Repaired)
                    signature |= 1 << i;
            return signature;
        }

        static int RelayMask(WorldRebuildState state)
        {
            int mask = 0;
            for (int i = 0; i < RegionalRelayIds.Length; i++)
                if (state.HasFlag(RegionalRelayIds[i])) mask |= 1 << i;
            return mask;
        }
    }
}
