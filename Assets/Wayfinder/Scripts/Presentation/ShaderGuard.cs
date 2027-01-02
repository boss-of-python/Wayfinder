using System.Collections.Generic;
using UnityEngine;
using Wayfinder.Core;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// The last line of defence against the magenta screen.
    ///
    /// A player build draws a shader that is **missing** (stripped by the build because no material or Resources
    /// entry referenced it) or **unsupported** (it failed to compile for the device's graphics API) as an
    /// unmissable magenta surface. Both failures are silent in the editor and loud on a phone, which is exactly
    /// the report that came back from the Moto G45: trees and ground painted magenta while the editor looked
    /// correct.
    ///
    /// Two rules, and nothing else, keep the picture honest:
    ///
    /// 1. **Resolve, never assume.** <see cref="Resolve"/> rejects a shader the device cannot run, so a caller that
    ///    creates a material at run time always ends up with something drawable — the Wayfinder shader when it is
    ///    there, stock URP Lit when it is not.
    /// 2. **Repair once, at start-up.** <see cref="RepairScene"/> walks the scene's renderers, finds any whose
    ///    shader is unusable — or, on an Android player, any that still uses a Wayfinder lit shader a device GPU is
    ///    not trusted to compile (<see cref="ShaderPolicy"/>, BUG 3's magenta trees) — and swaps *that renderer's
    ///    own material instance* onto URP Lit, with GPU instancing on so the instanced batches still draw. Nothing
    ///    shared is ever edited, and nothing is repaired twice. Every driver calls it in <c>Start</c>: the proving
    ///    ground used to skip the audit entirely, which is why the first thing a phone photographed was magenta.
    ///
    /// Engine-free in spirit: no state beyond a counter and a small set, no per-frame work, no allocation in a
    /// normal frame. The headless stubs cannot resolve a shader (<c>Shader.Find</c> throws there), so the rules
    /// that matter — which names are pinned, which fallback is used, that a broken shader is always replaced — are
    /// proved by reading this file and <see cref="RuntimeShaderCatalog"/> in the guard tests.
    /// </summary>
    public static class ShaderGuard
    {
        /// <summary>Property the instanced-lit path reads; set so a fallback batch still varies per instance.</summary>
        public const string InstanceTintProperty = "_InstanceTint";

        /// <summary>Renderers whose unusable shader has already been replaced this session.</summary>
        static readonly HashSet<int> Repaired = new HashSet<int>();

        /// <summary>How many renderers have been moved onto the fallback shader since the scene loaded.</summary>
        public static int RepairedCount { get; private set; }

        /// <summary>True when a shader exists *and* the active graphics device can actually run it.</summary>
        public static bool IsUsable(Shader shader) => shader != null && shader.isSupported;

        /// <summary>
        /// The shader for a name, or the fallback when the name is missing or unsupported. Returns null only when
        /// the fallback is unusable too, which a URP project cannot be.
        /// </summary>
        public static Shader Resolve(string shaderName, string fallbackName = RuntimeShaderCatalog.UrpLit)
        {
            Shader shader = IsUsableName(shaderName) ? Shader.Find(shaderName) : null;
            if (IsUsable(shader)) return shader;
            if (string.IsNullOrEmpty(fallbackName) || fallbackName == shaderName) return null;
            Shader fallback = IsUsableName(fallbackName) ? Shader.Find(fallbackName) : null;
            return IsUsable(fallback) ? fallback : null;
        }

        static bool IsUsableName(string shaderName) => !string.IsNullOrEmpty(shaderName);

        /// <summary>
        /// The two lit shaders this guard resolves are pinned in the build by name — <c>RuntimeShaderCatalog.InstancedLit</c>
        /// and <c>RuntimeShaderCatalog.GroundLit</c> — so <c>Shader.Find</c> can find them on a device at all (KI-060).
        /// <see cref="ShaderPolicy"/> decides which name a platform is allowed to use; this class only resolves it and
        /// falls back to <c>RuntimeShaderCatalog.UrpLit</c>.
        /// </summary>
        /// <summary>True when this build must use stock URP Lit for every lit surface (an Android player).</summary>
        public static bool PreferStockLit =>
            ShaderPolicy.PreferStockLit(Application.isEditor, Application.platform == RuntimePlatform.Android);

        /// <summary>
        /// The instanced-lit shader. On an Android player this is stock URP Lit, full stop (BUG 3: the custom
        /// instanced shader compiled in the editor, failed on the Moto G45's GPU, and every tree and rock was
        /// magenta). Elsewhere it is the Wayfinder instanced shader, with URP Lit as the runtime fallback.
        /// </summary>
        public static Shader ResolveInstancedLit() =>
            Resolve(ShaderPolicy.InstancedLitName(PreferStockLit), RuntimeShaderCatalog.UrpLit);

        /// <summary>The ground shader: stock URP Lit on Android, the Wayfinder ground shader elsewhere.</summary>
        public static Shader ResolveGroundLit() =>
            Resolve(ShaderPolicy.GroundLitName(PreferStockLit), RuntimeShaderCatalog.UrpLit);

        /// <summary>
        /// An instanced lit material for a runtime batch: the Wayfinder instanced shader when it resolves, URP Lit
        /// otherwise. Always <c>enableInstancing = true</c>, because <c>DrawMeshInstanced</c> on a material without
        /// it draws nothing at all and logs once per frame.
        /// </summary>
        public static Material CreateInstanced(string materialName, Color colour, float smoothness)
        {
            Shader shader = ResolveInstancedLit();
            if (shader == null) return null;
            var material = new Material(shader) { name = materialName, enableInstancing = true };
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", colour);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", 0f);
            if (material.HasProperty(InstanceTintProperty))
                material.SetVector(InstanceTintProperty, new Vector4(1f, 1f, 1f, 1f));
            return material;
        }

        /// <summary>
        /// True when a renderer's material will draw rather than glare magenta. A renderer with no material at all
        /// is not a shader fault, so it reports true and is left alone.
        /// </summary>
        public static bool DrawsCleanly(Renderer renderer)
        {
            if (renderer == null) return true;
            var shared = renderer.sharedMaterial;
            if (shared == null) return true;
            return IsUsable(shared.shader);
        }

        /// <summary>
        /// True when this renderer has to be moved onto the fallback: its shader is missing/unsupported, or the
        /// platform must not use that shader at all (a Wayfinder lit shader on an Android player).
        /// </summary>
        public static bool NeedsRepair(Renderer renderer) =>
            renderer != null && NeedsRepair(renderer.sharedMaterial);

        /// <summary>Material-level form of <see cref="NeedsRepair(Renderer)"/>.</summary>
        public static bool NeedsRepair(Material material)
        {
            if (material == null) return false;
            if (!IsUsable(material.shader)) return true;
            return PreferStockLit && ShaderPolicy.IsWayfinderLitShader(material.shader.name);
        }

        /// <summary>
        /// Swaps one renderer's unusable shader onto URP Lit, once. Takes the renderer's *own* instance
        /// (<c>renderer.material</c>), so a shared asset is never edited and no material is created or leaked here.
        /// </summary>
        public static bool Repair(Renderer renderer, string fallbackName = RuntimeShaderCatalog.UrpLit)
        {
            if (renderer == null) return false;
            var shared = renderer.sharedMaterial;
            if (shared == null || !NeedsRepair(renderer)) return false;
            if (!Repaired.Add(renderer.GetInstanceID())) return false;
            Shader fallback = IsUsableName(fallbackName) ? Shader.Find(fallbackName) : null;
            if (!IsUsable(fallback)) return false;
            var instance = renderer.material;
            if (instance == null) return false;
            instance.shader = fallback;
            // A fallback that cannot instance would silently drop every instanced batch it is asked to draw.
            instance.enableInstancing = true;
            if (instance.HasProperty(InstanceTintProperty))
                instance.SetVector(InstanceTintProperty, new Vector4(1f, 1f, 1f, 1f));
            RepairedCount++;
            return true;
        }

        /// <summary>
        /// The start-up audit: repairs every renderer whose shader cannot draw and returns how many were repaired.
        /// <paramref name="sampled"/> is the renderer list the caller already found (one scan at start-up, never
        /// per frame). A single warning names the shaders involved, because a device log is the only place this
        /// failure is ever visible.
        /// </summary>
        public static int RepairAll(IReadOnlyList<Renderer> sampled, string fallbackName = RuntimeShaderCatalog.UrpLit)
        {
            if (sampled == null) return 0;
            int repaired = 0;
            for (int i = 0; i < sampled.Count; i++)
                if (Repair(sampled[i], fallbackName)) repaired++;
            if (repaired > 0)
                Debug.LogWarning("[Wayfinder] " + repaired + " material(s) could not draw on this device " +
                                 "(shader missing or unsupported) and were moved to " + fallbackName + ".");
            return repaired;
        }

        /// <summary>
        /// The start-up audit every driver can call without preparing a renderer list: collects the live renderers
        /// once and hands them to <see cref="RepairAll"/>. Used by the proving ground, the vertical slice and the
        /// visual-fidelity driver, so no scene can ship without the magenta check (BUG 3).
        /// </summary>
        public static int RepairScene(string fallbackName = RuntimeShaderCatalog.UrpLit)
        {
            var renderers = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            if (renderers == null || renderers.Length == 0) return 0;
            RepairedList.Clear();
            for (int i = 0; i < renderers.Length; i++) RepairedList.Add(renderers[i]);
            int repaired = RepairAll(RepairedList, fallbackName);
            RepairedList.Clear();
            return repaired;
        }

        /// <summary>Scratch list for <see cref="RepairScene"/>, reused so the audit allocates once per scene.</summary>
        static readonly List<Renderer> RepairedList = new List<Renderer>(256);

        /// <summary>Human-readable name for a shader, for a device log line. Never throws.</summary>
        public static string Describe(Shader shader)
        {
            if (shader == null) return "<none>";
            string name = shader.name;
            return IsUsable(shader) ? name : name + " (unsupported)";
        }
    }
}
