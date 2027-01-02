using System.Collections.Generic;
using UnityEngine;
using Wayfinder.Core;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Phase G2: binds real 1K CC0 albedo/normal maps onto the ground materials, and — more importantly —
    /// refuses to touch a single renderer until a real file actually exists.
    ///
    /// Three rules make it safe to ship before any texture does:
    ///
    /// 1. **LEVEL gate.** Below <see cref="GroundTextureRules.FirstLevelThatMayBind"/> the binder restores every
    ///    renderer and stops. LEVEL 0 is the pixel-parity baseline, so a texture dropped into
    ///    <c>Resources/Textures/Ground/</c> cannot change a baseline capture.
    /// 2. **Never a shared material.** A rebind takes <c>renderer.material</c> (Unity's own instance) and edits
    ///    that. The shared asset stays untouched, so one renderer's texture can never leak into another's.
    /// 3. **Ownership.** The binder owns the material instances it creates and destroys exactly those. The
    ///    textures come from <see cref="GroundTextureCatalog"/> and belong to the build: they are never destroyed.
    ///
    /// A plain class, not a MonoBehaviour: the driver owns it, calls it on every LEVEL change, and disposes it in
    /// its own teardown. Nothing here allocates per frame — <see cref="Apply"/> only runs when the level moves.
    /// </summary>
    public sealed class GroundTextureBinder
    {
        public const string BaseMapProperty = "_BaseMap";
        public const string BumpMapProperty = "_BumpMap";
        public const string NormalKeyword = "_NORMALMAP";
        public const string BumpScaleProperty = "_BumpScale";
        public const string SmoothnessProperty = "_Smoothness";
        public const string MetallicProperty = "_Metallic";

        /// <summary>How wet the world is (0..1), set by the driver from the weather. Feeds the smoothness blend.</summary>
        public float Wetness01 { get; set; }

        /// <summary>Renderers wearing a real normal map after the last <see cref="Apply"/>, for the guard tests.</summary>
        public int NormalMappedRendererCount { get; private set; }

        struct Binding
        {
            public Renderer Renderer;
            public Material Original;
            public Material Instance;
            public bool Bound;
        }

        readonly List<Binding> _bindings = new List<Binding>();

        /// <summary>Renderers this binder has looked at (only ground materials are recorded).</summary>
        public int CapturedRendererCount => _bindings.Count;

        /// <summary>Renderers currently wearing a real texture set.</summary>
        public int BoundRendererCount { get; private set; }

        /// <summary>True when the last <see cref="Apply"/> left real textures bound.</summary>
        public bool Active { get; private set; }

        /// <summary>
        /// Materialises the renderer list once. Repeated calls are cheap and idempotent: a renderer already
        /// tracked by instance id is skipped, and non-ground materials are ignored entirely.
        /// </summary>
        public void Capture(IReadOnlyList<Renderer> renderers)
        {
            if (renderers == null) return;
            for (int i = 0; i < renderers.Count; i++)
            {
                var renderer = renderers[i];
                if (renderer == null) continue;
                var shared = renderer.sharedMaterial;
                // A streamed chunk's material is named `dirt_trail_128x128`, not `dirt_trail`; BaseMaterialId is
                // what makes the eight ground surfaces match at all (BUG 5).
                if (shared == null || GroundTextureRules.BaseMaterialId(shared.name) == null) continue;
                if (IndexOf(renderer) >= 0) continue;
                _bindings.Add(new Binding { Renderer = renderer, Original = shared });
            }
        }

        /// <summary>
        /// True when the binder is tracking at least one renderer. A streamed world has no chunk renderers at the
        /// first apply, so the driver recaptures as chunks arrive; this is how it knows there is work to do.
        /// </summary>
        public bool HasBindings => _bindings.Count > 0;

        /// <summary>Drops renderers Unity has destroyed, so a streamed world does not leak binding slots.</summary>
        public void Prune()
        {
            for (int i = _bindings.Count - 1; i >= 0; i--)
            {
                if (_bindings[i].Renderer != null) continue;
                _bindings.RemoveAt(i);
            }
            BoundRendererCount = 0;
            for (int i = 0; i < _bindings.Count; i++)
                if (_bindings[i].Bound) BoundRendererCount++;
            Active = BoundRendererCount > 0;
        }

        int IndexOf(Renderer renderer)
        {
            for (int i = 0; i < _bindings.Count; i++)
                if (ReferenceEquals(_bindings[i].Renderer, renderer)) return i;
            return -1;
        }

        /// <summary>
        /// Applies the LEVEL contract: below LEVEL 2 everything is restored, above it every ground renderer whose
        /// material has at least one real map is rebound onto its own instance material.
        /// </summary>
        public void Apply(int fidelityLevel)
        {
            if (!GroundTextureRules.ShouldBindRealTextures(fidelityLevel))
            {
                Restore();
                return;
            }

            int bound = 0;
            for (int i = 0; i < _bindings.Count; i++)
            {
                var binding = _bindings[i];
                if (binding.Bound && binding.Instance != null)
                {
                    bound++;
                    continue;
                }
                if (binding.Renderer == null) continue;
                string materialId = GroundTextureRules.BaseMaterialId(
                    binding.Renderer.sharedMaterial != null ? binding.Renderer.sharedMaterial.name : null);
                if (materialId == null) continue;
                if (!GroundTextureCatalog.HasRealTexture(materialId)) continue;

                var albedo = GroundTextureCatalog.TryLoad(materialId, GroundTextureMap.Albedo, out _);
                var normal = GroundTextureCatalog.TryLoad(materialId, GroundTextureMap.Normal, out _);
                if (albedo == null && normal == null) continue;

                // renderer.material is Unity's own copy: the shared asset is never edited.
                var instance = binding.Renderer.material;
                if (instance == null) continue;
                if (albedo != null) instance.SetTexture(BaseMapProperty, albedo);
                if (normal != null)
                {
                    instance.SetTexture(BumpMapProperty, normal);
                    instance.EnableKeyword(NormalKeyword);
                    var definition = PbrCatalog.ById(materialId);
                    // A real map gets the physically-derived relief, not Unity's default 1.0: a 1K normal of packed
                    // snow (4 mm of relief) must not read as deep as gravel (12 mm).
                    if (definition != null && instance.HasProperty(BumpScaleProperty))
                        instance.SetFloat(BumpScaleProperty, SurfaceTextureRules.NormalStrengthFor(definition));
                    NormalMappedRendererCount++;
                }
                var surface = PbrCatalog.ById(materialId);
                if (surface != null)
                {
                    // URP Lit reads smoothness and metallic from the material: this is what makes wet gravel
                    // glisten, dry sand stay matte and ice reflect, with the same map on both.
                    if (instance.HasProperty(SmoothnessProperty))
                        instance.SetFloat(SmoothnessProperty, SurfaceTextureRules.SmoothnessFor(surface, Wetness01));
                    if (instance.HasProperty(MetallicProperty))
                        instance.SetFloat(MetallicProperty, SurfaceTextureRules.MetallicFor(surface));
                }
                binding.Instance = instance;
                binding.Bound = true;
                _bindings[i] = binding;
                bound++;
            }

            // A roughness set rides along on the same instance when a project ships one, because URP Lit reads
            // smoothness from _MetallicGlossMap rather than a separate roughness map — so nothing is bound here
            // and the generated packed map stays authoritative. The slot still exists so a future ground shader
            // has somewhere to put it.
            BoundRendererCount = bound;
            NormalMappedRendererCount = 0;
            for (int i = 0; i < _bindings.Count; i++)
            {
                var instance = _bindings[i].Instance;
                if (!_bindings[i].Bound || instance == null) continue;
                if (instance.HasProperty(BumpMapProperty) && instance.GetTexture(BumpMapProperty) != null)
                    NormalMappedRendererCount++;
            }
            Active = bound > 0;
        }

        /// <summary>Puts every renderer back on the material it had and frees only the instance we created.</summary>
        public void Restore()
        {
            for (int i = 0; i < _bindings.Count; i++)
            {
                var binding = _bindings[i];
                if (!binding.Bound) continue;
                if (binding.Renderer != null) binding.Renderer.sharedMaterial = binding.Original;
                if (binding.Instance != null) Object.Destroy(binding.Instance);
                binding.Instance = null;
                binding.Bound = false;
                _bindings[i] = binding;
            }
            BoundRendererCount = 0;
            NormalMappedRendererCount = 0;
            Active = false;
        }

        /// <summary>Teardown: restore, then forget the renderers so a reloaded scene starts clean.</summary>
        public void Dispose()
        {
            Restore();
            _bindings.Clear();
        }
    }
}
