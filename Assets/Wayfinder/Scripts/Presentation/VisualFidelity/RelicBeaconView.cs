using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Wayfinder.Core;
using Wayfinder.Simulation;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Phase H3, part C: the visible half of KI-047.
    ///
    /// The relics were always placed — the sensor sweeps them, the field prompt offers them, the ledger records them —
    /// but nothing stood in the world to be seen, so a relic could only ever be found by watching a gauge. This view
    /// plants one pooled beacon per authored relic at its verified coordinates and hides it the instant the ledger
    /// says it has been collected.
    ///
    /// The beacon is a billboarded quad with a soft amber/cyan glint, tinted through a reused
    /// <see cref="MaterialPropertyBlock"/> (the shared material is never written), scaled up slightly when the player
    /// is close so a relic reads before its prompt appears. Gated to LEVEL 5+, so LEVEL 0–4 keep exactly the world
    /// they had — the sensor is still the only way to find a relic there.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(230)]
    public sealed class RelicBeaconView : MonoBehaviour
    {
        /// <summary>First visual level that plants beacons (one definition, in the engine-free rules).</summary>
        public const int MinimumLevel = RelicBeaconRules.MinimumLevel;
        /// <summary>Height of the glint above the relic's ground point, metres.</summary>
        public const float HeightMeters = RelicBeaconRules.HeightMeters;
        /// <summary>Half-width of the glint, metres.</summary>
        public const float SizeMeters = RelicBeaconRules.BaseSizeMeters;
        /// <summary>Pulse rate of the glint, Hz.</summary>
        public const float GlintHz = RelicBeaconRules.GlintHz;
        /// <summary>Hard cap: the content has 25 relics; anything more is clipped rather than growing a buffer.</summary>
        public const int Capacity = 64;

        [Header("References (auto-found when left empty)")]
        public VisualFidelityDriver driver;
        public Camera cameraOverride;

        [Header("State")]
        public VisualFidelityTier tier = VisualFidelityTier.High;
        public int levelOverride;
        public bool freezeForCapture;
        public float frozenTimeSeconds = 12.5f;

        public bool Active { get; private set; }
        public int TotalRelics { get; private set; }
        public int VisibleCount { get; private set; }
        public string LastNote { get; private set; } = "relic beacons idle";

        readonly List<string> _ids = new List<string>(Capacity);
        readonly List<Vector3> _positions = new List<Vector3>(Capacity);
        readonly Matrix4x4[] _chunk = new Matrix4x4[Capacity];
        Func<string, bool> _isCollected;
        Mesh _mesh;
        Material _material;
        MaterialPropertyBlock _block;
        float _time;

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        void Awake()
        {
            if (driver == null) driver = FindFirstObjectByType<VisualFidelityDriver>();
            if (cameraOverride == null && driver != null) cameraOverride = driver.Camera;
            _mesh = BuildQuadMesh();
            BuildMaterial();
        }

        void BuildMaterial()
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) return;
            _material = new Material(shader) { name = "WayfinderRelicBeacon" };
            _material.enableInstancing = true;
            _material.SetFloat("_Surface", 1f);
            _material.SetFloat("_Blend", 0f);
            _material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            _material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            _material.SetFloat("_ZWrite", 0f);
            _material.SetFloat("_Cull", 0f);
            _material.SetOverrideTag("RenderType", "Transparent");
            _material.renderQueue = (int)RenderQueue.Transparent;
        }

        static Mesh BuildQuadMesh()
        {
            var mesh = new Mesh { name = "WayfinderRelicBeaconQuad" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f)
            };
            mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Registers the authored relics. Positions are the same verified world coordinates the sensor uses, so a
        /// beacon can never point somewhere the relic is not.
        /// </summary>
        public void SetRelics(IReadOnlyList<string> ids, IReadOnlyList<Vector3> worldPositions)
        {
            _ids.Clear();
            _positions.Clear();
            if (ids == null || worldPositions == null) return;
            int count = Math.Min(Math.Min(ids.Count, worldPositions.Count), Capacity);
            for (int i = 0; i < count; i++)
            {
                if (string.IsNullOrEmpty(ids[i])) continue;
                _ids.Add(ids[i]);
                _positions.Add(worldPositions[i]);
            }
            TotalRelics = _ids.Count;
            LastNote = "relic beacons: " + TotalRelics + " authored";
        }

        /// <summary>
        /// The ledger hook: the session answers whether a relic has been collected. Passed as a delegate so the view
        /// never holds campaign state and the tests can drive it with a plain lambda.
        /// </summary>
        public void SetCollectedSource(Func<string, bool> isCollected) => _isCollected = isCollected;

        /// <summary>Called by the driver on every level change.</summary>
        public void Configure(VisualFidelityProfile profile, VisualFidelityTier activeTier)
        {
            tier = activeTier;
            int level = levelOverride > 0 ? levelOverride : (profile != null ? profile.Level : 0);
            bool wanted = level >= MinimumLevel && activeTier != VisualFidelityTier.BatteryLow;
            if (!wanted)
            {
                Active = false;
                VisibleCount = 0;
                LastNote = "relic beacons off @ LEVEL " + level;
                return;
            }
            Active = true;
            LastNote = "relic beacons @ LEVEL " + level + " (" + TotalRelics + " authored)";
        }

        /// <summary>True when the beacon for <paramref name="id"/> should be drawn this frame.</summary>
        public bool IsVisible(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            bool collected = _isCollected != null && _isCollected(id);
            return RelicBeaconRules.IsVisible(Active, collected);
        }

        void Update()
        {
            if (!Active) return;
            float dt = Time.deltaTime;
            if (dt > 0f && !freezeForCapture) _time += dt;
        }

        /// <summary>Draws the beacons (called by the driver next to the wildlife and weather fields).</summary>
        public void Draw(Camera camera)
        {
            if (!Active || _material == null || _mesh == null) return;
            if (!_material.enableInstancing)
            {
                LastNote = "relic beacon material lost instancing";
                return;
            }
            var cam = camera != null ? camera : (cameraOverride != null ? cameraOverride : Camera.main);
            if (cam == null) return;
            var cameraPosition = cam.transform.position;
            float pulse = RelicBeaconRules.GlintPulse(freezeForCapture ? frozenTimeSeconds : _time);
            int count = 0;
            for (int i = 0; i < _ids.Count && count < _chunk.Length; i++)
            {
                if (!IsVisible(_ids[i])) continue;
                var position = _positions[i] + Vector3.up * HeightMeters;
                float scale = RelicBeaconRules.ScaleFor(Vector3.Distance(cameraPosition, position), pulse);
                var rotation = Quaternion.LookRotation(position - cameraPosition, Vector3.up);
                _chunk[count++] = Matrix4x4.TRS(position, rotation, new Vector3(scale, scale, 1f));
            }
            VisibleCount = count;
            if (count == 0) return;

            if (_block == null) _block = new MaterialPropertyBlock();
            // Amber core with a cyan rim: warm enough to read as treasure, cold enough to read as "not a lamp".
            var colour = Color.Lerp(new Color(0.98f, 0.74f, 0.30f, 0.85f), new Color(0.35f, 0.90f, 0.92f, 0.85f),
                0.5f + 0.5f * Mathf.Sin(_time * 0.7f));
            colour.a = 0.55f + 0.35f * pulse;
            _block.SetColor(BaseColorId, colour);
            Graphics.DrawMeshInstanced(_mesh, 0, _material, _chunk, count, _block,
                ShadowCastingMode.Off, false, gameObject.layer, cam);
        }

        void OnDestroy()
        {
            if (_material != null) Destroy(_material);
            if (_mesh != null) Destroy(_mesh);
            _material = null;
            _mesh = null;
            _block = null;
        }
    }
}
