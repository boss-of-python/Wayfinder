using System;
using System.Collections.Generic;
using UnityEngine;
using Wayfinder.Core;
using Wayfinder.Simulation;
using Wayfinder.World;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Phase H3, part A: swaps every <see cref="WaterVolume"/> body onto <c>Wayfinder/Water</c> at LEVEL 5+ and
    /// publishes the globals the shader reads.
    ///
    /// The ladder's own rule is respected literally: the original material of each water renderer is captured before
    /// anything is replaced, and every capture is put back when the level drops below
    /// <see cref="WaterSurfaceRules.MinimumLevel"/>. LEVEL 0–4 keep the flat water they have always had.
    ///
    /// Only assignments are made, never mutations: one material instance is shared by all water bodies (a per-body
    /// instance would cost a material per ford), and the per-frame values arrive as <c>Shader.SetGlobal*</c> so no
    /// renderer is touched again after <see cref="Configure"/>.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(200)]
    public sealed class WaterSurfaceView : MonoBehaviour
    {
        public const string ShaderName = "Wayfinder/Water";
        /// <summary>Fallback when the project shader is missing: stock URP Unlit still renders the body.</summary>
        public const string FallbackShaderName = "Universal Render Pipeline/Unlit";

        [Header("References (auto-found when left empty)")]
        public VisualFidelityDriver driver;
        public VehicleController controller;

        [Header("State")]
        public VisualFidelityTier tier = VisualFidelityTier.High;
        public int levelOverride;

        public bool Active { get; private set; }
        public int WaterBodies { get; private set; }
        public WaterWakeState Wake { get; private set; }
        public WorldBiome ActiveBiome { get; private set; } = WorldBiome.Forest;
        /// <summary>Phase I4: wave chop from the wind (1 = the authored swell, 1.85 = a gale).</summary>
        public float ChopScale { get; set; } = 1f;
        public string LastNote { get; private set; } = "water idle";

        Renderer[] _renderers = Array.Empty<Renderer>();
        Material[] _original = Array.Empty<Material>();
        Material _material;
        float _wakeAge;
        float _time;

        static readonly int AbsorptionId = Shader.PropertyToID("_WayfinderWaterAbsorption");
        static readonly int SkyHorizonId = Shader.PropertyToID("_WayfinderSkyHorizon");
        static readonly int SkyZenithId = Shader.PropertyToID("_WayfinderSkyZenith");
        static readonly int WakePosId = Shader.PropertyToID("_WayfinderWakePos");
        static readonly int WakeStrengthId = Shader.PropertyToID("_WayfinderWakeStrength");
        static readonly int DepthId = Shader.PropertyToID("_WayfinderWaterDepth");
        static readonly int ShoreFoamId = Shader.PropertyToID("_WayfinderShoreFoam");
        static readonly int WaterTimeId = Shader.PropertyToID("_WayfinderWaterTime");
        /// <summary>Wind-driven wave amplitude multiplier read by <c>Wayfinder/Water</c> (Phase I4).</summary>
        public static readonly int ChopId = Shader.PropertyToID("_WayfinderWaterChop");

        void Awake()
        {
            if (driver == null) driver = FindFirstObjectByType<VisualFidelityDriver>();
            if (controller == null) controller = FindFirstObjectByType<VehicleController>();
        }

        /// <summary>Called by the driver on every level change.</summary>
        public void Configure(VisualFidelityProfile profile, VisualFidelityTier activeTier)
        {
            tier = activeTier;
            int level = levelOverride > 0 ? levelOverride : (profile != null ? profile.Level : 0);
            bool wanted = level >= WaterSurfaceRules.MinimumLevel && activeTier != VisualFidelityTier.BatteryLow;
            if (!wanted)
            {
                Restore();
                LastNote = "water off @ LEVEL " + level;
                return;
            }

            if (_material == null) BuildMaterial();
            if (_material == null)
            {
                Restore();
                LastNote = "water: " + ShaderName + " not found";
                return;
            }
            if (!Active) Capture();
            Active = true;
            LastNote = "water LEVEL " + level + " on " + WaterBodies + " body(ies)";
        }

        void BuildMaterial()
        {
            var shader = Shader.Find(ShaderName);
            if (shader == null) shader = Shader.Find(FallbackShaderName);
            if (shader == null) return;
            _material = new Material(shader) { name = "WayfinderWater" };
            _material.enableInstancing = true;
        }

        /// <summary>Finds every water body once and remembers what it was wearing.</summary>
        void Capture()
        {
            var volumes = FindObjectsByType<WaterVolume>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            var renderers = new List<Renderer>(volumes.Length);
            var originals = new List<Material>(volumes.Length);
            for (int i = 0; i < volumes.Length; i++)
            {
                var volume = volumes[i];
                if (volume == null) continue;
                var renderer = volume.GetComponent<Renderer>();
                if (renderer == null) renderer = volume.GetComponentInChildren<Renderer>();
                if (renderer == null) continue;
                renderers.Add(renderer);
                originals.Add(renderer.sharedMaterial);
                renderer.sharedMaterial = _material;
            }
            _renderers = renderers.ToArray();
            _original = originals.ToArray();
            WaterBodies = _renderers.Length;
        }

        void Restore()
        {
            if (!Active) return;
            for (int i = 0; i < _renderers.Length; i++)
                if (_renderers[i] != null) _renderers[i].sharedMaterial = _original[i];
            _renderers = Array.Empty<Renderer>();
            _original = Array.Empty<Material>();
            WaterBodies = 0;
            Active = false;
            Wake = default;
            _wakeAge = 0f;
            Shader.SetGlobalFloat(WakeStrengthId, 0f);
        }

        void LateUpdate()
        {
            if (!Active) return;
            float dt = Time.deltaTime;
            _time += dt;

            float depth = controller != null ? controller.WaterDepthMeters : 0f;
            var anchor = driver != null && driver.Camera != null
                ? driver.Camera.transform.position
                : transform.position;
            ActiveBiome = WorldHydrology.NearestBiome(anchor.x, anchor.z);
            var palette = WaterSurfaceRules.For(ActiveBiome);

            if (depth > 0.02f) _wakeAge = Math.Min(WaterSurfaceRules.WakeMaximumAgeSeconds, _wakeAge + dt);
            else _wakeAge = 0f;

            var origin = controller != null ? controller.transform.position : transform.position;
            float speedKph = controller != null ? controller.SpeedKph : 0f;
            Wake = WaterSurfaceRules.Wake(speedKph, depth, origin.x, origin.z, _wakeAge);

            Shader.SetGlobalVector(AbsorptionId, new Vector4(palette.Deep.R, palette.Deep.G, palette.Deep.B,
                palette.Absorption));
            var sky = driver != null ? driver.CurrentSky : null;
            var horizon = sky != null ? sky.HorizonColor : new LinearRgb(0.64f, 0.72f, 0.82f);
            Shader.SetGlobalColor(SkyHorizonId, new Color(horizon.R, horizon.G, horizon.B, 1f));
            // Phase I5: the grazing-angle reflection needs the dome's zenith too, or every lake turns the same
            // flat horizon grey no matter where the player looks.
            var zenith = sky != null ? sky.ZenithColor : new LinearRgb(0.30f, 0.46f, 0.72f);
            Shader.SetGlobalColor(SkyZenithId, new Color(zenith.R, zenith.G, zenith.B, 1f));
            Shader.SetGlobalVector(WakePosId, new Vector4(Wake.X, origin.y, Wake.Z, Wake.AgeSeconds));
            Shader.SetGlobalFloat(WakeStrengthId, Wake.Strength);
            Shader.SetGlobalFloat(DepthId, depth);
            Shader.SetGlobalFloat(ShoreFoamId, WaterSurfaceRules.ShoreFoam(depth, palette.FoamWidthMeters));
            Shader.SetGlobalFloat(WaterTimeId, _time);
            Shader.SetGlobalFloat(ChopId, Mathf.Max(0.05f, ChopScale));

            if (_material != null)
            {
                _material.SetColor("_ShallowColor", new Color(palette.Shallow.R, palette.Shallow.G, palette.Shallow.B, 1f));
                _material.SetColor("_DeepColor", new Color(palette.Deep.R, palette.Deep.G, palette.Deep.B, 1f));
                _material.SetFloat("_FoamWidth", palette.FoamWidthMeters);
            }
        }

        /// <summary>Capture hook: pins the scroll clock so a screenshot pair differs only by level.</summary>
        public void SetFrozenTime(float seconds) => _time = seconds;

        void OnDisable() => Restore();

        void OnDestroy()
        {
            Restore();
            if (_material != null)
            {
                Destroy(_material);
                _material = null;
            }
        }
    }
}
