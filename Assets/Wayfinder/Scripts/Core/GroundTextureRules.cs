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
