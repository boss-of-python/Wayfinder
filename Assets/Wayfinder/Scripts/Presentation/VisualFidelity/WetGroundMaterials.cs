using System.Collections.Generic;
using UnityEngine;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Prompt 6 / LEVEL 5 wet ground (ISS-018): the engine half of
    /// <see cref="WetGroundApplication"/>.
    ///
    /// Stock URP Lit has no wetness input, so the mobile path re-tunes the ground
    /// materials the scene already uses: roughness falls toward the puddle value
    /// (which is what makes the realtime probe visible) and base colour darkens —
    /// never brightens. Every touched material's original smoothness and colour is
    /// captured the first time, so LEVEL 0-4 restores the scene exactly, which is
    /// the pixel-identical guarantee.
    ///
    /// Only materials on renderers the caller classifies as ground are touched;
    /// vehicles, props and emissives keep their values.
    /// </summary>
    public sealed class WetGroundMaterials
    {
        /// <summary>URP Lit smoothness property (1 = mirror).</summary>
        public const string SmoothnessProperty = "_Smoothness";
        /// <summary>URP Lit metallic property (wet ground stays dielectric).</summary>
        public const string MetallicProperty = "_Metallic";
        public const string BaseColorProperty = "_BaseColor";

        struct Original
        {
            public Material Material;
            public float Smoothness;
            public float Metallic;
            public Color BaseColour;
            public bool Valid;
        }

        readonly List<Original> _originals = new List<Original>();
        readonly Dictionary<int, int> _indexByMaterial = new Dictionary<int, int>();

        public int TouchedMaterialCount => _originals.Count;
        public bool WetApplied { get; private set; }

        /// <summary>Materialises the capture list once (idempotent).</summary>
        public void Capture(IReadOnlyList<Renderer> groundRenderers)
        {
            if (groundRenderers == null) return;
            for (int i = 0; i < groundRenderers.Count; i++)
            {
                var renderer = groundRenderers[i];
                if (renderer == null) continue;
                var material = renderer.sharedMaterial;
                if (material == null || !material.HasProperty(SmoothnessProperty)) continue;
                // A Wayfinder ground-shader surface reads _WayfinderWetness / _WayfinderWetDarken
                // directly; retuning its material as well would darken it twice.
                if (material.shader != null &&
                    material.shader.name == Wayfinder.Core.RuntimeShaderCatalog.GroundLit) continue;
                int id = material.GetInstanceID();
                if (_indexByMaterial.ContainsKey(id)) continue;
                _indexByMaterial[id] = _originals.Count;
                _originals.Add(new Original
                {
                    Material = material,
                    Smoothness = material.GetFloat(SmoothnessProperty),
                    Metallic = material.HasProperty(MetallicProperty) ? material.GetFloat(MetallicProperty) : 0f,
                    BaseColour = material.HasProperty(BaseColorProperty) ? material.GetColor(BaseColorProperty) : Color.white,
                    Valid = true
                });
            }
        }

        /// <summary>
        /// Applies (or restores) the wet look. Returns the global shader values the
        /// caller should publish, so driver and materials can never disagree.
        /// </summary>
        public void Apply(WetGroundApplication wet)
        {
            bool touchedAny = false;
            for (int i = 0; i < _originals.Count; i++)
            {
                var original = _originals[i];
                if (!original.Valid || original.Material == null) continue;
                touchedAny = true;
                if (!wet.Enabled)
                {
                    original.Material.SetFloat(SmoothnessProperty, original.Smoothness);
                    if (original.Material.HasProperty(MetallicProperty))
                        original.Material.SetFloat(MetallicProperty, original.Metallic);
                    if (original.Material.HasProperty(BaseColorProperty))
                        original.Material.SetColor(BaseColorProperty, original.BaseColour);
                    continue;
                }

                // Ground is damp everywhere once it has rained; the puddle value is
                // reached in the low spots by the terrain's own heightmask bake.
                float roughness = wet.RoughnessFor(WetGroundClass.Damp);
                original.Material.SetFloat(SmoothnessProperty, Mathf.Clamp01(1f - roughness));
                if (original.Material.HasProperty(MetallicProperty))
                    original.Material.SetFloat(MetallicProperty, 0f);
                if (original.Material.HasProperty(BaseColorProperty))
                {
                    float factor = wet.AlbedoFactorFor(WetGroundClass.Damp);
                    var c = original.BaseColour;
                    original.Material.SetColor(BaseColorProperty,
                        new Color(c.r * factor, c.g * factor, c.b * factor, c.a));
                }
            }
            WetApplied = wet.Enabled && touchedAny;
        }

        /// <summary>Restores every captured original (used by the capture command
        /// when it returns a scene to its pre-capture state).</summary>
        public void RestoreAll()
        {
            for (int i = 0; i < _originals.Count; i++)
            {
                var original = _originals[i];
                if (!original.Valid || original.Material == null) continue;
                original.Material.SetFloat(SmoothnessProperty, original.Smoothness);
                if (original.Material.HasProperty(MetallicProperty))
                    original.Material.SetFloat(MetallicProperty, original.Metallic);
                if (original.Material.HasProperty(BaseColorProperty))
                    original.Material.SetColor(BaseColorProperty, original.BaseColour);
            }
            WetApplied = false;
        }
    }
}
