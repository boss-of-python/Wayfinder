using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Unity view for a <see cref="ProceduralInstancePlan"/> (LEVEL 1):
    /// one <see cref="Graphics.DrawMeshInstanced"/> batch per (part, LOD,
    /// lit) group, no colliders, no GameObjects per copy. Part meshes are
    /// optional — null slots fall back to the generated unit box, and instance
    /// scale carries the authored size, so authored part meshes must be
    /// normalised to 1 m (see <see cref="VisualMeshFactory"/>). Rebuilds the
    /// plan around the camera when it travels far enough that the LOD rings
    /// would otherwise be stale; the seed makes rebuilds reproducible.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class InstancedScatterView : MonoBehaviour
    {
        [Header("Avenue (road centreline in world space)")]
        public Vector3 roadStart = new Vector3(-400f, 0f, 0f);
        public Vector3 roadEnd = new Vector3(400f, 0f, 0f);
        public float roadHalfWidthMeters = 6f;
        public float frontageMeters = 9f;
        public float slotWidthMeters = 13f;
        public float lampSpacingMeters = 18f;
        public ulong seed = VisualFidelity.CanonicalVisualSeed;

        [Header("Rendering")]
        public Material partMaterial;
        /// <summary>Used for lit windows/lamps/signs when assigned (LEVEL 6 emissives).</summary>
        public Material emissiveMaterial;
        /// <summary>Optional unit-normalised mesh per <see cref="InstancePart"/> (index = enum value).</summary>
        public Mesh[] partMeshes;
        public VisualFidelityDriver driver;
        public VolumetricConeView coneView;
        public bool rebuildWhenAnchorMovesFar = true;
        public float rebuildDistanceMeters = 40f;

        ProceduralInstancePlan _plan;
        Vector3 _builtAtAnchor;
        bool _hasPlan;
        readonly Dictionary<int, Matrix4x4[]> _mainBatches = new Dictionary<int, Matrix4x4[]>();
        readonly Dictionary<int, Matrix4x4[]> _emissiveBatches = new Dictionary<int, Matrix4x4[]>();
        readonly Dictionary<int, int> _mainCounts = new Dictionary<int, int>();
        readonly Dictionary<int, int> _emissiveCounts = new Dictionary<int, int>();
        // Per-instance tint, parallel to each batch's matrices (prompt 2: every
        // building/prop varies subtly in colour instead of one flat tone).
        readonly Dictionary<int, Vector4[]> _mainTints = new Dictionary<int, Vector4[]>();
        readonly Dictionary<int, Vector4[]> _emissiveTints = new Dictionary<int, Vector4[]>();
        readonly Dictionary<int, Mesh> _meshByKey = new Dictionary<int, Mesh>();
        MaterialPropertyBlock _tintBlock;
        bool _warnedMainMaterial;
        bool _warnedEmissiveMaterial;
        bool _warnedNoTintSupport;

        public ProceduralInstancePlan Plan => _plan;
        public int InstanceCount => _plan != null ? _plan.TotalInstances : 0;
        /// <summary>Number of instanced draws the last frame submitted (prompt 2 asks
        /// for instance and draw-call counts to be visible next to the HUD).</summary>
        public int DrawCallCount => _mainBatches.Count + _emissiveBatches.Count;

        // ISS-019: emissive placements only become lit batches when the driver enables them (LEVEL 6+).
        // Default off, so a view that is never told its level stays on the dark part material.
        bool _emissivesEnabled;
        /// <summary>Whether placements marked <c>EmissiveLit</c> use the HDR emissive material. Rebuilds the batches
        /// only when the value actually changes, so the per-frame path allocates nothing.</summary>
        public bool EmissivesEnabled => _emissivesEnabled;
        public void SetEmissivesEnabled(bool enabled)
        {
            if (_emissivesEnabled == enabled) return;
            _emissivesEnabled = enabled;
            if (_hasPlan) BuildBatches();
        }
        /// <summary>Mesh families in use — near bevels/round pipes vs far silhouettes.</summary>
        public int MeshFamilyCount => _meshByKey.Count;

        void Awake()
        {
            if (driver == null) driver = FindFirstObjectByType<VisualFidelityDriver>();
            if (coneView == null) coneView = FindFirstObjectByType<VolumetricConeView>();
            RebuildAround(AnchorNow());
        }

        Vector3 AnchorNow()
        {
            if (driver != null && driver.Camera != null) return driver.Camera.transform.position;
            var cam = Camera.main;
            return cam != null ? cam.transform.position : transform.position;
        }

        public void RebuildAround(Vector3 anchor)
        {
            if (Mathf.Abs(roadEnd.x - roadStart.x) < 0.01f && Mathf.Abs(roadEnd.z - roadStart.z) < 0.01f)
            {
                Debug.LogWarning("[Wayfinder] InstancedScatterView has a degenerate avenue; nothing to draw.");
                _plan = null;
                _hasPlan = false;
                return;
            }
            // Phase H4: the desktop split halves the avenue slot width and lamp spacing (density ×2), so the
            // same kilometre of road carries twice the props; a phone keeps the authored layout exactly
            // (density 1 at LEVEL 0-1 and on MobilePhone at every level).
            int level = driver != null ? driver.EffectiveLevel : VisualFidelity.MinLevel;
            float density = Mathf.Max(1f, PlatformRealismProfile.ScatterDensity(level));
            var parms = new AvenuePlanParams(seed,
                roadStart.x, roadStart.z, roadEnd.x, roadEnd.z,
                roadHalfWidthMeters, frontageMeters, slotWidthMeters / density, lampSpacingMeters / density,
                anchor.x, anchor.z, groundYMeters: roadStart.y);
            _plan = ProceduralInstancePlanner.PlanAvenue(parms);
            _builtAtAnchor = anchor;
            _hasPlan = true;
            BuildBatches();
            if (coneView != null) coneView.RegisterLampHeads(_plan, anchor);
        }

        static int BatchKey(InstancePlacement p) =>
            InstanceBatchKey.Pack(p.Part, p.Lod, p.EmissiveLit, p.RoundedEdges);

        void BuildBatches()
        {
            _mainBatches.Clear();
            _emissiveBatches.Clear();
            _mainCounts.Clear();
            _emissiveCounts.Clear();
            _mainTints.Clear();
            _emissiveTints.Clear();
            _meshByKey.Clear();
            if (_plan == null) return;

            var grouped = new Dictionary<int, List<Matrix4x4>>();
            var litGrouped = new Dictionary<int, List<Matrix4x4>>();
            var groupedTints = new Dictionary<int, List<Vector4>>();
            var litTints = new Dictionary<int, List<Vector4>>();
            foreach (var p in _plan.Placements)
            {
                var matrix = Matrix4x4.TRS(
                    new Vector3(p.X, p.Y, p.Z),
                    Quaternion.Euler(0f, p.YawDegrees, 0f),
                    new Vector3(p.ScaleX, p.ScaleY, p.ScaleZ));
                bool lit = p.EmissiveLit && emissiveMaterial != null && _emissivesEnabled;
                var target = lit ? litGrouped : grouped;
                var tints = lit ? litTints : groupedTints;
                int key = BatchKey(p);
                if (!target.TryGetValue(key, out var list))
                {
                    list = new List<Matrix4x4>();
                    target[key] = list;
                }
                list.Add(matrix);
                if (!tints.TryGetValue(key, out var tintList))
                {
                    tintList = new List<Vector4>();
                    tints[key] = tintList;
                }
                // Linear-space tint: the plan authors sRGB-ish factors, the
                // shader multiplies them straight into the base colour.
                tintList.Add(new Vector4(p.TintR, p.TintG, p.TintB, 1f));
            }

            foreach (var kv in grouped)
                SplitIntoBatches(kv.Key, kv.Value, groupedTints[kv.Key], _mainBatches, _mainCounts, _mainTints);
            foreach (var kv in litGrouped)
                SplitIntoBatches(kv.Key, kv.Value, litTints[kv.Key], _emissiveBatches, _emissiveCounts, _emissiveTints);

            // Resolve one mesh per batch key once, instead of per frame.
            foreach (var kv in _mainBatches) _meshByKey[kv.Key / 1000] = MeshForKey(kv.Key / 1000);
            foreach (var kv in _emissiveBatches) _meshByKey[kv.Key / 1000] = MeshForKey(kv.Key / 1000);
        }

        static void SplitIntoBatches(int key, List<Matrix4x4> matrices, List<Vector4> tints,
            Dictionary<int, Matrix4x4[]> batches, Dictionary<int, int> counts,
            Dictionary<int, Vector4[]> tintBatches)
        {
            const int maxPerDraw = 1023;
            int slot = 0;
            for (int start = 0; start < matrices.Count; start += maxPerDraw, slot++)
            {
                int n = Math.Min(maxPerDraw, matrices.Count - start);
                var chunk = new Matrix4x4[n];
                matrices.CopyTo(start, chunk, 0, n);
                var tintChunk = new Vector4[n];
                tints.CopyTo(start, tintChunk, 0, n);
                int batchKey = key * 1000 + slot;
                batches[batchKey] = chunk;
                counts[batchKey] = n;
                tintBatches[batchKey] = tintChunk;
            }
        }

        /// <summary>Authored part mesh wins when supplied; otherwise the generated
        /// family for this (part, LOD, bevel) key (prompt 2).</summary>
        Mesh MeshForKey(int key)
        {
            InstanceBatchKey.Unpack(key, out var part, out _, out _, out _);
            if (partMeshes != null && (int)part < partMeshes.Length && partMeshes[(int)part] != null)
                return partMeshes[(int)part];
            switch (InstanceBatchKey.MeshFor(key))
            {
                case InstanceMeshKind.RoundedBox: return VisualMeshFactory.RoundedUnitBox();
                case InstanceMeshKind.Cylinder: return VisualMeshFactory.UnitCylinder();
                case InstanceMeshKind.Strip: return VisualMeshFactory.UnitStrip();
                default: return VisualMeshFactory.UnitBox();
            }
        }

        void Update()
        {
            if (!_hasPlan || !rebuildWhenAnchorMovesFar) return;
            var anchor = AnchorNow();
            if ((anchor - _builtAtAnchor).sqrMagnitude > rebuildDistanceMeters * rebuildDistanceMeters)
                RebuildAround(anchor);
        }

        void LateUpdate()
        {
            RenderImmediate(driver != null ? driver.Camera : Camera.main);
        }

        public void RenderImmediate(Camera camera)
        {
            if (!_hasPlan || partMaterial == null) return;
            if (driver != null && driver.EffectiveLevel < 1) return;
            if (_plan == null) return;

            DrawBatches(_mainBatches, _mainCounts, partMaterial, camera);
            if (emissiveMaterial != null)
                DrawBatches(_emissiveBatches, _emissiveCounts, emissiveMaterial, camera);
        }

        void DrawBatches(Dictionary<int, Matrix4x4[]> batches, Dictionary<int, int> counts, Material material, Camera cam)
        {
            bool emissive = material == emissiveMaterial;
            if (!material.enableInstancing)
            {
                if (emissive ? !_warnedEmissiveMaterial : !_warnedMainMaterial)
                {
                    Debug.LogError("[Wayfinder] Scatter material '" + material.name +
                                   "' does not support GPU instancing; its draw batches were skipped.");
                    if (emissive) _warnedEmissiveMaterial = true;
                    else _warnedMainMaterial = true;
                }
                return;
            }
            var tints = emissive ? _emissiveTints : _mainTints;
            bool tintSupport = SupportsInstanceTint(material);
            foreach (var kv in batches)
            {
                int key = kv.Key / 1000;
                if (!_meshByKey.TryGetValue(key, out var mesh) || mesh == null) continue;
                MaterialPropertyBlock block = null;
                if (tintSupport && tints.TryGetValue(kv.Key, out var batchTints) &&
                    batchTints.Length == counts[kv.Key])
                {
                    _tintBlock ??= new MaterialPropertyBlock();
                    _tintBlock.Clear();
                    _tintBlock.SetVectorArray(InstanceTintProperty, batchTints);
                    block = _tintBlock;
                }
                Graphics.DrawMeshInstanced(mesh, 0, material, kv.Value, counts[kv.Key],
                    block, UnityEngine.Rendering.ShadowCastingMode.On, true, gameObject.layer, cam);
            }
        }

        /// <summary>Property name the Wayfinder instanced-lit shader reads for
        /// per-instance colour; stock URP Lit has no such slot, so the view
        /// silently falls back to one flat material tone there.</summary>
        public const string InstanceTintProperty = "_InstanceTint";

        bool SupportsInstanceTint(Material material)
        {
            if (_warnedNoTintSupport) return false;
            bool has = material.HasProperty(InstanceTintProperty);
            if (!has)
            {
                _warnedNoTintSupport = true;
                Debug.LogWarning("[Wayfinder] Scatter material '" + material.name +
                                 "' has no " + InstanceTintProperty +
                                 " property; per-instance tints are disabled for it.");
            }
            return has;
        }
    }
}
