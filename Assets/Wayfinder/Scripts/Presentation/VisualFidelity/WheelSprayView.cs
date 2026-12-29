using System;
using UnityEngine;
using UnityEngine.Rendering;
using Wayfinder.Core;
using Wayfinder.Simulation;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Prompt 9 / LEVEL 8 wheel spray and splashes (KI-051).
    ///
    /// A fixed pool per wheel (48 on High, 24 on Balanced, 0 on BatteryLow — see
    /// <see cref="WheelSprayRules"/>) is recycled forever; nothing is allocated
    /// after <see cref="EnsurePool"/>. Emission follows the same engine-free rules
    /// the tests assert: nothing below <see cref="WheelSprayRules.MinimumSpeedKph"/>,
    /// deep mud throws far more than clean asphalt, snow haze lingers longer than
    /// mud clods.
    ///
    /// Spray is visual-only: no rigidbody, no collider, no force. It cannot change
    /// grip, speed or placement, so `gameplayFingerprint` is unaffected.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(215)]
    public sealed class WheelSprayView : MonoBehaviour
    {
        public const float GravityMetersPerSecondSquared = 9.81f;
        public const float SurfaceProbeMeters = 2.5f;

        [Header("References (auto-found when left empty)")]
        public VisualFidelityDriver driver;
        public VehicleController controller;
        public Camera cameraOverride;
        public LayerMask groundMask = ~0;

        [Header("State")]
        public VisualFidelityTier tier = VisualFidelityTier.High;
        public float wetness = 0.7f;

        public bool spraying;

        struct Particle
        {
            public Vector3 Position;
            public Vector3 Velocity;
            public float Age;
            public float Life;
            public float Size;
            public bool Snow;
            public bool Alive;
        }

        Particle[] _particles = Array.Empty<Particle>();
        StableRandom[] _rng = Array.Empty<StableRandom>();
        int _perWheel;
        float[] _emitAccumulator = Array.Empty<float>();
        WheelCollider[] _wheels = Array.Empty<WheelCollider>();
        Material _mudMaterial;
        Material _snowMaterial;
        Mesh _mesh;
        Matrix4x4[] _mudChunk = new Matrix4x4[1023];
        Matrix4x4[] _snowChunk = new Matrix4x4[1023];

        public int LiveParticleCount { get; private set; }

        void Awake()
        {
            if (driver == null) driver = FindFirstObjectByType<VisualFidelityDriver>();
            if (controller == null) controller = GetComponent<VehicleController>();
            if (cameraOverride == null) cameraOverride = driver != null ? driver.Camera : Camera.main;
            _wheels = controller != null
                ? new[]
                {
                    controller.wheelFrontLeft, controller.wheelFrontRight,
                    controller.wheelRearLeft, controller.wheelRearRight
                }
                : GetComponentsInChildren<WheelCollider>(true);
            _mesh = VisualMeshFactory.UnitQuad();
            BuildMaterials();
        }

        void BuildMaterials()
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) return;
            _mudMaterial = SprayMaterial(shader, "WayfinderSprayMud", new Color(0.32f, 0.26f, 0.18f, 0.55f));
            _snowMaterial = SprayMaterial(shader, "WayfinderSpraySnow", new Color(0.90f, 0.93f, 0.96f, 0.5f));
        }

        static Material SprayMaterial(Shader shader, string name, Color colour)
        {
            var material = new Material(shader) { name = name };
            // Draw() batches every particle with Graphics.DrawMeshInstanced. A material
            // without instancing enabled makes that call throw InvalidOperationException
            // every frame the spray emits (LEVEL 8+), which is exactly what a stripped
            // or re-created material would do on device.
            material.enableInstancing = true;
            material.SetColor("_BaseColor", colour);
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetFloat("_Cull", 0f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)RenderQueue.Transparent;
            return material;
        }

        /// <summary>Called by the driver on every level change.</summary>
        public void Configure(VisualFidelityProfile profile, VisualFidelityTier activeTier)
        {
            tier = activeTier;
            bool wanted = profile != null && profile.Has(VisualFeature.WeatherAndMotion);
            spraying = wanted && WheelSprayRules.PoolSizeFor(activeTier) > 0;
            EnsurePool(WheelSprayRules.PoolSizeFor(activeTier));
            if (!spraying) ClearParticles();
        }

        void EnsurePool(int perWheel)
        {
            if (!spraying || perWheel <= 0)
            {
                _perWheel = 0;
                return;
            }
            if (_perWheel == perWheel && _particles.Length == perWheel * Mathf.Max(1, _wheels.Length)) return;
            _perWheel = perWheel;
            int wheels = Mathf.Max(1, _wheels.Length);
            _particles = new Particle[perWheel * wheels];
            _emitAccumulator = new float[wheels];
            _rng = new StableRandom[wheels];
            for (int i = 0; i < wheels; i++)
                _rng[i] = new StableRandom((ulong)VisualFidelity.CanonicalVisualSeed ^ (ulong)(i * 7919));
        }

        void ClearParticles()
        {
            for (int i = 0; i < _particles.Length; i++) _particles[i].Alive = false;
            LiveParticleCount = 0;
        }

        void Update()
        {
            if (!spraying || _perWheel <= 0 || _wheels.Length == 0) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            float speedKph = controller != null ? controller.SpeedKph : 0f;
            for (int w = 0; w < _wheels.Length; w++)
            {
                var wheel = _wheels[w];
                if (wheel == null) continue;
                var surface = ProbeSurface(wheel, out bool snow);
                float rate = WheelSprayRules.EmissionPerSecond(speedKph, surface, wetness, _perWheel);
                _emitAccumulator[w] += rate * dt;
                int emits = Mathf.FloorToInt(_emitAccumulator[w]);
                if (emits <= 0) continue;
                _emitAccumulator[w] -= emits;
                Emit(w, wheel, surface, snow, speedKph, Mathf.Min(emits, 4));
            }
            Integrate(dt);
        }

        SurfaceType ProbeSurface(WheelCollider wheel, out bool snow)
        {
            snow = false;
            var origin = wheel.transform.position + Vector3.up * 0.2f;
            if (!Physics.Raycast(origin, Vector3.down, out RaycastHit hit, SurfaceProbeMeters, groundMask))
                return SurfaceType.PackedDirt;
            if (hit.collider != null && hit.collider.TryGetComponent<SurfaceLabel>(out var label))
                return label.surface;
            return SurfaceType.PackedDirt;
        }

        void Emit(int wheelIndex, WheelCollider wheel, SurfaceType surface, bool snow, float speedKph, int count)
        {
            int start = wheelIndex * _perWheel;
            float launch = WheelSprayRules.LaunchSpeed(speedKph, surface);
            for (int e = 0; e < count; e++)
            {
                int slot = -1;
                for (int i = 0; i < _perWheel; i++)
                {
                    int index = start + i;
                    if (_particles[index].Alive) continue;
                    slot = index;
                    break;
                }
                if (slot < 0) return; // pool full: drop the excess, never grow

                var p = new Particle
                {
                    Alive = true,
                    Age = 0f,
                    Life = WheelSprayRules.LifetimeSeconds(surface),
                    Size = Mathf.Lerp(0.10f, 0.26f, _rng[wheelIndex].NextFloat()),
                    Snow = snow || surface == SurfaceType.PackedSnow || surface == SurfaceType.Ice
                };
                var origin = wheel.transform.position;
                p.Position = origin;
                // Thrown backwards and up, with a little lateral scatter.
                var back = -transform.forward;
                p.Velocity = back * launch + Vector3.up * (0.6f + 0.4f * _rng[wheelIndex].NextFloat())
                    + transform.right * ((_rng[wheelIndex].NextFloat() - 0.5f) * 0.8f);
                _particles[slot] = p;
            }
        }

        void Integrate(float dt)
        {
            int live = 0;
            for (int i = 0; i < _particles.Length; i++)
            {
                if (!_particles[i].Alive) continue;
                _particles[i].Age += dt;
                if (_particles[i].Age >= _particles[i].Life)
                {
                    _particles[i].Alive = false;
                    continue;
                }
                _particles[i].Velocity += Vector3.down * (GravityMetersPerSecondSquared * 0.55f * dt);
                _particles[i].Position += _particles[i].Velocity * dt;
                live++;
            }
            LiveParticleCount = live;
        }

        /// <summary>Draws the pools (called by the driver in LateUpdate).</summary>
        public void Draw(Camera camera)
        {
            if (!spraying || LiveParticleCount == 0) return;
            var cam = camera != null ? camera : (cameraOverride != null ? cameraOverride : Camera.main);
            if (cam == null) return;
            if (_mudMaterial == null || _snowMaterial == null) return;

            int mudCount = 0, snowCount = 0;
            for (int i = 0; i < _particles.Length; i++)
            {
                var p = _particles[i];
                if (!p.Alive) continue;
                float t = p.Age / Mathf.Max(0.01f, p.Life);
                float scale = p.Size * (1f + t * 1.6f);
                var toCamera = p.Position - cam.transform.position;
                if (toCamera.sqrMagnitude < 0.0001f) continue;
                var rotation = Quaternion.LookRotation(toCamera.normalized, Vector3.up);
                var matrix = Matrix4x4.TRS(p.Position, rotation, new Vector3(scale, scale, 1f));
                if (p.Snow)
                {
                    if (snowCount < _snowChunk.Length) _snowChunk[snowCount++] = matrix;
                }
                else if (mudCount < _mudChunk.Length)
                {
                    _mudChunk[mudCount++] = matrix;
                }
            }

            // Defensive guard (same shape as WeatherStreaksView): a material that lost
            // instancing must skip the batch and say so, never throw inside a frame.
            if (mudCount > 0 && InstancingReady(_mudMaterial, "mud"))
                Graphics.DrawMeshInstanced(_mesh, 0, _mudMaterial, _mudChunk, mudCount,
                    null, ShadowCastingMode.Off, false, gameObject.layer, cam);
            if (snowCount > 0 && InstancingReady(_snowMaterial, "snow"))
                Graphics.DrawMeshInstanced(_mesh, 0, _snowMaterial, _snowChunk, snowCount,
                    null, ShadowCastingMode.Off, false, gameObject.layer, cam);
        }

        /// <summary>Last reason the spray batch could not be drawn (empty when it drew).</summary>
        public string LastNote { get; private set; } = string.Empty;

        bool InstancingReady(Material material, string which)
        {
            if (material != null && material.enableInstancing)
            {
                LastNote = string.Empty;
                return true;
            }
            LastNote = which + " spray material lost instancing";
            return false;
        }

        void OnDestroy()
        {
            if (_mudMaterial != null) Destroy(_mudMaterial);
            if (_snowMaterial != null) Destroy(_snowMaterial);
        }
    }
}
