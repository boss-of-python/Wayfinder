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
        bool _warnedMainMaterial;
        bool _warnedEmissiveMaterial;

        public ProceduralInstancePlan Plan => _plan;
        public int InstanceCount => _plan != null ? _plan.TotalInstances : 0;
        public int DrawCallCount => _mainBatches.Count + _emissiveBatches.Count;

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
            var parms = new AvenuePlanParams(seed,
                roadStart.x, roadStart.z, roadEnd.x, roadEnd.z,
                roadHalfWidthMeters, frontageMeters, slotWidthMeters, lampSpacingMeters,
                anchor.x, anchor.z, groundYMeters: roadStart.y);
            _plan = ProceduralInstancePlanner.PlanAvenue(parms);
            _builtAtAnchor = anchor;
            _hasPlan = true;
            BuildBatches();
            if (coneView != null) coneView.RegisterLampHeads(_plan, anchor);
        }

        static int BatchKey(InstancePlacement p) => ((int)p.Part * 3 + (int)p.Lod) * 2 + (p.EmissiveLit ? 1 : 0);

        void BuildBatches()
        {
            _mainBatches.Clear();
            _emissiveBatches.Clear();
            _mainCounts.Clear();
            _emissiveCounts.Clear();
            if (_plan == null) return;

            var grouped = new Dictionary<int, List<Matrix4x4>>();
            var litGrouped = new Dictionary<int, List<Matrix4x4>>();
            foreach (var p in _plan.Placements)
            {
                var matrix = Matrix4x4.TRS(
                    new Vector3(p.X, p.Y, p.Z),
                    Quaternion.Euler(0f, p.YawDegrees, 0f),
                    new Vector3(p.ScaleX, p.ScaleY, p.ScaleZ));
                bool lit = p.EmissiveLit && emissiveMaterial != null;
                var target = lit ? litGrouped : grouped;
                int key = BatchKey(p);
                List<Matrix4x4> list;
                if (!target.TryGetValue(key, out list))
                {
                    list = new List<Matrix4x4>();
                    target[key] = list;
                }
                list.Add(matrix);
            }

            foreach (var kv in grouped) SplitIntoBatches(kv.Key, kv.Value, _mainBatches, _mainCounts);
            foreach (var kv in litGrouped) SplitIntoBatches(kv.Key, kv.Value, _emissiveBatches, _emissiveCounts);
        }

        static void SplitIntoBatches(int key, List<Matrix4x4> matrices,
            Dictionary<int, Matrix4x4[]> batches, Dictionary<int, int> counts)
        {
            const int maxPerDraw = 1023;
            int slot = 0;
            for (int start = 0; start < matrices.Count; start += maxPerDraw, slot++)
            {
                int n = Math.Min(maxPerDraw, matrices.Count - start);
                var chunk = new Matrix4x4[n];
                matrices.CopyTo(start, chunk, 0, n);
                int batchKey = key * 1000 + slot;
                batches[batchKey] = chunk;
                counts[batchKey] = n;
            }
        }

        Mesh MeshForPart(InstancePart part)
        {
            if (partMeshes != null && (int)part < partMeshes.Length && partMeshes[(int)part] != null)
                return partMeshes[(int)part];
            return VisualMeshFactory.UnitBox();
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
            foreach (var kv in batches)
            {
                int key = kv.Key / 1000;
                int lit = key % 2;
                int lodAndPart = key / 2;
                int lod = lodAndPart % 3;
                int part = lodAndPart / 3;
                _ = lit;
                _ = lod;
                var mesh = MeshForPart((InstancePart)part);
                Graphics.DrawMeshInstanced(mesh, 0, material, kv.Value, counts[kv.Key],
                    null, UnityEngine.Rendering.ShadowCastingMode.On, true, gameObject.layer, cam);
            }
        }
    }
}
