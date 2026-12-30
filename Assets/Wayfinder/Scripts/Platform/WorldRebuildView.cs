using System.Collections.Generic;
using UnityEngine;
using Wayfinder.World;

namespace Wayfinder.Platform
{
    /// <summary>
    /// Phase E2 visible world rebuilding: owns the GameObjects whose *look* depends on campaign progress
    /// (bridge barriers, relay beacons, rockfall boulders) and applies a <see cref="WorldRebuildState"/>
    /// only when <see cref="WorldRebuildRules.RequiresVisualUpdate"/> says the transition matters.
    /// <para>
    /// All the decision logic lives in the engine-free rule layer and its tests; this class is deliberately
    /// dumb — it toggles pre-built groups and swaps emissive colours. Nothing is instantiated or allocated
    /// on a state that does not change.
    /// </para>
    /// </summary>
    public sealed class WorldRebuildView : MonoBehaviour
    {
        /// <summary>Barrier/rockfall groups keyed by the rebuild id (e.g. "bridge.canyon.q07").</summary>
        public readonly Dictionary<string, GameObject> Blockers = new Dictionary<string, GameObject>();

        /// <summary>Relay tower renderers keyed by relay id ("relay.forest" …).</summary>
        public readonly Dictionary<string, Renderer> RelayBeacons = new Dictionary<string, Renderer>();

        /// <summary>Intact-span groups shown only once the infrastructure flag exists.</summary>
        public readonly Dictionary<string, GameObject> RepairedSpans = new Dictionary<string, GameObject>();

        public Color DormantBeaconColor = new Color(0.35f, 0.36f, 0.38f);
        public Color ActiveBeaconColor = new Color(1.0f, 0.78f, 0.32f);

        /// <summary>Number of times this view actually rebuilt itself — asserted by tests / the profiler.</summary>
        public int ApplyCount { get; private set; }

        /// <summary>Last applied state, so an unchanged poll is a no-op.</summary>
        public WorldRebuildState State { get; private set; }

        public void RegisterBlocker(string rebuildId, GameObject blocker) => Blockers[rebuildId] = blocker;

        public void RegisterRepairedSpan(string rebuildId, GameObject span) => RepairedSpans[rebuildId] = span;

        public void RegisterRelayBeacon(string relayId, Renderer beacon) => RelayBeacons[relayId] = beacon;

        /// <summary>Applies a state. Returns false (and touches nothing) when the transition is invisible.</summary>
        public bool Apply(WorldRebuildState state)
        {
            if (!WorldRebuildRules.RequiresVisualUpdate(State, state)) return false;
            State = state;
            ApplyCount++;

            foreach (var pair in Blockers)
            {
                bool repaired = WorldRebuildRules.BridgeStateFor(state, pair.Key) == BridgeVisualState.Repaired ||
                                (pair.Key.StartsWith("shortcut.") &&
                                 WorldRebuildRules.RockfallState(state, pair.Key) == RockfallVisualState.Cleared);
                if (pair.Value != null) pair.Value.SetActive(!repaired);
            }

            foreach (var pair in RepairedSpans)
            {
                bool repaired = WorldRebuildRules.BridgeStateFor(state, pair.Key) == BridgeVisualState.Repaired;
                if (pair.Value != null) pair.Value.SetActive(repaired);
            }

            foreach (var pair in RelayBeacons)
            {
                if (pair.Value == null) continue;
                bool active = WorldRebuildRules.RelayState(state, pair.Key) == RelayVisualState.Active;
                var material = pair.Value.sharedMaterial;
                if (material == null) continue;
                material.color = active ? ActiveBeaconColor : DormantBeaconColor;
                if (material.HasProperty("_EmissionColor"))
                {
                    if (active) material.EnableKeyword("_EMISSION");
                    material.SetColor("_EmissionColor", active ? ActiveBeaconColor : Color.black);
                }
            }

            return true;
        }
    }
}
