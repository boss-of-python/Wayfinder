using System;

namespace Wayfinder.Core
{
    /// <summary>One map of a ground material set. Albedo is sRGB, normal and roughness are linear data.</summary>
    public enum GroundTextureMap
    {
        Albedo = 0,
        Normal = 1,
        Roughness = 2,
    }

    /// <summary>
    /// Phase G2: the naming rule for real 1K ground textures, and the single gate that keeps LEVEL 0 identical.
    ///
    /// A slot is <c>&lt;materialId&gt;_albedo</c> / <c>_normal</c> / <c>_roughness</c> under
    /// <c>Resources/Textures/Ground/</c>. The material ids are exactly
    /// <see cref="PbrGroundShaderRules.GroundSurfaceIds"/> — the eight surfaces the ground shader covers — so a
    /// texture can never be dropped next to a wall or a wheel and quietly change it.
    ///
    /// Engine-free on purpose: the naming, the size cap and the LEVEL gate are unit-tested headlessly, and the
    /// Python validator in <c>Tools/Build/check_ground_textures.py</c> parses this same table.
    /// </summary>
    public static class GroundTextureRules
    {
        /// <summary>Folder under a <c>Resources/</c> directory. No leading or trailing slash.</summary>
        public const string ResourceFolder = "Textures/Ground";

        /// <summary>Mobile cap: a larger texture is a memory bug, not a style choice (LEGAL-01 / M5).</summary>
        public const int MaxTexturePixels = 1024;

        /// <summary>
        /// LEVEL 2 is "PBR materials" on the ladder, and LEVEL 0 is the pixel-parity contract: below LEVEL 2 no
        /// real texture may be bound, so a baseline capture cannot change because a file was dropped in.
        /// </summary>
        public const int FirstLevelThatMayBind = 2;

        /// <summary>The eight ground surfaces that accept a real texture set, in a stable order.</summary>
        public static readonly string[] MaterialIds = PbrGroundShaderRules.GroundSurfaceIds;

        public static bool IsGroundMaterial(string materialId)
        {
            if (string.IsNullOrEmpty(materialId)) return false;
            for (int i = 0; i < MaterialIds.Length; i++)
                if (string.Equals(MaterialIds[i], materialId, StringComparison.Ordinal)) return true;
            return false;
        }

        /// <summary>
        /// The canonical material id behind a material's *name*, or null when it is not a ground surface.
        ///
        /// The streamed world does not wear a material called <c>dirt_trail</c>: it wears one called
        /// <c>dirt_trail_128x128</c>, because <c>SceneBuilder.GetScaledPbrMaterial</c> bakes the chunk size into
        /// the name so two chunk scales can coexist. An exact-name check therefore matched **nothing** and the
        /// phone kept the generated 256 px brown maps on every terrain chunk — the barren repeating ground of
        /// BUG 5 — while the eight real 1K CC0 sets sat in Resources, loaded by nobody. This strips the scale
        /// suffix (<c>_128x128</c>), Unity's duplicate suffix (<c> (Instance)</c>, <c> (1)</c>) and a trailing
        /// <c>_albedo</c>/<c>_normal</c>/<c>_roughness</c> slot suffix, then matches the remaining id exactly.
        /// </summary>
        public static string BaseMaterialId(string materialName)
        {
            if (string.IsNullOrEmpty(materialName)) return null;
            string name = materialName.Trim();
            // Unity appends " (Instance)" to a runtime instance and " (1)" to a duplicated asset.
            int paren = name.IndexOf(" (", StringComparison.Ordinal);
            if (paren > 0) name = name.Substring(0, paren).Trim();
            // A scaled terrain material: <id>_<width>x<height>.
            int scale = name.LastIndexOf('_');
            if (scale > 0)
            {
                string tail = name.Substring(scale + 1);
                int x = tail.IndexOf('x');
                if (x > 0 && x < tail.Length - 1 && IsAllDigits(tail, 0, x) && IsAllDigits(tail, x + 1, tail.Length))
                    name = name.Substring(0, scale);
            }
            // A texture slot name: <id>_albedo / _normal / _roughness.
            for (int map = 0; map < 3; map++)
            {
                string suffix = MapSuffix((GroundTextureMap)map);
                if (name.Length <= suffix.Length || !name.EndsWith(suffix, StringComparison.Ordinal)) continue;
                string stripped = name.Substring(0, name.Length - suffix.Length);
                if (IsGroundMaterial(stripped)) name = stripped;
                break;
            }
            return IsGroundMaterial(name) ? name : null;
        }

        static bool IsAllDigits(string text, int start, int end)
        {
            if (end <= start) return false;
            for (int i = start; i < end; i++)
                if (text[i] < '0' || text[i] > '9') return false;
            return true;
        }

        /// <summary>May a renderer wearing a material with this *name* be rebound onto real textures?</summary>
        public static bool MayRebindName(string materialName) => BaseMaterialId(materialName) != null;

        public static string MapSuffix(GroundTextureMap map)
        {
            switch (map)
            {
                case GroundTextureMap.Albedo: return "_albedo";
                case GroundTextureMap.Normal: return "_normal";
                case GroundTextureMap.Roughness: return "_roughness";
                default: return "_albedo";
            }
        }

        /// <summary>The slot name for one map of one ground material, e.g. <c>mud_wetland_normal</c>.</summary>
        public static string SlotName(string materialId, GroundTextureMap map)
        {
            if (string.IsNullOrEmpty(materialId)) return string.Empty;
            return materialId + MapSuffix(map);
        }

        /// <summary>The path handed to <c>Resources.Load&lt;Texture2D&gt;</c>. Never a leading slash.</summary>
        public static string ResourcePath(string materialId, GroundTextureMap map)
        {
            string slot = SlotName(materialId, map);
            return slot.Length == 0 ? ResourceFolder : ResourceFolder + "/" + slot;
        }

        /// <summary>Everything a shipped file may be called; the README and the validator both use this list.</summary>
        public static string[] AllSlots
        {
            get
            {
                var slots = new string[MaterialIds.Length * 3];
                int n = 0;
                for (int i = 0; i < MaterialIds.Length; i++)
                    for (int map = 0; map < 3; map++)
                        slots[n++] = SlotName(MaterialIds[i], (GroundTextureMap)map);
                return slots;
            }
        }

        /// <summary>May a real texture be bound at this LEVEL? False for the parity baseline (0 and 1).</summary>
        public static bool ShouldBindRealTextures(int fidelityLevel) => fidelityLevel >= FirstLevelThatMayBind;

        /// <summary>True when a texture is small enough to ship on a Moto G45 (either orientation).</summary>
        public static bool IsAcceptableSize(int width, int height) =>
            width > 0 && height > 0 && width <= MaxTexturePixels && height <= MaxTexturePixels;

        /// <summary>
        /// True when the material may lose its generated maps. Restated here so the binder has one condition to
        /// read, and so a test can prove that the eight ground ids are the only ones ever rebound.
        /// </summary>
        public static bool MayRebind(string materialId) => IsGroundMaterial(materialId);
    }
}
