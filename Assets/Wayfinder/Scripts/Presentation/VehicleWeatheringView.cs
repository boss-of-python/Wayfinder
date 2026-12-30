using UnityEngine;
using Wayfinder.Simulation;
using Wayfinder.World;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Puts the mud on the truck (Phase F3). The accumulation rules are engine-free
    /// (<see cref="VehicleWeatheringRules"/>); this class only writes a <see cref="MaterialPropertyBlock"/> per
    /// renderer, so no material asset is ever modified — a rig that repainted every other vehicle because it
    /// drove through a puddle would be a spectacular bug.
    ///
    /// The authored base colours are captured once, then blended toward the dirt tint; the block also drops
    /// smoothness, because mud is not glossy.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VehicleWeatheringView : MonoBehaviour
    {
        [Header("References (auto-found when left empty)")]
        public VehicleController controller;

        /// <summary>Supplied by the driver: true while the rig is parked in a garage, which washes it clean.</summary>
        public System.Func<bool> InGarageProvider;

        Renderer[] _renderers = System.Array.Empty<Renderer>();
        Color[] _baseColors = System.Array.Empty<Color>();
        float[] _baseSmoothness = System.Array.Empty<float>();
        MaterialPropertyBlock _block;
        VehicleWeathering _state;

        public float DirtLevel => _state.DirtLevel;

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
        static readonly int GlossinessId = Shader.PropertyToID("_Glossiness");

        void Awake()
        {
            if (controller == null) controller = GetComponentInParent<VehicleController>();
        }

        void Start()
        {
            Capture();
        }

        /// <summary>Captures the authored colours. Safe to call again after a repaint.</summary>
        public void Capture()
        {
            _renderers = GetComponentsInChildren<Renderer>(true);
            _baseColors = new Color[_renderers.Length];
            _baseSmoothness = new float[_renderers.Length];
            _block = new MaterialPropertyBlock();
            for (int i = 0; i < _renderers.Length; i++)
            {
                var material = _renderers[i].sharedMaterial;
                if (material == null) continue;
                _baseColors[i] = material.HasProperty(BaseColorId)
                    ? material.GetColor(BaseColorId)
                    : material.HasProperty(ColorId) ? material.GetColor(ColorId) : Color.white;
                _baseSmoothness[i] = material.HasProperty(SmoothnessId)
                    ? material.GetFloat(SmoothnessId)
                    : material.HasProperty(GlossinessId) ? material.GetFloat(GlossinessId) : 0.5f;
            }
        }

        void Update()
        {
            if (controller == null || _block == null) return;
            if (_renderers.Length == 0) Capture();
            if (_renderers.Length == 0) return;

            var position = controller.transform.position;
            var biome = WorldHydrology.NearestBiome(position.x, position.z);
            bool inGarage = InGarageProvider != null && InGarageProvider();

            VehicleWeatheringRules.Step(ref _state, biome, controller.CurrentSurface,
                controller.SpeedMetersPerSecond, controller.WaterDepthMeters, inGarage, Time.deltaTime);
            Apply();
        }

        void Apply()
        {
            float strength = VehicleWeatheringRules.TintStrengthFor(_state);
            float roughness = VehicleWeatheringRules.RoughnessFor(_state);
            var tint = new Color(_state.Red, _state.Green, _state.Blue);
            for (int i = 0; i < _renderers.Length; i++)
            {
                var renderer = _renderers[i];
                if (renderer == null) continue;
                renderer.GetPropertyBlock(_block);
                Color blended = Color.Lerp(_baseColors[i], tint, strength);
                _block.SetColor(BaseColorId, blended);
                _block.SetColor(ColorId, blended);
                float smoothness = Mathf.Clamp01(_baseSmoothness[i] - roughness);
                _block.SetFloat(SmoothnessId, smoothness);
                _block.SetFloat(GlossinessId, smoothness);
                renderer.SetPropertyBlock(_block);
            }
        }

        /// <summary>Washes the rig immediately (garage service, or a test).</summary>
        public void Wash()
        {
            _state = default(VehicleWeathering);
            if (_block != null && _renderers.Length > 0) Apply();
        }
    }
}
