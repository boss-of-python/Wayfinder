using System.Collections.Generic;
using UnityEngine;
using Wayfinder.Platform;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Draws seeded forest dressing in a few instanced batches, without colliders.
    /// Prompt 2 layers: near ground detail (fallen logs/stumps/small rocks),
    /// mid pines and granite outcrops, and far treeline silhouettes. Every
    /// instance asks the scene for its ground height first, so nothing floats
    /// above or sinks into the terrain on a slope (ISS-014).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ForestSceneryView : MonoBehaviour
    {
        public VisualFidelityDriver driver;
        public Material pineMaterial;
        public Material boulderMaterial;
        /// <summary>Near-layer logs/stumps/stones (falls back to <see cref="boulderMaterial"/>).</summary>
        public Material groundDetailMaterial;
        /// <summary>Far treeline silhouettes; kept dark so they read as distance haze.</summary>
        public Material treelineMaterial;
        public Vector2 areaMin;
        public Vector2 areaMax;
        public Vector3[] routePoints = System.Array.Empty<Vector3>();
        public Vector3[] keepoutPoints = System.Array.Empty<Vector3>();
        public int pineCount = 420;
        public int boulderCount = 160;
        public int groundDetailCount = 240;
        public int treelineCount = 96;
        public ulong seed = VisualFidelity.CanonicalVisualSeed;
        /// <summary>Probe the scene for ground height under every instance instead
        /// of assuming y = 0. Turn off only for flat analytic tests.</summary>
        public bool sampleGroundHeight = true;

        Mesh _pineMesh;
        Mesh _boulderMesh;
        Mesh _logMesh;
        Matrix4x4[][] _pines;
        Matrix4x4[][] _boulders;
        Matrix4x4[][] _groundDetail;
        Matrix4x4[][] _treeline;
        bool _warnedPineInstancing;
        bool _warnedBoulderInstancing;
        bool _warnedGroundDetailInstancing;
        bool _warnedTreelineInstancing;

        /// <summary>Instances the plan accepted (pines + boulders + detail + treeline).</summary>
        public int InstanceCount { get; private set; }
        /// <summary>Instanced draws submitted for the forest dressing.</summary>
        public int DrawCallCount => CountBatches(_pines) + CountBatches(_boulders) +
                                   CountBatches(_groundDetail) + CountBatches(_treeline);

        static int CountBatches(Matrix4x4[][] batches) => batches == null ? 0 : batches.Length;

        void Awake()
        {
            if (driver == null) driver = FindFirstObjectByType<VisualFidelityDriver>();

            var routes = new List<ForestSceneryRoute>();
            for (int i = 1; i < routePoints.Length; i++)
            {
                var a = routePoints[i - 1];
                var b = routePoints[i];
                routes.Add(new ForestSceneryRoute(a.x, a.z, b.x, b.z, Mathf.Max(0f, a.y)));
            }

            var keepouts = new List<ForestSceneryKeepout>();
            for (int i = 0; i < keepoutPoints.Length; i++)
            {
                var point = keepoutPoints[i];
                keepouts.Add(new ForestSceneryKeepout(point.x, point.z, Mathf.Max(0f, point.y)));
            }

            var plan = ForestSceneryPlanner.Plan(
                areaMin.x, areaMin.y, areaMax.x, areaMax.y,
                seed, pineCount, boulderCount, routes, keepouts,
                sampleGroundHeight ? (System.Func<float, float, float>)GroundHeightAt : null,
                groundDetailCount, treelineCount);
            InstanceCount = plan.Count;

            var pineMatrices = new List<Matrix4x4>(pineCount);
            var boulderMatrices = new List<Matrix4x4>(boulderCount);
            var detailMatrices = new List<Matrix4x4>(groundDetailCount);
            var treelineMatrices = new List<Matrix4x4>(treelineCount);
            foreach (var placement in plan)
            {
                var position = new Vector3(placement.X, placement.Y, placement.Z);
                switch (placement.Kind)
                {
                    case ForestSceneryKind.Pine:
                        pineMatrices.Add(Matrix4x4.TRS(position,
                            Quaternion.Euler(0f, placement.YawDegrees, 0f), Vector3.one * placement.Scale));
                        break;
                    case ForestSceneryKind.Boulder:
                        boulderMatrices.Add(Matrix4x4.TRS(position,
                            Quaternion.Euler(0f, placement.YawDegrees, 0f), Vector3.one * placement.Scale));
                        break;
                    case ForestSceneryKind.GroundLog:
                        // Cylinder axis is +Y, so tip it over to lie along the ground.
                        detailMatrices.Add(Matrix4x4.TRS(position + Vector3.up * 0.18f * placement.Scale,
                            Quaternion.Euler(90f, placement.YawDegrees, 0f),
                            new Vector3(0.28f * placement.Scale, 2.6f * placement.Scale, 0.28f * placement.Scale)));
                        break;
                    case ForestSceneryKind.TreelineSilhouette:
                        treelineMatrices.Add(Matrix4x4.TRS(position,
                            Quaternion.Euler(0f, placement.YawDegrees, 0f), Vector3.one * placement.Scale));
                        break;
                }
            }

            _pines = Batch(pineMatrices);
            _boulders = Batch(boulderMatrices);
            _groundDetail = Batch(detailMatrices);
            _treeline = Batch(treelineMatrices);
            var catalog = StreamingMeshRuntime.LoadDefaultCatalog();
            _pineMesh = StreamingMeshRuntime.LoadMeshById("env.tree.forest_pine", catalog);
            _boulderMesh = StreamingMeshRuntime.LoadMeshById("env.rock.granite_outcrop", catalog);
            _logMesh = VisualMeshFactory.UnitCylinder();
        }

        /// <summary>Ground height under (x, z): the top of whatever collider is there,
        /// else 0. Runs once at scene setup, never per frame.</summary>
        float GroundHeightAt(float x, float z)
        {
            var origin = new Vector3(x, GroundProbeHeightMeters, z);
            if (Physics.Raycast(origin, Vector3.down, out var hit, GroundProbeHeightMeters * 2f,
                    ~0, QueryTriggerInteraction.Ignore))
                return hit.point.y;
            return 0f;
        }

        /// <summary>Probe start height: above every mainland heightfield peak.</summary>
        public const float GroundProbeHeightMeters = 600f;

        static Matrix4x4[][] Batch(List<Matrix4x4> matrices)
        {
            const int maxInstancesPerDraw = 1023;
            var batches = new Matrix4x4[(matrices.Count + maxInstancesPerDraw - 1) / maxInstancesPerDraw][];
            for (int start = 0, batch = 0; start < matrices.Count; start += maxInstancesPerDraw, batch++)
            {
                int count = Mathf.Min(maxInstancesPerDraw, matrices.Count - start);
                batches[batch] = new Matrix4x4[count];
                matrices.CopyTo(start, batches[batch], 0, count);
            }
            return batches;
        }

        void LateUpdate()
        {
            RenderImmediate(driver != null ? driver.Camera : Camera.main);
        }

        public void RenderImmediate(Camera camera)
        {
            if (driver == null || driver.EffectiveLevel < 1) return;
            if (camera == null) return;
            Draw(_pineMesh, pineMaterial, _pines, camera, InstanceLayer.Pine);
            Draw(_boulderMesh, boulderMaterial, _boulders, camera, InstanceLayer.Boulder);
            Draw(_logMesh, groundDetailMaterial != null ? groundDetailMaterial : boulderMaterial,
                _groundDetail, camera, InstanceLayer.GroundDetail);
            Draw(_pineMesh, treelineMaterial != null ? treelineMaterial : pineMaterial,
                _treeline, camera, InstanceLayer.Treeline);
        }

        enum InstanceLayer { Pine, Boulder, GroundDetail, Treeline }

        void Draw(Mesh mesh, Material material, Matrix4x4[][] batches, Camera camera, InstanceLayer layer)
        {
            if (mesh == null || material == null || batches == null || batches.Length == 0) return;
            if (!material.enableInstancing)
            {
                if (!WarnedInstancing(layer))
                {
                    Debug.LogError("[Wayfinder] Forest material '" + material.name +
                                   "' does not support GPU instancing; its draw batches were skipped.");
                    MarkWarnedInstancing(layer);
                }
                return;
            }
            foreach (var batch in batches)
                Graphics.DrawMeshInstanced(mesh, 0, material, batch, batch.Length, null,
                    UnityEngine.Rendering.ShadowCastingMode.On, true, gameObject.layer, camera);
        }

        bool WarnedInstancing(InstanceLayer layer)
        {
            switch (layer)
            {
                case InstanceLayer.Pine: return _warnedPineInstancing;
                case InstanceLayer.Boulder: return _warnedBoulderInstancing;
                case InstanceLayer.GroundDetail: return _warnedGroundDetailInstancing;
                default: return _warnedTreelineInstancing;
            }
        }

        void MarkWarnedInstancing(InstanceLayer layer)
        {
            switch (layer)
            {
                case InstanceLayer.Pine: _warnedPineInstancing = true; break;
                case InstanceLayer.Boulder: _warnedBoulderInstancing = true; break;
                case InstanceLayer.GroundDetail: _warnedGroundDetailInstancing = true; break;
                default: _warnedTreelineInstancing = true; break;
            }
        }
    }
}
