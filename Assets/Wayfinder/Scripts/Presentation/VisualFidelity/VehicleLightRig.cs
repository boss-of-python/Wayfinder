using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Prompt 7 / LEVEL 6 vehicle lights (ISS-019): HDR emissive headlight and tail
    /// light quads plus two forward spot lights, switched on with
    /// <see cref="VisualFeature.EmissiveAndBloom"/> and off below it.
    ///
    /// HDR emissive colours above 1.0 are what feed the tight+wide bloom, so the
    /// rig publishes <see cref="DynamicLightRules.CanonicalLampEmissive"/> and
    /// <see cref="DynamicLightRules.CanonicalTailLightEmissive"/> rather than new
    /// magic numbers. The spots are non-shadowing and short-range by design: a
    /// phone cannot afford four shadow-casting spots, and the LEVEL 7 cones do the
    /// volumetric half of the look.
    ///
    /// Colliders, rigidbody and wheel setup are never touched — this only adds
    /// child visuals and non-physical lights.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VehicleLightRig : MonoBehaviour
    {
        public const float HeadlightRangeMeters = 34f;
        public const float HeadlightAngleDegrees = 42f;
        public const float HeadlightSpotIntensity = 6.5f;
        public const float TailQuadWidthMeters = 0.26f;
        public const float TailQuadHeightMeters = 0.12f;

        /// <summary>Nominal chassis for the Scout/Mule/Lynx/Atlas rigs (metres).</summary>
        public Vector3 headlightOffset = new Vector3(0f, 0.62f, 1.9f);
        public Vector3 tailLightOffset = new Vector3(0f, 0.78f, -1.85f);

        public bool lightsActive;

        public Light[] Headlights { get; private set; } = Array.Empty<Light>();
        public Renderer[] EmissiveQuads { get; private set; } = Array.Empty<Renderer>();

        Material _headlightMaterial;
        Material _tailMaterial;
        bool _built;

        void Awake()
        {
            Build();
        }

        void Build()
        {
            if (_built) return;
            _built = true;
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
            {
                Debug.LogWarning("[Wayfinder] URP Unlit missing; vehicle emissives stay off (LEVEL 6 needs them).");
                return;
            }

            // HDR emissive quads: the colour is multiplied out of range so bloom at
            // LEVEL 6 has something to pick up. Linear colour space is assumed, as
            // ProjectSetup configures it.
            _headlightMaterial = EmissiveMaterial(shader, "WayfinderHeadlight",
                new Color(1f, 0.94f, 0.82f) * DynamicLightRules.CanonicalLampEmissive);
            _tailMaterial = EmissiveMaterial(shader, "WayfinderTailLight",
                new Color(0.95f, 0.12f, 0.08f) * DynamicLightRules.CanonicalTailLightEmissive);

            EmissiveQuads = new[]
            {
                CreateQuad("Headlight L", new Vector3(-0.52f, 0f, 0f) + headlightOffset,
                    new Vector3(0.30f, 0.16f, 1f), _headlightMaterial),
                CreateQuad("Headlight R", new Vector3(0.52f, 0f, 0f) + headlightOffset,
                    new Vector3(0.30f, 0.16f, 1f), _headlightMaterial),
                CreateQuad("Tail L", new Vector3(-0.58f, 0f, 0f) + tailLightOffset,
                    new Vector3(TailQuadWidthMeters, TailQuadHeightMeters, 1f), _tailMaterial),
                CreateQuad("Tail R", new Vector3(0.58f, 0f, 0f) + tailLightOffset,
                    new Vector3(TailQuadWidthMeters, TailQuadHeightMeters, 1f), _tailMaterial)
            };

            Headlights = new[]
            {
                CreateSpot("Headlight Spot L", new Vector3(-0.52f, 0f, 0f) + headlightOffset),
                CreateSpot("Headlight Spot R", new Vector3(0.52f, 0f, 0f) + headlightOffset)
            };

            SetActive(false);
        }

        static Material EmissiveMaterial(Shader shader, string name, Color hdr)
        {
            var material = new Material(shader) { name = name };
            material.SetColor("_BaseColor", hdr);
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", hdr);
            material.SetFloat("_Surface", 0f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_ZWrite", 0f);
            material.SetFloat("_Cull", 0f);
            material.renderQueue = (int)RenderQueue.Transparent - 1;
            return material;
        }

        Renderer CreateQuad(string name, Vector3 localPosition, Vector3 scale, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPosition;
            go.transform.localScale = scale;
            var filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = VisualMeshFactory.UnitQuad();
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        Light CreateSpot(string name, Vector3 localPosition)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.identity;
            var light = go.AddComponent<Light>();
            light.type = LightType.Spot;
            light.spotAngle = HeadlightAngleDegrees;
            light.range = HeadlightRangeMeters;
            light.intensity = HeadlightSpotIntensity;
            light.color = new Color(1f, 0.95f, 0.86f);
            light.shadows = LightShadows.None;
            light.enabled = false;
            return light;
        }

        /// <summary>Called by the driver on every level change.</summary>
        public void SetActive(bool active)
        {
            lightsActive = active;
            for (int i = 0; i < Headlights.Length; i++)
                if (Headlights[i] != null) Headlights[i].enabled = active;
            for (int i = 0; i < EmissiveQuads.Length; i++)
                if (EmissiveQuads[i] != null) EmissiveQuads[i].enabled = active;
        }

        void OnDestroy()
        {
            if (_headlightMaterial != null) Destroy(_headlightMaterial);
            if (_tailMaterial != null) Destroy(_tailMaterial);
        }
    }
}
