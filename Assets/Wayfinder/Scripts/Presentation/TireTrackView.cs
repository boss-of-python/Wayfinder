using UnityEngine;
using Wayfinder.Core;
using Wayfinder.Simulation;
using Wayfinder.World;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Draws the tyre tracks (Phase F3) with a single instanced call. The ring buffer and the rules are
    /// engine-free (<see cref="TireTrackBuffer"/>, <see cref="TireTrackRules"/>); this class owns one mesh, one
    /// material and two arrays, all created once.
    ///
    /// LEVEL 0, LEVEL 1 and the battery-low tier draw nothing at all — the capacity is zero, so not one matrix is
    /// built. That is what keeps the baseline picture bit-identical.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TireTrackView : MonoBehaviour
    {
        /// <summary>Levels below this never draw tracks.</summary>
        public const int MinimumLevel = 2;
        /// <summary>Graphics.DrawMeshInstanced's per-call ceiling.</summary>
        public const int MaxInstancesPerCall = 1023;

        [Header("References (auto-found when left empty)")]
        public VisualFidelityDriver driver;
        public VehicleController controller;

        readonly TireTrackBuffer _buffer = new TireTrackBuffer();
        readonly WheelCollider[] _wheels = new WheelCollider[4];
        readonly float[] _odometer = new float[4];
        readonly Vector3[] _lastPosition = new Vector3[4];
        readonly bool[] _primed = new bool[4];

        Mesh _mesh;
        Material _material;
        Matrix4x4[] _matrices = System.Array.Empty<Matrix4x4>();
        TireMark[] _marks = System.Array.Empty<TireMark>();
        bool _warned;

        public TireTrackBuffer Buffer => _buffer;
        public bool Drawing { get; private set; }

        void Awake()
        {
            if (driver == null) driver = FindFirstObjectByType<VisualFidelityDriver>();
            if (controller == null) controller = GetComponentInParent<VehicleController>();
            _mesh = VisualMeshFactory.UnitQuad();
            BuildMaterial();
        }

        void BuildMaterial()
        {
            var shader = Shader.Find(RuntimeShaderCatalog.UrpUnlit);
            if (shader == null) shader = Shader.Find(RuntimeShaderCatalog.SpritesDefault);
            if (shader == null)
            {
                if (!_warned)
                {
                    _warned = true;
                    Debug.LogWarning("[Wayfinder] No unlit shader for tyre tracks; the trail stays hidden.");
                }
                enabled = false;
                return;
            }

            var dirt = new Color(0.24f, 0.20f, 0.16f, 0.55f);
            _material = new Material(shader) { name = "TireTracks (instance)" };
            // Instancing must be on: DrawMeshInstanced warns (and does nothing) every frame otherwise.
            _material.enableInstancing = true;
            if (_material.HasProperty("_BaseColor")) _material.SetColor("_BaseColor", dirt);
            if (_material.HasProperty("_Color")) _material.SetColor("_Color", dirt);
            if (_material.HasProperty("_Surface")) _material.SetFloat("_Surface", 1f);
            if (_material.HasProperty("_Blend")) _material.SetFloat("_Blend", 0f);
            if (_material.HasProperty("_ZWrite")) _material.SetFloat("_ZWrite", 0f);
            if (_material.HasProperty("_Cull")) _material.SetFloat("_Cull", 0f);
            _material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }

        /// <summary>Called on every level or settings change. Reallocates only when the capacity really changes.</summary>
        public void Configure(int requestedLevel, string qualityTier)
        {
            int budget = requestedLevel < MinimumLevel ? TireTrackRules.CapacityNone : TireTrackRules.CapacityFor(qualityTier);
            budget = Mathf.Min(budget, MaxInstancesPerCall);
            if (budget == _buffer.Capacity) return;

            _buffer.Resize(budget);
            _matrices = budget == 0 ? System.Array.Empty<Matrix4x4>() : new Matrix4x4[budget];
            _marks = budget == 0 ? System.Array.Empty<TireMark>() : new TireMark[budget];
            for (int i = 0; i < 4; i++)
            {
                _odometer[i] = 0f;
                _primed[i] = false;
            }
        }

        void Update()
        {
            if (controller == null || _buffer.Capacity == 0 || _material == null) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            _wheels[0] = controller.wheelFrontLeft;
            _wheels[1] = controller.wheelFrontRight;
            _wheels[2] = controller.wheelRearLeft;
            _wheels[3] = controller.wheelRearRight;
            float speed = controller.SpeedMetersPerSecond;
            var surface = controller.CurrentSurface;

            for (int i = 0; i < _wheels.Length; i++)
            {
                var wheel = _wheels[i];
                if (wheel == null) continue;
                Vector3 position = wheel.transform.position;
                if (!_primed[i])
                {
                    // First frame: remember where the wheel is rather than claiming it travelled from origin.
                    _primed[i] = true;
                    _lastPosition[i] = position;
                    continue;
                }

                float travelled = Vector3.Distance(position, _lastPosition[i]);
                if (travelled <= 0f) continue;
                _lastPosition[i] = position;
                _odometer[i] += travelled;
                if (!_buffer.TryEmit(position.x, position.y - wheel.radius, position.z,
                        wheel.transform.eulerAngles.y, surface, speed, _odometer[i]))
                    continue;
                _odometer[i] = 0f;
            }

            Draw();
        }

        void Draw()
        {
            int count = _buffer.CopyTo(_marks);
            if (count <= 0)
            {
                Drawing = false;
                return;
            }

            for (int i = 0; i < count; i++)
            {
                var mark = _marks[i];
                _matrices[i] = Matrix4x4.TRS(
                    new Vector3(mark.X, mark.Y, mark.Z),
                    Quaternion.Euler(0f, mark.YawDegrees, 0f),
                    new Vector3(mark.Width, 1f, mark.Length));
            }

            Graphics.DrawMeshInstanced(_mesh, 0, _material, _matrices, count);
            Drawing = true;
        }

        void OnDestroy()
        {
            if (_material != null)
            {
                Destroy(_material);
                _material = null;
            }
            if (_mesh != null)
            {
                Destroy(_mesh);
                _mesh = null;
            }
            _buffer.Resize(0);
        }
    }
}
