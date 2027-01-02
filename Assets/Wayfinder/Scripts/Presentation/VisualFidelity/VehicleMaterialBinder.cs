using UnityEngine;
using Wayfinder.Simulation;
using Wayfinder.World;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Phase I2, part B: puts the authored material families on the rig at LEVEL 3+.
    ///
    /// <para>
    /// <see cref="VehicleMaterialRules"/> decides everything — which renderer is paint, rubber, glass or steel,
    /// and what metallic/smoothness/albedo that family has at the current dirt and wetness. This class only
    /// writes the numbers through a <see cref="MaterialPropertyBlock"/>, so no material asset is ever modified
    /// (a repaint that followed every vehicle into the next scene would be the classic bug). Dirt comes from
    /// <see cref="VehicleWeatheringRules"/> — the same state the existing weathering view uses — and wetness
    /// from the living climate, so a truck that has just crossed the ford is glossy and dark until it dries.
    /// </para>
    /// <para>
    /// LEVEL 0–2 are untouched: the gate is <see cref="VehicleMaterialRules.BindAtLevel"/>, and on the way down
    /// the binder restores every captured value it ever wrote.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(227)]
    public sealed class VehicleMaterialBinder : MonoBehaviour
    {
        public VehicleController controller;
        public VisualFidelityDriver driver;
        public VehicleWeatheringView weathering;
        public int levelOverride;
        /// <summary>Diagnostics: how many renderers the binder is driving.</summary>
        public int BoundCount { get; private set; }
        public float Wetness01 { get; private set; }
        public string LastNote { get; private set; } = "materials idle";

        Renderer[] _renderers = System.Array.Empty<Renderer>();
        VehicleSurfaceClass[] _classes = System.Array.Empty<VehicleSurfaceClass>();
        Color[] _baseColors = System.Array.Empty<Color>();
        float[] _baseMetallic = System.Array.Empty<float>();
        float[] _baseSmoothness = System.Array.Empty<float>();
        MaterialPropertyBlock _block;
        bool _captured;
        bool _applied;

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly int MetallicId = Shader.PropertyToID("_Metallic");
        static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
        static readonly int GlossinessId = Shader.PropertyToID("_Glossiness");

        void Awake()
        {
            if (controller == null) controller = GetComponentInParent<VehicleController>();
            if (driver == null) driver = FindFirstObjectByType<VisualFidelityDriver>();
            if (weathering == null) weathering = GetComponentInParent<VehicleWeatheringView>();
            if (weathering == null && controller != null) weathering = controller.GetComponent<VehicleWeatheringView>();
        }

        void Start() => Capture();

        /// <summary>Captures the authored materials once. Safe to call again after a repaint or a model swap.</summary>
        public void Capture()
        {
            var root = controller != null ? controller.transform : transform;
            _renderers = root.GetComponentsInChildren<Renderer>(true);
            _classes = new VehicleSurfaceClass[_renderers.Length];
            _baseColors = new Color[_renderers.Length];
            _baseMetallic = new float[_renderers.Length];
            _baseSmoothness = new float[_renderers.Length];
            _block = new MaterialPropertyBlock();
            for (int i = 0; i < _renderers.Length; i++)
            {
                var renderer = _renderers[i];
                var material = renderer != null ? renderer.sharedMaterial : null;
                if (material == null)
                {
                    _classes[i] = VehicleSurfaceClass.Untouched;
                    continue;
                }
                _classes[i] = VehicleMaterialRules.Classify(renderer.gameObject.name);
                _baseColors[i] = material.HasProperty(BaseColorId)
                    ? material.GetColor(BaseColorId)
                    : material.HasProperty(ColorId) ? material.GetColor(ColorId) : Color.white;
                _baseMetallic[i] = material.HasProperty(MetallicId) ? material.GetFloat(MetallicId) : 0f;
                _baseSmoothness[i] = material.HasProperty(SmoothnessId)
                    ? material.GetFloat(SmoothnessId)
                    : material.HasProperty(GlossinessId) ? material.GetFloat(GlossinessId) : 0.5f;
            }
            _captured = true;
            BoundCount = 0;
        }

        void Update()
        {
            int level = levelOverride > 0
                ? levelOverride
                : (driver != null ? driver.EffectiveLevel : (levelOverride));
            if (!VehicleMaterialRules.BindAtLevel(level))
            {
                if (_applied) Restore();
                return;
            }
            if (!_captured || _renderers.Length == 0) Capture();
            if (_renderers.Length == 0) return;

            float dt = Time.deltaTime;
            float rain = 0f;
            var climate = driver != null ? driver.ClimateNow : null;
            if (climate.HasValue) rain = climate.Value.PrecipitationIntensity01;
            float depth = controller != null ? controller.WaterDepthMeters : 0f;
            Wetness01 = VehicleMaterialRules.WetnessStep(Wetness01, rain, depth, dt);

            float dirt = weathering != null
                ? VehicleMaterialRules.Dirt01(new VehicleWeathering { DirtLevel = weathering.DirtLevel })
                : 0f;

            Apply(dirt, Wetness01);
            LastNote = "materials damp " + Wetness01.ToString("0.00") + " dirt " + dirt.ToString("0.00");
        }

        void Apply(float dirt, float wetness)
        {
            if (_block == null) _block = new MaterialPropertyBlock();
            int bound = 0;
            for (int i = 0; i < _renderers.Length; i++)
            {
                var renderer = _renderers[i];
                if (renderer == null) continue;
                var surfaceClass = _classes[i];
                if (surfaceClass == VehicleSurfaceClass.Untouched) continue;
                var sample = VehicleMaterialRules.Sample(surfaceClass, dirt, wetness);
                renderer.GetPropertyBlock(_block);
                VehicleMaterialBlockWriter.Apply(renderer, _block, sample, _baseColors[i]);
                bound++;
            }
            BoundCount = bound;
            _applied = true;
        }

        /// <summary>Puts every captured value back: what LEVEL 0–2 and the pool teardown both need.</summary>
        public void Restore()
        {
            if (_block == null) _block = new MaterialPropertyBlock();
            for (int i = 0; i < _renderers.Length; i++)
            {
                var renderer = _renderers[i];
                if (renderer == null) continue;
                renderer.GetPropertyBlock(_block);
                _block.SetColor(BaseColorId, _baseColors[i]);
                _block.SetColor(ColorId, _baseColors[i]);
                _block.SetFloat(MetallicId, _baseMetallic[i]);
                _block.SetFloat(SmoothnessId, _baseSmoothness[i]);
                _block.SetFloat(GlossinessId, _baseSmoothness[i]);
                renderer.SetPropertyBlock(_block);
            }
            BoundCount = 0;
            Wetness01 = 0f;
            _applied = false;
            LastNote = "materials restored";
        }

        void OnDisable() => Restore();
    }

    /// <summary>
    /// The property-block write, kept in one place so the binder's rule (never touch a shared material) is
    /// also literally true at the call site.
    /// </summary>
    internal static class VehicleMaterialBlockWriter
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly int MetallicId = Shader.PropertyToID("_Metallic");
        static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
        static readonly int GlossinessId = Shader.PropertyToID("_Glossiness");

        internal static void Apply(Renderer renderer, MaterialPropertyBlock block, in VehicleSurfaceSample sample,
            Color baseColour)
        {
            float albedo = VehicleMaterialRules.AlbedoMultiplier(sample);
            var colour = new Color(baseColour.r * albedo, baseColour.g * albedo, baseColour.b * albedo, baseColour.a);
            block.SetColor(BaseColorId, colour);
            block.SetColor(ColorId, colour);
            block.SetFloat(MetallicId, sample.Metallic);
            block.SetFloat(SmoothnessId, sample.Smoothness);
            block.SetFloat(GlossinessId, sample.Smoothness);
            renderer.SetPropertyBlock(block);
        }
    }
}
