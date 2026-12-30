using UnityEngine;
using Wayfinder.Core;
using Wayfinder.World;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Bolts the visible parts onto the truck (Phase F3): snorkel, roof rack, winch bumper, light bar, cargo
    /// crates and relic badges. The mapping lives in the engine-free <see cref="VisibleRigAttachmentRules"/>;
    /// this class builds a handful of primitives once and afterwards only flips <c>SetActive</c> when the state
    /// struct actually changed — the steady state costs one comparison per frame.
    ///
    /// The parts are deliberately simple shapes: this is a greybox read at 60 km/h, and a detailed crate that
    /// nobody can see is a download nobody wants.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RigAttachmentView : MonoBehaviour
    {
        /// <summary>Supplied by the driver: the parts that should be visible right now.</summary>
        public System.Func<RigAttachmentState> StateProvider;

        GameObject _snorkel, _rack, _bumper, _lightBar;
        GameObject[] _crates = System.Array.Empty<GameObject>();
        GameObject[] _badges = System.Array.Empty<GameObject>();
        Material _material;
        RigAttachmentState _applied;
        bool _hasApplied;

        public RigAttachmentState AppliedState => _applied;
        public bool HasApplied => _hasApplied;

        void Awake()
        {
            Build();
        }

        void Build()
        {
            var shader = Shader.Find(RuntimeShaderCatalog.UrpLit);
            if (shader == null) shader = Shader.Find(RuntimeShaderCatalog.UrpSimpleLit);
            if (shader == null) shader = Shader.Find(RuntimeShaderCatalog.Standard);
            if (shader != null)
            {
                var grey = new Color(0.20f, 0.21f, 0.22f);
                _material = new Material(shader) { name = "RigAttachments (instance)" };
                if (_material.HasProperty("_BaseColor")) _material.SetColor("_BaseColor", grey);
                if (_material.HasProperty("_Color")) _material.SetColor("_Color", grey);
            }

            _snorkel = Part("Snorkel", new Vector3(0.62f, 0.95f, 0.55f), new Vector3(0.10f, 0.75f, 0.10f));
            _rack = Part("RoofRack", new Vector3(0f, 1.28f, -0.15f), new Vector3(1.45f, 0.06f, 1.90f));
            _bumper = Part("WinchBumper", new Vector3(0f, 0.55f, 1.62f), new Vector3(1.50f, 0.18f, 0.16f));
            _lightBar = Part("LightBar", new Vector3(0f, 1.40f, 0.72f), new Vector3(1.10f, 0.10f, 0.12f));

            _crates = new GameObject[VisibleRigAttachmentRules.MaxCargoCrates];
            for (int i = 0; i < _crates.Length; i++)
            {
                float x = i % 2 == 0 ? -0.40f : 0.40f;
                float z = i < 2 ? -0.50f : 0.35f;
                _crates[i] = Part("Crate" + i, new Vector3(x, 1.42f, z), new Vector3(0.62f, 0.28f, 0.62f));
            }

            _badges = new GameObject[VisibleRigAttachmentRules.MaxRelicBadges];
            for (int i = 0; i < _badges.Length; i++)
                _badges[i] = Part("Badge" + i, new Vector3(-0.55f, 0.85f, 0.85f + i * 0.001f),
                    new Vector3(0.14f, 0.14f, 0.02f));
        }

        GameObject Part(string name, Vector3 localPosition, Vector3 localScale)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Rig_" + name;
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPosition;
            go.transform.localScale = localScale;
            var collider = go.GetComponent<Collider>();
            if (collider != null) Destroy(collider);   // decoration must never touch physics
            var renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null && _material != null) renderer.sharedMaterial = _material;
            go.SetActive(false);
            return go;
        }

        void LateUpdate()
        {
            if (StateProvider == null) return;
            var state = StateProvider();
            if (_hasApplied && state.Equals(_applied)) return;
            _applied = state;
            _hasApplied = true;
            Apply(state);
        }

        /// <summary>Applies a state directly (tests and the garage preview).</summary>
        public void Apply(in RigAttachmentState state)
        {
            _applied = state;
            _hasApplied = true;
            Set(_snorkel, state.HasSnorkel);
            Set(_rack, state.HasRoofRack);
            Set(_bumper, state.HasWinchBumper);
            Set(_lightBar, state.HasExpeditionLights);
            for (int i = 0; i < _crates.Length; i++) Set(_crates[i], i < state.CargoCrateCount);
            for (int i = 0; i < _badges.Length; i++) Set(_badges[i], i < state.RelicBadgeCount);
        }

        static void Set(GameObject go, bool active)
        {
            if (go != null && go.activeSelf != active) go.SetActive(active);
        }

        void OnDestroy()
        {
            if (_material != null)
            {
                Destroy(_material);
                _material = null;
            }
        }
    }
}
