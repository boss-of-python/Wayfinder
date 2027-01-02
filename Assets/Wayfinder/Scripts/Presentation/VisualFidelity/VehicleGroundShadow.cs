using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Prompt 5 / LEVEL 4 soft contact shadow under a vehicle chassis (KI-055).
    ///
    /// A single unlit quad hugs the ground beneath the chassis and fades with the
    /// same rules the engine-free <see cref="AmbientOcclusionSettings"/> asserts:
    /// full strength when the body sits on the ground, gone when it is airborne,
    /// softened (never erased) when the suspension is articulating over uneven
    /// terrain. It follows the terrain height under the chassis, so a crest does
    /// not show a floating decal.
    ///
    /// The quad has no collider and lives on a child transform, so it cannot
    /// affect physics, placement or the camera.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VehicleGroundShadow : MonoBehaviour
    {
        /// <summary>Vertical offset above the ground so the quad never z-fights.</summary>
        public const float SurfaceOffsetMeters = 0.03f;
        /// <summary>Down-cast length used to find the ground under the chassis.</summary>
        public const float ProbeDistanceMeters = 6f;
        /// <summary>Gap at which the shadow reaches full opacity (metres).</summary>
        public const float ReferenceGapMeters = 0.35f;

        [Header("References (auto-found when left empty)")]
        public VisualFidelityDriver driver;
        public WheelCollider[] wheels;
        public LayerMask groundMask = ~0;

        public float CurrentOpacity { get; private set; }
        public float CurrentGapMeters { get; private set; }

        AmbientOcclusionSettings _settings;
        GameObject _quad;
        Renderer _renderer;
        Material _material;
        WheelCollider[] _wheels = Array.Empty<WheelCollider>();
        Color _baseColour = new Color(0.02f, 0.025f, 0.03f, 0.62f);

        void Awake()
        {
            if (driver == null) driver = FindFirstObjectByType<VisualFidelityDriver>();
            _wheels = wheels != null && wheels.Length > 0
                ? wheels
                : GetComponentsInChildren<WheelCollider>(true);
            BuildQuad();
        }

        void BuildQuad()
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader == null)
            {
                Debug.LogWarning("[Wayfinder] No unlit shader for the contact shadow; LEVEL 4 keeps SSAO only.");
                return;
            }
            _quad = new GameObject("ContactShadow");
            _quad.transform.SetParent(transform, false);
            _quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var filter = _quad.AddComponent<MeshFilter>();
            filter.sharedMesh = VisualMeshFactory.UnitQuad();
            var renderer = _quad.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            _material = new Material(shader) { name = "WayfinderContactShadow" };
            _material.SetColor("_BaseColor", _baseColour);
            _material.SetFloat("_Surface", 1f);
            _material.SetFloat("_Blend", 0f);
            _material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            _material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            _material.SetFloat("_ZWrite", 0f);
            _material.SetOverrideTag("RenderType", "Transparent");
            _material.renderQueue = (int)RenderQueue.Transparent;
            renderer.sharedMaterial = _material;
            _renderer = renderer;
        }

        /// <summary>Called by the driver whenever the level changes.</summary>
        public void Apply(AmbientOcclusionSettings settings)
        {
            _settings = settings;
            if (_quad == null) return;
            _quad.SetActive(settings.Enabled);
        }

        void LateUpdate()
        {
            if (_quad == null || !_settings.Enabled) return;

            // Ground under the chassis: a 6 m down-cast is enough for a crest and
            // cheap enough for four vehicles per frame.
            if (!Physics.Raycast(transform.position + Vector3.up * 0.5f, Vector3.down,
                    out RaycastHit hit, ProbeDistanceMeters, groundMask))
            {
                CurrentOpacity = 0f;
                _renderer.enabled = false;
                return;
            }

            CurrentGapMeters = Mathf.Max(0f, hit.distance - 0.5f);
            CurrentOpacity = _settings.ContactShadowOpacity(CurrentGapMeters, WheelArticulation());

            _renderer.enabled = CurrentOpacity > 0.002f;
            if (!_renderer.enabled) return;

            float radius = _settings.ContactShadowRadiusMeters;
            // Phase I5: the shadow lies *on the slope*, not on the horizontal plane. The quad's +Z is its normal,
            // so aiming it along the hit normal and its +Y along the rig's forward projected into that plane
            // keeps the decal flat against a hillside — no gap under the uphill tyres, no clipping on the crest.
            Vector3 up = hit.normal.sqrMagnitude > 0.0001f ? hit.normal.normalized : Vector3.up;
            Vector3 forward = Vector3.ProjectOnPlane(transform.forward, up);
            if (forward.sqrMagnitude < 0.0001f) forward = Vector3.ProjectOnPlane(transform.up, up);
            if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
            _quad.transform.position = hit.point + up * SurfaceOffsetMeters;
            _quad.transform.rotation = Quaternion.LookRotation(up, forward.normalized);
            // Slightly longer than it is wide: a chassis throws a longer shadow than it does a wide one.
            _quad.transform.localScale = new Vector3(radius * 2f, radius * 2.4f, 1f);
            _material.SetColor("_BaseColor",
                new Color(_baseColour.r, _baseColour.g, _baseColour.b, _baseColour.a * CurrentOpacity));
        }

        /// <summary>Maximum wheel-to-wheel ground height difference under the rig,
        /// clamped to the range the shadow cares about (0 .. 2× reference gap).</summary>
        float WheelArticulation()
        {
            float min = float.MaxValue, max = float.MinValue;
            int hits = 0;
            for (int i = 0; i < _wheels.Length; i++)
            {
                var wheel = _wheels[i];
                if (wheel == null) continue;
                if (!Physics.Raycast(wheel.transform.position, Vector3.down, out RaycastHit hit,
                        ProbeDistanceMeters, groundMask))
                    continue;
                min = Mathf.Min(min, hit.point.y);
                max = Mathf.Max(max, hit.point.y);
                hits++;
            }
            if (hits < 2) return 0f;
            return Mathf.Clamp(max - min, 0f, ReferenceGapMeters * 2f);
        }

        void OnDestroy()
        {
            if (_material != null) Destroy(_material);
        }
    }
}
