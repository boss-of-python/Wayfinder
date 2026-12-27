using System.Collections.Generic;
using UnityEngine;
using Wayfinder.Platform;

namespace Wayfinder.Presentation
{
    /// <summary>Draws seeded forest dressing in a few instanced batches, without colliders.</summary>
    [DisallowMultipleComponent]
    public sealed class ForestSceneryView : MonoBehaviour
    {
        public VisualFidelityDriver driver;
        public Material pineMaterial;
        public Material boulderMaterial;
        public Vector2 areaMin;
        public Vector2 areaMax;
        public Vector3[] routePoints = System.Array.Empty<Vector3>();
        public Vector3[] keepoutPoints = System.Array.Empty<Vector3>();
        public int pineCount = 420;
        public int boulderCount = 160;
        public ulong seed = VisualFidelity.CanonicalVisualSeed;

        Mesh _pineMesh;
        Mesh _boulderMesh;
        Matrix4x4[][] _pines;
        Matrix4x4[][] _boulders;
        bool _warnedPineInstancing;
        bool _warnedBoulderInstancing;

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
                seed, pineCount, boulderCount, routes, keepouts);
            var pineMatrices = new List<Matrix4x4>(pineCount);
            var boulderMatrices = new List<Matrix4x4>(boulderCount);
            foreach (var placement in plan)
            {
                var matrix = Matrix4x4.TRS(
                    new Vector3(placement.X, placement.Y, placement.Z),
                    Quaternion.Euler(0f, placement.YawDegrees, 0f),
                    Vector3.one * placement.Scale);
                if (placement.Kind == ForestSceneryKind.Pine) pineMatrices.Add(matrix);
                else boulderMatrices.Add(matrix);
            }

            _pines = Batch(pineMatrices);
            _boulders = Batch(boulderMatrices);
            var catalog = StreamingMeshRuntime.LoadDefaultCatalog();
            _pineMesh = StreamingMeshRuntime.LoadMeshById("env.tree.forest_pine", catalog);
            _boulderMesh = StreamingMeshRuntime.LoadMeshById("env.rock.granite_outcrop", catalog);
        }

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
            Draw(_pineMesh, pineMaterial, _pines, camera);
            Draw(_boulderMesh, boulderMaterial, _boulders, camera);
        }

        void Draw(Mesh mesh, Material material, Matrix4x4[][] batches, Camera camera)
        {
            if (mesh == null || material == null || batches == null) return;
            if (!material.enableInstancing)
            {
                bool pine = material == pineMaterial;
                if (pine ? !_warnedPineInstancing : !_warnedBoulderInstancing)
                {
                    Debug.LogError("[Wayfinder] Forest material '" + material.name +
                                   "' does not support GPU instancing; its draw batches were skipped.");
                    if (pine) _warnedPineInstancing = true;
                    else _warnedBoulderInstancing = true;
                }
                return;
            }
            foreach (var batch in batches)
                Graphics.DrawMeshInstanced(mesh, 0, material, batch, batch.Length, null,
                    UnityEngine.Rendering.ShadowCastingMode.On, true, gameObject.layer, camera);
        }
    }
}
