using System;
using System.Collections.Generic;
using UnityEngine;
using Wayfinder.World;

namespace Wayfinder.Platform
{
    /// <summary>
    /// One scene-authored object the rebuild view toggles, keyed by its rebuild id
    /// ("bridge.canyon.q07", "shortcut.forest.rockfall").
    /// <para>
    /// A plain <see cref="SerializableAttribute"/> struct rather than a dictionary entry: Unity serializes
    /// lists of serializable structs into a <c>.unity</c> scene, and it never serializes a
    /// <c>Dictionary</c> or a <c>readonly</c> field. Before PR #57's hotfix the registrations were
    /// dictionaries filled at runtime, so every scene loaded with an empty view and nothing in the world
    /// ever rebuilt (BUG 1).
    /// </para>
    /// </summary>
    [Serializable]
    public struct GameObjectBinding
    {
        public string id;
        public GameObject target;

        public GameObjectBinding(string id, GameObject target)
        {
            this.id = id;
            this.target = target;
        }
    }

    /// <summary>A renderer the rebuild view tints (relay beacons). Serialized for the same reason.</summary>
    [Serializable]
    public struct RendererBinding
    {
        public string id;
        public Renderer target;

        public RendererBinding(string id, Renderer target)
        {
            this.id = id;
            this.target = target;
        }
    }

    /// <summary>
    /// Phase E2 visible world rebuilding: owns the GameObjects whose *look* depends on campaign progress
    /// (bridge barriers, relay beacons, rockfall boulders) and applies a <see cref="WorldRebuildState"/>
    /// only when <see cref="WorldRebuildRules.RequiresVisualUpdate"/> says the transition matters.
    /// <para>
    /// All the decision logic lives in the engine-free rule layer and its tests; this class is deliberately
    /// dumb — it toggles pre-built groups and swaps emissive colours. Nothing is instantiated or allocated
    /// on a state that does not change.
    /// </para>
    /// <para>
    /// Beacons never touch <c>sharedMaterial</c> (BUG 2): the props in a scene share one project material
    /// per colour, so writing it lit every tower sharing that material and dirtied the asset in the Editor.
    /// Each beacon instead gets exactly one cloned material instance, created on first use and destroyed in
    /// <see cref="OnDestroy"/> so there is no native leak.
    /// </para>
    /// </summary>
    public sealed class WorldRebuildView : MonoBehaviour
    {
        /// <summary>Barrier/rockfall groups keyed by rebuild id. Serialized — authored by <c>SceneBuilder</c>.</summary>
        public List<GameObjectBinding> BlockerBindings = new List<GameObjectBinding>();

        /// <summary>Relay tower beacons keyed by relay id ("relay.forest" …). Serialized.</summary>
        public List<RendererBinding> RelayBeaconBindings = new List<RendererBinding>();

        /// <summary>Intact-span groups shown only once the infrastructure flag exists. Serialized.</summary>
        public List<GameObjectBinding> RepairedSpanBindings = new List<GameObjectBinding>();

        public Color DormantBeaconColor = new Color(0.35f, 0.36f, 0.38f);
        public Color ActiveBeaconColor = new Color(1.0f, 0.78f, 0.32f);

        /// <summary>Number of times this view actually rebuilt itself — asserted by tests / the profiler.</summary>
        public int ApplyCount { get; private set; }

        /// <summary>Last applied state, so an unchanged poll is a no-op.</summary>
        public WorldRebuildState State { get; private set; }

        /// <summary>Cloned beacon materials, one per beacon id — never shared with the project assets.</summary>
        readonly Dictionary<string, Material> _beaconMaterials = new Dictionary<string, Material>();

        /// <summary>Live cloned-material count: grows to the number of registered beacons, then stays put.</summary>
        public int BeaconMaterialCount => _beaconMaterials.Count;

        public int BlockerCount => BlockerBindings.Count;
        public int RepairedSpanCount => RepairedSpanBindings.Count;
        public int RelayBeaconCount => RelayBeaconBindings.Count;

        public void RegisterBlocker(string rebuildId, GameObject blocker) =>
            Upsert(BlockerBindings, rebuildId, blocker);

        public void RegisterRepairedSpan(string rebuildId, GameObject span) =>
            Upsert(RepairedSpanBindings, rebuildId, span);

        public void RegisterRelayBeacon(string relayId, Renderer beacon) =>
            Upsert(RelayBeaconBindings, relayId, beacon);

        public GameObject FindBlocker(string rebuildId) => Find(BlockerBindings, rebuildId);

        public GameObject FindRepairedSpan(string rebuildId) => Find(RepairedSpanBindings, rebuildId);

        public Renderer FindRelayBeacon(string relayId)
        {
            for (int i = 0; i < RelayBeaconBindings.Count; i++)
                if (string.Equals(RelayBeaconBindings[i].id, relayId, StringComparison.Ordinal))
                    return RelayBeaconBindings[i].target;
            return null;
        }

        /// <summary>Applies a state. Returns false (and touches nothing) when the transition is invisible.</summary>
        public bool Apply(WorldRebuildState state)
        {
            bool visible = WorldRebuildRules.RequiresVisualUpdate(State, state);
            State = state;
            ApplyBindings(state);
            if (visible) ApplyCount++;
            return visible;
        }

        /// <summary>
        /// Puts every registered object in the state's shape without asking whether the transition is
        /// visible — used once on scene load, where the scene's authored default must not be assumed to
        /// match the save (BUG 1.3).
        /// </summary>
        public void ApplyInitial(WorldRebuildState state)
        {
            State = state;
            ApplyBindings(state);
        }

        void ApplyBindings(WorldRebuildState state)
        {
            for (int i = 0; i < BlockerBindings.Count; i++)
            {
                var binding = BlockerBindings[i];
                if (binding.target == null) continue;
                bool repaired = WorldRebuildRules.BridgeStateFor(state, binding.id) == BridgeVisualState.Repaired ||
                                (binding.id.StartsWith("shortcut.", StringComparison.Ordinal) &&
                                 WorldRebuildRules.RockfallState(state, binding.id) == RockfallVisualState.Cleared);
                binding.target.SetActive(!repaired);
            }

            for (int i = 0; i < RepairedSpanBindings.Count; i++)
            {
                var binding = RepairedSpanBindings[i];
                if (binding.target == null) continue;
                binding.target.SetActive(
                    WorldRebuildRules.BridgeStateFor(state, binding.id) == BridgeVisualState.Repaired);
            }

            for (int i = 0; i < RelayBeaconBindings.Count; i++)
            {
                var binding = RelayBeaconBindings[i];
                if (binding.target == null) continue;
                var material = BeaconMaterial(binding);
                if (material == null) continue;
                bool active = WorldRebuildRules.RelayState(state, binding.id) == RelayVisualState.Active;
                material.color = active ? ActiveBeaconColor : DormantBeaconColor;
                if (material.HasProperty("_EmissionColor"))
                    material.SetColor("_EmissionColor", active ? ActiveBeaconColor : Color.black);
            }
        }

        /// <summary>
        /// The beacon's own material instance, cloned from whatever the prop shipped with. Created lazily,
        /// once per beacon, and reused on every later rebuild.
        /// </summary>
        Material BeaconMaterial(RendererBinding binding)
        {
            if (_beaconMaterials.TryGetValue(binding.id, out var existing) && existing != null) return existing;

            var source = binding.target.sharedMaterial;
            if (source == null) return null;

            var material = new Material(source)
            {
                name = $"{source.name} (beacon {binding.id})"
            };
            if (material.HasProperty("_EmissionColor"))
            {
                // A black default emission keeps the tower dark until its relay is actually restored,
                // while letting the same instance glow later without touching the shared asset.
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", Color.black);
            }
            binding.target.sharedMaterial = material;   // this renderer only: an instance, not the asset
            _beaconMaterials[binding.id] = material;
            return material;
        }

        void OnDestroy()
        {
            foreach (var material in _beaconMaterials.Values)
                if (material != null) Destroy(material);
            _beaconMaterials.Clear();
        }

        static void Upsert(List<GameObjectBinding> bindings, string id, GameObject target)
        {
            if (string.IsNullOrEmpty(id)) return;
            for (int i = 0; i < bindings.Count; i++)
            {
                if (!string.Equals(bindings[i].id, id, StringComparison.Ordinal)) continue;
                var updated = bindings[i];
                updated.target = target;
                bindings[i] = updated;   // in place: a duplicate registration must not double-add
                return;
            }
            bindings.Add(new GameObjectBinding(id, target));
        }

        static void Upsert(List<RendererBinding> bindings, string id, Renderer target)
        {
            if (string.IsNullOrEmpty(id)) return;
            for (int i = 0; i < bindings.Count; i++)
            {
                if (!string.Equals(bindings[i].id, id, StringComparison.Ordinal)) continue;
                var updated = bindings[i];
                updated.target = target;
                bindings[i] = updated;
                return;
            }
            bindings.Add(new RendererBinding(id, target));
        }

        static GameObject Find(List<GameObjectBinding> bindings, string id)
        {
            for (int i = 0; i < bindings.Count; i++)
                if (string.Equals(bindings[i].id, id, StringComparison.Ordinal)) return bindings[i].target;
            return null;
        }
    }
}
