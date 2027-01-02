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
        /// <summary>
        /// One material per print class (mud, sand, snow, soil). Allocated in Awake rather than here: Unity forbids
        /// engine objects in a component field initializer, and the lifetime gate is right to refuse an array of them.
        /// </summary>
        Material[] _materials;
        Matrix4x4[] _matrices = System.Array.Empty<Matrix4x4>();
        TireMark[] _marks = System.Array.Empty<TireMark>();
        bool _warned;

        public TireTrackBuffer Buffer => _buffer;
        public bool Drawing { get; private set; }
        /// <summary>Draw calls the last frame needed: one per print class present (1 is the usual case).</summary>
        public int Batches { get; private set; }
        /// <summary>The view's own clock, used to age prints. Never <c>Time.time</c>: a paused frame must not age.</summary>
        float _clock;

        void Awake()
        {
            if (driver == null) driver = FindFirstObjectByType<VisualFidelityDriver>();
            if (controller == null) controller = GetComponentInParent<VehicleController>();
            _mesh = VisualMeshFactory.UnitQuad();
            _materials = new Material[TireTrackRules.ClassCount];
            BuildMaterials();
        }

        /// <summary>
        /// Builds one material per print class. A mud print is near-black and 78 % opaque, a snow print cold white
        /// and half opaque, sand a pale scuff — the ground decides, and a frame draws only the classes it has marks
        /// for (usually one, never more than four).
        /// </summary>
        void BuildMaterials()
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

            for (int i = 0; i < _materials.Length; i++)
            {
                var sample = TireTrackRules.SampleSurface((TrackClass)i);
                TireTrackRules.TintFor(sample, out float r, out float g, out float b);
                var colour = new Color(r, g, b, TireTrackRules.OpacityFor(sample));
                var material = new Material(shader) { name = "TireTracks " + (TrackClass)i };
                // Instancing must be on: DrawMeshInstanced warns (and does nothing) every frame otherwise.
                material.enableInstancing = true;
                if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", colour);
                if (material.HasProperty("_Color")) material.SetColor("_Color", colour);
                if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 1f);
                if (material.HasProperty("_Blend")) material.SetFloat("_Blend", 0f);
                if (material.HasProperty("_ZWrite")) material.SetFloat("_ZWrite", 0f);
                if (material.HasProperty("_Cull")) material.SetFloat("_Cull", 0f);
                material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                _materials[i] = material;
            }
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
            _clock = 0f;
        }

        void Update()
        {
            if (controller == null || _buffer.Capacity == 0 || _materials == null || _materials[1] == null) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            _clock += dt;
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
                        wheel.transform.eulerAngles.y, surface, speed, _odometer[i], _clock))
                    continue;
                _odometer[i] = 0f;
            }

            Draw();
        }

        void Draw()
        {
            // Copies with each print's width already tapered for its age, and drops the expired ones: the trail fades
            // out behind the rig instead of ending at the buffer's oldest slot.
            int count = _buffer.CopyTo(_marks, _clock);
            if (count <= 0)
            {
                Drawing = false;
                return;
            }

            // One batch per print class, so a mud trail and a snow trail can be different colours in the same
            // frame. Typically there is one class in the buffer and this is a single draw call.
            Batches = 0;
            if (_materials == null)
            {
                Drawing = false;
                return;
            }
            for (int c = 1; c < _materials.Length; c++)
            {
                var material = _materials[c];
                if (material == null) continue;
                int batch = 0;
                for (int i = 0; i < count; i++)
                {
                    var mark = _marks[i];
                    if ((int)mark.Class != c) continue;
                    _matrices[batch++] = Matrix4x4.TRS(
                        new Vector3(mark.X, mark.Y, mark.Z),
                        Quaternion.Euler(0f, mark.YawDegrees, 0f),
                        new Vector3(mark.Width, 1f, mark.Length));
                }
                if (batch == 0) continue;
                Graphics.DrawMeshInstanced(_mesh, 0, material, _matrices, batch);
                Batches++;
            }
            Drawing = true;
        }

        void OnDestroy()
        {
            if (_materials == null) return;
            for (int i = 0; i < _materials.Length; i++)
            {
                if (_materials[i] == null) continue;
                Destroy(_materials[i]);
                _materials[i] = null;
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
